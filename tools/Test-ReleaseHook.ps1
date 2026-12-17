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
command that is only gh release edit <tag> with notes (--notes, -n, --notes-file, -F, with -R/--repo), once or more, every
value plain or single-quoted and every tag resolving to a commit, touches no installer, tag, commit or version. Each tag's
commit is gated at -Stage Build (the release audit of that commit, or its sign-off) and needs no installer test record. Any
other flag, verb, quoting or command beside it is gated at -Stage Release as before. Anything else, and any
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
    if (-not $Root -or -not (Test-Path -LiteralPath (Join-Path $Root 'docs/audit/release-gate.json'))) { return }
    $ErrorActionPreference = 'Continue'   # Windows PowerShell turns a child's stderr into errors; they are part of the answer here
    $out = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $gate -Repo $Root @GateArgs 2>&1 | ForEach-Object { [string]$_ })
    if ($LASTEXITCODE -eq 0) { return }
    [Console]::Error.WriteLine(($out -join "`n"))
    [Console]::Error.WriteLine('Blocked by the pre-release gate hook (sgc-shared/tools/Test-ReleaseHook.ps1). Do not work around it: run the gate, or bring the disputed finding to the Product Owner.')
    exit 2
}

# The edits of a command that is nothing but `gh release edit <tag>` with notes (--notes/-n, --notes-file/-F) and at most one
# repository (-R/--repo), as Tag and Repo; $null for any other command. Such an edit changes no installer file, tag, commit or
# version, so the installer test, which is of what was built, does not bear on it (the audit still does). The whole command must
# be such edits, separated by ; or && or a line break. A word is read only when the shell can take it one way: plain characters,
# or one whole single-quoted value. Anything else (double quotes, --flag=value, a variable, a pipe, a comment, another command)
# is not read, and the command is gated as a release.
function Read-NotesOnlyEdits([string]$Cmd, [bool]$IsPowerShell) {
    $plain = if ($IsPowerShell) { '^[A-Za-z0-9._/:+\\-]$' } else { '^[A-Za-z0-9._/:+-]$' }   # in Bash a \ escapes
    $statements = New-Object System.Collections.Generic.List[object]
    $words = New-Object System.Collections.Generic.List[object]
    $w = New-Object System.Text.StringBuilder
    $endWord = { if ($w.Length) { $words.Add(@{ Text = $w.ToString(); Quoted = $false }); [void]$w.Clear() } }
    for ($i = 0; $i -lt $Cmd.Length; $i++) {
        $c = $Cmd[$i]
        if ($c -eq ' ' -or $c -eq "`t") { . $endWord; continue }
        if ($c -eq ';' -or $c -eq "`n" -or $c -eq '&') {
            if ($c -eq '&') { if ($i + 1 -ge $Cmd.Length -or $Cmd[$i + 1] -ne '&') { return $null }; $i++ }
            . $endWord
            if ($words.Count) { $statements.Add($words.ToArray()); $words.Clear() }
            continue
        }
        if ($c -eq "'") {
            if ($w.Length) { return $null }
            $end = $Cmd.IndexOf([char]39, $i + 1)
            if ($end -le $i + 1) { return $null }   # left open, or empty
            $value = $Cmd.Substring($i + 1, $end - $i - 1)
            if ($end + 1 -lt $Cmd.Length -and " `t;`n&".IndexOf($Cmd[$end + 1]) -lt 0) { return $null }   # more text joined to it
            # PowerShell also closes such a value at a curly quote, and 5.1 hands " and a last \ to a program unescaped
            if ($IsPowerShell -and $value -match '["\u2018-\u201B]|\\$') { return $null }
            $words.Add(@{ Text = $value; Quoted = $true }); $i = $end; continue
        }
        if ([string]$c -cnotmatch $plain) { return $null }
        [void]$w.Append($c)
    }
    . $endWord
    if ($words.Count) { $statements.Add($words.ToArray()) }
    if (-not $statements.Count) { return $null }

    $edits = @()
    foreach ($st in $statements) {
        if ($st.Count -lt 6) { return $null }   # gh release edit <tag> <flag> <value>
        for ($j = 0; $j -lt 3; $j++) { if ($st[$j].Quoted -or $st[$j].Text -cne @('gh', 'release', 'edit')[$j]) { return $null } }
        $edit = @{ Tag = $st[3].Text; Repo = '' }; $notes = $false
        if ($edit.Tag -cnotmatch '^[A-Za-z0-9][A-Za-z0-9._/+-]*\z') { return $null }
        for ($j = 4; $j -lt $st.Count; $j += 2) {
            if ($st[$j].Quoted -or $j + 1 -ge $st.Count) { return $null }
            $flag = $st[$j].Text; $value = $st[$j + 1]
            if (-not $value.Quoted -and $value.Text.StartsWith('-')) { return $null }
            if ($flag -cin @('-n', '--notes')) { $notes = $true }
            elseif ($flag -cin @('-F', '--notes-file')) {
                if ($value.Text -match '^(-|/dev/|/proc/)') { return $null }   # not a file that can be looked at
                $notes = $true
            } elseif ($flag -cin @('-R', '--repo')) {
                if ($edit.Repo -or $value.Text -cnotmatch '^sgc-labs/[A-Za-z0-9_-][A-Za-z0-9._-]*\z') { return $null }
                $edit.Repo = $value.Text.Substring(9)
            } else { return $null }
        }
        if (-not $notes -or (-not $edit.Repo -and $env:GH_REPO)) { return $null }
        $edits += $edit
    }
    return , $edits
}

