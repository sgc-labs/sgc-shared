# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Refuses personal details in what is about to be shared. Used by the Git pre-commit hook
# (-Staged: scans exactly what is being committed, from the index, not the working files),
# by the full check and GitHub's Build (-Tracked: every file git tracks in the repository that holds
# -Repo, the current folder by default) and usable on any files (-Path).
# -Tracked reads git's list NUL-separated, so a name with spaces or letters outside ASCII comes back as it
# is (git quotes and escapes such names in its plain output, and Test-Path then never found them), and
# it stops when a listed file is not there: a tracked file is never left out without a word. A
# submodule pin is not a file here: its own repository checks its files.
#
# Checks: the maintainer's private identifiers, one regex per line, from
# private-patterns.txt in the app's settings folder (kept outside the project on purpose); any e-mail
# address; any C:\Users\<name> path; any public IPv4 address. Allowed: RFC 5737 documentation
# addresses, 0.x.x.x (never a real address; tor's version numbers look like one), loopback, private,
# link-local, carrier-grade NAT (100.64/10) and multicast or reserved (224 and up), none of which is anyone's
# internet address, and the well-known public resolvers (Cloudflare, Google, Quad9) the app offers and the tests use.
# Exit code 1 (and the commit is stopped) on any hit.

# -GenericOnly: the generic rules alone, for GitHub's build machines, which never hold the
# private list (it stays on the maintainer's PC); the commit hook and releases use both.
# With neither switch, a PC without the private list (anyone else's) still gets the generic rules,
# and the check says the list was not found (sgc-labs/sgc-shared#125); a hit still stops it.
# -RequirePrivate: the private list must be there, or the check fails. For a release build and any run
# that must not go without the list; the commit hook passes it where git's setting
# sgc.requirePrivatePatterns is set to anything but false (the maintainer's PC).
param([switch]$Staged, [string[]]$Path = @(), [switch]$Tracked, [string]$Repo = '', [switch]$GenericOnly, [switch]$RequirePrivate)
$ErrorActionPreference = 'Stop'

# one source of files per run: a second one given beside it would be silently ignored
if (@(@($Staged.IsPresent, $Tracked.IsPresent, ($Path.Count -gt 0)) | Where-Object { $_ }).Count -gt 1) {
    Write-Host 'Personal-data check: give only one of -Staged, -Tracked and -Path, so the check fails.' -ForegroundColor Red
    exit 1
}
if ($Repo -and -not $Tracked) {
    Write-Host 'Personal-data check: -Repo goes only with -Tracked, so the check fails.' -ForegroundColor Red
    exit 1
}

# the app's settings folder; said as %APPDATA%, so no user name is printed
$patFile = Join-Path $env:APPDATA 'Chappaai\private-patterns.txt'
$patSaid = '%APPDATA%\Chappaai\private-patterns.txt'
$privateMissing = $false
if ($GenericOnly -and $RequirePrivate) {
    Write-Host 'Personal-data check: -GenericOnly and -RequirePrivate cannot be used together, so the check fails.' -ForegroundColor Red
    exit 1
}
if ($GenericOnly) { $patFile = $null }
elseif (-not (Test-Path -LiteralPath $patFile -PathType Leaf)) {
    if ($RequirePrivate) {
        Write-Host "Personal-data check: $patSaid is missing, so the check fails (the commit or the release build is stopped)." -ForegroundColor Red
        exit 1
    }
    Write-Host "Personal-data check: the private list was not found ($patSaid), so only the generic rules are checked." -ForegroundColor Yellow
    $patFile = $null; $privateMissing = $true
}
$patLines = if ($patFile) { Get-Content $patFile } else { @() }
$private = @($patLines | Where-Object { $_ -and $_ -notmatch '^\s*#' } | ForEach-Object { $_.Trim() })
$generic = @(
    @{ Name = 'e-mail address';    Re = '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}' },
    @{ Name = 'user profile path'; Re = '(?i)C:\\Users\\(?!<you>|Public\b)[^\\\s"''<>]+' },
    @{ Name = 'public IPv4';       Re = '\b(?:\d{1,3}\.){3}\d{1,3}\b' }
)
$allowedIp = '^(192\.0\.2\.|198\.51\.100\.|203\.0\.113\.|0\.|127\.|10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|169\.254\.|100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.|(22[4-9]|2[3-5]\d)\.|1\.1\.1\.1$|8\.8\.8\.8$|8\.8\.4\.4$|9\.9\.9\.9$)'

