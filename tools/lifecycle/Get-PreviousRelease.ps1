# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Get-PreviousRelease.ps1 - the last public release, as docs/audit/lifecycle.json names it (previous.url, sha256 and kind), downloaded
# once into a folder of the runner's own. Dot-sourced by tools/Invoke-InstallerLifecycle.ps1; tests/Lifecycle.Tests.ps1 tests it.

# What is wrong with previous.sha256, kind or (when it is to be downloaded) url, or '' when nothing is.
function Get-PreviousReleaseFault($Previous, [bool]$ToDownload) {
    if ([string]$Previous.sha256 -notmatch '^[0-9A-Fa-f]{64}\z') { return 'previous.sha256 in docs/audit/lifecycle.json must be a SHA-256: 64 hexadecimal digits.' }
    if ([string]$Previous.kind -cnotin @('msi', 'exe')) { return 'previous.kind in docs/audit/lifecycle.json must be msi or exe.' }
    if (-not $ToDownload) { return '' }
    $uri = $null
    if (-not [uri]::TryCreate([string]$Previous.url, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -cne 'https' -or -not $uri.Host) { return 'previous.url in docs/audit/lifecycle.json must be an https address.' }
    return ''
}

# The path of the downloaded release: <Cache>\<sha256>\previous.msi or .exe. No part of it comes from the address. A file counts
# only once its SHA-256 is the one named: it is downloaded under a temporary name, checked, then moved; one that differs is
# deleted, and so is an earlier copy that no longer matches.
function Get-PreviousRelease($Previous, [string]$Cache, [scriptblock]$Download) {
    $fault = Get-PreviousReleaseFault $Previous $true
    if ($fault) { throw $fault }
    $want = ([string]$Previous.sha256).ToUpperInvariant()
    $dir = Join-Path $Cache $want
    $path = Join-Path $dir "previous.$($Previous.kind)"
    if (Test-Path -LiteralPath $path) {
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $want) { return $path }
        Remove-Item -LiteralPath $path -Force
    }
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $part = Join-Path $dir "$([guid]::NewGuid().ToString('N')).part"
    try {
        $null = & $Download ([string]$Previous.url) $part
        $got = (Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash
        if ($got -ne $want) { throw "The previous release downloaded from $($Previous.url) has SHA-256 $got, not $want (docs/audit/lifecycle.json), and was deleted." }
        Move-Item -LiteralPath $part -Destination $path -Force
    } finally {
        if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part -Force }
    }
    return $path
}
