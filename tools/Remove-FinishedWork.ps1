# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Removes the worktrees and branches whose work is all in origin/main (sgc-labs/Chappaai#208).

.DESCRIPTION
Run by tests\check.ps1 after a successful push, so finished work is cleared away every time and does not pile up.
A worktree under the repository is removed only when all of these hold:
- every commit it has is in origin/main (its HEAD is an ancestor of origin/main, or each of its commits has the same change there);
- it has no changed, staged or untracked files (files git ignores, such as build output, do not count);
- it has no files in docs/audit/reports, nor does a submodule in it: git ignores them, so removing the worktree would delete the only copy;
- nothing has happened in it for -IdleMinutes (default 120): no commit and no change to its index, so a session still working in it is left alone;
- each submodule in it (lib\sgc-shared) has no commit that is not on a remote.
Then each local branch other than main, and not checked out in a worktree that is kept, is deleted when all its changes are in origin/main.
Everything else is kept and listed with the reason. The main worktree, main and origin are never touched. Windows PowerShell 5.1.

.PARAMETER Repo
Any folder of the repository. Default: the current folder.

.PARAMETER IdleMinutes
How long a worktree must have been untouched before it is removed.

.PARAMETER WhatIf
Says what would be removed, and removes nothing.
#>
param(
    [string]$Repo = (Get-Location).Path,
    [int]$IdleMinutes = 120,
    [switch]$WhatIf
)
$ErrorActionPreference = 'Continue'

function Invoke-Git([string[]]$GitArgs) {
    $o = @(& git -C $Repo @GitArgs 2>&1 | ForEach-Object { [string]$_ })
    $script:GitCode = $LASTEXITCODE
    return , $o
}
function Test-AllInMain([string]$rev) {
    # true when the commits of $rev not in origin/main all have the same change there (rebased, cherry-picked or squashed one by one)
    [void](Invoke-Git @('merge-base', '--is-ancestor', $rev, 'origin/main'))
    if ($script:GitCode -eq 0) { return $true }
    $cherry = Invoke-Git @('cherry', 'origin/main', $rev)
    if ($script:GitCode -ne 0) { return $false }
    return -not @($cherry | Where-Object { $_ -match '^\+' }).Count
}
function Test-HasAuditReports([string]$folder) {
    # audit reports and test records are ignored by git, so a plain status calls a folder that holds them clean
    $o = @(& git --no-optional-locks -C $folder status --porcelain --ignored -- docs/audit/reports 2>$null)
    return [bool]($LASTEXITCODE -ne 0 -or @($o | Where-Object { $_ -like '!!*' }).Count)
}

$top = (Invoke-Git @('rev-parse', '--show-toplevel'))[0]
if ($script:GitCode -ne 0) { "Remove-FinishedWork: $Repo is not in a git repository"; exit 1 }
[void](Invoke-Git @('rev-parse', '--verify', '-q', 'origin/main'))
if ($script:GitCode -ne 0) { 'Remove-FinishedWork: there is no origin/main to compare with, so nothing was removed'; exit 0 }
$Repo = $top
$cutoff = (Get-Date).AddMinutes(-$IdleMinutes)

# git worktree list --porcelain: blocks of "worktree <path>", "HEAD <sha>", "branch refs/heads/<name>" or "detached", "locked", "prunable"
$trees = @()
$cur = $null
foreach ($l in (Invoke-Git @('worktree', 'list', '--porcelain'))) {
    if ($l -match '^worktree (.+)$') { $cur = [ordered]@{ Path = $Matches[1]; Head = ''; Branch = ''; Locked = $false; Prunable = $false; Subs = 0 }; $trees += $cur }
    elseif ($null -ne $cur -and $l -match '^HEAD (\w+)') { $cur.Head = $Matches[1] }
    elseif ($null -ne $cur -and $l -match '^branch refs/heads/(.+)$') { $cur.Branch = $Matches[1] }
    elseif ($null -ne $cur -and $l -match '^locked') { $cur.Locked = $true }
    elseif ($null -ne $cur -and $l -match '^prunable') { $cur.Prunable = $true }
}

