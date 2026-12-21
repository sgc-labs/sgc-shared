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
    # The venv with the pinned SDK; made on first use, and brought up to date when requirements.txt changes. Returns the path of its python.exe.
    $venv = Join-Path (Get-SgcClaudeHome) 'claude-venv'
    $py = Join-Path $venv 'Scripts\python.exe'
    $req = Join-Path $PSScriptRoot 'requirements.txt'
    $stamp = Join-Path $venv 'sgc-requirements.txt'
    $want = (Get-Content -LiteralPath $req -Raw)
    if ((Test-Path -LiteralPath $py) -and (Test-Path -LiteralPath $stamp) -and
        ((Get-Content -LiteralPath $stamp -Raw) -eq $want)) { return $py }

    $launcher = Get-Command py -ErrorAction SilentlyContinue
    if (-not $launcher) { $launcher = Get-Command python -ErrorAction SilentlyContinue }
    if (-not $launcher) { throw 'Python 3.11 or later is needed (the "py" launcher from python.org). None was found.' }
    Write-Host 'Setting up the Python tools for Claude (once; about a minute)...'
    # Made again from empty each time the pins change: pip keeps a package already there at the pinned version without
    # checking its hash, and leaves alone any package the pins no longer name, so only an empty environment holds just
    # what the hashes allow.
    & $launcher.Source -m venv --clear $venv
    if ($LASTEXITCODE -ne 0) { throw "Could not make the Python environment in $venv. If a review or a bulk job is running, let it finish and run this again." }
    # the pinned httpx2, httpcore2 and jiter need 3.11; say so plainly instead of leaving pip's "no matching distribution"
    & $py -c 'import sys; sys.exit(sys.version_info < (3, 11))'
    if ($LASTEXITCODE -ne 0) { throw "Python 3.11 or later is needed; the environment in $venv has an older one. Install a newer Python from python.org, delete that folder and run this again." }
    # every package is pinned with its hashes (requirements.txt, made from requirements.in): pip installs nothing else and nothing
    # whose download does not match. Wheels only, so no source package runs its own build on this PC.
    & $py -m pip install --quiet --disable-pip-version-check --require-hashes --only-binary ':all:' -r $req
    if ($LASTEXITCODE -ne 0) { throw 'Could not install the Claude SDK (pip failed; its message is above). Check the internet connection. If that is fine, a pinned package may have no build for this version of Python: requirements.txt names the Python it was made with.' }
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
    # Clear the other credential and host variables so the child uses this key against api.anthropic.com.
    # Remove them through Env:, not by setting $null: PowerShell passes $null to a .NET string as '',
    # PowerShell 7 keeps it as an empty value, and an empty ANTHROPIC_BASE_URL leaves the SDK with no address.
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
