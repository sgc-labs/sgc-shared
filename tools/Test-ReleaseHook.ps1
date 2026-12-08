# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Claude Code PreToolUse hook: holds the pre-release gate (AGENTS.md section 7) in front of every release step an agent takes.

.DESCRIPTION
Reads the hook's JSON on stdin. A shell command that creates a git tag (git tag <name>) or makes, uploads to or edits a
GitHub release (gh release create|upload|edit) is gated at -Stage Release; an Edit or Write that changes a version line in
one of the repository's version files (docs/audit/release-gate.json) is gated at -Stage Bump. Installer files named in a
gh release command (.msi, .exe) are passed on, so only the tested installer can be published. Anything else, and any
repository without docs/audit/release-gate.json, passes untouched. A refusal exits 2 with the gate's reason on stderr,
which blocks the tool call and tells the agent why.

Wired in the user's Claude Code settings (PreToolUse, matcher Bash|PowerShell|Edit|Write). The git hooks hold the same gate
for people and for any other tool: .githooks/pre-commit (a version bump) and .githooks/pre-push (a tag).
Windows PowerShell 5.1 and PowerShell 7.
#>
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [Text.Encoding]::UTF8
$gate = Join-Path $PSScriptRoot 'Test-ReleaseGate.ps1'
$family = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)   # the folder that holds sgc-shared and the apps

try { $hook = [Console]::In.ReadToEnd() | ConvertFrom-Json } catch { exit 0 }   # not a hook call this script understands
$tool = [string]$hook.tool_name
$in = $hook.tool_input
$cwd = if ($hook.cwd) { [string]$hook.cwd } else { (Get-Location).Path }

function Get-RepoRoot([string]$Dir) {
    if (-not $Dir -or -not (Test-Path -LiteralPath $Dir)) { return $null }
    $t = @(& git -C $Dir rev-parse --show-toplevel 2>$null)
    if ($LASTEXITCODE -ne 0 -or $t.Count -eq 0) { return $null }
    return $t[0].Trim()
}

function Invoke-Gate([string]$Root, [string[]]$GateArgs) {
    if (-not $Root -or -not (Test-Path -LiteralPath (Join-Path $Root 'docs/audit/release-gate.json'))) { exit 0 }
    $ErrorActionPreference = 'Continue'   # Windows PowerShell turns a child's stderr into errors; they are part of the answer here
    $out = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $gate -Repo $Root @GateArgs 2>&1 | ForEach-Object { [string]$_ })
    if ($LASTEXITCODE -eq 0) { exit 0 }
    [Console]::Error.WriteLine(($out -join "`n"))
    [Console]::Error.WriteLine('Blocked by the pre-release gate hook (sgc-shared/tools/Test-ReleaseHook.ps1). Do not work around it: run the gate, or bring the disputed finding to the Product Owner.')
    exit 2
}

if ($tool -in @('Bash', 'PowerShell')) {
    $cmd = [string]$in.command
    $tagRx = '(?<![\w-])git(\s+-C\s+("[^"]+"|''[^'']+''|\S+))?\s+tag(?=\s)(?![^\r\n;|&]*\s(-l|--list|-d|--delete|-v|--verify|--contains|--no-contains|--merged|--no-merged|--points-at)\b)\s+[^\s-]'
    $tagSigned = '(?<![\w-])git(\s+-C\s+("[^"]+"|''[^'']+''|\S+))?\s+tag\s+(-[asf]\b|--annotate|--sign|--force|-m\b|-F\b|-u\b)'
    $releaseRx = '(?<![\w-])gh\s+release\s+(create|upload|edit)\b'
    $isTag = ($cmd -match $tagRx) -or ($cmd -match $tagSigned)
    $isRelease = $cmd -match $releaseRx
    if (-not ($isTag -or $isRelease)) { exit 0 }

    $dir = $cwd
    if ($cmd -match '(?<![\w-])git\s+-C\s+("([^"]+)"|''([^'']+)''|(\S+))') {
        $p = @($Matches[2], $Matches[3], $Matches[4]) | Where-Object { $_ } | Select-Object -First 1
        $dir = if ([IO.Path]::IsPathRooted($p)) { $p } else { Join-Path $cwd $p }
    }
    if ($cmd -match '(--repo|-R)\s+sgc-labs/([\w.-]+)') { $named = Join-Path $family $Matches[2]; if (Test-Path -LiteralPath $named) { $dir = $named } }
    $root = Get-RepoRoot $dir

    $gateArgs = @('-Stage', 'Release'); $installers = @()
    if ($isRelease -and $cmd -match 'gh\s+release\s+(create|upload|edit)\s+("([^"]+)"|(\S+))') {
        $tag = @($Matches[3], $Matches[4]) | Where-Object { $_ } | Select-Object -First 1
        if ($root -and $tag) {
            $c = @(& git -C $root rev-parse --verify -q "$tag^{commit}" 2>$null)
            if ($LASTEXITCODE -eq 0 -and $c.Count) { $gateArgs += @('-Commit', $c[0].Trim()) }
        }
    }
    foreach ($m in [regex]::Matches($cmd, '("([^"]+\.(msi|exe))"|''([^'']+\.(msi|exe))''|([^\s"'']+\.(msi|exe)))(?=\s|$)')) {
        $f = @($m.Groups[2].Value, $m.Groups[4].Value, $m.Groups[6].Value) | Where-Object { $_ } | Select-Object -First 1
        $full = if ([IO.Path]::IsPathRooted($f)) { $f } else { Join-Path $cwd $f }
        if (Test-Path -LiteralPath $full) { $installers += $full }
    }
    if ($installers.Count) { $gateArgs += @('-Installer', ($installers -join ';')) }
    Invoke-Gate $root $gateArgs
}

if ($tool -in @('Edit', 'Write', 'MultiEdit')) {
    $path = [string]$in.file_path
    if (-not $path) { exit 0 }
    $root = Get-RepoRoot (Split-Path -Parent $path)
    if (-not $root) { exit 0 }
    $configPath = Join-Path $root 'docs/audit/release-gate.json'
    if (-not (Test-Path -LiteralPath $configPath)) { exit 0 }
    $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    $rel = $path.Substring($root.Length).TrimStart('\', '/').Replace('\', '/')
    if (@($config.versionFiles) -notcontains $rel) { exit 0 }
    $rx = [string]$config.versionLine
    function Get-VersionLines([string]$Text) { @(($Text -split "`r?`n") | Where-Object { $_ -match $rx } | ForEach-Object { $_.Trim() }) -join "`n" }
    if ($tool -eq 'Write') {
        $before = if (Test-Path -LiteralPath $path) { Get-VersionLines (Get-Content -LiteralPath $path -Raw) } else { '' }
        $changed = (Get-VersionLines ([string]$in.content)) -ne $before
    } else {
        $pairs = if ($tool -eq 'MultiEdit') { @($in.edits) } else { @($in) }
        $changed = $false
        foreach ($e in $pairs) { if ((Get-VersionLines ([string]$e.old_string)) -ne (Get-VersionLines ([string]$e.new_string))) { $changed = $true } }
    }
    if ($changed) { Invoke-Gate $root @('-Stage', 'Bump') }
}
exit 0
