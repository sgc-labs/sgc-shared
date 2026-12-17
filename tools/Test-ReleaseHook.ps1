# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Claude Code PreToolUse hook: holds the pre-release gate (AGENTS.md section 7) in front of the release steps it recognises.

.DESCRIPTION
Reads the hook's JSON on stdin. A shell command that makes a git tag (git tag with any options, git update-ref of refs/tags/,
a push or fetch of something else to refs/tags/) or makes, uploads to or edits a GitHub release (gh release
create|new|upload|edit, or gh api writing to releases, tags or tag refs) is gated at -Stage Release, at the current commit and
every commit it names; listing, checking and deleting tags pass. An Edit or Write that changes a version line in one of the
repository's version files (docs/audit/release-gate.json, as committed) is gated at -Stage Bump. Installer files named in a
gh release command (.msi, .exe) are passed on, so only the tested installer can be published. The one exception: a
command that is only gh release edit <tag> with notes (--notes, -n, --notes-file, -F, with -R/--repo), once or more, every
value plain or single-quoted and every tag resolving to a commit, touches no installer, tag, commit or version. Each tag's
commit is gated at -Stage Build (the release audit of that commit, or its sign-off) and needs no installer test record. Any
other flag, verb, quoting or command beside it is gated at -Stage Release as before. Anything else, and any
repository without docs/audit/release-gate.json, passes untouched. A refusal exits 2 with the gate's reason on stderr,
which blocks the tool call and tells the agent why. So does input it cannot read and any error of its own: Claude Code lets
the call through on every other exit code.

A guard against mistakes, not a security boundary: it reads the text of a command, so a script the command runs or a tool
other than these is not seen, and it runs only where the user's Claude Code settings name it (PreToolUse, matcher
Bash|PowerShell|Edit|Write); nothing in the repository does that. The git hooks hold the same gate for people and for any
other tool, where core.hooksPath names them: .githooks/pre-commit (a version bump) and .githooks/pre-push (a tag). The
boundary is on GitHub: the audit check a release tag's commit needs (.github/workflows/audit.yml), once it is switched on.
Windows PowerShell 5.1 and PowerShell 7.
#>
$ErrorActionPreference = 'Stop'
function Write-Blocked([string]$Why) { [Console]::Error.WriteLine("Blocked by the pre-release gate hook (sgc-shared/tools/Test-ReleaseHook.ps1): $Why"); exit 2 }
trap { [Console]::Error.WriteLine("Blocked by the pre-release gate hook (sgc-shared/tools/Test-ReleaseHook.ps1): it failed, so nothing was checked ($($_.Exception.Message), line $($_.InvocationInfo.ScriptLineNumber))."); exit 2 }
[Console]::InputEncoding = [Text.Encoding]::UTF8
$gate = Join-Path $PSScriptRoot 'Test-ReleaseGate.ps1'
$family = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)   # the folder that holds sgc-shared and the apps

try { $hook = [Console]::In.ReadToEnd() | ConvertFrom-Json } catch { Write-Blocked 'its input is not JSON, so nothing was checked.' }
$tool = [string]$hook.tool_name
if (-not $tool) { Write-Blocked 'its input names no tool, so nothing was checked.' }
$in = $hook.tool_input
$cwd = if ($hook.cwd) { [string]$hook.cwd } else { (Get-Location).Path }

# A path as Windows programs take it: Git Bash's /c/Users and ~ are read as Bash reads them.
function ConvertTo-WindowsPath([string]$Path) {
    if ($Path -match '^/([A-Za-z])(/.*)?$') { return "$($Matches[1]):$(if ($Matches[2]) { $Matches[2] } else { '/' })" }
    if ($Path -match '^~(?=[\\/]|$)') { return $HOME + $Path.Substring(1) }
    return $Path
}

# A path as a command run in a folder takes it.
function Join-Folder([string]$Dir, [string]$Path) {
    $p = ConvertTo-WindowsPath $Path
    if ([IO.Path]::IsPathRooted($p)) { return $p }
    return (Join-Path $Dir $p)
}

