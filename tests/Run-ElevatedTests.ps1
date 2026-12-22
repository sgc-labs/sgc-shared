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
# It tests what is already built in Release, so build first (dotnet build -c Release on the solution in the repository root; tests\check.ps1 does) and the administrator account needs no packages. It runs the tests of the shared library (tests\Sgc.Core.Tests) and of Puddle Jumper's code (tests\PuddleJumper.Core.Tests, which holds the lifecycle test).
# Approving the administrator prompt trusts this checkout: the tests built from it run with
# administrator rights. Only that is trusted. The SDK is the one installed in Program Files (the .NET SDK installer's place,
# which only an administrator can change), never a copy in the checkout, the profile or the PATH, and none is handed over from the
# window that asks; a global.json whose sdk.paths would send the host elsewhere is refused; dotnet starts with a fixed environment
# (Windows' own variables, the known folders, a PATH of Windows' and that SDK's folders), so no variable of the account redirects
# the host or the SDK, or loads code into the tests; and the built test files are run as they are (dotnet vstest), so no project
# file is read, nor what one would bring in from the profile (MSBuild's user extensions, the package folder). Without that SDK it stops before the prompt and says so.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-ElevatedTests.ps1
param([switch]$Elevated)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$result = Join-Path $PSScriptRoot 'elevated-results.txt'
# the one dotnet it uses: Program Files by its known folder (Windows reads it from the machine's settings, not from the
# ProgramFiles variable, which an account can set for itself)
function Get-ElevatedDotnet {
    return [IO.Path]::Combine([Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles), 'dotnet\dotnet.exe')
}
# only a dotnet with an SDK beside it counts: one with only the runtime cannot run tests and answers "The command could not be loaded"
function Test-Sdk([string]$exe) {
    if (-not $exe -or -not [IO.File]::Exists($exe)) { return $false }
    $sdk = [IO.Path]::Combine([IO.Path]::GetDirectoryName($exe), 'sdk')
    return [IO.Directory]::Exists($sdk) -and @([IO.Directory]::GetDirectories($sdk)).Count -gt 0
}
# the host reads the first global.json found from the working folder up to the drive's root; sdk.paths there (.NET 10 hosts and
# later) would make it take an SDK from those folders instead of its own. Anything but "$host$" (the host's own folder) is refused,
# and so is a global.json that cannot be read, or that names sdk or paths twice or with an escaped letter: PowerShell keeps the last
# of two and the host the first.
function Get-SdkPathsProblem([string]$start) {
    $dir = [IO.Path]::GetFullPath($start)
    while ($dir) {
        $file = [IO.Path]::Combine($dir, 'global.json')
        if ([IO.File]::Exists($file)) {
            $text = [IO.File]::ReadAllText($file)
            $flat = $text.Replace('\\', '')   # an escaped backslash, so the u after one in a folder's name is not taken for an escape
            if ($flat.Contains('\u') -or [regex]::Matches($flat, '(?i)"sdk"').Count -gt 1 -or [regex]::Matches($flat, '(?i)"paths"').Count -gt 1) {
                return "$file names sdk or paths more than once, or holds an escaped letter, so which SDK dotnet would take is unknown."
            }
            try { $json = $text | ConvertFrom-Json }
            catch { return "$file cannot be read as JSON, so which SDK dotnet would take is unknown." }
            $sdk = if ($json -and $json.PSObject.Properties['sdk']) { $json.sdk } else { $null }
            if ($sdk -and $sdk.PSObject.Properties['paths']) {
                $other = @(@($sdk.paths) | Where-Object { [string]$_ -cne '$host$' })
                if ($other.Count -gt 0) { return "$file sends dotnet to an SDK outside Program Files (sdk.paths: $($other -join ', ')). Only `"`$host`$`" may be listed there for this run." }
            }
            return ''
        }
        $dir = [IO.Path]::GetDirectoryName($dir)
    }
    return ''
}
# the version the first global.json up from here pins, when it allows no other (rollForward disable); '' when it does not
function Get-PinnedSdk([string]$start) {
    $dir = [IO.Path]::GetFullPath($start)
    while ($dir) {
        $file = [IO.Path]::Combine($dir, 'global.json')
        if ([IO.File]::Exists($file)) {
            $json = [IO.File]::ReadAllText($file) | ConvertFrom-Json
            if ($json -and $json.PSObject.Properties['sdk'] -and $json.sdk.PSObject.Properties['version'] -and $json.sdk.PSObject.Properties['rollForward'] -and $json.sdk.rollForward -eq 'disable') { return [string]$json.sdk.version }
            return ''
        }
        $dir = [IO.Path]::GetDirectoryName($dir)
    }
    return ''
}
# the built test files to run: the shared library's tests and Puddle Jumper's code's, whichever this repository has
function Get-ElevatedTests([string]$repoRoot) {
    foreach ($project in 'Sgc.Core.Tests', 'PuddleJumper.Core.Tests') {
        if ([IO.Directory]::Exists([IO.Path]::Combine($repoRoot, 'tests', $project))) { [IO.Path]::Combine($repoRoot, 'tests', $project, 'bin\Release\net11.0-windows', "$project.dll") }
    }
}
# what stops the run before the prompt (and again once elevated, which never takes the other side's word): a 32-bit PowerShell on
# 64-bit Windows (its Program Files is the x86 one), no SDK in Program Files or not the pinned one, a global.json that redirects
# it, or no built tests
function Get-ElevatedRefusal([string]$dotnet, [string]$repoRoot) {
    if ([Environment]::Is64BitOperatingSystem -and -not [Environment]::Is64BitProcess) {
        return 'This is a 32-bit PowerShell: run it from the 64-bit Windows PowerShell.'
    }
    if (-not (Test-Sdk $dotnet)) {
        return "No .NET SDK is installed in Program Files ($dotnet with an sdk folder beside it). Install the .NET SDK this repository's global.json names, with Microsoft's installer: these tests run only with that SDK."
    }
    $problem = Get-SdkPathsProblem $repoRoot
    if ($problem) { return $problem }
    $pinned = Get-PinnedSdk $repoRoot
    if ($pinned -and -not [IO.Directory]::Exists([IO.Path]::Combine([IO.Path]::GetDirectoryName($dotnet), 'sdk', $pinned))) {
        return "The .NET SDK in Program Files is not the one global.json names ($pinned). Install that one with Microsoft's installer."
    }
    $tests = @(Get-ElevatedTests $repoRoot)
    if (-not $tests.Count) { return 'This repository has none of the tests this runs.' }
    foreach ($t in $tests) { if (-not [IO.File]::Exists($t)) { return "$t is not there: build the solution in Release first." } }
    return ''
}
# the environment dotnet starts with: Windows' own variables, the known folders from Windows, and a PATH of Windows' folders and
# the SDK's folder. Nothing else of the account's is passed on (an environment variable is an MSBuild property and can redirect
# the host, the SDK, an import or a profiler).
function Set-ElevatedEnvironment([Diagnostics.ProcessStartInfo]$start, [string]$dotnet) {
    $keep = @('COMPUTERNAME', 'USERNAME', 'USERDOMAIN', 'USERDNSDOMAIN', 'OS', 'PATHEXT', 'NUMBER_OF_PROCESSORS', 'PROCESSOR_ARCHITECTURE',
        'PROCESSOR_IDENTIFIER', 'PROCESSOR_LEVEL', 'PROCESSOR_REVISION', 'SESSIONNAME', 'DOTNET_CLI_TELEMETRY_OPTOUT')
    $saved = @{}
    foreach ($k in $keep) { $v = [Environment]::GetEnvironmentVariable($k); if ($null -ne $v) { $saved[$k] = $v } }
    $start.EnvironmentVariables.Clear()
    foreach ($k in $saved.Keys) { $start.EnvironmentVariables[$k] = $saved[$k] }
    $sf = [Environment+SpecialFolder]
    $windows = [Environment]::GetFolderPath($sf::Windows)
    $system = [Environment]::GetFolderPath($sf::System)
    $known = [ordered]@{
        SystemRoot = $windows; windir = $windows; SystemDrive = [IO.Path]::GetPathRoot($windows).TrimEnd('\')
        ComSpec = [IO.Path]::Combine($system, 'cmd.exe')
        ProgramFiles = [Environment]::GetFolderPath($sf::ProgramFiles); 'ProgramFiles(x86)' = [Environment]::GetFolderPath($sf::ProgramFilesX86)
        ProgramW6432 = [Environment]::GetFolderPath($sf::ProgramFiles)
        CommonProgramFiles = [Environment]::GetFolderPath($sf::CommonProgramFiles); 'CommonProgramFiles(x86)' = [Environment]::GetFolderPath($sf::CommonProgramFilesX86)
        CommonProgramW6432 = [Environment]::GetFolderPath($sf::CommonProgramFiles)
        ProgramData = [Environment]::GetFolderPath($sf::CommonApplicationData); ALLUSERSPROFILE = [Environment]::GetFolderPath($sf::CommonApplicationData)
        USERPROFILE = [Environment]::GetFolderPath($sf::UserProfile); APPDATA = [Environment]::GetFolderPath($sf::ApplicationData)
        LOCALAPPDATA = [Environment]::GetFolderPath($sf::LocalApplicationData)
        TEMP = [IO.Path]::Combine([Environment]::GetFolderPath($sf::LocalApplicationData), 'Temp'); TMP = [IO.Path]::Combine([Environment]::GetFolderPath($sf::LocalApplicationData), 'Temp')
        PATH = (@($system, $windows, [IO.Path]::Combine($system, 'Wbem'), [IO.Path]::Combine($system, 'WindowsPowerShell\v1.0'), [IO.Path]::GetDirectoryName($dotnet)) -join ';')
        DOTNET_CLI_UI_LANGUAGE = 'en-US'   # the lines kept below are picked by English words, whatever the PC's language
        DOTNET_NOLOGO = '1'
    }
    foreach ($k in $known.Keys) { if ($known[$k]) { $start.EnvironmentVariables[$k] = $known[$k] } }
}
if (-not $Elevated) {
    if (Test-Path -LiteralPath $result) { Remove-Item -LiteralPath $result -Force }
    # checked here first, so a run that cannot work never asks for administrator rights
    $refusal = Get-ElevatedRefusal (Get-ElevatedDotnet) $repo
    if ($refusal) { Write-Output "Not run: $refusal"; exit 1 }
    # Windows PowerShell by its fixed place: $PSHOME is PowerShell 7's folder when this is run from PowerShell 7, which has no powershell.exe
    $winPs = Join-Path ([Environment]::GetFolderPath('System')) 'WindowsPowerShell\v1.0\powershell.exe'
    Start-Process -FilePath $winPs -Verb RunAs -Wait -WorkingDirectory $repo -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'), '-Elevated')
    if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result } else { 'No results were written: the administrator prompt was declined or the elevated run could not start.' }
    return
}
try {
    Set-Content -LiteralPath $result -Value ("Started elevated at $([DateTime]::Now.ToString('s')) as " + [Security.Principal.WindowsIdentity]::GetCurrent().Name)
    Set-Location -LiteralPath $repo
    $dotnet = Get-ElevatedDotnet
    $refusal = Get-ElevatedRefusal $dotnet $repo
    if ($refusal) { throw "not run: $refusal Running as $([Security.Principal.WindowsIdentity]::GetCurrent().Name)" }
    $raw = Join-Path $PSScriptRoot 'elevated-raw.txt'
    # plain .NET for the file, not Tee-Object: that cmdlet's module can fail to load in an elevated session
    $out = @()
    foreach ($test in @(Get-ElevatedTests $repo)) {
        # dotnet is started directly, not with & and 2>&1: in Windows PowerShell a native program's line on stderr, with
        # $ErrorActionPreference at Stop, becomes an error that ends the run before its output is kept
        $start = New-Object Diagnostics.ProcessStartInfo
        $start.FileName = $dotnet
        $start.Arguments = 'vstest "' + $test + '"'
        $start.WorkingDirectory = $repo
        Set-ElevatedEnvironment $start $dotnet
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $p = [Diagnostics.Process]::Start($start)
        $err = $p.StandardError.ReadToEndAsync()
        $out += $p.StandardOutput.ReadToEnd() -split '\r?\n'
        $p.WaitForExit()
        $out += $err.Result -split '\r?\n'
        $out += "dotnet vstest $([IO.Path]::GetFileName($test)) exited with $($p.ExitCode)"
    }
    [IO.File]::WriteAllLines($raw, [string[]]$out)
    $lines = @($out | Where-Object { $_ -match '^\s*(Passed|Failed)!\s|^\s*Failed\s|Skipped|error|warn|exited with' })
    Set-Content -LiteralPath $result -Value (@("Run at $([DateTime]::Now.ToString('s')) elevated, with $dotnet") + $lines)
}
catch {
    Set-Content -LiteralPath $result -Value ("The elevated run failed before or during the tests: " + $_.Exception.Message + [Environment]::NewLine + $_.ScriptStackTrace)
}
