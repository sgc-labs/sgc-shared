# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Downloads the pinned code checkers for tests\check.ps1 into .sgc-labs\checkers in your user folder.
.DESCRIPTION
Each download is checked against its pinned hash before it is unpacked. Nothing is installed, and neither PATH nor any setting is changed.
What is already there is left alone.
.EXAMPLE
pwsh -NoProfile -File tools\checkers\Get-CodeCheckers.ps1 -Repo C:\code\app
#>
#Requires -Version 7
param(
    [string]$Repo,   # also download the Go modules this repository's code needs
    [string]$Folder = (Join-Path $HOME '.sgc-labs/checkers')
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
. (Join-Path $PSScriptRoot 'CheckerTools.ps1')

$null = New-Item -ItemType Directory -Force -Path $Folder
foreach ($name in $CheckerPins.Keys) {
    $pin = $CheckerPins[$name]
    $place = Get-CheckerFolder $Folder $name
    if (-not (Get-CheckerProblem $Folder $name)) { "$name $($pin.Version) is there"; continue }
    $work = Join-Path $Folder "getting-$([guid]::NewGuid().ToString('N'))"
    $null = New-Item -ItemType Directory -Path $work
    try {
        "getting $name $($pin.Version)"
        $zip = Join-Path $work 'download.zip'
        Invoke-WebRequest -Uri $pin.Url -OutFile $zip
        $hash = (Get-FileHash -LiteralPath $zip -Algorithm $pin.Algorithm).Hash
        if ($hash -ne $pin.Hash) { throw "$($pin.Url) has the hash $hash, not the pinned one. Nothing was unpacked." }
        $unpacked = Join-Path $work 'unpacked'
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $unpacked)
        if (Test-Path -LiteralPath $place) { Remove-Item -LiteralPath $place -Recurse -Force }
        Move-Item -LiteralPath $unpacked -Destination $place
    }
    finally { Remove-Item -LiteralPath $work -Recurse -Force }
    $problem = Get-CheckerProblem $Folder $name
    if ($problem) { throw $problem }
}

if ($Repo) {
    $go = Get-CheckerProgram $Folder 'go'
    foreach ($module in Get-GoModules $Repo) {
        "getting the Go modules of $module"
        Invoke-WithGo $Folder 'https://proxy.golang.org' {
            Push-Location -LiteralPath (Join-Path $Repo $module)
            try { & $go mod download }
            finally { Pop-Location }
            if ($LASTEXITCODE) { throw "the Go modules of $module could not be downloaded" }
        }
    }
}
'The code checkers are ready.'
