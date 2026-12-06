# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Run-ElevatedTests.ps1 - runs the tests that need an administrator (the [ElevatedFact] ones: real registry, real folders, real
# permissions), by starting itself again with Windows' administrator prompt, and writes what they said to
# tests\elevated-results.txt (not committed). The tests leave the PC as they found it: scratch folders under the profile and a
# randomly named event log source removed afterwards, and no tor and no existing service touched. One test is the exception to
# "no service, no proxy": SnowflakeLifecycleWindowsTests sets up, changes and removes a real throwaway proxy service named
# ChappaaiTest<random> with the real proxy program (needs snowflake\sgc-snowflake.exe), which for a short time talks to the
# Tor Project's servers. It never runs on a PC that already has a proxy service of any name, or in a container: it is then
# skipped, and the results say so ("Skipped" and the reason; look for it before trusting a run to have covered the lifecycle).
# If the elevated run fails before the tests, the reason is written to the same file (the elevated window closes by itself).
# It tests what is already built in Release (--no-build), so build first (dotnet build -c Release on the solution in the repository root; tests\check.ps1 does) and the administrator account needs no packages. It runs the tests of the shared library (tests\Sgc.Core.Tests) and of Puddle Jumper's code (tests\PuddleJumper.Core.Tests, which holds the lifecycle test).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-ElevatedTests.ps1
param([switch]$Elevated, [string]$DotnetPath = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$result = Join-Path $PSScriptRoot 'elevated-results.txt'
# where the SDK is: a copy in probes\dotnet-sdk (not committed) first, then a user-level install, then a copy in a neighbouring repository's probes, DOTNET_ROOT, the PATH and Program Files.
# Only a dotnet with an SDK beside it counts: the one in Program Files or on the PATH may be only the runtime, which cannot run tests
# and answers "The command could not be loaded" (the step 6 run of 5 Dec 2026).
function Test-Sdk([string]$exe) {
    if (-not $exe -or -not [IO.File]::Exists($exe)) { return $false }
    $sdk = [IO.Path]::Combine([IO.Path]::GetDirectoryName($exe), 'sdk')
    return [IO.Directory]::Exists($sdk) -and @([IO.Directory]::GetDirectories($sdk)).Count -gt 0
}
function Get-DotnetPlaces {
    $places = @(
        [IO.Path]::Combine((Split-Path -Parent $PSScriptRoot), 'probes\dotnet-sdk\dotnet.exe'),
        [IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'), 'Microsoft\dotnet\dotnet.exe'),
        [IO.Path]::Combine([Environment]::GetFolderPath('UserProfile'), 'AppData\Local\Microsoft\dotnet\dotnet.exe'),
        [IO.Path]::Combine($HOME, 'AppData\Local\Microsoft\dotnet\dotnet.exe'))
    # the profile the repository is in: an administrator prompt may run as another account, with another profile
    $root = Split-Path -Parent $PSScriptRoot
    if ($root -match '^([A-Za-z]:\\Users\\[^\\]+)\\') { $places += [IO.Path]::Combine($Matches[1], 'AppData\Local\Microsoft\dotnet\dotnet.exe') }
    # a copy in a neighbouring repository's probes\dotnet-sdk (one copy serves them all: the SDK is 780 MB)
    $parent = Split-Path -Parent $root
    if ($parent -and [IO.Directory]::Exists($parent)) {
        foreach ($d in [IO.Directory]::GetDirectories($parent)) { $places += [IO.Path]::Combine($d, 'probes\dotnet-sdk\dotnet.exe') }
    }
    if ($env:DOTNET_ROOT) { $places += [IO.Path]::Combine($env:DOTNET_ROOT, 'dotnet.exe') }
    $c = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($c -and $c.Source) { $places += $c.Source }
    if ($env:ProgramFiles) { $places += [IO.Path]::Combine($env:ProgramFiles, 'dotnet\dotnet.exe') }
    return $places
}
function Find-Dotnet {
    foreach ($p in Get-DotnetPlaces) {
        if (Test-Sdk $p) { return $p }
    }
    return ''
}
if (-not $Elevated) {
    if (Test-Path -LiteralPath $result) { Remove-Item -LiteralPath $result -Force }
    # Windows PowerShell by its fixed place: $PSHOME is PowerShell 7's folder when this is run from PowerShell 7, which has no powershell.exe
    $winPs = Join-Path ([Environment]::GetFolderPath('System')) 'WindowsPowerShell\v1.0\powershell.exe'
    # the SDK is found here, as the person, and handed over: the elevated copy may be another account with another profile
    # a path given with -DotnetPath first; if no SDK is found here, the elevated run looks for itself (it can see what this shell may not)
    $sdk = if (Test-Sdk $DotnetPath) { $DotnetPath } else { Find-Dotnet }
    if (-not $sdk) { "No .NET SDK was found from this window (as $([Security.Principal.WindowsIdentity]::GetCurrent().Name), profile $([Environment]::GetFolderPath('UserProfile'))): the elevated run will look for one itself." }
    Start-Process -FilePath $winPs -Verb RunAs -Wait -WorkingDirectory $repo -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'), '-Elevated', '-DotnetPath', ('"' + $sdk + '"'))
    if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result } else { 'No results were written: the administrator prompt was declined or the elevated run could not start.' }
    return
}
try {
    Set-Content -LiteralPath $result -Value ("Started elevated at $([DateTime]::Now.ToString('s')) as " + [Security.Principal.WindowsIdentity]::GetCurrent().Name)
    Set-Location -LiteralPath $repo
    $dotnet = if (Test-Sdk $DotnetPath) { $DotnetPath } else { Find-Dotnet }
    if (-not $dotnet) {
        throw ("no dotnet with an SDK was found (handed over: '$DotnetPath'; looked in $((Get-DotnetPlaces) -join ', ')). Install the .NET SDK, or put a copy in probes\dotnet-sdk. Running as $([Security.Principal.WindowsIdentity]::GetCurrent().Name)")
    }
    $raw = Join-Path $PSScriptRoot 'elevated-raw.txt'
    # plain .NET for the file, not Tee-Object: that cmdlet's module can fail to load in an elevated session
    $out = @()
    # the shared library's tests and Puddle Jumper's code's, whichever this repository has (the shared library's own repository has the first, Puddle Jumper's has the second, and the library's tests are not in an app's repository)
    foreach ($project in 'Sgc.Core.Tests', 'PuddleJumper.Core.Tests') {
        $folder = [IO.Path]::Combine($repo, 'tests', $project)
        if (-not [IO.Directory]::Exists($folder)) { continue }
        # dotnet is started directly, not with & and 2>&1: in Windows PowerShell a native program's line on stderr, with
        # $ErrorActionPreference at Stop, becomes an error that ends the run before its output is kept
        $start = New-Object Diagnostics.ProcessStartInfo
        $start.FileName = $dotnet
        $start.Arguments = '"test" "' + $folder + '" -c Release --nologo --no-build'
        $start.WorkingDirectory = $repo
        $start.EnvironmentVariables['DOTNET_CLI_UI_LANGUAGE'] = 'en-US'   # the lines kept below are picked by English words, whatever the PC's language (sgc-shared#26)
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $p = [Diagnostics.Process]::Start($start)
        $err = $p.StandardError.ReadToEndAsync()
        $out += $p.StandardOutput.ReadToEnd() -split '\r?\n'
        $p.WaitForExit()
        $out += $err.Result -split '\r?\n'
        $out += "dotnet test $project exited with $($p.ExitCode)"
    }
    [IO.File]::WriteAllLines($raw, [string[]]$out)
    $lines = @($out | Where-Object { $_ -match '^\s*(Passed|Failed)!\s|^\s*Failed\s|Skipped|error|warn|exited with' })
    Set-Content -LiteralPath $result -Value (@("Run at $([DateTime]::Now.ToString('s')) elevated, with $dotnet") + $lines)
}
catch {
    Set-Content -LiteralPath $result -Value ("The elevated run failed before or during the tests: " + $_.Exception.Message + [Environment]::NewLine + $_.ScriptStackTrace)
}
