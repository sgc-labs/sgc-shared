# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Claude Code PreToolUse hook: holds the pre-release gate (AGENTS.md section 7) in front of every release step an agent takes.

.DESCRIPTION
Reads the hook's JSON on stdin. A shell command that creates a git tag (git tag <name>) or makes, uploads to or edits a
GitHub release (gh release create|upload|edit) is gated at -Stage Release; an Edit or Write that changes a version line in
one of the repository's version files (docs/audit/release-gate.json) is gated at -Stage Bump. Installer files named in a
gh release command (.msi, .exe) are passed on, so only the tested installer can be published. The one exception: a
gh release edit that changes only the notes (--notes, -n, --notes-file, -F, with -R/--repo) on a tag that resolves to a
commit touches no installer, tag, commit or version, so it is gated at -Stage Build (the release audit of that commit, or
its sign-off) and needs no installer test record; any other flag, verb, chained release command or text the hook cannot
read with certainty is gated at -Stage Release as before. Anything else, and any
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

# True only when every `gh release` in the command is `gh release edit <tag>` with nothing but notes (--notes/-n, --notes-file/-F)
# and the repository (-R/--repo): such an edit changes no installer file, tag, commit or version, so the installer test, which is
# of what was built, does not bear on it (the audit still does). Strict: anything it cannot read with certainty (another verb or
# flag, an extra word, a variable or substitution where a flag or the tag would be, text left open) is not notes-only, and the
# command is gated as a release. A quoted value (the notes text itself) is read as one word and is never parsed.
function Test-NotesOnlyReleaseEdit([string]$Cmd) {
    $starts = @([regex]::Matches($Cmd, '(?<![\w-])gh\s+release\b'))
    if (-not $starts.Count) { return $false }
    foreach ($s in $starts) {
        # the words of this one command: up to an unquoted ; | & or line break
        $words = New-Object System.Collections.Generic.List[string]
        $w = New-Object System.Text.StringBuilder; $has = $false; $q = [char]0
        $i = $s.Index + $s.Length
        for (; $i -lt $Cmd.Length; $i++) {
            $c = $Cmd[$i]
            if ($q -ne [char]0) {
                if ($c -eq $q) { $q = [char]0 } else { [void]$w.Append($c) }
                continue
            }
            if ($c -eq '"' -or $c -eq "'") { $q = $c; $has = $true; continue }
            if ($c -in @(';', '|', '&', "`r", "`n")) { break }
            if ($c -in @('`', '<', '>', '(', ')', '{', '}')) { return $false }
            if ([char]::IsWhiteSpace($c)) { if ($has) { $words.Add($w.ToString()); [void]$w.Clear(); $has = $false }; continue }
            [void]$w.Append($c); $has = $true
        }
        if ($q -ne [char]0) { return $false }   # a quote left open
        if ($has) { $words.Add($w.ToString()) }
        if ($words.Count -lt 2 -or $words[0] -ne 'edit' -or $words[1].StartsWith('-') -or $words[1] -match '[\$@%]') { return $false }
        $notes = $false; $j = 2
        while ($j -lt $words.Count) {
            $a = $words[$j]
            if ($a -in @('-n', '--notes', '-F', '--notes-file')) {
                if ($j + 1 -ge $words.Count) { return $false }
                if ($a -in @('-F', '--notes-file') -and $words[$j + 1] -eq '-') { return $false }   # notes read from a pipe: not checkable
                $notes = $true; $j += 2
            } elseif ($a -in @('-R', '--repo')) {
                if ($j + 1 -ge $words.Count -or $words[$j + 1].StartsWith('-')) { return $false }
                $j += 2
            } elseif ($a -match '^(--notes|--notes-file|--repo)=.') {
                if ($a -match '^--notes') { $notes = $true }
                $j += 1
            } else { return $false }
        }
        if (-not $notes) { return $false }
    }
    return $true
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
    $notesOnly = $isRelease -and -not $isTag -and (Test-NotesOnlyReleaseEdit $cmd)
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
    # a notes-only release edit names the commit the tag points at and is held to the audit of that commit (-Stage Build), not the installer test
    if ($notesOnly -and $gateArgs -contains '-Commit' -and -not $installers.Count) { $gateArgs[1] = 'Build' }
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