$removed = @(); $kept = @(); $keptBranches = @{}
foreach ($t in @($trees | Select-Object -Skip 1)) {
    $name = Split-Path -Leaf $t.Path
    $why = $null
    if ($t.Prunable) { $why = $null }   # its folder is gone: prune below takes it
    elseif ($t.Locked) { $why = 'locked' }
    elseif (-not (Test-AllInMain $t.Head)) { $why = 'has work not in main' }
    else {
        # when it was last used: read before anything here touches it (a plain git status rewrites the index, which would look like use)
        $gitDir = (& git -C $t.Path rev-parse --absolute-git-dir 2>$null)
        $index = if ($gitDir) { Join-Path $gitDir 'index' } else { '' }
        $last = [datetime]::MinValue
        if ($index -and (Test-Path -LiteralPath $index)) { $last = (Get-Item -LiteralPath $index).LastWriteTime }
        $ct = (& git -C $t.Path log -1 --format=%ct 2>$null)
        if ($ct) { $c = [DateTimeOffset]::FromUnixTimeSeconds([long]$ct).LocalDateTime; if ($c -gt $last) { $last = $c } }
        $dirty = @(& git --no-optional-locks -C $t.Path status --porcelain --untracked-files=normal 2>$null)
        if ($LASTEXITCODE -ne 0) { $why = 'its status could not be read' }
        elseif ($dirty.Count) { $why = 'has uncommitted or untracked files' }
        elseif (Test-HasAuditReports $t.Path) { $why = 'has files in docs/audit/reports, which git does not keep' }
        elseif ($last -gt $cutoff) { $why = "used in the last $IdleMinutes minutes" }
        else {
            # a submodule (lib\sgc-shared in the app repositories) keeps its own git folder inside this worktree's, and removing the worktree deletes it:
            # keep the worktree while that copy has a commit no remote has, on any branch or a detached HEAD
            $subs = @(& git -C $t.Path submodule --quiet foreach --recursive 'echo $displaypath' 2>$null | Where-Object { $_ })
            foreach ($s in $subs) {
                $ahead = @(& git -C (Join-Path $t.Path $s) log --format=%h HEAD --branches --not --remotes 2>$null)
                if ($LASTEXITCODE -ne 0 -or $ahead.Count) { $why = "its copy of $s has commits that are not pushed"; break }
                if (Test-HasAuditReports (Join-Path $t.Path $s)) { $why = "its copy of $s has files in docs/audit/reports, which git does not keep"; break }
            }
            $t.Subs = $subs.Count
        }
    }
    if ($t.Prunable) { continue }
    if ($why) { $kept += "$name ($why)"; if ($t.Branch) { $keptBranches[$t.Branch] = $true }; continue }
    if ($WhatIf) { $removed += $name; continue }
    # git removes a worktree with submodules only with --force; the checks above already found it clean, idle and with nothing unpushed
    $force = @(if ($t.Subs) { '--force' })
    [void](Invoke-Git (@('worktree', 'remove') + $force + @($t.Path)))
    if ($script:GitCode -eq 0) { $removed += $name }
    else { $kept += "$name (git would not remove it)"; if ($t.Branch) { $keptBranches[$t.Branch] = $true } }
}
if (-not $WhatIf) { [void](Invoke-Git @('worktree', 'prune')) }

$current = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD'))[0]
$deleted = @(); $keptB = @()
foreach ($b in (Invoke-Git @('for-each-ref', '--format=%(refname:short)', 'refs/heads/'))) {
    # a branch checked out in a kept worktree is in $keptBranches; one in a removed worktree is free now
    if (-not $b -or $b -eq 'main' -or $b -eq $current -or $keptBranches.ContainsKey($b)) { continue }
    if (-not (Test-AllInMain $b)) { $keptB += $b; continue }
    if ($WhatIf) { $deleted += $b; continue }
    [void](Invoke-Git @('branch', '-D', $b))
    if ($script:GitCode -eq 0) { $deleted += $b } else { $keptB += $b }
}

$verb = if ($WhatIf) { 'would remove' } else { 'removed' }
"Finished work: $verb $($removed.Count) worktree(s) and $($deleted.Count) branch(es) whose work is all in main; kept $($kept.Count) worktree(s) and $($keptB.Count) other branch(es)."
foreach ($k in $kept) { "  kept worktree $k" }
if ($keptB.Count) { "  kept branches with work not in main: $($keptB -join ', ')" }
exit 0
