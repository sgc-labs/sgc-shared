# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Refuses personal details in what is about to be shared. Used by the Git pre-commit hook
# (-Staged: scans exactly what is being committed, from the index, not the working files),
# by the full check and GitHub's Build (-Tracked: every file git tracks in the repository that holds
# -Repo, the current folder by default, as the index holds it, and as edited where it differs) and usable on any files (-Path).
# With -Staged and -Tracked a file's name is checked too, like a line of the file.
# -Tracked reads git's list NUL-separated, so a name with spaces or letters outside ASCII comes back as it
# is (git quotes and escapes such names in its plain output, and Test-Path then never found them), and
# it stops when a listed file is not there: a tracked file is never left out without a word. A
# submodule pin is not a file here: its own repository checks its files.
#
# Checks: the maintainer's private identifiers, one regex per line, from
# private-patterns.txt in the app's settings folder (kept outside the project on purpose); any e-mail
# address; any C:\Users\<name> path; any public IPv4 or IPv6 address. Allowed:
# the ranges no subscriber can hold (listed with their sources at $reservedIp and $reservedIp6), 0.x.x.x (never a real
# address; tor's version numbers look like one), loopback, private, link-local, carrier-grade NAT (100.64/10) and multicast or reserved (224 and up), none of which is anyone's
# internet address, and the well-known public resolvers (Cloudflare, Google, Quad9) the app offers and the tests use. In IPv6 only 2000::/3 is
# handed out to anybody, so loopback, link-local, unique local (private) and multicast pass, and hashes, times and C++ names do not look like one.
# Exit code 1 (and the commit is stopped) on any hit.

# -GenericOnly: the generic rules alone, for GitHub's build machines, which never hold the
# private list (it stays on the maintainer's PC); the commit hook and releases use both.
# With neither switch, a PC without the private list (anyone else's) still gets the generic rules,
# and the check says the list was not found (sgc-labs/sgc-shared#125); a hit still stops it.
# -RequirePrivate: the private list must be there, or the check fails. For a release build and any run
# that must not go without the list; the commit hook passes it where git's setting
# sgc.requirePrivatePatterns is set to anything but false (the maintainer's PC).
[CmdletBinding()]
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
    @{ Name = 'public IPv4';       Re = '\b(?:\d{1,3}\.){3}\d{1,3}\b' },
    # hex digits, colons and dots with two colons or more, that a letter or digit neither starts nor ends (a \n before one in source text is no letter)
    @{ Name = 'public IPv6';       Re = '(?:(?<![0-9A-Za-z])|(?<=\\[nrtv]))(?=[0-9A-Fa-f.]*:[0-9A-Fa-f.]*:)[0-9A-Fa-f:.]{3,}(?![0-9A-Za-z])' }
)
# Ranges assigned to a protocol or a purpose, never to a subscriber: IANA's IPv4 special-purpose address registry
# (https://www.iana.org/assignments/iana-ipv4-special-registry), read on 22 Dec 2026, and the RFC it names for each.
# 192.88.99/24 (the old 6to4 relay anycast) is left out: its entry there has ended.
$reservedIp = @(
    '192\.0\.0\.',        # 192.0.0.0/24     IETF protocol assignments (RFC 6890)
    '192\.0\.2\.',        # 192.0.2.0/24     documentation, TEST-NET-1 (RFC 5737)
    '192\.31\.196\.',     # 192.31.196.0/24  AS112-v4 (RFC 7535)
    '192\.52\.193\.',     # 192.52.193.0/24  automatic multicast tunnelling, AMT (RFC 7450)
    '192\.175\.48\.',     # 192.175.48.0/24  direct delegation AS112 (RFC 7534)
    '198\.1[89]\.',       # 198.18.0.0/15    benchmarking (RFC 2544)
    '198\.51\.100\.',     # 198.51.100.0/24  documentation, TEST-NET-2 (RFC 5737)
    '203\.0\.113\.'       # 203.0.113.0/24   documentation, TEST-NET-3 (RFC 5737)
) -join '|'
$allowedIp = "^($reservedIp|" + '0\.|127\.|10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|169\.254\.|100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.|(22[4-9]|2[3-5]\d)\.|1\.1\.1\.1$|8\.8\.8\.8$|8\.8\.4\.4$|9\.9\.9\.9$)'