# git's lines, without what it says on stderr (Windows PowerShell would make that a terminating error); read $LASTEXITCODE after.
function Invoke-Git([string]$Dir, [string[]]$GitArgs) {
    $ErrorActionPreference = 'Continue'
    & git -C $Dir @GitArgs 2>$null
}

function Get-RepoRoot([string]$Dir) {
    if (-not $Dir -or -not (Test-Path -LiteralPath $Dir)) { return $null }
    $t = @(Invoke-Git $Dir @('rev-parse', '--show-toplevel'))
    if ($LASTEXITCODE -ne 0 -or $t.Count -eq 0) { return $null }
    return $t[0].Trim()
}

# The release rules of a repository: those of its current commit, else (not committed yet) the file on disk; $null when it has none.
function Get-GateRules([string]$Root) {
    if (-not $Root) { return $null }
    $text = @(Invoke-Git $Root @('show', 'HEAD:docs/audit/release-gate.json'))
    if ($LASTEXITCODE -ne 0 -or -not $text.Count) {
        $file = Join-Path $Root 'docs/audit/release-gate.json'
        if (-not (Test-Path -LiteralPath $file)) { return $null }
        $text = @(Get-Content -LiteralPath $file)
    }
    return ($text -join "`n") | ConvertFrom-Json
}

function Invoke-Gate([string]$Root, [string[]]$GateArgs) {
    if (-not (Get-GateRules $Root)) { return }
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
    $url = [string]@(Invoke-Git $Current @('remote', 'get-url', 'origin'))[0]
    if ($url -match ('[/:]sgc-labs/' + [regex]::Escape($Name) + '(\.git)?/?\s*$')) { return $Current }
    return $null
}

# The commit a name (a branch, a tag, an id) stands for in a repository, or ''.
function Get-Commit([string]$Root, [string]$Name) {
    if (-not $Root -or -not $Name -or $Name.StartsWith('-')) { return '' }
    $c = @(Invoke-Git $Root @('rev-parse', '--verify', '-q', "$Name^{commit}"))
    if ($LASTEXITCODE -eq 0 -and $c.Count) { return $c[0].Trim() }
    return ''
}

# The commit a tag (refs/tags/<tag>) points at in a repository, or '' when there is no such tag.
function Get-TagCommit([string]$Root, [string]$Tag) {
    if (-not $Root -or -not $Tag) { return '' }
    $c = @(Invoke-Git $Root @('rev-parse', '--verify', '-q', "refs/tags/$Tag^{commit}"))
    if ($LASTEXITCODE -eq 0 -and $c.Count) { return $c[0].Trim() }
    return ''
}

