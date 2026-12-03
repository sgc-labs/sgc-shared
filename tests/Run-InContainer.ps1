# Runs the Puddle Jumper core tests (or those of the project named), including the administrator-only ones, inside a throwaway Windows container (Docker in
# Windows-container mode, Hyper-V isolation), so the real registry and folder code runs somewhere that is not this PC.
# Needs: Docker Desktop switched to Windows containers, and mcr.microsoft.com/windows/servercore:ltsc2022 pulled.
# Usage: pwsh tests\Run-InContainer.ps1 [-Filter SnowflakeWindows] [-Project PuddleJumper.Core.Tests]   (build the tests first: tests\check.ps1 does)
# The container's C: lets every signed-in user change it; a real Windows lets them only add folders, so that is set first (the chain checks need it).
param([string]$Filter = 'SnowflakeWindows', [string]$Project = 'PuddleJumper.Core.Tests')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$sdk = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
$stage = 'C:\ctest'   # Docker's daemon cannot see folders under AppData, so the SDK and packages are copied here once
if (-not (Test-Path "$stage\dotnet\dotnet.exe")) { robocopy $sdk "$stage\dotnet" /E /NFL /NDL /NJH /NJS /NP | Out-Null }
if (-not (Test-Path "$stage\packages")) { robocopy (Join-Path $env:USERPROFILE '.nuget\packages') "$stage\packages" /E /NFL /NDL /NJH /NJS /NP | Out-Null }
$dll = "tests\$Project\bin\Debug\net10.0-windows\$Project.dll"
$filterArg = if ($Filter) { "/TestCaseFilter:FullyQualifiedName~$Filter" } else { '' }
docker run --rm --isolation=hyperv `
    -v "${repo}:${repo}" -v "${stage}\dotnet:C:\dotnet" -v "${stage}\packages:$env:USERPROFILE\.nuget\packages" `
    -e DOTNET_ROOT=C:\dotnet -e DOTNET_CLI_HOME=C:\tmp -e DOTNET_NOLOGO=1 -e DOTNET_SYSTEM_GLOBALIZATION_USENLS=1 -w $repo `
    mcr.microsoft.com/windows/servercore:ltsc2022 `
    cmd /c "icacls C:\ /remove:g *S-1-5-11 >nul & icacls C:\ /grant *S-1-5-11:(AD) >nul & icacls C:\ /grant *S-1-5-11:(OI)(CI)(IO)(M) >nul & C:\dotnet\dotnet.exe vstest $dll $filterArg"
