# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Builds sgc-launcher.exe, the small native program in front of every elevated helper (docs\elevated-helper.md),
# twice, and fails unless both builds give the same bytes and
# those bytes match src\Sgc.Launcher\SHA256SUMS.
#
# - Toolchain: the same pinned Go as the Snowflake host's (snowflake\build.ps1 explains the
#   checks): the zip's SHA-256 is pinned below, and every run unpacks the zip it hashed into
#   a fresh .build\launcher\go. The zip comes from -GoZip, or .build\snowflake\dl or
#   .build\launcher\dl, or is downloaded from go.dev.
# - No modules: the launcher uses Go's standard library only, so a build fetches nothing else. Unless
#   -NoTest, Go's own scanner for known security holes (govulncheck, and the modules it needs) is fetched
#   from proxy.golang.org and checked by Go against its public checksum database (sum.golang.org).
# - Flags: CGO_ENABLED=0, -trimpath, -buildvcs=false, -ldflags "-s -w -buildid= -H=windowsgui".
# - Writes src\Sgc.Launcher\sgc-launcher.exe, which is not tracked. With -Update, or when it is
#   missing, it writes SHA256SUMS; otherwise the build must match it. -Check never writes it and
#   is the default when GITHUB_ACTIONS=true. Runs go vet and the tests unless -NoTest; the tests
#   start the launcher, as this account, in front of a stand-in helper with a hostile environment.
# - Runs as the signed-in user, never elevated, except on GitHub's own machines.
#
# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File src\Sgc.Launcher\build.ps1 [-GoZip <zip>] [-Update | -Check] [-NoTest]

param([string]$GoZip = '', [switch]$Update, [switch]$Check, [switch]$NoTest)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3

if ($Update -and $Check) { throw '-Check only compares with SHA256SUMS and -Update rewrites it: use one or the other.' }
if ($env:GITHUB_ACTIONS -eq 'true' -and -not $Update) { $Check = $true }

$GoVersion = '1.27.5'
$GoZipName = "go$GoVersion.windows-amd64.zip"
$GoZipSha256 = 'd32fac0b088b92c35df5c230fd5e8a71f3b68c5196c5c53dd349cbcb989e1847'
$ExeName = 'sgc-launcher.exe'

$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..\..'))
$work = Join-Path $repo '.build\launcher'
$sumsPath = Join-Path $here 'SHA256SUMS'

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -and $env:GITHUB_ACTIONS -ne 'true') {
    throw 'Run this build as yourself, not as administrator.'
}
if ($Check -and -not (Test-Path -LiteralPath $sumsPath -PathType Leaf)) { throw 'src\Sgc.Launcher\SHA256SUMS is missing, and -Check never writes it.' }

function Get-GoExe {
    # a relative path is from PowerShell's folder: .NET's own current folder, used further down, does not follow Set-Location
    $zip = if ($GoZip) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($GoZip) }
    if (-not $zip) {
        # the Snowflake build's copy, in this repository or, when this is an app's lib\sgc-shared, in the app's (its hash is checked below either way)
        $zip = @($repo, [IO.Path]::GetFullPath((Join-Path $repo '..\..'))) | Where-Object { $_ -eq $repo -or ((Split-Path -Leaf $repo) -eq 'sgc-shared' -and (Split-Path -Leaf (Split-Path -Parent $repo)) -eq 'lib') } |
            ForEach-Object { Join-Path $_ ".build\snowflake\dl\$GoZipName" } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $zip) {
            $zip = Join-Path $work "dl\$GoZipName"
            if (-not (Test-Path -LiteralPath $zip)) {
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $zip) | Out-Null
                Write-Host "Downloading $GoZipName from go.dev..."
                [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
                $ProgressPreference = 'SilentlyContinue'
                Invoke-WebRequest -UseBasicParsing -Uri "https://go.dev/dl/$GoZipName" -OutFile $zip
            }
        }
    }
    $root = Join-Path $work 'go'
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    # one handle for the hash and the unpacking: the bytes unpacked are the bytes hashed
    $fs = [IO.File]::Open([IO.Path]::GetFullPath($zip), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $got = -join ($sha.ComputeHash($fs) | ForEach-Object { $_.ToString('x2') }) } finally { $sha.Dispose() }
        if ($got -cne $GoZipSha256) { throw "$zip has SHA-256 $got, not the pinned $GoZipSha256. Nothing was unpacked." }
        $fs.Position = 0
        $za = New-Object IO.Compression.ZipArchive($fs, [IO.Compression.ZipArchiveMode]::Read, $true)
        try { [IO.Compression.ZipFileExtensions]::ExtractToDirectory($za, $root) } finally { $za.Dispose() }
    } finally { $fs.Dispose() }
    Join-Path $root 'go\bin\go.exe'
}

