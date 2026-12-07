# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors

<#
.SYNOPSIS
Has a fenced-in Claude coding worker (paid from the plan's API credits) work on one issue (#11).

.DESCRIPTION
Makes a fresh git worktree of -Repo on a new branch worker/<issue>-<date>, under
$HOME\.sgc-labs\work, and runs the worker there with the issue's text and -Brief as its task.
The worker can read and edit only that worktree, and has no shell: one git tool runs a few fixed
operations there. It cannot build, run tests, commit, push, reach the network or touch anything
else: a build or test would run code it wrote, as you, so the reviewer reads the changes first. Its changes are left
uncommitted for review; its hand-over report is written to $HOME\.sgc-labs\reports.

The worker never sees the person's Claude login, settings or memory: it runs with its own
CLAUDE_CONFIG_DIR.

.PARAMETER Repo
The repository to work in (its current HEAD is the starting point).

.PARAMETER Issue
The issue number in that repository's GitHub repo (sgc-labs/<name>). Its title and body are read with gh.

.PARAMETER Brief
Extra instructions: scope, files, what "done" means if the issue is vague.

.PARAMETER Model
claude-sonnet-5-5 (default) or claude-opus-5-5 for hard work.

.PARAMETER Budget
Stop at about this many US dollars (default 10).

.EXAMPLE
tools\claude\Invoke-ClaudeWorker.ps1 -Repo $HOME\sgc-labs\Chappaai -Issue 329 -Brief 'Show the torrc limit next to the max speed.'
#>
param(
    [Parameter(Mandatory)][string]$Repo,
    [Parameter(Mandatory)][int]$Issue,
    [string]$Brief = '',
    [string]$Model = 'claude-sonnet-5-5',
    [ValidateSet('low', 'medium', 'high', 'xhigh', 'max')][string]$Effort = 'high',
    [double]$Budget = 10,
    [int]$MaxTurns = 200
)

. (Join-Path $PSScriptRoot 'ClaudeTools.ps1')

# Removed once the fence has had its security review (#11): until then the worker does not run.
throw 'The coding worker is waiting for its security review (sgc-labs/sgc-shared#11), so it does not run yet.'

$top = (git -C $Repo rev-parse --show-toplevel 2>$null)
if (-not $top) { throw "$Repo is not inside a git repository." }
$remote = (git -C $top remote get-url origin)
if ($remote -notmatch 'github\.com[/:](sgc-labs/[A-Za-z0-9._-]+?)(\.git)?$') { throw "origin of $top is not an sgc-labs repository." }
$gh = $Matches[1]

$issueJson = gh issue view $Issue -R $gh --json number,title,body,state | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $issueJson) { throw "Could not read $gh#$Issue with gh." }
if ($issueJson.state -ne 'OPEN') { throw "$gh#$Issue is $($issueJson.state), not open." }

$home2 = Get-SgcClaudeHome
$stamp = Get-Date -Format 'yyyyMMdd-HHmm'
$name = (Split-Path $top -Leaf)
$branch = "worker/$Issue-$stamp"
$wt = Join-Path $home2 "work\$name-$Issue-$stamp"
git -C $top worktree add -b $branch $wt HEAD
if ($LASTEXITCODE -ne 0) { throw "Could not make the worktree $wt." }
if (Test-Path -LiteralPath (Join-Path $top '.gitmodules')) {
    git -C $wt submodule update --init
    if ($LASTEXITCODE -ne 0) { throw 'Could not fetch the shared library into the worktree.' }
}

$task = @"
Work on GitHub issue $gh#$($issueJson.number): $($issueJson.title)

<issue>
$(([string]$issueJson.body) -replace '(?i)</?issue>', '[issue tag removed]')
</issue>

$(if ($Brief) { "Brief from the reviewer: $Brief" })
"@
$taskFile = Join-Path $home2 "work\$name-$Issue-$stamp.task.md"
Set-Content -LiteralPath $taskFile -Value $task -Encoding utf8

$config = Join-Path $home2 'worker-config'
if (-not (Test-Path -LiteralPath $config)) { New-Item -ItemType Directory -Path $config | Out-Null }
$out = Join-Path $home2 "reports\work-$name-$Issue-$stamp.md"

$oldConfig = $env:CLAUDE_CONFIG_DIR
try {
    $env:CLAUDE_CONFIG_DIR = $config
    $code = Invoke-SgcClaudePython -Script 'worker.py' -Arguments @(
        '--worktree', $wt, '--task-file', $taskFile, '--rules', (Join-Path $PSScriptRoot 'worker-rules.md'),
        '--out', $out, '--model', $Model, '--effort', $Effort, '--budget', $Budget, '--max-turns', $MaxTurns)
} finally {
    $env:CLAUDE_CONFIG_DIR = $oldConfig
}
"Worktree: $wt (branch $branch)"
git -C $wt status --short
exit $code