# not one of the allowed ones, nor a version number (a part over 255)
function Test-PublicIp([string]$Ip) { $Ip -notmatch $allowedIp -and -not @($Ip.Split('.') | Where-Object { [int]$_ -gt 255 }).Count }

# IPv6 ranges for a protocol or a purpose, never for a subscriber: IANA's IPv6 special-purpose address registry
# (https://www.iana.org/assignments/iana-ipv6-special-registry), read on 22 Dec 2026, and the RFC it names for each. Left out, because they can point at
# one person: Teredo (2001::/32) and 6to4 (2002::/16) carry the user's IPv4 address, and the range of RFC 9374 names a drone.
$reservedIp6 = @(
    @('2001:2::', 48),         # benchmarking (RFC 5180)
    @('2001:3::', 32),         # automatic multicast tunnelling, AMT (RFC 7450)
    @('2001:4:112::', 48),     # AS112-v6 (RFC 7535)
    @('2001:20::', 28),        # names of hosts, not places in the network, ORCHIDv2 (RFC 7343)
    @('2001:db8::', 32),       # documentation (RFC 3849)
    @('2620:4f:8000::', 48),   # direct delegation AS112 (RFC 7534)
    @('3fff::', 20)            # documentation (RFC 9637)
) | ForEach-Object { @{ Net = [Net.IPAddress]::Parse($_[0]).GetAddressBytes(); Bits = $_[1] } }
$resolvers6 = '2606:4700:4700::1111', '2606:4700:4700::1001', '2001:4860:4860::8888', '2001:4860:4860::8844', '2620:fe::fe', '2620:fe::9'

function Test-InRange([byte[]]$Address, [byte[]]$Net, [int]$Bits) {
    for ($i = 0; $i * 8 -lt $Bits; $i++) { $mask = 0xFF -band (0xFF -shl [Math]::Max(0, ($i + 1) * 8 - $Bits)); if (($Address[$i] -band $mask) -ne ($Net[$i] -band $mask)) { return $false } }
    $true
}

# what one address is: 'public' (someone can have it), 'other' (nobody's: allowed), or '' (no address anybody writes, so it may be a line number, a time or a
# word before one). One with an IPv4 address inside (::ffff:, 64:ff9b::) is judged as that address
function Get-Ip6Kind([Net.IPAddress]$Ip) {
    $b = $Ip.GetAddressBytes()
    if ((Test-InRange $b ([Net.IPAddress]::Parse('::ffff:0:0').GetAddressBytes()) 96) -or (Test-InRange $b ([Net.IPAddress]::Parse('64:ff9b::').GetAddressBytes()) 96)) { return $(if (Test-PublicIp ($b[12..15] -join '.')) { 'public' } else { 'other' }) }
    if (($b[0] -band 0xFE) -eq 0xFC -or ($b[0] -eq 0xFE -and ($b[1] -band 0xC0) -eq 0x80) -or $b[0] -eq 0xFF) { return 'other' }   # private, link-local, multicast
    if (($b[0] -band 0xE0) -ne 0x20) { return '' }                                        # outside 2000::/3
    if ($b[0] -eq 0x20 -and $b[1] -eq 0) { return '' }                                    # 2000::/16: IANA has handed out none of it, and x[2000::2] is a slice
    if (-not @($b[2..15] | Where-Object { $_ }).Count) { return 'other' }                 # 2002:: and the like: the start of a range of 2^112, nobody's
    if ($resolvers6 -contains $Ip.ToString()) { return 'other' }
    foreach ($r in $reservedIp6) { if (Test-InRange $b $r.Net $r.Bits) { return 'other' } }
    'public'
}