$saved = @{}
function Set-BuildEnv([string]$Dir) {
    $vars = [ordered]@{
        GOTOOLCHAIN = 'local'; GOFLAGS = '-mod=readonly'; GOENV = 'off'; GOWORK = 'off'; GOPROXY = 'off'; GOEXPERIMENT = ''; GODEBUG = ''; GOROOT = ''; GOTMPDIR = ''
        # what is fetched (govulncheck) is always checked against Go's checksum database, whatever this PC's environment says
        GOSUMDB = 'sum.golang.org'; GONOSUMDB = ''; GOPRIVATE = ''; GOINSECURE = ''
        CGO_ENABLED = '0'; GOOS = 'windows'; GOARCH = 'amd64'; GOAMD64 = 'v1'
        GOPATH = (Join-Path $Dir 'gopath'); GOCACHE = (Join-Path $Dir 'gocache'); APPDATA = (Join-Path $Dir 'appdata')
    }
    foreach ($k in $vars.Keys) {
        if (-not $saved.ContainsKey($k)) { $saved[$k] = [Environment]::GetEnvironmentVariable($k, 'Process') }
        $val = $vars[$k]
        if ($val -eq '') { $val = $null }
        [Environment]::SetEnvironmentVariable($k, $val, 'Process')
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $Dir 'appdata') | Out-Null
}

function Invoke-Go([string]$Go, [string[]]$GoArgs) {
    Push-Location -LiteralPath $here
    try {
        & $Go @GoArgs | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "go $($GoArgs -join ' ') failed (exit $LASTEXITCODE)." }
    } finally { Pop-Location }
}

function Invoke-Build([string]$Go, [int]$N) {
    $dir = Join-Path $work "run$N"
    if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Set-BuildEnv $dir
    $out = Join-Path $dir $ExeName
    Invoke-Go $Go @('build', '-trimpath', '-buildvcs=false', '-ldflags=-s -w -buildid= -H=windowsgui', '-o', $out, '.')
    $out
}

try {
    $go = Get-GoExe
    $a = Invoke-Build $go 1
    $b = Invoke-Build $go 2
    $ha = (Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash.ToLowerInvariant()
    $hb = (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($ha -cne $hb) { throw "The two builds differ ($ha, $hb): the build is not reproducible. Nothing was written." }
    if (-not $NoTest) {
        Invoke-Go $go @('vet', './...')
        Invoke-Go $go @('test', '-count=1', '.')
        # known security holes in what ships: Go's own scanner, with the toolchain that built it
        $env:GOPROXY = 'https://proxy.golang.org'
        Invoke-Go $go @('run', 'golang.org/x/vuln/cmd/govulncheck@v1.11.0', './...')
    }
    $sums = "$ha  $ExeName`n"
    if ((Test-Path -LiteralPath $sumsPath) -and -not $Update) {
        if ([IO.File]::ReadAllText($sumsPath) -cne $sums) { throw "The build ($ha) differs from src\Sgc.Launcher\SHA256SUMS. Run with -Update if the change is intended." }
        Write-Host 'Matches SHA256SUMS.'
    } else {
        [IO.File]::WriteAllText($sumsPath, $sums, (New-Object Text.UTF8Encoding($false)))
        Write-Host 'Wrote SHA256SUMS.'
    }
    Copy-Item -LiteralPath $a -Destination (Join-Path $here $ExeName) -Force
    Write-Host "Wrote src\Sgc.Launcher\$ExeName ($((Get-Item -LiteralPath $a).Length) bytes, $ha)."
} finally {
    foreach ($k in @($saved.Keys)) { [Environment]::SetEnvironmentVariable($k, $saved[$k], 'Process') }
}
