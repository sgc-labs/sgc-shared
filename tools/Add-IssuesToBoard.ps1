# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Puts every open issue of this repository that is not on the SGC Labs roadmap board onto it (sgc-labs/sgc-shared#12).

.DESCRIPTION
The board (organisation project 1) has no workflow that adds new issues by itself, so tests\check.ps1 -Push runs this after each push; run it by hand
after a push made another way. It needs the GitHub CLI signed in with the project scope. It never fails: a board that cannot be read or written is said
in one line and the script ends with exit code 0, so it can never fail a push. An issue it adds has no Order set: place it on the board by hand.

.PARAMETER Repo
The repository's folder (its origin names the GitHub repository). Default: the current folder.

.PARAMETER WhatIf
Says which issues are missing and adds none.
#>
param(
    [string]$Repo = (Get-Location).Path,
    [string]$Owner = 'sgc-labs',
    [int]$Board = 1,
    [switch]$WhatIf
)

function Get-Lines([string]$What, [string[]]$GhArgs) {
    $all = @(& gh @GhArgs 2>&1)
    $code = $LASTEXITCODE
    if ($code -ne 0) {
        # gh's own last word says why (most often a sign-in without the project scope: gh auth refresh -s project)
        $why = @($all | Where-Object { $_ -is [Management.Automation.ErrorRecord] } | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_ }) | Select-Object -Last 1
        throw "could not read $What (gh exit code $code$(if ($why) { ': ' + $why }))"
    }
    return @($all | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] } | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_ })
}

try {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw 'the GitHub CLI (gh) is not installed' }
    $origin = [string](& git -C $Repo remote get-url origin 2>$null)
    $slug = ($origin -replace '^.*github\.com[:/]', '' -replace '\.git$', '').Trim()
    if ($slug -notmatch '^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$') { throw "this repository's origin is not on GitHub" }
    $open = Get-Lines "$slug's open issues" @('issue', 'list', '-R', $slug, '--state', 'open', '--limit', '1000', '--json', 'url', '--jq', '.[].url')
    $onBoard = Get-Lines 'the roadmap board' @('project', 'item-list', [string]$Board, '--owner', $Owner, '--limit', '5000', '--format', 'json', '--jq', '.items[].content.url')
    $missing = @($open | Where-Object { $onBoard -notcontains $_ })
    if (-not $missing.Count) { "the roadmap board has every open issue of $slug ($($open.Count))"; exit 0 }
    $numbers = ($missing | ForEach-Object { '#' + ($_ -replace '^.*/', '') }) -join ', '
    if ($WhatIf) { "not on the roadmap board: $numbers (nothing added: -WhatIf)"; exit 0 }
    $added = @()
    $failed = @()
    foreach ($url in $missing) {
        & gh project item-add $Board --owner $Owner --url $url 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) { $added += '#' + ($url -replace '^.*/', '') } else { $failed += '#' + ($url -replace '^.*/', '') }
    }
    if ($added.Count) { "added to the roadmap board: $($added -join ', ') (no Order set: place them on the board)" }
    if ($failed.Count) { "the roadmap board did not take: $($failed -join ', ')" }
} catch {
    "the roadmap board was not updated: $($_.Exception.Message)"
}
exit 0