# whether the text holds an address someone can have: from its start, or from after a colon ("app.log:12:2a02:..."), the longest first, and each as it is and
# without a last part (a port: tools write address:443 and address.443)
function Test-PublicIp6([string]$Text) {
    $s = $Text.TrimEnd('.') -replace '^5[Bb](?=[0-9A-Fa-f]{3,4}:)', ''   # %5B is a [ in a link
    if ($s.EndsWith(':') -and -not $s.EndsWith('::')) { $s = $s.Substring(0, $s.Length - 1) }
    $ip = $null; $at = 0
    while ($at -lt $s.Length) {
        $from = $s.Substring($at)
        if ($from -notmatch '^:(?!:)') {
            foreach ($a in $from, ($from -replace '[:.]\d{1,5}$', '')) {
                if ($a -notmatch ':.*:' -or -not [Net.IPAddress]::TryParse($a, [ref]$ip) -or $ip.AddressFamily -ne 'InterNetworkV6') { continue }
                $kind = Get-Ip6Kind $ip
                if ($kind) { return $kind -eq 'public' }
            }
        }
        $next = $s.IndexOf(':', $at); if ($next -lt 0) { break }; $at = $next + 1
    }
    $false
}

# what a rule found, when it is only shaped like an address or is one of the allowed ones
function Test-Harmless([string]$Rule, [string]$Value) { ($Rule -eq 'public IPv4' -and -not (Test-PublicIp $Value)) -or ($Rule -eq 'public IPv6' -and -not (Test-PublicIp6 $Value)) }

# The rules a file's name breaks. "@2x" in a picture's name and "@18.2.0" in a package's patch or archive are a size and a version,
# not the domain of an e-mail address.
function Get-NameHits([string]$Name) {
    $private | Where-Object { $Name -match "(?i)$_" } | ForEach-Object { 'matches a private identifier' }
    $noSize = $Name -replace '@(?:\d(?:\.\d+)?x(?=(?:\.[a-z]+)?\.(?:png|ico|jpe?g|svg|webp|gif)$)|\d+\.\d+\.\d+(?=\.(?:patch|tgz)$))', ''
    foreach ($g in $generic) { foreach ($m in [regex]::Matches($(if ($g.Name -eq 'e-mail address') { $noSize } else { $Name }), $g.Re)) { if (-not (Test-Harmless $g.Name $m.Value)) { $g.Name } } }
}
# a name as it may be shown: one that breaks a rule is not
function Get-ShownName([string]$Name) { if (@(Get-NameHits $Name).Count) { '(a file whose name is not shown)' } else { $Name } }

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

# git by its full path: a bare name is looked for in the current folder first
$git = (Get-Command git -CommandType Application -TotalCount 1).Source
# Git's raw output as bytes: no console code page decodes it and no shell expands %VAR% in a
# file name. A git that fails stops the check: a file that cannot be
# read is never passed as empty.
function Invoke-GitBytes([string[]]$GitArgs, [string]$What, [string]$In = '') {
    $psi = New-Object System.Diagnostics.ProcessStartInfo $git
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

# text is read as ReadAllText reads a file for -Path: UTF-8, unless a byte-order mark says UTF-16 or UTF-32 (the mark itself is dropped)
function Get-ItemText([string]$Name, [byte[]]$Bytes) {
    if ($Name -match $binary) { return (Get-BinaryText $Bytes) }
    (New-Object IO.StreamReader((New-Object IO.MemoryStream(, $Bytes)), $utf8, $true)).ReadToEnd()
}

# Many blobs from one git (git cat-file --batch): an id is asked for only once the one before it has been read, so neither side waits
# on a full pipe. Its answer is "<id> blob <size>", the bytes and a newline; any other answer stops the check. $Use gets the entry and the bytes.
function Read-GitBlobs($Entries, [string]$In, [scriptblock]$Use) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo $git, 'cat-file --batch'
    $psi.WorkingDirectory = $In
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $proc = [Diagnostics.Process]::Start($psi)
    try {
        $ask = $proc.StandardInput.BaseStream
        $answer = New-Object IO.BufferedStream($proc.StandardOutput.BaseStream, 65536)
        # where the console's encoding is UTF-8, Windows PowerShell starts what it writes with a byte-order mark: a first line of nothing
        # takes it, and git's answer to that line (missing) is dropped
        $ask.WriteByte(10); $ask.Flush()
        while (($b = $answer.ReadByte()) -ge 0 -and $b -ne 10) { }
        foreach ($e in $Entries) {
            $line = [Text.Encoding]::ASCII.GetBytes("$($e.Id)`n"); $ask.Write($line, 0, $line.Length); $ask.Flush()
            $head = New-Object System.Text.StringBuilder
            while (($b = $answer.ReadByte()) -ge 0 -and $b -ne 10) { [void]$head.Append([char]$b) }
            $size = 0
            if ($head.ToString() -cnotmatch "^$($e.Id) blob (\d+)$" -or -not [int]::TryParse($Matches[1], [ref]$size)) { throw "git answered '$head' for $(Get-ShownName $e.Name)" }
            $bytes = New-Object byte[] $size
            $at = 0
            while ($at -lt $size) { $n = $answer.Read($bytes, $at, $size - $at); if ($n -le 0) { throw "git stopped in the middle of $(Get-ShownName $e.Name)" }; $at += $n }
            if ($answer.ReadByte() -ne 10) { throw "git's answer for $(Get-ShownName $e.Name) did not end where it said" }
            & $Use $e $bytes
        }
    } catch {
        Write-Host "Personal-data check: could not read the tracked files ($($_.Exception.Message)), so the check fails." -ForegroundColor Red
        exit 1
    } finally { try { $proc.StandardInput.Close() } catch { }; if (-not $proc.WaitForExit(5000)) { try { $proc.Kill() } catch { } } }
}

