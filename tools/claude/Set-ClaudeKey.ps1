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
$plain = [Net.NetworkCredential]::new('', $secure).Password
if ([string]::IsNullOrWhiteSpace($plain)) { 'Nothing was pasted, so nothing is saved.'; return }
if ($plain -notmatch '^sk-ant-api\d\d-[A-Za-z0-9_\-]{20,}$') {
    'That does not look like a Claude API key (they start with sk-ant-api). Nothing is saved.'
    return
}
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
