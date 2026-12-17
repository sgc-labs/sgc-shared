# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
The server-side half of the pre-release gate (AGENTS.md section 7): the check the Audit workflow runs on GitHub's machines, whose passing
`audit` check a release tag on GitHub requires.

.DESCRIPTION
The release audit and the installer test stay on the developer's PC (their records are git-ignored on purpose). The local gate,
tools/Test-ReleaseGate.ps1, decides whether they pass; tools/Start-ReleaseAttestation.ps1 runs it and, only when it passes, pushes a
branch named attest/<the commit the release audit covered>-<verdict> at the commit, which starts the Audit workflow. This script is what
the workflow runs. It cannot read the audit, so it checks only what a repository can show:

  - both commits are full, lower-case commit ids, and the first is the commit this run checked out (so a run for one commit is never
    taken for another);
  - the audited commit is that commit or an ancestor of it;
  - since the audit, only version lines of the version files have changed, by the list in docs/audit/release-gate.json as it was AT the
    audited commit (a later edit of that file cannot widen what counts as a version line);
  - the verdict is PASS (the audit passed and its report lists no BLOCKER or MAJOR), or SIGNED-OFF (the audit did not pass, or passed
    and listed a BLOCKER or MAJOR, and the Product Owner's sign-off naming every one is recorded beside it, as the local gate checks).

GitHub's tag rule (ruleset "release tags: only on an audited commit") then refuses any v* tag, and any published release, on a commit
without a passing `audit` check from GitHub Actions. This script does not replace the local gate: it is the lock on the door the local
gate is the key to. Anyone who may push to the repository can still make an attest/ branch by hand, and an administrator can change the
rule; both are deliberate, visible acts, and AGENTS.md section 7 forbids them.

Windows PowerShell 5.1 and PowerShell 7 (the runner's). Exit code: 0 passes, 1 refused.

.EXAMPLE
pwsh -File tools/Test-AuditAttestation.ps1 -Commit <40 hex> -Audited <40 hex> -Verdict PASS
#>
param(
    [string]$Repo = '.',
    [string]$Commit = '',
    [string]$Audited = '',
    [string]$Verdict = ''
)
$ErrorActionPreference = 'Stop'

function Write-Refusal([string]$Why) {
    $text = "Audit check: REFUSED. $Why"
    Write-Host $text
    if ($env:GITHUB_STEP_SUMMARY) { Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $text }
    exit 1
}
function Invoke-Git([string[]]$GitArgs) {
    $out = @(& git -C $script:Root @GitArgs 2>$null | ForEach-Object { [string]$_ })
    $script:GitCode = $LASTEXITCODE
    return , $out
}

# \z, not $: a trailing line end must not pass
if ($Commit -cnotmatch '^[0-9a-f]{40}\z') { Write-Refusal 'The commit input is not a full, lower-case commit id.' }
if ($Audited -cnotmatch '^[0-9a-f]{40}\z') { Write-Refusal 'The audited-commit input is not a full, lower-case commit id.' }
if ($Verdict -cnotmatch '^(PASS|SIGNED-OFF)\z') { Write-Refusal 'The verdict input is neither PASS nor SIGNED-OFF.' }

$top = @(& git -C $Repo rev-parse --show-toplevel 2>$null)
if ($LASTEXITCODE -ne 0 -or $top.Count -eq 0) { Write-Refusal "$Repo is not a git repository." }
$script:Root = ([string]$top[0]).Trim()

$head = Invoke-Git @('rev-parse', 'HEAD')
if ($script:GitCode -ne 0 -or $head.Count -eq 0 -or ([string]$head[0]).Trim() -cne $Commit) { Write-Refusal 'The commit input is not the commit this run checked out.' }
foreach ($c in @($Commit, $Audited)) {
    [void](Invoke-Git @('cat-file', '-e', "$c^{commit}"))
    if ($script:GitCode -ne 0) { Write-Refusal "$($c.Substring(0, 9)) is not a commit in this repository (the checkout must hold the whole history)." }
}
[void](Invoke-Git @('merge-base', '--is-ancestor', $Audited, $Commit))
if ($script:GitCode -ne 0) { Write-Refusal "The audited commit $($Audited.Substring(0, 9)) is not an ancestor of $($Commit.Substring(0, 9))." }

# the list of version files and the version line, as they were at the audited commit
$raw = Invoke-Git @('show', "${Audited}:docs/audit/release-gate.json")
if ($script:GitCode -ne 0) { Write-Refusal "The audited commit $($Audited.Substring(0, 9)) has no docs/audit/release-gate.json." }
try { $config = ($raw -join "`n") | ConvertFrom-Json } catch { Write-Refusal 'docs/audit/release-gate.json at the audited commit is not valid JSON.' }
$versionFiles = @($config.versionFiles | ForEach-Object { ([string]$_).Replace('\', '/') })
$versionLine = [string]$config.versionLine
if ($versionFiles.Count -eq 0 -or -not $versionLine) { Write-Refusal 'docs/audit/release-gate.json at the audited commit must name versionFiles and versionLine.' }

if ($Audited -cne $Commit) {
    $names = Invoke-Git @('-c', 'core.quotepath=off', 'diff', '--name-only', '--no-renames', '--no-ext-diff', '--ignore-submodules=none', $Audited, $Commit)
    if ($script:GitCode -ne 0) { Write-Refusal 'The change since the audited commit could not be listed.' }
    foreach ($n in $names) {
        if ($n -and $versionFiles -cnotcontains $n) { Write-Refusal "Since the audit, $n changed, and it is not a version file." }
    }
    foreach ($l in (Invoke-Git @('-c', 'core.quotepath=off', 'diff', '--numstat', '--no-renames', '--no-ext-diff', '--ignore-submodules=none', $Audited, $Commit))) {
        if ($l -match '^-\t-\t(.+)$') { Write-Refusal "Since the audit, $($Matches[1]) changed as a binary file, so its lines cannot be read." }
    }
    if ($script:GitCode -ne 0) { Write-Refusal 'The change since the audited commit could not be listed.' }
    $file = ''; $inHunk = $false
    foreach ($l in (Invoke-Git @('-c', 'core.quotepath=off', 'diff', '-U0', '--text', '--no-textconv', '--no-color', '--no-ext-diff', '--ignore-submodules=none', '--no-renames', '--src-prefix=a/', '--dst-prefix=b/', $Audited, $Commit))) {
        if ($l.StartsWith('diff --git ')) { $inHunk = $false; $file = ''; continue }
        if (-not $inHunk) {
            if ($l.StartsWith('+++ b/')) { $file = $l.Substring(6) }
            elseif ($l.StartsWith('--- a/') -and $file -eq '') { $file = $l.Substring(6) }
            if ($l.StartsWith('@@')) { $inHunk = $true }
            continue
        }
        if ($l.StartsWith('@@') -or $l.StartsWith('\')) { continue }
        # a line with no + or - is the rest of a changed line that holds a lone carriage return: a change of its own
        $changed = if ($l.StartsWith('+') -or $l.StartsWith('-')) { $l.Substring(1) } else { $l }
        if ($versionFiles -cnotcontains $file) { Write-Refusal "Since the audit, $file changed, and it is not a version file." }
        if ($changed -notmatch $versionLine) { Write-Refusal "Since the audit, $file changed on a line that is not a version line." }
    }
}

$text = "Audit check: PASS for $($Commit.Substring(0, 9)): the release audit covered $($Audited.Substring(0, 9)) ($Verdict)$(if ($Audited -cne $Commit) { ', and only version lines have changed since' })."
Write-Host $text
if ($env:GITHUB_STEP_SUMMARY) { Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $text }
exit 0
