# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors

<#
.SYNOPSIS
Sends a half-price batch job to Claude with your own API key, or reads one back.

.DESCRIPTION
Jobs only propose; nothing in a repository or on GitHub is changed.
  wording  every user-facing file of -Repo, one request per file (beginner wording, old names, jargon)
  readmes  each README and doc of -Repo, read as a stranger
  issues   every open issue of sgc-labs (fetched with gh), for a tidy-up proposal; -Repo is the folder that
           holds the four repositories, or one of them with the others beside it
Batches usually finish within the hour. Read one back with -Collect <batch id> (add -Wait to wait).

.EXAMPLE
tools\claude\Invoke-ClaudeBulk.ps1 -Job wording -Repo $HOME\sgc-labs\PuddleJumper
tools\claude\Invoke-ClaudeBulk.ps1 -Collect msgbatch_01... -Wait
#>
param(
    [ValidateSet('wording', 'readmes', 'issues')][string]$Job,
    [string]$Repo = (Get-Location).Path,
    [string[]]$Globs = @(),
    [string]$Model = 'claude-sonnet-5-6',
    [ValidateSet('low', 'medium', 'high', 'xhigh', 'max')][string]$Effort = 'medium',
    [switch]$DryRun,
    [string]$Collect,
    [switch]$Wait
)

. (Join-Path $PSScriptRoot 'ClaudeTools.ps1')

if ($Collect) {
    $a = @('collect', $Collect)
    if ($Wait) { $a += '--wait' }
    exit (Invoke-SgcClaudePython -Script 'bulk.py' -Arguments $a)
}
if (-not $Job) { throw 'Give -Job wording, readmes or issues, or -Collect <batch id>.' }

$a = @('submit', $Job, '--model', $Model, '--effort', $Effort)
if ($DryRun) { $a += '--dry-run' }
if ($Job -eq 'issues') {
    # Every repository's key-like files are held against the issues: all four must be on this PC.
    $names = 'Chappaai', 'PuddleJumper', 'MALP', 'sgc-shared'
    $top = (git -C $Repo rev-parse --show-toplevel 2>$null)
    $places = @((Resolve-Path -LiteralPath $Repo -ErrorAction Stop).ProviderPath)
    if ($top) { $places += Split-Path -Parent $top }
    $family = $places | Where-Object { $p = $_; -not ($names | Where-Object { -not (Test-Path -LiteralPath (Join-Path $p $_)) }) } |
        Select-Object -First 1
    if (-not $family) { throw "$($names -join ', ') are not all in or beside $Repo. Give -Repo the folder that holds them." }
    foreach ($r in $names) { $a += @('--repo', (Join-Path $family $r)) }
    $all = foreach ($r in $names) {
        $list = gh issue list -R "sgc-labs/$r" --state open --limit 500 --json number,title,body,labels,createdAt,updatedAt | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0) { throw "gh could not list the issues of sgc-labs/$r." }
        foreach ($i in $list) {
            [pscustomobject]@{ id = "$r#$($i.number)"; title = $i.title; body = $i.body
                labels = @($i.labels | ForEach-Object { $_.name }); created = $i.createdAt; updated = $i.updatedAt }
        }
    }
    $file = Join-Path (Get-SgcClaudeHome) 'issues.json'
    ConvertTo-Json -InputObject @($all) -Depth 5 | Set-Content -LiteralPath $file -Encoding utf8
    $a += @('--issues-json', $file)
} else {
    $top = (git -C $Repo rev-parse --show-toplevel 2>$null)
    if (-not $top) { throw "$Repo is not inside a git repository." }
    $a += @('--repo', $top)
    if ($Globs.Count) { $a += '--globs'; $a += $Globs }
}
exit (Invoke-SgcClaudePython -Script 'bulk.py' -Arguments $a)
