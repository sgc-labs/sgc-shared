# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Run-ElevatedTests.ps1 - runs the tests that need an administrator (the [ElevatedFact] ones: real registry, real folders, real
# permissions), by starting itself again with Windows' administrator prompt, and writes what they said to
# tests\elevated-results.txt (not committed). The tests leave the PC as they found it: scratch folders under the profile, a
# randomly named event log source removed afterwards, and no service, no tor and no proxy touched.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-ElevatedTests.ps1
param([switch]$Elevated)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$result = Join-Path $PSScriptRoot 'elevated-results.txt'
if (-not $Elevated) {
    Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -Verb RunAs -Wait -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-Elevated')
    if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result } else { 'No results were written: the administrator prompt was declined or the run failed.' }
    return
}
Set-Location -LiteralPath $repo
$dotnet = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'
& $dotnet test (Join-Path $repo 'tests\Midway.Core.Tests') --nologo 2>&1 | Tee-Object -FilePath $result | Out-Null
$lines = @(Get-Content -LiteralPath $result | Where-Object { $_ -match '^\s*(Passed|Failed)!\s|^\s*Failed\s|Skipped' })
Set-Content -LiteralPath $result -Value (@("Run at $([DateTime]::Now.ToString('s')) elevated") + $lines)
