# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Run-ElevatedTests.ps1 - runs the tests that need an administrator (the [ElevatedFact] ones: real registry, real folders, real
# permissions, and the whole life of a throwaway proxy: a service with a random name, set up, changed and removed again), by starting
# itself again with Windows' administrator prompt, and writes what they said to tests\elevated-results.txt (not committed). The tests
# leave the PC as they found it: scratch folders, a randomly named event log source, service, speed limit and folder removed afterwards.
# The proxy test skips itself if a proxy of ours is already set up on this PC, and never touches tor.
# If the elevated run fails before the tests, the reason is written to the same file (the elevated window closes by itself).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-ElevatedTests.ps1
param([switch]$Elevated)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$result = Join-Path $PSScriptRoot 'elevated-results.txt'
if (-not $Elevated) {
    if (Test-Path -LiteralPath $result) { Remove-Item -LiteralPath $result -Force }
    # Windows PowerShell by its fixed place: $PSHOME is PowerShell 7's folder when this is run from PowerShell 7, which has no powershell.exe
    $winPs = Join-Path ([Environment]::GetFolderPath('System')) 'WindowsPowerShell\v1.0\powershell.exe'
    Start-Process -FilePath $winPs -Verb RunAs -Wait -WorkingDirectory $repo -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'), '-Elevated')
    if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result } else { 'No results were written: the administrator prompt was declined or the elevated run could not start.' }
    return
}
try {
    Set-Content -LiteralPath $result -Value ("Started elevated at $([DateTime]::Now.ToString('s')) as " + [Security.Principal.WindowsIdentity]::GetCurrent().Name)
    Set-Location -LiteralPath $repo
    $dotnet = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'
    if (-not (Test-Path -LiteralPath $dotnet)) { throw "dotnet was not found at $dotnet (an administrator account with its own profile cannot see the user-level SDK)" }
    $raw = Join-Path $PSScriptRoot 'elevated-raw.txt'
    & $dotnet test (Join-Path $repo 'tests\Midway.Core.Tests') --nologo 2>&1 | Tee-Object -FilePath $raw | Out-Null
    $lines = @(Get-Content -LiteralPath $raw | Where-Object { $_ -match '^\s*(Passed|Failed)!\s|^\s*Failed\s|Skipped|error|warn' })
    Set-Content -LiteralPath $result -Value (@("Run at $([DateTime]::Now.ToString('s')) elevated") + $lines)
}
catch {
    Set-Content -LiteralPath $result -Value ("The elevated run failed before or during the tests: " + $_.Exception.Message + [Environment]::NewLine + $_.ScriptStackTrace)
}
