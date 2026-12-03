# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Run-ElevatedTests.ps1 - runs the tests that need an administrator (the [ElevatedFact] ones: real registry, real folders, real
# permissions), by starting itself again with Windows' administrator prompt, and writes what they said to
# tests\elevated-results.txt (not committed). The tests leave the PC as they found it: scratch folders under the profile and a
# randomly named event log source removed afterwards, and no tor and no existing service touched. One test is the exception to
# "no service, no proxy": SnowflakeLifecycleWindowsTests sets up, changes and removes a real throwaway proxy service named
# MidwayTest<random> with the real proxy program (needs snowflake\midway-snowflake.exe), which for a short time talks to the
# Tor Project's servers. It never runs on a PC that already has a proxy service of any name, or in a container: it is then
# skipped, and the results say so ("Skipped" and the reason; look for it before trusting a run to have covered the lifecycle).
# If the elevated run fails before the tests, the reason is written to the same file (the elevated window closes by itself).
# It tests what is already built (--no-build), so build first (dotnet build, on the solution in the repository root) and the administrator account needs no packages. It runs the tests of the shared library (tests\Sgc.Core.Tests) and of Puddle Jumper's code (tests\PuddleJumper.Core.Tests, which holds the lifecycle test).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-ElevatedTests.ps1
param([switch]$Elevated, [string]$DotnetPath = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$result = Join-Path $PSScriptRoot 'elevated-results.txt'
# where the SDK is: a copy in probes\dotnet-sdk (not committed) first, then a user-level install (the one on the PATH may be only the runtime, with no SDK), then the PATH and Program Files
function Find-Dotnet {
    $places = @((Join-Path (Split-Path -Parent $PSScriptRoot) 'probes\dotnet-sdk\dotnet.exe'), (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'), (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'))
    $c = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($c -and $c.Source) { $places += $c.Source }
    foreach ($p in $places) {
        if (Test-Path -LiteralPath $p) { return $p }
    }
    return ''
}
if (-not $Elevated) {
    if (Test-Path -LiteralPath $result) { Remove-Item -LiteralPath $result -Force }
    # Windows PowerShell by its fixed place: $PSHOME is PowerShell 7's folder when this is run from PowerShell 7, which has no powershell.exe
    $winPs = Join-Path ([Environment]::GetFolderPath('System')) 'WindowsPowerShell\v1.0\powershell.exe'
    # the SDK is found here, as the person, and handed over: the elevated copy may be another account with another profile
    $sdk = Find-Dotnet
    Start-Process -FilePath $winPs -Verb RunAs -Wait -WorkingDirectory $repo -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'), '-Elevated', '-DotnetPath', ('"' + $sdk + '"'))
    if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result } else { 'No results were written: the administrator prompt was declined or the elevated run could not start.' }
    return
}
try {
    Set-Content -LiteralPath $result -Value ("Started elevated at $([DateTime]::Now.ToString('s')) as " + [Security.Principal.WindowsIdentity]::GetCurrent().Name)
    Set-Location -LiteralPath $repo
    $dotnet = if ($DotnetPath -and (Test-Path -LiteralPath $DotnetPath)) { $DotnetPath } else { Find-Dotnet }
    if (-not $dotnet) { $dotnet = $DotnetPath }
    if (-not $dotnet -or -not (Test-Path -LiteralPath $dotnet)) {
        $why = try { Get-Item -LiteralPath $DotnetPath -ErrorAction Stop | Out-Null; 'Get-Item worked' } catch { $_.Exception.Message }
        $acl = try { (Get-Acl -LiteralPath (Split-Path -Parent $DotnetPath) -ErrorAction Stop).AccessToString } catch { $_.Exception.Message }
        throw ("dotnet was not found at $DotnetPath. Running as $([Security.Principal.WindowsIdentity]::GetCurrent().Name); Get-Item said: $why; the folder's permissions: $acl")
    }
    $raw = Join-Path $PSScriptRoot 'elevated-raw.txt'
    # plain .NET for the file, not Tee-Object: that cmdlet's module can fail to load in an elevated session
    $out = @()
    # the shared library's tests and Puddle Jumper's code's, whichever this repository has (the shared library's own repository has the first, Puddle Jumper's has the second, and the library's tests are not in an app's repository)
    foreach ($project in 'Sgc.Core.Tests', 'PuddleJumper.Core.Tests') {
        if (-not (Test-Path -LiteralPath (Join-Path $repo "tests\$project"))) { continue }
        $out += @(& $dotnet test (Join-Path $repo "tests\$project") --nologo --no-build 2>&1 | ForEach-Object { "$_" })
    }
    [IO.File]::WriteAllLines($raw, [string[]]$out)
    $lines = @(Get-Content -LiteralPath $raw | Where-Object { $_ -match '^\s*(Passed|Failed)!\s|^\s*Failed\s|Skipped|error|warn' })
    Set-Content -LiteralPath $result -Value (@("Run at $([DateTime]::Now.ToString('s')) elevated") + $lines)
}
catch {
    Set-Content -LiteralPath $result -Value ("The elevated run failed before or during the tests: " + $_.Exception.Message + [Environment]::NewLine + $_.ScriptStackTrace)
}