# what to scan: name + text; and each name's place in git's list, submodule pins counted
$items = @()
$place = New-Object System.Collections.Hashtable ([StringComparer]::Ordinal)
if ($Staged) {
    # NUL-separated and unquoted, so a name with spaces or letters outside ASCII comes back as it is.
    # A submodule pin is not a file here: its own repository checks its files.
    $list = Invoke-GitBytes @('-c', 'core.quotepath=off', 'diff', '--cached', '--name-only', '-z', '--diff-filter=ACMR', '--ignore-submodules=all') 'the list of staged files'
    $names = @($utf8.GetString($list).Split([char]0) | Where-Object { $_ })
    foreach ($n in $names) {
        $place[$n] = $place.Count + 1
        $bytes = Invoke-GitBytes @('cat-file', 'blob', ":$n") "the staged copy of $(Get-ShownName $n)"   # the staged version, not the working copy
        $items += , @($n, (Get-ItemText $n $bytes))
    }
} elseif ($Tracked) {
    # the whole repository, whichever of its folders -Repo names; a folder outside any repository stops the check
    # a full path: a program started from here takes a relative one from the process's folder, which Set-Location does not change
    $start = if ($Repo) { $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Repo) } else { (Get-Location -PSProvider FileSystem).ProviderPath }
    if (-not (Test-Path -LiteralPath $start -PathType Container)) {
        Write-Host "Personal-data check: the folder $start was not found, so the check fails." -ForegroundColor Red
        exit 1
    }
    $top = $utf8.GetString((Invoke-GitBytes @('rev-parse', '--show-toplevel') 'the repository''s top folder' $start)).Trim()
    if (-not $top) {
        Write-Host 'Personal-data check: git named no top folder for the repository, so the check fails.' -ForegroundColor Red
        exit 1
    }
    # -s gives each entry's mode, blob and stage, then a TAB, then the name; -z ends each entry with NUL and never quotes the name. An
    # unmerged file has one entry per stage, and each is checked.
    $list = Invoke-GitBytes @('-c', 'core.quotepath=off', 'ls-files', '-s', '-z') 'the list of tracked files' $top
    $blobs = New-Object 'System.Collections.Generic.List[object]'
    $missing = New-Object 'System.Collections.Generic.List[string]'
    foreach ($entry in @($utf8.GetString($list).Split([char]0) | Where-Object { $_ })) {
        $tab = $entry.IndexOf("`t")
        if ($tab -lt 0) {
            Write-Host 'Personal-data check: git''s list of tracked files could not be read, so the check fails.' -ForegroundColor Red
            exit 1
        }
        $n = $entry.Substring($tab + 1)
        if (-not $place.ContainsKey($n)) { $place[$n] = $place.Count + 1 }
        if ($entry.StartsWith('160000 ', [StringComparison]::Ordinal)) { continue }   # a submodule pin
        if (-not (Test-Path -LiteralPath (Join-Path $top $n) -PathType Leaf)) { $missing.Add($n); continue }
        $blobs.Add([pscustomobject]@{ Name = $n; Id = $entry.Substring(0, $tab).Split(' ')[1] })
    }
    # no file to look at is no clean result
    if (-not $blobs.Count -and -not $missing.Count) {
        Write-Host 'Personal-data check: git listed no tracked file, so nothing was looked at and the check fails.' -ForegroundColor Red
        exit 1
    }
    if ($missing.Count) {
        Write-Host 'Stopped: git tracks these files, but they are not in the working folder, so they could not be checked:' -ForegroundColor Red
        $missing | ForEach-Object { Write-Host "  $(Get-ShownName $_)" }
        exit 1
    }
    $held = New-Object 'System.Collections.Generic.List[object]'
    Read-GitBlobs $blobs $top { param($e, $bytes) $held.Add(@($e.Name, (Get-ItemText $e.Name $bytes))) }
    # an edit not staged yet is read as well: the working copy of each file git says differs from the index
    $changed = Invoke-GitBytes @('-c', 'core.quotepath=off', 'diff-files', '--name-only', '-z', '--ignore-submodules=all') 'the list of edited files' $top
    foreach ($n in @($utf8.GetString($changed).Split([char]0) | Where-Object { $_ } | Select-Object -Unique)) { $held.Add(@($n, (Get-ItemText $n ([IO.File]::ReadAllBytes((Join-Path $top $n)))))) }
    $items = $held.ToArray()
} else {
    foreach ($p in $Path) {
        $text = if ($p -match $binary) { Get-BinaryText ([IO.File]::ReadAllBytes($p)) } else { [IO.File]::ReadAllText($p) }
        $items += , @($p, $text)
    }
}