# Images (.ico, .png) are binary: their pixels can match a pattern by chance, but their metadata
# (an author or a path an image editor wrote in) is text. So only their readable runs of 5 or
# more printable characters are checked, each on its own line.
function Get-BinaryText([byte[]]$Bytes) {
    $sb = New-Object System.Text.StringBuilder; $run = New-Object System.Text.StringBuilder
    foreach ($b in $Bytes) {
        if ($b -ge 0x20 -and $b -le 0x7E) { [void]$run.Append([char]$b); continue }
        if ($run.Length -ge 5) { [void]$sb.Append($run.ToString()).Append("`n") }
        [void]$run.Clear()
    }
    if ($run.Length -ge 5) { [void]$sb.Append($run.ToString()) }
    $sb.ToString()
}
$binary = '(?i)\.(ico|png)$'

# Git's raw output as bytes: no console code page decodes it and no shell expands %VAR% in a
# file name. A git that fails stops the check: a file that cannot be
# read is never passed as empty.
function Invoke-GitBytes([string[]]$GitArgs, [string]$What, [string]$In = '') {
    $psi = New-Object System.Diagnostics.ProcessStartInfo 'git'
    $psi.Arguments = ($GitArgs | ForEach-Object { '"' + $_ + '"' }) -join ' '   # Windows names hold no '"'
    # the folder is given to the process, not on its command line, where a trailing \ would escape the closing quote
    if ($In) { $psi.WorkingDirectory = $In }
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $proc = [Diagnostics.Process]::Start($psi)
    $err = $proc.StandardError.ReadToEndAsync()
    $buf = New-Object IO.MemoryStream
    $proc.StandardOutput.BaseStream.CopyTo($buf)
    $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) {
        Write-Host "Personal-data check: could not read $What ($($err.Result.Trim())), so the check fails." -ForegroundColor Red
        exit 1
    }
    , $buf.ToArray()
}
$utf8 = New-Object System.Text.UTF8Encoding $false

