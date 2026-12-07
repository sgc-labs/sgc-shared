# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors

<#
.SYNOPSIS
Has Claude (Opus, paid from the plan's API credits) review the commits since a base, read-only (#11).

.DESCRIPTION
Reviews base...HEAD of a repository: the diff plus whatever tracked files the reviewer chooses to
read. It cannot change, run or fetch anything. Writes a Markdown report and prints its path and
an estimate of what it cost. Check each finding against the code before acting on it.

.PARAMETER Repo
The repository (any folder inside it). Default: the current folder.

.PARAMETER Base
What to compare with. Default: origin/main.

.PARAMETER Effort
low, medium, high (default), xhigh or max. Higher reads more and costs more.

.PARAMETER Focus
Extra things to look at hard, in a sentence.

.PARAMETER Out
Where to write the report. Default: $HOME\.sgc-labs\reports\review-<repo>-<commit>.md

.EXAMPLE
tools\claude\Invoke-ClaudeReview.ps1 -Repo $HOME\sgc-labs\PuddleJumper -Focus 'the new elevation path'
#>
param(
    [string]$Repo = (Get-Location).Path,
    [string]$Base = 'origin/main',
    [ValidateSet('low', 'medium', 'high', 'xhigh', 'max')][string]$Effort = 'high',
    [string]$Focus = '',
    [string]$Model = 'claude-opus-5-5',
    [int]$MaxIterations = 80,
    [string]$Out = ''
)

. (Join-Path $PSScriptRoot 'ClaudeTools.ps1')

$top = (git -C $Repo rev-parse --show-toplevel 2>$null)
if (-not $top) { throw "$Repo is not inside a git repository." }
if (-not $Out) {
    $name = Split-Path $top -Leaf
    $short = (git -C $top rev-parse --short=10 HEAD)
    $Out = Join-Path (Get-SgcClaudeHome) "reports\review-$name-$short.md"
}

$pyArgs = @('--repo', $top, '--base', $Base, '--out', $Out, '--model', $Model, '--effort', $Effort,
    '--max-iterations', $MaxIterations)
if ($Focus) { $pyArgs += @('--focus', $Focus) }
$code = Invoke-SgcClaudePython -Script 'review.py' -Arguments $pyArgs
exit $code