$problems = New-Object 'System.Collections.Generic.List[string]'
foreach ($it in $items) {
    $name = $it[0]; $lineNo = 0; $inArmor = $false
    # Tor's table of which country a range of addresses is in (geoip6, half a million ranges, for everybody): its rows "first,last,CC" are not anybody's address
    $isCountryTable = $name -match '(^|[\\/])geoip6$'
    if ($Staged -or $Tracked) {
        # the name as well. One that hits is never shown: the file is given by its place in the list read.
        $said = @(Get-NameHits $name)
        if ($said.Count) { $name = "file $($place[$name]) of git's list (its name is not shown)"; foreach ($s in $said) { $problems.Add("${name}: the name: $s") } }
    }
    foreach ($line in ($it[1] -split "`r?`n")) {
        $lineNo++
        # The body of an OpenPGP armor block (a public key or signature) is base64 of binary
        # data: a pattern found there is chance, and an encoded name could not be seen anyway.
        # Only the pure base64 lines and the checksum are skipped; armor headers are checked.
        if ($line -cmatch '^-----BEGIN PGP (PUBLIC KEY|SIGNATURE) BLOCK-----$') { $inArmor = $true; continue }
        if ($line -cmatch '^-----END PGP (PUBLIC KEY|SIGNATURE) BLOCK-----$') { $inArmor = $false; continue }
        if ($inArmor -and ($line -cmatch '^[A-Za-z0-9+/]{1,76}={0,2}$' -or $line -cmatch '^=[A-Za-z0-9+/]{4}$')) { continue }
        foreach ($p in $private) { if ($line -match "(?i)$p") { $problems.Add("${name}:${lineNo}: matches a private identifier") } }
        $isCountryRow = $isCountryTable -and $line -cmatch '^[0-9a-f:]+,[0-9a-f:]+,(?:\?\?|[A-Z]{2})$'
        foreach ($g in $generic) {
            if ($isCountryRow -and $g.Name -eq 'public IPv6') { continue }
            foreach ($m in [regex]::Matches($line, $g.Re)) {
                if (Test-Harmless $g.Name $m.Value) { continue }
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
