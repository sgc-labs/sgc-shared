# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Runs the tests of one test project (by default Puddle Jumper's core tests, where the repository has them), including the administrator-only ones, inside a throwaway Windows container (Docker in
# Windows-container mode, Hyper-V isolation), so the real registry and folder code runs somewhere that is not this PC.
# Needs: Docker Desktop switched to Windows containers, and mcr.microsoft.com/windows/servercore:ltsc2022 pulled.
# Usage: pwsh tests\Run-InContainer.ps1 [-Filter SnowflakeWindows] [-Project PuddleJumper.Core.Tests]   (build the tests first, in Release: tests\check.ps1 does)
# -Project is any one test project under tests\ (the solution has Sgc.Core.Tests, Sgc.Shell.Tests, PuddleJumper.Core.Tests, PuddleJumper.App.Tests, Chappaai.Tor.Tests,
# Chappaai.App.Tests and MALP.App.Tests); the administrator-only real tests (ElevatedFact) are in PuddleJumper.Core.Tests; the app and Shell tests need a desktop and are not run here.
# The container's C: lets every signed-in user change it; a real Windows lets them only add folders, so that is set first (the chain checks need it).
# Without -Project it takes PuddleJumper.Core.Tests where there is one, else the first test project there is.
# -Script runs a PowerShell test script of this repository there instead, as the container's administrator (for example tests\Test-AdminTools.ps1,
# whose install, uninstall and move tests then run on the container's own Program Files, registry and Start menu, never this PC's).
# The checkout, the SDK and the packages are mounted read-only: what runs in there as administrator cannot change what is built or committed
# here. What the tests write goes to the container's own folders and is gone with it.
# From an app: lib\sgc-shared\tests\Run-InContainer.ps1 -Repo . ; without -Repo it takes the repository it is in.
param([string]$Filter = 'SnowflakeWindows', [string]$Project = '', [string]$Script = '', [string]$Repo = '')
$ErrorActionPreference = 'Stop'
$repo = if ($Repo) { (Resolve-Path -LiteralPath $Repo).ProviderPath.TrimEnd('\') } else { Split-Path -Parent $PSScriptRoot }
if ($Script) {
    $full = [IO.Path]::GetFullPath((Join-Path $repo $Script))
    if (-not $full.StartsWith($repo + '\', [StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path -LiteralPath $full -PathType Leaf)) { throw "Not a script of this repository: $Script" }
    docker run --rm --isolation=hyperv -v "${repo}:${repo}:ro" -w $repo mcr.microsoft.com/windows/servercore:ltsc2022 `
        cmd /c "icacls C:\ /remove:g *S-1-5-11 >nul & icacls C:\ /grant *S-1-5-11:(AD) >nul & icacls C:\ /grant *S-1-5-11:(OI)(CI)(IO)(M) >nul & powershell -NoProfile -ExecutionPolicy Bypass -File `"$full`""
    exit $LASTEXITCODE
}
if (-not $Project) {
    $Project = if (Test-Path -LiteralPath (Join-Path $repo 'tests\PuddleJumper.Core.Tests')) { 'PuddleJumper.Core.Tests' }
               else { (Get-ChildItem -LiteralPath (Join-Path $repo 'tests') -Directory -Filter '*.Tests' | Select-Object -First 1).Name }
    if (-not $Project) { throw 'No test project under tests\.' }
}
$sdk = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
$stage = Join-Path $env:USERPROFILE 'sgc-labs\.work\ctest'   # Docker's daemon cannot see folders under AppData, so the SDK and packages are copied here once
if (-not (Test-Path "$stage\dotnet\dotnet.exe")) { robocopy $sdk "$stage\dotnet" /E /NFL /NDL /NJH /NJS /NP | Out-Null }
if (-not (Test-Path "$stage\packages")) { robocopy (Join-Path $env:USERPROFILE '.nuget\packages') "$stage\packages" /E /NFL /NDL /NJH /NJS /NP | Out-Null }
$dll = "tests\$Project\bin\Release\net11.0-windows\$Project.dll"   # the build tests\check.ps1 makes and tests
$filterArg = if ($Filter) { "/TestCaseFilter:FullyQualifiedName~$Filter" } else { '' }
docker run --rm --isolation=hyperv `
    -v "${repo}:${repo}:ro" -v "${stage}\dotnet:C:\dotnet:ro" -v "${stage}\packages:$env:USERPROFILE\.nuget\packages:ro" `
    -e DOTNET_ROOT=C:\dotnet -e DOTNET_CLI_HOME=C:\tmp -e DOTNET_NOLOGO=1 -e DOTNET_SYSTEM_GLOBALIZATION_USENLS=1 -w $repo `
    mcr.microsoft.com/windows/servercore:ltsc2022 `
    cmd /c "icacls C:\ /remove:g *S-1-5-11 >nul & icacls C:\ /grant *S-1-5-11:(AD) >nul & icacls C:\ /grant *S-1-5-11:(OI)(CI)(IO)(M) >nul & C:\dotnet\dotnet.exe vstest $dll /ResultsDirectory:C:\TestResults $filterArg"
