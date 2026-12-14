# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Shared helpers for the Claude API tools. Dot-source this file; it defines functions only.
#
# Where things live: $HOME\.sgc-labs, not AppData. A packaged host (the Claude desktop app)
# redirects AppData writes into its own private folder, so a venv or key made from there would
# be invisible to an ordinary PowerShell window, and the other way round.
#
# The key: a Claude Console API key, encrypted with Windows DPAPI for the current Windows user
# (ConvertFrom-SecureString with no -Key). Only this user on this PC can decrypt it. It is put in
# ANTHROPIC_API_KEY for the one Python process that needs it and removed again straight after:
# never for the whole account, because Claude Code reads that variable too and would then bill
# its own sessions to the key instead of the person's usual sign-in.

Set-StrictMode -Version Latest

function Get-SgcClaudeHome {
    $dir = Join-Path $HOME '.sgc-labs'
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
    (Resolve-Path -LiteralPath $dir).Path
}

function Get-SgcClaudeKeyPath { Join-Path (Get-SgcClaudeHome) 'claude-key.dat' }

function Get-SgcClaudePython {
    # The venv with the pinned SDK; made on first use. Returns the path of its python.exe.
    $venv = Join-Path (Get-SgcClaudeHome) 'claude-venv'
    $py = Join-Path $venv 'Scripts\python.exe'
    $req = Join-Path $PSScriptRoot 'requirements.txt'
    $stamp = Join-Path $venv 'sgc-requirements.txt'
    $want = (Get-Content -LiteralPath $req -Raw)
    if ((Test-Path -LiteralPath $py) -and (Test-Path -LiteralPath $stamp) -and
        ((Get-Content -LiteralPath $stamp -Raw) -eq $want)) { return $py }

    $launcher = Get-Command py -ErrorAction SilentlyContinue
    if (-not $launcher) { $launcher = Get-Command python -ErrorAction SilentlyContinue }
    if (-not $launcher) { throw 'Python 3.10 or later is needed (the "py" launcher from python.org). None was found.' }
    Write-Host 'Setting up the Python tools for Claude (once; about a minute)...'
    if (-not (Test-Path -LiteralPath $py)) {
        & $launcher.Source -m venv $venv
        if ($LASTEXITCODE -ne 0) { throw "Could not make the Python environment in $venv." }
    }
    & $py -m pip install --quiet --disable-pip-version-check -r $req
    if ($LASTEXITCODE -ne 0) { throw 'Could not install the Claude SDK (pip failed). Check the internet connection and try again.' }
    Set-Content -LiteralPath $stamp -Value $want -NoNewline
    $py
}

function Read-SgcClaudeKey {
    $path = Get-SgcClaudeKeyPath
    if (-not (Test-Path -LiteralPath $path)) {
        throw "No Claude API key is saved yet. Run tools\claude\Set-ClaudeKey.ps1 once (it asks for the key and keeps it encrypted for your Windows account)."
    }
    $secure = Get-Content -LiteralPath $path -Raw | ConvertTo-SecureString
    [Net.NetworkCredential]::new('', $secure).Password
}

function Invoke-SgcClaudePython {
    # Runs one of this folder's Python scripts with the key in its environment only.
    param(
        [Parameter(Mandatory)][string]$Script,
        [string[]]$Arguments = @()
    )
    $py = Get-SgcClaudePython
    $key = Read-SgcClaudeKey
    # Other ways the SDK could pick a credential or a host are cleared for the child, so it
    # always uses this key against api.anthropic.com.
    # Removed through the Env: drive, never by setting $null: PowerShell passes $null to a .NET
    # string as '', and PowerShell 7 then keeps the variable as an empty value (an empty
    # ANTHROPIC_BASE_URL leaves the SDK with no address at all).
    $names = 'ANTHROPIC_AUTH_TOKEN', 'ANTHROPIC_BASE_URL', 'ANTHROPIC_PROFILE', 'ANTHROPIC_API_KEY'
    $cleared = @{}
    foreach ($name in $names) {
        $item = Get-Item -LiteralPath "Env:\$name" -ErrorAction SilentlyContinue
        if ($item) { $cleared[$name] = $item.Value; Remove-Item -LiteralPath "Env:\$name" }
    }
    try {
        Set-Item -LiteralPath 'Env:\ANTHROPIC_API_KEY' -Value $key
        $key = $null
        # Out-Host: the script's own lines go to the screen; otherwise they would become part of
        # this function's return value, and the caller would take them for the exit code.
        & $py -I (Join-Path $PSScriptRoot $Script) @Arguments | Out-Host
        $LASTEXITCODE
    } finally {
        foreach ($name in $names) {
            if ($cleared.ContainsKey($name)) { Set-Item -LiteralPath "Env:\$name" -Value $cleared[$name] }
            else { Remove-Item -LiteralPath "Env:\$name" -ErrorAction SilentlyContinue }
        }
    }
}
