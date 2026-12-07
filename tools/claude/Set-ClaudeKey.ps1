# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors

<#
.SYNOPSIS
Saves a Claude Console API key for the Claude API tools, encrypted for this Windows account (#11).

.DESCRIPTION
Run this yourself, once, in an ordinary PowerShell window. It asks for the key without showing
it, checks that it works with one tiny request, and saves it in $HOME\.sgc-labs\claude-key.dat,
encrypted with Windows DPAPI so only your Windows account on this PC can read it. The key is
never printed, never put in a repository and never set for the whole account (Claude Code reads
ANTHROPIC_API_KEY too and would bill its own sessions to the key).

Get a key at https://platform.claude.com/settings/keys (the Claude Console, signed in with the
account that gets the plan's API credits). Setting a monthly spend limit there is recommended.

.PARAMETER Remove
Deletes the saved key.
#>
param([switch]$Remove)

. (Join-Path $PSScriptRoot 'ClaudeTools.ps1')
$path = Get-SgcClaudeKeyPath

if ($Remove) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path; 'The saved key is deleted.' }
    else { 'No key was saved.' }
    return
}

$secure = Read-Host -AsSecureString 'Paste the Claude API key (it will not show) and press Enter'
# Spaces, line breaks and quotes picked up by the copy are dropped. Only the start is checked
# here: whether the key really works is decided by the test call below.
$plain = [Net.NetworkCredential]::new('', $secure).Password -replace '[\s"'']', ''
if (-not $plain) { 'Nothing was pasted, so nothing is saved.'; return }
if (-not $plain.StartsWith('sk-ant-', [StringComparison]::Ordinal)) {
    "What was pasted ($($plain.Length) characters) does not start with sk-ant-, as every Claude API key does. A key is shown only once, when it is made: make a new one at https://platform.claude.com/settings/keys and paste that. Nothing is saved."
    return
}
$secure.Dispose()
$secure = ConvertTo-SecureString -String $plain -AsPlainText -Force
$plain = $null

# Saved first (encrypted), then checked with a real call through the same path the tools use.
$secure | ConvertFrom-SecureString | Set-Content -LiteralPath $path -NoNewline
$code = Invoke-SgcClaudePython -Script 'check_key.py'
if ($code -eq 0) {
    "The key works and is saved, encrypted for this Windows account: $path"
} else {
    Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue
    'The key did not work (see the message above), so it is not saved.'
}