# Where the quoted value that opens at a place ends, or -1: an escaped double quote inside one (\" in Bash, `" in PowerShell)
# does not end it.
function Find-QuoteEnd([string]$Text, [int]$At, [bool]$IsPowerShell) {
    $q = $Text[$At]
    for ($i = $At + 1; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq $q) { return $i }
        if ($q -eq '"' -and $Text[$i] -eq $(if ($IsPowerShell) { '`' } else { '\' })) { $i++ }
    }
    return -1
}

# The words of one command in a shell text, from $Start to where that command ends, with quotes taken off. Redirections are left
# out, $( ) and ( ) are kept whole, and a comment ends it. $Outer is the quote the whole command sits in (bash -c "git tag v1").
# An approximation, for finding release steps only: where it cannot tell, the caller errs towards finding one.
function Read-CommandWords([string]$Text, [int]$Start, [bool]$IsPowerShell, [string]$Outer = '') {
    $words = New-Object System.Collections.Generic.List[string]
    $w = New-Object System.Text.StringBuilder
    $open = $false; $skip = $false
    $endWord = {
        if ($open) { if ($skip) { $skip = $false } else { $words.Add($w.ToString()) } }
        [void]$w.Clear(); $open = $false
    }
    for ($i = $Start; $i -lt $Text.Length; $i++) {
        $c = [string]$Text[$i]
        $next = if ($i + 1 -lt $Text.Length) { [string]$Text[$i + 1] } else { '' }
        if ($c -eq '\' -and -not $IsPowerShell -and $next -match '[\s"'']') { [void]$w.Append($next); $open = $true; $i++; continue }
        if ($Outer -and $c -eq $Outer) { break }
        if ($c -eq ' ' -or $c -eq "`t") { . $endWord; continue }
        if ($c -match '[;|&)\r\n]') { break }
        if ($c -eq '#' -and -not $open) { break }
        if ($c -eq '`') { if ($IsPowerShell) { continue } else { break } }
        if ($c -eq '"' -or $c -eq "'") {
            $end = Find-QuoteEnd $Text $i $IsPowerShell
            if ($end -lt 0) { break }
            [void]$w.Append($Text, $i + 1, $end - $i - 1); $open = $true; $i = $end; continue
        }
        if ($c -eq '<' -or $c -eq '>') {
            if ($w.ToString() -match '^(\d+|\*)$') { [void]$w.Clear(); $open = $false }
            . $endWord
            while ($i + 1 -lt $Text.Length -and '<>&|-'.IndexOf($Text[$i + 1]) -ge 0) { $i++ }
            $skip = $true; continue
        }
        if ($c -eq '(') {
            $depth = 1; $from = $i
            while ($depth -and $i + 1 -lt $Text.Length) { $i++; if ($Text[$i] -eq '(') { $depth++ } elseif ($Text[$i] -eq ')') { $depth-- } }
            [void]$w.Append($Text, $from, $i - $from + 1); $open = $true; continue
        }
        [void]$w.Append($c); $open = $true
    }
    . $endWord
    return , $words.ToArray()
}

# The quote still open at a place in a shell text, or ''.
function Get-OpenQuote([string]$Text, [int]$At, [bool]$IsPowerShell) {
    for ($i = 0; $i -lt $At; $i++) {
        $c = [string]$Text[$i]
        if ($c -ne '"' -and $c -ne "'") { continue }
        $i = Find-QuoteEnd $Text $i $IsPowerShell
        if ($i -lt 0 -or $i -ge $At) { return $c }
    }
    return ''
}

# The folder a command at a place in a shell text runs in: $cwd, then each cd (Set-Location, pushd) before it in turn.
function Get-FolderAt([string]$Text, [int]$At, [bool]$IsPowerShell) {
    $dir = $cwd
    foreach ($m in [regex]::Matches($Text.Substring(0, $At), '(?im)(?:^|[;&|({"'']|\b(?:then|do|else)\s)\s*(?:cd|chdir|pushd|sl|set-location|push-location)\s+')) {
        $to = @((Read-CommandWords $Text ($m.Index + $m.Length) $IsPowerShell) | Where-Object { $_ -notmatch '^-.' } | Select-Object -First 1)
        if ($to.Count) { $dir = Join-Folder $dir $to[0] }
    }
    return $dir
}

# Every command in a text that a program name starts, as its words and the folder it runs in. One inside an open quote is read both ways: to the end of
# the quote, and as if there were none (a stray apostrophe earlier in the text).
function Get-CommandsOf([string]$Text, [string]$Program, [bool]$IsPowerShell) {
    foreach ($m in [regex]::Matches($Text, "(?i)(?<![\w-])$Program(\.exe|\.cmd)?[`"']?(?=\s)")) {
        $at = $m.Index + $m.Length
        $outer = Get-OpenQuote $Text $at $IsPowerShell
        $folder = Get-FolderAt $Text $m.Index $IsPowerShell
        @{ Words = (Read-CommandWords $Text $at $IsPowerShell); Folder = $folder }
        if ($outer) { @{ Words = (Read-CommandWords $Text $at $IsPowerShell $outer); Folder = $folder } }
    }
}

# The tag-making step a git command takes, as Dir (git -C) and Names (the refs whose commits it bears on), or $null.
function Get-TagStep([string[]]$Words) {
    $dir = ''; $i = 0
    while ($i -lt $Words.Count -and $Words[$i].StartsWith('-')) {
        $o = $Words[$i]
        if ($o -cin @('-C', '-c', '--git-dir', '--work-tree', '--namespace', '--config-env', '--super-prefix', '--attr-source')) {
            $i++
            if ($i -lt $Words.Count) {
                if ($o -ceq '-C') { $dir = if ($dir -and -not [IO.Path]::IsPathRooted((ConvertTo-WindowsPath $Words[$i]))) { "$dir/$($Words[$i])" } else { $Words[$i] } }
                elseif ($o -ceq '--git-dir') { $dir = $Words[$i] -replace '[\\/]\.git[\\/]?$', '' }
            }
        } elseif ($o -cmatch '^--git-dir=(.+)$') { $dir = $Matches[1] -replace '[\\/]\.git[\\/]?$', '' }
        $i++
    }
    if ($i -ge $Words.Count) { return $null }
    $verb = $Words[$i]
    $rest = @(if ($i + 1 -lt $Words.Count) { $Words[($i + 1)..($Words.Count - 1)] })
    if ($verb -eq 'tag') {
        $makes = $false; $lists = $false; $names = @()
        for ($j = 0; $j -lt $rest.Count; $j++) {
            $a = $rest[$j]
            if ($a -ceq '--') { continue }
            if (-not $a.StartsWith('-') -or $a -ceq '-') { $names += $a; continue }
            if ($a -cmatch '^(-n\d*|-l|-d|-v|-i|-li|-il|--list|--delete|--verify|--(no-)?contains(=.*)?|--(no-)?merged(=.*)?|--points-at(=.*)?)$') { $lists = $true; continue }
            if ($a -cmatch '^--(sort|format|column|no-column|color|ignore-case|omit-empty)(=|$)') { if ($a -cmatch '^--(sort|format)$') { $j++ }; continue }
            if ($a -cmatch '^-[a-zA-Z]*[asfmFue]' -or $a -cmatch '^--(annotate|sign|force|message|file|local-user|edit|trailer|cleanup|create-reflog)(=|$)') { $makes = $true }
            if ($a -cmatch '^-[asfe]*[mFu]$' -or $a -cmatch '^--(message|file|local-user|trailer|cleanup)$') { $j++ }
        }
        if ($makes -or ($names.Count -and -not $lists)) { return @{ Dir = $dir; Names = @($names | Select-Object -Skip 1) } }
        return $null
    }
    if ($verb -in @('update-ref', 'symbolic-ref')) {
        $refs = @($rest | Where-Object { $_ -match '^refs/tags/' })
        if ($rest -ccontains '-d' -or $rest -ccontains '--delete') { return $null }
        if ($rest -ccontains '--stdin') { return @{ Dir = $dir; Names = @() } }
        $values = @($rest | Where-Object { -not $_.StartsWith('-') })
        if ($refs.Count -and $values.Count -ge 2) { return @{ Dir = $dir; Names = @($values | Where-Object { $_ -notmatch '^refs/tags/' }) } }
        return $null
    }
    if ($verb -in @('push', 'fetch', 'pull')) {
        # <source>:refs/tags/<tag> makes a tag out of something else; one tag to the same tag only copies it, and no source deletes it
        $made = @($rest | ForEach-Object { if ($_ -match '^\+?([^:]+):refs/tags/' -and $Matches[1] -notmatch '^refs/tags/') { $Matches[1] } })
        if ($made.Count) { return @{ Dir = $dir; Names = $made } }
    }
    return $null
}

# The release step a gh command takes, as Repo, Names (tags and targets named) and Files (installers named), or $null.
function Get-ReleaseStep([string[]]$Words, [string]$Text) {
    $repo = ''; $plain = @(); $named = @(); $i = 0
    for ($i = 0; $i -lt $Words.Count; $i++) {
        $a = $Words[$i]
        if ($a -cin @('-R', '--repo')) { $i++; if ($i -lt $Words.Count) { $repo = $Words[$i] }; continue }
        if ($a -cmatch '^(--repo=|-R=?)(.+)$') { $repo = $Matches[2]; continue }
        if ($a -cin @('--target', '--tag') -and $i + 1 -lt $Words.Count) { $i++; $named += $Words[$i]; continue }
        if ($a -cmatch '^--(target|tag)=(.+)$') { $named += $Matches[2]; continue }
        if (-not $a.StartsWith('-')) { $plain += $a }
    }
    if ($plain.Count -ge 2 -and $plain[0] -eq 'release' -and $plain[1] -in @('create', 'new', 'upload', 'edit')) {
        $files = @($Words | Where-Object { $_ -match '\.(msi|exe)(#.*)?$' } | ForEach-Object { $_ -replace '(\.(msi|exe))#.*$', '$1' })
        return @{ Repo = $repo; Names = @($(if ($plain.Count -gt 2) { $plain[2] } else { '' })) + $named; Files = $files; IsApi = $false }
    }
    if (-not $plain.Count -or $plain[0] -ne 'api') { return $null }
    $method = ''; $body = $false; $tags = @()
    for ($i = 0; $i -lt $Words.Count; $i++) {
        $a = $Words[$i]
        if ($a -cin @('-X', '--method')) { if ($i + 1 -lt $Words.Count) { $method = $Words[$i + 1] } }
        elseif ($a -cmatch '^(-X=?|--method=)(.+)$') { $method = $Matches[2] }
        elseif ($a -cmatch '^(-f|-F|--field|--raw-field|--input)') { $body = $true }
        if ($a -cmatch '(^|=|-f|-F)(tag_name|target_commitish|sha|object)=(.+)$') { $tags += $Matches[3] }
    }
    if (-not $method) { $method = if ($body) { 'POST' } else { 'GET' } }   # as gh api documents it
    if ($method -in @('GET', 'HEAD', 'DELETE')) { return $null }
    $paths = @($plain | Select-Object -Skip 1)
    $all = $Words -join ' '
    $hit = @($paths | Where-Object { $_ -match '(^|/)releases([/?]|$)' -and $_ -notmatch '/releases/generate-notes' }).Count -or
        @($paths | Where-Object { $_ -match '(^|/)git/tags([/?]|$)' }).Count -or
        (@($paths | Where-Object { $_ -match '(^|/)git/refs([/?]|$)' }).Count -and ($all -match 'refs/tags/' -or $all -cmatch '(^| )--input')) -or
        ($paths -contains 'graphql' -and ($Text -match '\b(create|update)Release\b|\b(create|update)Refs?\b' -or $all -cmatch '(^| )--input|query=@'))
    if (-not $hit) { return $null }
    foreach ($p in $paths) { if ($p -match '(^|/)repos/([\w.-]+/[\w.-]+)/') { $repo = $Matches[2]; break } }
    return @{ Repo = $repo; Names = @('') + $tags; Files = @(); IsApi = $true }
}

if ($tool -in @('Bash', 'PowerShell')) {
    $isPs = $tool -eq 'PowerShell'
    $cmd = [string]$in.command
    # a \ (PowerShell: a backtick) at the end of a line carries the command on
    $text = [regex]::Replace($cmd, $(if ($isPs) { '`\r?\n' } else { '\\\r?\n' }), ' ')
    $tagSteps = @(Get-CommandsOf $text 'git' $isPs | ForEach-Object { $f = $_.Folder; Get-TagStep $_.Words | ForEach-Object { if ($_) { $_.Folder = $f; $_ } } } | Where-Object { $_ })
    $releaseSteps = @(Get-CommandsOf $text 'gh' $isPs | ForEach-Object { $f = $_.Folder; Get-ReleaseStep $_.Words $text | ForEach-Object { if ($_) { $_.Folder = $f; $_ } } } | Where-Object { $_ })
    if (-not $tagSteps.Count -and -not $releaseSteps.Count) { exit 0 }
    $current = Get-RepoRoot $cwd

    $installers = @()
    foreach ($m in [regex]::Matches($text, '("([^"]+\.(msi|exe))"|''([^'']+\.(msi|exe))''|([^\s"'']+\.(msi|exe)))(?=\s|$)')) {
        $f = ConvertTo-WindowsPath (@($m.Groups[2].Value, $m.Groups[4].Value, $m.Groups[6].Value) | Where-Object { $_ } | Select-Object -First 1)
        $full = if ([IO.Path]::IsPathRooted($f)) { $f } else { Join-Path $cwd $f }
        if (Test-Path -LiteralPath $full) { $installers += $full }
    }

    # notes-only edits: every tag named is held to the audit of the commit it points at (-Stage Build), not to the installer test
    if (-not $tagSteps.Count -and -not $installers.Count) {
        $edits = Read-NotesOnlyEdits $cmd $isPs
        $targets = @()
        foreach ($e in @($edits | Where-Object { $_ })) {
            $r = Get-NamedRoot $e.Repo $current
            $c = Get-TagCommit $r $e.Tag
            if (-not $c) { $targets = @(); break }   # a tag or repository it cannot check: gated as a release below
            $targets += , @($r, $c)
        }
        if ($targets.Count) {
            foreach ($t in $targets) { Invoke-Gate $t[0] @('-Stage', 'Build', '-Commit', $t[1]) }
            exit 0
        }
    }

    # an installer named after the release command goes to the gate even when it is not there to look at (the gate then refuses)
    foreach ($s in $releaseSteps) { foreach ($f in $s.Files) { $installers += (Join-Folder $s.Folder $f) } }
    $installers = @($installers | Select-Object -Unique)

    # what to hold to the gate: the current commit of the repository for a tag to be made, and the commit of every tag or target named
    $checks = [ordered]@{}
    foreach ($s in $tagSteps) {
        $root = $current
        if ($s.Dir -or $s.Folder -ne $cwd) {
            $d = if ($s.Dir) { Join-Folder $s.Folder $s.Dir } else { $s.Folder }
            $root = Get-RepoRoot $d
            if (-not $root) { Write-Blocked "this makes a tag in $d, which is not a folder of a git repository this hook can find: write the folder out in full." }
            if (-not $s.Dir -and $root -ne $current) { $checks["$current|"] = @($current, '') }   # a cd is read from the text: hold the folder it starts in too
        }
        $checks["$root|"] = @($root, '')
        foreach ($n in $s.Names) { $c = Get-Commit $root $n; if ($c) { $checks["$root|$c"] = @($root, $c) } }
    }
    foreach ($s in $releaseSteps) {
        $root = $current
        if (-not $s.Repo -and $s.Folder -ne $cwd) {
            $root = Get-RepoRoot $s.Folder
            if (-not $root) { Write-Blocked "this releases from $($s.Folder), which is not a folder of a git repository this hook can find: write the folder out in full, or name the repository with -R." }
            if ($root -ne $current) { $checks["$current|"] = @($current, '') }
        }
        if ($s.Repo -match '(^|[/:])sgc-labs/([\w.-]+?)(\.git)?/?$') { $r = Get-NamedRoot $Matches[2] $current; if ($r) { $root = $r } }
        $first = $true
        foreach ($n in $s.Names) {
            $c = Get-TagCommit $root $n
            if (-not $c -and -not $first) { $c = Get-Commit $root $n }
            if ($c -or $first) { $checks["$root|$c"] = @($root, $c) }   # the current commit for a new tag or one it cannot read
            $first = $false
        }
    }
    foreach ($k in $checks.Values) {
        $gateArgs = @('-Stage', 'Release')
        if ($k[1]) { $gateArgs += @('-Commit', $k[1]) }
        if ($installers.Count) { $gateArgs += @('-Installer', ($installers -join ';')) }
        Invoke-Gate $k[0] $gateArgs
    }
    exit 0
}

if ($tool -in @('Edit', 'Write', 'MultiEdit')) {
    $path = [string]$in.file_path
    if (-not $path) { exit 0 }
    $root = Get-RepoRoot (Split-Path -Parent $path)
    if (-not $root) { exit 0 }
    $rules = Get-GateRules $root
    if (-not $rules) { exit 0 }
    $rel = $path.Substring($root.Length).TrimStart('\', '/').Replace('\', '/')
    if (@($rules.versionFiles) -notcontains $rel) { exit 0 }
    # wider than versionLine on purpose: a version element with anything beside it on its line is still a bump
    $rx = [string]$rules.versionLine
    function Get-VersionLines([string]$Text) { @(($Text -split "`r?`n") | Where-Object { $_ -match $rx -or $_ -match '</?Version(Prefix|Suffix)?\b' } | ForEach-Object { $_.Trim() }) -join "`n" }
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
