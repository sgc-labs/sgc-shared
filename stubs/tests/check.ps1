# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# check.ps1 - the full check before a push. It is the shared library's, run from lib\sgc-shared\tests\check.ps1, which says what it does and takes.
# It stops when the library is missing, edited or not at the commit this one pins. The same file is in every app; its master is the library's stubs\.
$repo = Split-Path -Parent $PSScriptRoot
$lib = Join-Path $repo 'lib\sgc-shared'
$check = Join-Path $lib 'tests\check.ps1'
function Stop-Check([string]$Why) { Write-Host "FAIL  $Why" -ForegroundColor Red; exit 1 }
if (-not (Test-Path -LiteralPath $check -PathType Leaf)) { Stop-Check 'the shared library is not in lib\sgc-shared. Run: git submodule update --init' }
# (the top of a checkout of its own: in a plain folder git would answer for this repository)
if ((@(& git -C $lib rev-parse --is-inside-work-tree --show-prefix 2>$null) -join '') -ne 'true') { Stop-Check 'the shared library in lib\sgc-shared is not a checkout of its own. Remove that folder, then run: git submodule update --init' }
$quiet = '-c', 'core.fsmonitor=false', '-c', 'core.ignoreStat=false'
$global:LASTEXITCODE = 127
$edits = @(& git -C $lib @quiet status --porcelain --untracked-files=all 2>&1)
if ($LASTEXITCODE -eq 0) { $edits += @(& git -C $lib @quiet ls-files -v 2>&1 | Where-Object { [string]$_ -cnotmatch '^H ' }) }   # not marked H: git was told not to look at it
if ($LASTEXITCODE -ne 0 -or $edits.Count) { Stop-Check 'the shared library in lib\sgc-shared has edits. See them with: git -C lib/sgc-shared status. Undo them, or commit them in the library. (If it shows none, git was told not to look: git -C lib/sgc-shared ls-files -v names those files, the ones not marked H. tests\fast.ps1 runs with edits.)' }
$at = [string](& git -C $lib rev-parse --verify -q HEAD)
$pin = [string](& git -C $repo rev-parse --verify -q HEAD:lib/sgc-shared)
if (-not $at -or $at -ne $pin) { Stop-Check "the shared library is at $at, but this commit pins $pin. Run: git submodule update, or, to take it, commit lib/sgc-shared first" }
$global:LASTEXITCODE = 1
& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File $check -Repo $repo @args
exit $LASTEXITCODE