# what to scan: name + text
$items = @()
if ($Staged) {
    # NUL-separated and unquoted, so a name with spaces or letters outside ASCII comes back as it is.
    # A submodule pin is not a file here: its own repository checks its files.
    $list = Invoke-GitBytes @('-c', 'core.quotepath=off', 'diff', '--cached', '--name-only', '-z', '--diff-filter=ACMR', '--ignore-submodules=all') 'the list of staged files'
    $names = @($utf8.GetString($list).Split([char]0) | Where-Object { $_ })
    foreach ($n in $names) {
        $bytes = Invoke-GitBytes @('cat-file', 'blob', ":$n") "the staged copy of $n"   # the staged version, not the working copy
        # text is read as ReadAllText reads a file for -Path: UTF-8, unless a byte-order mark says UTF-16 or UTF-32 (the mark itself is dropped)
        $text = if ($n -match $binary) { Get-BinaryText $bytes } else { (New-Object IO.StreamReader((New-Object IO.MemoryStream(, $bytes)), $utf8, $true)).ReadToEnd() }
        $items += , @($n, $text)
    }
} elseif ($Tracked) {
    # the whole repository, whichever of its folders -Repo names; a folder outside any repository stops the check
    $start = if ($Repo) { $Repo } else { (Get-Location -PSProvider FileSystem).ProviderPath }
    if (-not (Test-Path -LiteralPath $start -PathType Container)) {
        Write-Host "Personal-data check: the folder $start was not found, so the check fails." -ForegroundColor Red
        exit 1
    }
    $top = $utf8.GetString((Invoke-GitBytes @('rev-parse', '--show-toplevel') 'the repository''s top folder' $start)).Trim()
    if (-not $top) {
        Write-Host 'Personal-data check: git named no top folder for the repository, so the check fails.' -ForegroundColor Red
        exit 1
    }
    # -s gives each entry's mode, then a TAB, then the name; -z ends each entry with NUL and never quotes the name. An unmerged file has one
    # entry per stage, so a name is taken once.
    $list = Invoke-GitBytes @('-c', 'core.quotepath=off', 'ls-files', '-s', '-z') 'the list of tracked files' $top
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    $missing = New-Object 'System.Collections.Generic.List[string]'
    foreach ($entry in @($utf8.GetString($list).Split([char]0) | Where-Object { $_ })) {
        $tab = $entry.IndexOf("`t")
        if ($tab -lt 0) {
            Write-Host 'Personal-data check: git''s list of tracked files could not be read, so the check fails.' -ForegroundColor Red
            exit 1
        }
        $n = $entry.Substring($tab + 1)
        if ($entry.StartsWith('160000 ', [StringComparison]::Ordinal)) { continue }   # a submodule pin
        if (-not $seen.Add($n)) { continue }
        $full = Join-Path $top $n
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { $missing.Add($n); continue }
        $text = if ($n -match $binary) { Get-BinaryText ([IO.File]::ReadAllBytes($full)) } else { [IO.File]::ReadAllText($full) }
        $items += , @($n, $text)
    }
    if ($missing.Count) {
        Write-Host 'Stopped: git tracks these files, but they are not in the working folder, so they could not be checked:' -ForegroundColor Red
        $missing | ForEach-Object { Write-Host "  $_" }
        exit 1
    }
} else {
    foreach ($p in $Path) {
        $text = if ($p -match $binary) { Get-BinaryText ([IO.File]::ReadAllBytes($p)) } else { [IO.File]::ReadAllText($p) }
        $items += , @($p, $text)
    }
}

$problems = New-Object 'System.Collections.Generic.List[string]'
foreach ($it in $items) {
    $name = $it[0]; $lineNo = 0; $inArmor = $false
    foreach ($line in ($it[1] -split "`r?`n")) {
        $lineNo++
        # The body of an OpenPGP armor block (a public key or signature) is base64 of binary
        # data: a pattern found there is chance, and an encoded name could not be seen anyway.
        # Only the pure base64 lines and the checksum are skipped; armor headers are checked.
        if ($line -cmatch '^-----BEGIN PGP (PUBLIC KEY|SIGNATURE) BLOCK-----$') { $inArmor = $true; continue }
        if ($line -cmatch '^-----END PGP (PUBLIC KEY|SIGNATURE) BLOCK-----$') { $inArmor = $false; continue }
        if ($inArmor -and ($line -cmatch '^[A-Za-z0-9+/]{1,76}={0,2}$' -or $line -cmatch '^=[A-Za-z0-9+/]{4}$')) { continue }
        foreach ($p in $private) { if ($line -match "(?i)$p") { $problems.Add("${name}:${lineNo}: matches a private identifier") } }
        foreach ($g in $generic) {
            foreach ($m in [regex]::Matches($line, $g.Re)) {
                if ($g.Name -eq 'public IPv4') {
                    if ($m.Value -match $allowedIp) { continue }
                    if (@($m.Value.Split('.') | Where-Object { [int]$_ -gt 255 }).Count) { continue }   # a version number, not an address
                }
                $problems.Add("${name}:${lineNo}: $($g.Name)")   # never the match itself: GitHub's Build prints this in a public log
            }
        }
    }
}
if ($problems.Count) {
    Write-Host 'Stopped: personal details found (the file, the line and the rule; what matched is not shown):' -ForegroundColor Red
    $problems | Select-Object -Unique | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host ("Personal-data check: $($items.Count) file(s) clean." + $(if ($privateMissing) { ' Generic rules only: the private list was not found.' })) -ForegroundColor Green
exit 0