# The folder of the repository a release edit names: the family's own checkout of it, or the current one when that is its origin.
function Get-NamedRoot([string]$Name, [string]$Current) {
    if (-not $Name) { return $Current }
    $root = Get-RepoRoot (Join-Path $family $Name)
    if ($root -and (Split-Path -Leaf $root) -eq $Name) { return $root }
    if (-not $Current) { return $null }
    $url = [string]@(& git -C $Current remote get-url origin 2>$null)[0]
    if ($url -match ('[/:]sgc-labs/' + [regex]::Escape($Name) + '(\.git)?/?\s*$')) { return $Current }
    return $null
}

# The commit a tag (refs/tags/<tag>) points at in a repository, or '' when there is no such tag.
function Get-TagCommit([string]$Root, [string]$Tag) {
    if (-not $Root -or -not $Tag) { return '' }
    $c = @(& git -C $Root rev-parse --verify -q "refs/tags/$Tag^{commit}" 2>$null)
    if ($LASTEXITCODE -eq 0 -and $c.Count) { return $c[0].Trim() }
    return ''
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

    $installers = @()
    foreach ($m in [regex]::Matches($cmd, '("([^"]+\.(msi|exe))"|''([^'']+\.(msi|exe))''|([^\s"'']+\.(msi|exe)))(?=\s|$)')) {
        $f = @($m.Groups[2].Value, $m.Groups[4].Value, $m.Groups[6].Value) | Where-Object { $_ } | Select-Object -First 1
        $full = if ([IO.Path]::IsPathRooted($f)) { $f } else { Join-Path $cwd $f }
        if (Test-Path -LiteralPath $full) { $installers += $full }
    }

    # notes-only edits: every tag named is held to the audit of the commit it points at (-Stage Build), not to the installer test
    if ($isRelease -and -not $isTag -and -not $installers.Count) {
        $edits = Read-NotesOnlyEdits $cmd ($tool -eq 'PowerShell')
        $targets = @()
        foreach ($e in @($edits | Where-Object { $_ })) {
            $r = Get-NamedRoot $e.Repo (Get-RepoRoot $cwd)
            $c = Get-TagCommit $r $e.Tag
            if (-not $c) { $targets = @(); break }   # a tag or repository it cannot check: gated as a release below
            $targets += , @($r, $c)
        }
        if ($targets.Count) {
            foreach ($t in $targets) { Invoke-Gate $t[0] @('-Stage', 'Build', '-Commit', $t[1]) }
            exit 0
        }
    }

    # a release: the commit of every tag named, and the current one for a new tag or a tag it cannot read
    $commits = @()
    if ($isTag) { $commits += '' }
    foreach ($m in [regex]::Matches($cmd, 'gh\s+release\s+(create|upload|edit)\b(\s+("([^"]+)"|''([^'']+)''|([^\s;|&]+)))?')) {
        $tag = @($m.Groups[4].Value, $m.Groups[5].Value, $m.Groups[6].Value) | Where-Object { $_ } | Select-Object -First 1
        $commits += Get-TagCommit $root $tag
    }
    foreach ($c in @($commits | Select-Object -Unique)) {
        $gateArgs = @('-Stage', 'Release')
        if ($c) { $gateArgs += @('-Commit', $c) }
        if ($installers.Count) { $gateArgs += @('-Installer', ($installers -join ';')) }
        Invoke-Gate $root $gateArgs
    }
    exit 0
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
