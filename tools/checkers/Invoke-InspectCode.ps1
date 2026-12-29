# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Runs InspectCode on a solution that has just been built, and gives the findings of ten rules. For Invoke-CodeCheckers.ps1.
.DESCRIPTION
Its network goes to a port on this PC that answers nobody, and it is stopped when it is seen to call out.
Throws when it could not do its work or did not read each project.
#>
param(
    [Parameter(Mandatory)] [string]$Solution,
    [Parameter(Mandatory)] [string]$Program,
    [int]$Limit = 900   # seconds
)
$ErrorActionPreference = 'Stop'
$rules = 'AsyncVoidLambda', 'AsyncVoidMethod', 'FormatStringProblem', 'InvocationIsCultureSensitive', 'EqualExpressionComparison',
    'PossibleLossOfFraction', 'PossibleMultipleEnumeration', 'Xaml.IndexOutOfGridDefinition', 'Xaml.DuplicateStyleSetter',
    'Xaml.InvalidResourceTargetType'

. (Join-Path $PSScriptRoot 'CheckerTools.ps1')

# the SDK that tests\check.ps1 builds with
$dotnet = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft/dotnet/dotnet.exe'
Push-Location -LiteralPath (Split-Path $Solution)
try { $sdk = & $dotnet --version }   # the version the folder's global.json asks for
finally { Pop-Location }
if ($LASTEXITCODE) { throw 'no .NET SDK on this PC fits the solution' }
$msbuild = Join-Path (Split-Path $dotnet) "sdk/$sdk/MSBuild.dll"

function Assert-NoCallOut([hashtable]$Own, [Net.Sockets.TcpListener]$Listener) {
    if ($Listener.Pending()) { throw 'it was stopped: it tried to call out' }
    $direct = Get-NetTCPConnection -ErrorAction Ignore |
        Where-Object { $Own.ContainsKey([int]$_.OwningProcess) -and $_.RemoteAddress -notin '0.0.0.0', '::', '127.0.0.1', '::1' } |
        Select-Object -First 1
    if ($direct) { throw "it was stopped: it connected to $($direct.RemoteAddress)" }
}

$work = Join-Path ([IO.Path]::GetTempPath()) "inspectcode-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory $work
$own = @{}
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
try {
    $listener.Start()
    $proxy = "http://127.0.0.1:$($listener.LocalEndpoint.Port)"
    $options = $Program, 'inspectcode', $Solution, '--no-updates', '--no-build', '--no-buildin-settings', '-e=INFO', '--swea', '--jobs=4',
        '--properties=RunAnalyzers=false;Configuration=Release',
        "--caches-home=$work/cache", "--toolset-path=$msbuild", "-o=$work/found.sarif"
    $start = [Diagnostics.ProcessStartInfo]::new($dotnet)
    foreach ($option in $options) { $start.ArgumentList.Add($option) }
    foreach ($name in 'HTTP_PROXY', 'HTTPS_PROXY', 'ALL_PROXY') { $start.Environment[$name] = $proxy }
    $start.Environment['NO_PROXY'] = ''
    $start.Environment['DOTNET_ROOT'] = Split-Path $dotnet
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $tool = [Diagnostics.Process]::Start($start)
    $log = $tool.StandardOutput.ReadToEndAsync()   # both are read as they come: a full pipe would stop the tool
    $errors = $tool.StandardError.ReadToEndAsync()
    $tool.PriorityClass = 'BelowNormal'
    $own[$tool.Id] = $tool
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $tool.WaitForExit(500)) {
        Add-Children $own
        Assert-NoCallOut $own $listener
        if ($clock.Elapsed.TotalSeconds -gt $Limit) { throw "it was stopped after $Limit seconds" }
    }
    Assert-NoCallOut $own $listener
    if ($tool.ExitCode -or -not (Test-Path -LiteralPath "$work/found.sarif")) {
        throw "it ended with code $($tool.ExitCode). $($errors.Result)"
    }
    # it leaves out a project that it cannot load, and still ends with code 0
    foreach ($project in Get-SolutionProjects $Solution) {
        $file = Split-Path $project -Leaf
        if (-not $log.Result.Contains("Inspecting $file")) { throw "it did not read $file" }
    }
    $all = @((Get-Content -LiteralPath "$work/found.sarif" -Raw | ConvertFrom-Json).runs[0].results)
    foreach ($f in $all | Where-Object ruleId -In $rules) {
        $place = $f.locations[0].physicalLocation
        "$($place.artifactLocation.uri):$($place.region.startLine) $($f.ruleId): $($f.message.text)"
    }
}
finally {
    foreach ($p in $own.Values) { if (-not $p.HasExited) { try { $p.Kill() } catch { Write-Warning $_.Exception.Message } } }
    $listener.Stop()
    # a file may stay in use for a moment after its program has ended
    for ($i = 0; $i -lt 40 -and (Test-Path -LiteralPath $work); $i++) {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Ignore
        if (Test-Path -LiteralPath $work) { Start-Sleep -Milliseconds 250 }
    }
}
