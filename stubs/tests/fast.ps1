# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# fast.ps1 - a quick answer while working. It is the shared library's, run from lib\sgc-shared\tests\fast.ps1, which says what it does and takes.
# It never stands in for tests\check.ps1. The same file is in every app; its master is the library's stubs\.
$repo = Split-Path -Parent $PSScriptRoot
$fast = Join-Path $repo 'lib\sgc-shared\tests\fast.ps1'
if (-not (Test-Path -LiteralPath $fast -PathType Leaf)) { Write-Host 'FAIL  the shared library is not in lib\sgc-shared. Run: git submodule update --init' -ForegroundColor Red; exit 1 }
$global:LASTEXITCODE = 1
& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File $fast -Repo $repo @args
exit $LASTEXITCODE
