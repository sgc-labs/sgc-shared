# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
The one reader of release-audit verdicts and of the Product Owner's sign-off of an audit (AGENTS.md sections 5 and 7), used by
tools/Invoke-AgyAudit.ps1 (the verdict it records) and tools/Test-ReleaseGate.ps1 (whether a release audit's report may pass:
a PASS that lists no BLOCKER or MAJOR, or any verdict whose BLOCKER and MAJOR findings are all signed off). Windows PowerShell
5.1 and PowerShell 7.

A sign-off covers only the findings it names. Beside the Product Owner's words, <report>.approved.md holds, each on a line of its
own, at the start of the line, outside any code block and outside any HTML comment:
    Report SHA-256: <the report file's SHA-256>
    Signed off: <severity> <number>
one "Signed off:" line for each finding it covers, by the severity and number the report heads it with (### 4. under ## MAJOR
is "Signed off: MAJOR" and then 4). A FAIL or PASS WITH MINOR FIXES audit is signed off only when every BLOCKER and MAJOR of its
report is named; a PASS audit needs no sign-off when its report lists no BLOCKER or MAJOR, and otherwise the same one. Everything
fails closed: a report whose verdict, sections, findings or code blocks cannot be read with certainty, a severity or count the
reading cannot account for, a duplicate finding, a sign-off naming a finding the report does not have, a malformed "Signed off:"
line or one hidden in an HTML comment, a report changed since its record was written, or a record or report of another commit.
#>
Set-StrictMode -Version 2

$script:NumberWords = @{ 'no' = 0; 'zero' = 0; 'none' = 0; 'one' = 1; 'two' = 2; 'three' = 3; 'four' = 4; 'five' = 5; 'six' = 6; 'seven' = 7; 'eight' = 8; 'nine' = 9; 'ten' = 10; 'eleven' = 11; 'twelve' = 12 }
$script:CountWords = 'no|zero|none|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve'
# a heading's plain text that opens a severity section ("MAJOR", "Major findings (2)"), and one that heads a numbered finding
$script:SeverityHeading = '^(?i)(blocker|major|minor)s?(?:\s+(?:findings?|issues?))?(?:\s*[(\[]\s*(\d+)\s*[)\]])?$'
$script:FindingHeading = '^(?i:finding\s+)?#?(\d+)\s*[.):]?\s+(\S.*)$'
# a line that reads as the title of a finding without being a heading: "**2. Title**", "2. **Title**"
$script:TitleLine = '^\s{0,3}(?:\*\*\s*(?i:finding\s+)?#?\d+\s*[.):]?\s+.*\S\s*\*\*|\d+[.)]\s+\*\*.*\S\*\*\s*:?)\s*$'
# a verify report's section on the findings of the audit it follows (docs/audit/agy-verify-prompt.md), and one line of it:
# "MAJOR 3: FIXED (where it was checked)" or "MAJOR 6: NOT FIXED (why)". A note is taken only in brackets after the word
# (brackets inside it one deep), so that nothing after FIXED can take it back ("FIXED - but it is still broken").
$script:EarlierHeading = '^(?i)earlier\s+findings$'
$script:EarlierLine = '^(?i)(?:[-*+]\s+)?(BLOCKER|MAJOR|MINOR)\s+(\d+)\s*:\s*(NOT\s+FIXED|FIXED)\s*(\([^()]*(?:\([^()]*\)[^()]*)*\))?\s*\.?\s*$'
# the limit of a verify run: past it, the change is audited in full
$script:VerifyMaxFiles = 150
$script:VerifyMaxLines = 6000
# what git writes between the hunks of a patch: a file's headings, and the note that a file has no newline at its end
$script:PatchHeadingLine = '^(index [0-9a-f]+\.\.[0-9a-f]+( [0-7]{6})?$|--- |\+\+\+ |(old mode|new mode|deleted file mode|new file mode) [0-7]{6}$|(similarity|dissimilarity) index \d+%$|(rename|copy) (from|to) |\\ No newline at end of file$)'
# what a binary file's change counts toward that limit: the patch cannot show it, but it is no less to check
$script:VerifyBinaryLines = 100
# the files whose change a patch may show only as "Binary files ... differ": any other file shown so (a text file marked -diff,
# or one saved as UTF-16) hides its change, and then the change is audited in full
$script:VerifyBinaryTypes = @('.png', '.jpg', '.jpeg', '.gif', '.bmp', '.ico', '.webp', '.tif', '.tiff', '.cur', '.ttf', '.otf', '.woff', '.woff2', '.zip', '.7z', '.gz', '.exe', '.dll', '.msi', '.pdf', '.mp4', '.webm', '.wav', '.mp3')

# A heading's or line's words without Markdown emphasis or code marks.
function ConvertTo-PlainText([string]$Text) {
    return ($Text -replace '[*`]', '' -replace '\s+', ' ').Trim()
}

# The plain text of a heading line (up to three spaces before the #, as CommonMark allows), or $null when it is not one.
function Get-HeadingText([string]$Line) {
    if ($Line -match '^ {0,3}#{1,6}(?:\s+(.*?))?\s*#*\s*$') { return ((ConvertTo-PlainText ([string]$Matches[1])) -replace '[:.]+$', '') }
    return $null
}

<#
Where a Markdown text's code blocks and HTML comments are, by the CommonMark rules: a fence opens with three or more backticks
(and an info string without a backtick) or three or more tildes, indented at most three spaces, and closes only with a line of
the same character, at least as long, indented at most three spaces, and nothing after it. Returns Kind (one entry per line: '' for Markdown, 'fence' for a fence line or a line inside one,
'comment' for a line with or inside an HTML comment), OpenFence and OpenComment (the text ends inside one).
#>
function Get-MarkdownRegions([string[]]$Lines) {
    $kind = New-Object 'string[]' $Lines.Count
    $fenceChar = ''; $fenceLength = 0; $inComment = $false
    for ($i = 0; $i -lt $Lines.Count; $i++) {
        $line = $Lines[$i]
        $kind[$i] = ''
        if ($fenceChar) {
            $kind[$i] = 'fence'
            if ($line -match '^ {0,3}(`{3,}|~{3,})[ \t]*$' -and ([string]$Matches[1][0]) -eq $fenceChar -and $Matches[1].Length -ge $fenceLength) { $fenceChar = '' }
            continue
        }
        if ($inComment) {
            $kind[$i] = 'comment'
            if ($line.Contains('-->')) { $inComment = $false }
            continue
        }
        if ($line -match '^ {0,3}(`{3,})[^`]*$' -or $line -match '^ {0,3}(~{3,})') {
            $fenceChar = [string]$Matches[1][0]; $fenceLength = $Matches[1].Length; $kind[$i] = 'fence'
            continue
        }
        # an HTML comment outside inline code ("`<!-- x -->`" shows the text, so it hides nothing)
        $shown = $line -replace '(`+)[^`].*?\1', ''
        $at = $shown.IndexOf('<!--')
        if ($at -ge 0) {
            $kind[$i] = 'comment'
            if ($shown.IndexOf('-->', $at + 4) -lt 0) { $inComment = $true }
        }
    }
    return [pscustomobject]@{ Kind = $kind; OpenFence = [bool]$fenceChar; OpenComment = $inComment }
}

<#
The verdict of an audit report's body (what agy wrote, without the runner's header), as docs/audit/agy-audit-prompt.md asks for
it: PASS, PASS WITH MINOR FIXES or FAIL. Read from the first five non-empty lines above the first severity heading. A line counts
when, after Markdown marks and at most one label ("Verdict:", "Audit result -"), it is exactly one of the three verdicts, in any
case, followed by nothing but counts of findings ("(2 BLOCKER, 3 MAJOR)"). UNKNOWN when no line does, when two lines give
different verdicts, or when any of those lines names PASS or FAIL in any other way ("PASS with fixes", "PASS criteria: ...").
#>
function Get-AuditVerdict([string]$Body) {
    $found = @(); $seen = 0
    foreach ($line in @($Body -split "`r?`n")) {
        if (-not $line.Trim()) { continue }
        $heading = Get-HeadingText $line
        if ($null -ne $heading -and ($heading -match $script:SeverityHeading -or $heading -match $script:EarlierHeading)) { break }
        if (++$seen -gt 5) { break }
        $plain = (($line -replace '[*`_]', '' -replace '\s+', ' ').Trim() -replace '^[#>\s]+', '' -replace '^[-+]\s+', '').Trim()
        if ($plain -notmatch '(?i)\b(pass|fail)\b') { continue }
        # one label of up to four words, without a verdict in it, before a colon, an equals sign or a dash
        if ($plain -match '^((?:[A-Za-z][A-Za-z0-9''/-]*\s+){0,3}[A-Za-z][A-Za-z0-9''/-]*)\s*(?:[:=]|\s[-–—]|[–—])\s*(.*)$' -and $Matches[1] -notmatch '(?i)\b(pass|fail)\b') {
            $plain = $Matches[2]
        }
        if ($plain -notmatch '^(?i)(pass\s+with\s+minor\s+fixes|pass|fail)\b(.*)$') { return 'UNKNOWN' }
        $word = ($Matches[1] -replace '\s+', ' ').ToUpperInvariant(); $tail = $Matches[2]
        # what may follow: counts of findings, and the marks between them
        $tail = $tail -replace "(?i)\b(\d+|$script:CountWords)\s+(blockers?|majors?|minors?|findings?|issues?)\b", ' '
        $tail = $tail -replace '(?i)\b(blockers?|majors?|minors?)\s*[:=]\s*\d+\b', ' '
        $tail = $tail -replace '(?i)\band\b', ' '
        if ($tail -notmatch '^[\s,;:()\[\].\-–—]*$') { return 'UNKNOWN' }
        $found += $word
    }
    $distinct = @($found | Select-Object -Unique)
    if ($distinct.Count -ne 1) { return 'UNKNOWN' }
    return $distinct[0]
}

# Every BLOCKER or MAJOR word in text outside a finding must be part of a count ("2 BLOCKER", "MAJOR: 3", "no major"): those counts
# are returned in $Counts; any other mention is returned as a problem.
function Test-SeverityMentions([string]$Line, [hashtable]$Counts, [Collections.Generic.List[string]]$Problems) {
    $covered = @()
    foreach ($m in [regex]::Matches($Line, "(?i)\b(\d+|$script:CountWords)\s+(blocker|major)s?\b")) {
        $n = $m.Groups[1].Value.ToLowerInvariant()
        $value = if ($n -match '^\d+$') { [int]$n } else { $script:NumberWords[$n] }
        $Counts[$m.Groups[2].Value.ToUpperInvariant()] += @($value); $covered += , @($m.Index, ($m.Index + $m.Length))
    }
    foreach ($m in [regex]::Matches($Line, '(?i)\b(blocker|major)s?\s*(?:[:=]\s*|\(\s*)(\d+)\b')) {
        $Counts[$m.Groups[1].Value.ToUpperInvariant()] += @([int]$m.Groups[2].Value); $covered += , @($m.Index, ($m.Index + $m.Length))
    }
    foreach ($m in [regex]::Matches($Line, '(?i)\b(blocker|major)s?\b')) {
        $inside = $false
        foreach ($c in $covered) { if ($m.Index -ge $c[0] -and $m.Index -lt $c[1]) { $inside = $true; break } }
        if (-not $inside) { $Problems.Add("it mentions $($m.Groups[1].Value) outside a finding, in a way that is not a count: '$($Line.Trim())'"); return }
    }
}

<#
Reads a report written by tools/Invoke-AgyAudit.ps1: the runner's header (above the first --- line) and agy's body. Returns
Verdict, Repo and Commit (the first folder the header names: the repository under audit), Findings (Severity, Number, Id such as
"MAJOR 4", Title, Text: the finding's whole text, its heading included), Earlier, HasEarlier and Problems: every reason the report
cannot be read with certainty. Findings are the numbered headings under the ## BLOCKER, ## MAJOR and ## MINOR headings, as
docs/audit/agy-audit-prompt.md asks for them. A verify report (docs/audit/agy-verify-prompt.md) also has an ## Earlier findings
section, one line for each finding of the audit it follows: Earlier holds them (Severity, Number, Id, Status FIXED or NOT FIXED,
Note), and any other line in that section is a problem.
#>
function Read-AuditReport([string]$Path) {
    $problems = New-Object 'Collections.Generic.List[string]'
    $findings = New-Object 'Collections.Generic.List[object]'
    $earlierList = New-Object 'Collections.Generic.List[object]'
    $result = [pscustomobject]@{ Verdict = 'UNKNOWN'; Repo = ''; Commit = ''; Findings = $findings; Earlier = $earlierList; HasEarlier = $false; Problems = $problems }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { $problems.Add("the report $Path does not exist"); return $result }
    $lines = @([IO.File]::ReadAllText($Path) -split "`r?`n")
    $split = -1
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i].Trim() -eq '---') { $split = $i; break } }
    if ($split -lt 0) { $problems.Add('it has no header (the --- line Invoke-AgyAudit.ps1 writes under it)'); return $result }
    for ($i = 0; $i -lt $split; $i++) {
        if ($lines[$i] -match '^- (\S+) at commit ([0-9a-fA-F]{7,40}) ') { $result.Repo = $Matches[1]; $result.Commit = $Matches[2].ToLowerInvariant(); break }
    }
    if (-not $result.Commit) { $problems.Add('its header names no folder at a commit') }
    $body = @($lines | Select-Object -Skip ($split + 1))
    $result.Verdict = Get-AuditVerdict ($body -join "`n")
    if ($result.Verdict -eq 'UNKNOWN') { $problems.Add('its verdict is not one clear PASS, PASS WITH MINOR FIXES or FAIL in its first lines') }

    $regions = Get-MarkdownRegions $body
    if ($regions.OpenFence) { $problems.Add('it ends inside a code block (a ``` or ~~~ fence that is never closed), so what follows the fence cannot be told') }
    $sections = @{}          # severity -> @{ Level; Empty; Claimed }
    $claims = @{ BLOCKER = @(); MAJOR = @() }
    $section = $null; $finding = $null; $earlier = $null; $earlierSeen = $null
    for ($i = 0; $i -lt $body.Count; $i++) {
        $line = $body[$i]
        if ($regions.Kind[$i] -eq 'comment') {
            $problems.Add("it has an HTML comment, whose text is hidden when the report is shown: '$($line.Trim())'"); continue
        }
        if ($regions.Kind[$i] -eq 'fence') {
            # a code block may show any text, but not text a reader of the report could take for a severity or a finding
            $inner = Get-HeadingText $line.TrimStart()
            if ($null -ne $inner -and ($inner -match $script:SeverityHeading -or $inner -match $script:FindingHeading)) {
                $problems.Add("it has a line in a code block shaped like a severity or finding heading: '$($line.Trim())'")
            }
            continue
        }
        $serious = $section -and $section.Severity -ne 'MINOR'
        if ($line -match '^[ \t]+#{1,6}\s+\S' -and ($serious -or $line -match '^ {1,3}#')) {
            $problems.Add("it has an indented heading$(if ($section) { " in its $($section.Severity) section" }): '$($line.Trim())'")
        }
        $heading = if ($line -match '^(#{1,6})\s+(.*?)\s*#*\s*$') { $Matches } else { $null }
        if ($earlier) {
            # the Earlier findings section: one line per finding of the audit it follows, until a heading of its level or above
            if ($heading -and $heading[1].Length -le $earlier.Level) { $earlier = $null }
            elseif ($heading) { $problems.Add("it has a heading inside its Earlier findings section: '$($line.Trim())'"); continue }
            else {
                $plainLine = ConvertTo-PlainText $line
                if (-not $plainLine) { continue }
                if (($plainLine -replace '_', '') -match '^(?i)(no findings?|none)\.?$') { $earlier.Empty = $true; continue }
                if ($plainLine -notmatch $script:EarlierLine) { $problems.Add("its Earlier findings section has a line that is not in the form 'MAJOR <number>: FIXED' or 'MAJOR <number>: NOT FIXED', with any note in brackets after it: '$($line.Trim())'"); continue }
                $sev = $Matches[1].ToUpperInvariant(); $num = [int]$Matches[2]
                $status = ($Matches[3].ToUpperInvariant() -replace '\s+', ' ')
                $id = "$sev $num"
                if (@($earlierList | Where-Object { $_.Id -eq $id }).Count) { $problems.Add("its Earlier findings section names $id twice"); continue }
                $earlierList.Add([pscustomobject]@{ Severity = $sev; Number = $num; Id = $id; Status = $status; Note = ([string]$Matches[4]).Trim() })
                continue
            }
        }
        if ($heading) {
            $level = $heading[1].Length; $text = ConvertTo-PlainText $heading[2]
            $plain = $text -replace '[:.]+$', ''
            if ($plain -match $script:EarlierHeading) {
                if ($result.HasEarlier) { $problems.Add('it has two Earlier findings sections') }
                if ($section -and $level -gt $section.Level) { $problems.Add("it has an Earlier findings heading inside its $($section.Severity) section: '$($line.Trim())'") }
                $result.HasEarlier = $true
                $earlier = @{ Level = $level; Empty = $false }; $earlierSeen = $earlier; $section = $null; $finding = $null
                continue
            }
            if ($plain -match $script:SeverityHeading) {
                $sev = $Matches[1].ToUpperInvariant()
                $claimed = if ($Matches[2]) { [int]$Matches[2] } else { -1 }
                if ($section -and $level -gt $section.Level) {
                    # a severity heading below a section's own level reads as part of that section, not as a section of its own
                    $problems.Add("it has a $sev heading inside its $($section.Severity) section$(if ($finding) { ", in finding $($finding.Id)" }): '$($line.Trim())'")
                    continue
                }
                if ($sections.ContainsKey($sev)) { $problems.Add("it has two $sev sections") }
                $section = @{ Severity = $sev; Level = $level; Empty = $false; Claimed = $claimed; Found = 0 }
                $sections[$sev] = $section; $finding = $null
                continue
            }
            if ($text -match $script:FindingHeading) {
                $num = [int]$Matches[1]; $title = $Matches[2]
                if (-not $section) { $problems.Add("the numbered heading '$text' is not under a BLOCKER, MAJOR or MINOR heading"); $finding = $null; continue }
                $id = "$($section.Severity) $num"
                if (@($findings | Where-Object { $_.Id -eq $id }).Count) { $problems.Add("it has two findings $id") }
                if ($section.Empty) { $problems.Add("its $($section.Severity) section says it has no findings, and then has $id") }
                foreach ($m in [regex]::Matches($title, '\b(BLOCKER|MAJOR|MINOR)\b')) {
                    if ($m.Value -ne $section.Severity) { $problems.Add("finding $id is headed $($m.Value) in its title: '$text'") }
                }
                $findings.Add([pscustomobject]@{ Severity = $section.Severity; Number = $num; Id = $id; Title = $title; Text = ''; Start = $i; Level = $level })
                $section.Found++
                $finding = @{ Level = $level; Severity = $section.Severity; Id = $id }
                continue
            }
            if ($finding -and $level -gt $finding.Level) { $line = $text }                      # a sub-heading of the finding: its text, read below
            elseif ($section -and $level -gt $section.Level) { $finding = $null; $line = $text } # a sub-heading of the section, outside a finding
            else { $section = $null; $finding = $null; $line = $text }                         # a heading that ends the section
        }
        if (-not $line.Trim()) { continue }
        if ($finding) {
            if ($line -match '(?i)^\s*[-*]?\s*\**severity\**\s*:\s*\**\s*([a-z]+)') {
                if ($Matches[1].ToUpperInvariant() -ne $finding.Severity) { $problems.Add("finding $($finding.Id) says it is severity $($Matches[1])") }
            }
            if ($finding.Severity -eq 'MINOR' -and $line -cmatch '\b(BLOCKER|MAJOR)\b') {
                $problems.Add("finding $($finding.Id), under MINOR, says $($Matches[1]): '$($line.Trim())'")
            }
            if ($finding.Severity -ne 'MINOR' -and -not $heading -and $line -match $script:TitleLine) {
                $problems.Add("finding $($finding.Id) has a line that reads as the title of another finding, not as a heading: '$($line.Trim())'")
            }
            continue
        }
        if ($section) {
            if (((ConvertTo-PlainText $line) -replace '_', '') -match '^(?i)(no findings?|none)\.?$') {
                if ($section.Found) { $problems.Add("its $($section.Severity) section has findings and also says it has none") }
                $section.Empty = $true; continue
            }
            if ($section.Severity -ne 'MINOR') { $problems.Add("its $($section.Severity) section has text that is not under a numbered finding heading: '$($line.Trim())'"); continue }
        }
        Test-SeverityMentions $line $claims $problems
    }

    foreach ($sev in 'BLOCKER', 'MAJOR') {
        if (-not $sections.ContainsKey($sev)) { $problems.Add("it has no $sev section"); continue }
        $s = $sections[$sev]
        if (-not $s.Found -and -not $s.Empty) { $problems.Add("its $sev section neither lists findings nor says it has none") }
        if ($s.Claimed -ge 0 -and $s.Claimed -ne $s.Found) { $problems.Add("its $sev heading counts $($s.Claimed) findings, and $($s.Found) are listed") }
        $have = @($findings | Where-Object { $_.Severity -eq $sev }).Count
        foreach ($c in @($claims[$sev])) { if ($c -ne $have) { $problems.Add("it counts $c $sev, and $have are listed") } }
    }
    if ($sections.ContainsKey('MINOR')) {
        $s = $sections['MINOR']
        if ($s.Claimed -ge 0 -and $s.Claimed -ne $s.Found) { $problems.Add("its MINOR heading counts $($s.Claimed) findings, and $($s.Found) are listed") }
    }
    $notFixed = @($earlierList | Where-Object { $_.Status -ne 'FIXED' })
    if ($result.Verdict -eq 'FAIL' -and -not @($findings | Where-Object { $_.Severity -ne 'MINOR' }).Count -and -not $notFixed.Count) {
        $problems.Add('it says FAIL and lists no BLOCKER or MAJOR, so what failed cannot be told')
    }
    if ($notFixed.Count -and $result.Verdict -ne 'FAIL') { $problems.Add("it says $($result.Verdict) and finds $($notFixed[0].Id) of the earlier audit not fixed") }
    if ($earlierSeen -and $earlierSeen.Empty -and $earlierList.Count) { $problems.Add('its Earlier findings section names findings and also says it has none') }
    # each finding's whole text: from its heading to the next heading of its level or above, outside code blocks
    foreach ($f in $findings) {
        $end = $body.Count
        for ($j = $f.Start + 1; $j -lt $body.Count; $j++) {
            if ($regions.Kind[$j] -eq '' -and $body[$j] -match '^(#{1,6})\s' -and $Matches[1].Length -le $f.Level) { $end = $j; break }
        }
        $f.Text = (@($body[$f.Start..($end - 1)]) -join "`n").TrimEnd()
    }
    return $result
}

<#
Reads the Product Owner's sign-off <report>.approved.md of a report whose file has the SHA-256 $Hash and whose reading is
$Report (Read-AuditReport): Named (the findings it names, as "MAJOR 4") and Problems (every reason it does not count as written).
#>
function Read-SignOffFile([string]$Path, [string]$Hash, $Report) {
    $problems = New-Object 'Collections.Generic.List[string]'
    $named = New-Object 'Collections.Generic.List[string]'
    $hashes = @()
    $signLines = @([IO.File]::ReadAllText($Path) -split "`r?`n")
    $regions = Get-MarkdownRegions $signLines
    for ($i = 0; $i -lt $signLines.Count; $i++) {
        $line = $signLines[$i]
        if ($regions.Kind[$i] -eq 'fence') { continue }
        if ($regions.Kind[$i] -eq 'comment') {
            # hidden when the sign-off is shown: it must not name anything there
            if ($line -match '(?i)signed\s*off|report\s*sha') { $problems.Add("the sign-off has a Signed off or Report SHA-256 line inside an HTML comment, where it is hidden: '$($line.Trim())'") }
            continue
        }
        $l = $line.TrimEnd()
        if ($l -cmatch '^Signed off: (BLOCKER|MAJOR|MINOR) (\d+)$') {
            $id = "$($Matches[1]) $([int]$Matches[2])"
            if ($named.Contains($id)) { $problems.Add("the sign-off names $id twice") } else { $named.Add($id) }
            continue
        }
        if ($l -match '^\s*(?i:signed off)\b') { $problems.Add("the sign-off has a line that is not in the form 'Signed off: MAJOR <number>': '$($l.Trim())'"); continue }
        if ($l -cmatch '^Report SHA-256: ([0-9a-fA-F]{64})$') { $hashes += $Matches[1].ToLowerInvariant(); continue }
        if ($l -match '^\s*(?i:report sha-?256)\b') { $problems.Add("the sign-off has a line that is not in the form 'Report SHA-256: <64 hex digits>': '$($l.Trim())'") }
    }
    if ($hashes.Count -eq 0) { $problems.Add('the sign-off does not name the report it covers (Report SHA-256)') }
    elseif ($hashes.Count -gt 1) { $problems.Add('the sign-off names the report it covers more than once') }
    elseif ($hashes[0] -ne $Hash) { $problems.Add('the sign-off is of another report, or of this report before it changed (its Report SHA-256 differs)') }
    foreach ($n in $named) {
        if (-not @($Report.Findings | Where-Object { $_.Id -eq $n }).Count) { $problems.Add("the sign-off names $n, which the report does not have") }
    }
    return [pscustomobject]@{ Named = $named; Problems = $problems }
}

<#
Whether a release audit record may pass, finding by finding. $Record is the audit record Invoke-AgyAudit.ps1 wrote (report,
reportSha256, verdict, repo, commit). A PASS whose report lists no BLOCKER or MAJOR needs no sign-off (SignOffNeeded is false); a
PASS that lists one, a PASS WITH MINOR FIXES and a FAIL need the Product Owner's sign-off naming every BLOCKER and MAJOR. Returns
Passed, SignOffNeeded, Problems, Unnamed (the BLOCKER and MAJOR findings the sign-off does not name, as "MAJOR 4 (title)"), Named,
Approval (the sign-off's path) and ReportSha256 (the report file's, for the form).
#>
function Test-AuditSignOff($Record) {
    $problems = New-Object 'Collections.Generic.List[string]'
    $out = [pscustomobject]@{ Passed = $false; SignOffNeeded = $true; Problems = $problems; Unnamed = @(); Named = @(); Approval = ''; ReportSha256 = '' }
    $reportPath = [string]$Record.report
    $verdict = [string]$Record.verdict
    if ($verdict -cnotin @('FAIL', 'PASS WITH MINOR FIXES', 'PASS')) { $problems.Add("its verdict is $verdict, which neither passes nor can be signed off"); return $out }
    # a PASS needs a sign-off only once its report is found to list a BLOCKER or MAJOR
    $out.SignOffNeeded = ($verdict -ne 'PASS')
    if (-not $reportPath -or -not (Test-Path -LiteralPath $reportPath -PathType Leaf)) { $problems.Add("its report $reportPath does not exist"); return $out }
    $out.Approval = $reportPath -replace '\.md$', '.approved.md'
    $hash = (Get-FileHash -LiteralPath $reportPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $out.ReportSha256 = $hash
    $recorded = if ($Record.PSObject.Properties.Name -contains 'reportSha256') { ([string]$Record.reportSha256).ToLowerInvariant() } else { '' }
    if (-not $recorded) { $problems.Add('its record has no reportSha256 (written by Invoke-AgyAudit.ps1 since the gate reads the report), so the report cannot be shown unchanged: audit again') }
    elseif ($recorded -ne $hash) { $problems.Add('the report has changed since its record was written') }

    $report = Read-AuditReport $reportPath
    foreach ($p in $report.Problems) { $problems.Add("the report cannot be read with certainty: $p") }
    if ($report.Verdict -ne $verdict) { $problems.Add("the report says $($report.Verdict) and its record says $verdict") }
    $commit = ([string]$Record.commit).ToLowerInvariant()
    if ($report.Commit -and -not ($commit.StartsWith($report.Commit))) { $problems.Add("the report is of commit $($report.Commit), and its record of $commit") }
    if ($report.Repo -and $Record.PSObject.Properties.Name -contains 'repo' -and [string]$Record.repo -and $report.Repo -ne [string]$Record.repo) { $problems.Add("the report is of $($report.Repo), and its record of $($Record.repo)") }

    $needed = @($report.Findings | Where-Object { $_.Severity -ne 'MINOR' })
    if ($verdict -eq 'PASS' -and $needed.Count -eq 0) {
        # a clean PASS: nothing to sign off, as long as the report reads with certainty and is the one recorded
        $out.Passed = ($problems.Count -eq 0)
        return $out
    }
    $out.SignOffNeeded = $true
    if (-not (Test-Path -LiteralPath $out.Approval -PathType Leaf)) {
        $problems.Add("no sign-off is recorded beside it ($(Split-Path -Leaf $out.Approval))")
        $out.Unnamed = @($needed | ForEach-Object { "$($_.Id) ($($_.Title))" })
        return $out
    }
    $sign = Read-SignOffFile $out.Approval $hash $report
    foreach ($p in $sign.Problems) { $problems.Add($p) }
    $named = $sign.Named
    $out.Named = @($named)
    $out.Unnamed = @($needed | Where-Object { -not $named.Contains($_.Id) } | ForEach-Object { "$($_.Id) ($($_.Title))" })
    if ($out.Unnamed.Count) { $problems.Add("the sign-off does not name $($out.Unnamed.Count) of the report's BLOCKER and MAJOR findings") }
    $out.Passed = ($problems.Count -eq 0)
    return $out
}

# the family's own security boundary, in every repository whatever its release-gate.json says: the shared code that runs as
# administrator, starts what does or guards the folders and files it trusts, and what checks the work. Each counts at its place
# in sgc-shared and in an app's lib/sgc-shared.
$script:FamilyBoundary = @(
    'src/Sgc.Core/Security/', 'src/Sgc.Core/Elevated*', 'src/Sgc.Core/WindowsElevation.cs', 'src/Sgc.Core/UnelevatedShell.cs',
    'src/Sgc.Core/ProcessToken.cs', 'src/Sgc.Core/HelperLock.cs', 'src/Sgc.Core/ScExe.cs', 'src/Sgc.Core/InstalledAppEnder.cs',
    'src/Sgc.Core/VelopackLeftovers.cs', 'src/Sgc.Core/WindowPlacesFile.cs', 'src/Sgc.Core/SupportLogStore.cs',
    'src/Sgc.Core/StartWithWindows.cs', 'src/Sgc.Core/PersonalValues.cs', 'src/Elevated.manifest', 'src/Sgc.Elevated.props',
    'src/Sgc.Launcher/', 'src/Sgc.Setup/', 'docs/audit/release-gate.json', 'docs/audit/agy-*.md', 'tools/', 'tests/check.ps1',
    'tests/fast.ps1', 'tests/Sgc-Check*', '.githooks/', '.github/workflows/', '.claude/', '.gitattributes', '.gitmodules', 'AGENTS.md')

<#
The patterns of the security boundary for a change in $Repo: the family's own, and every one that sensitivePaths in
docs/audit/release-gate.json names at any of $Commits (a verify gives the fully audited commit and the one under audit, so a
change that shortens the list is judged by the longer one). Throws when one of those files is there and cannot be read.
Windows PowerShell 5.1 and PowerShell 7.
#>
function Get-SensitivePaths([string]$Repo, [string[]]$Commits) {
    $ErrorActionPreference = 'Continue'
    $list = New-Object 'Collections.Generic.List[string]'
    foreach ($p in $script:FamilyBoundary) { $list.Add($p); $list.Add("lib/sgc-shared/$p") }
    foreach ($c in $Commits) {
        # a commit without the file adds nothing; a commit git does not have is an error, never an empty list
        $null = & git -C $Repo rev-parse --verify --quiet "$c^{commit}" 2>$null
        if ($LASTEXITCODE -ne 0) { throw "The commit $c is not in $Repo, so its list of security-boundary paths cannot be read." }
        $null = & git -C $Repo rev-parse --verify --quiet "${c}:docs/audit/release-gate.json" 2>$null
        if ($LASTEXITCODE -ne 0) { continue }
        # as UTF-8, whatever the console's code page: a path with another letter in it would else match nothing
        $was = [Console]::OutputEncoding
        try { [Console]::OutputEncoding = New-Object Text.UTF8Encoding($false); $text = @(& git -C $Repo show "${c}:docs/audit/release-gate.json" 2>$null) -join "`n" }
        finally { [Console]::OutputEncoding = $was }
        try { $config = $text | ConvertFrom-Json -ErrorAction Stop } catch { $config = $null }
        if ($null -eq $config) { throw "docs/audit/release-gate.json at commit $c cannot be read, so its list of security-boundary paths cannot be told." }
        if (@($config.PSObject.Properties | ForEach-Object { $_.Name }) -notcontains 'sensitivePaths') { continue }
        foreach ($p in @($config.sensitivePaths)) { if ($null -ne $p -and $list -notcontains [string]$p) { $list.Add([string]$p) } }
    }
    return $list.ToArray()
}

# True when a path (forward slashes, from the repository's top) is one a pattern of release-gate.json sensitivePaths names: a
# pattern ending in / names a folder and everything in it; any other is a -like pattern (* and ?) for the whole path. Case is ignored.
function Test-PathMatch([string]$Path, [string]$Pattern) {
    $p = $Pattern.Replace('\', '/').Trim()
    if (-not $p) { return $false }
    if ($p.EndsWith('/')) { return $Path.StartsWith($p, [StringComparison]::OrdinalIgnoreCase) }
    return ($Path -like $p)
}

<#
What changed from the commit $Base to the commit $Commit in the repository $Repo, as a verify run sends it and as the gate
re-counts it: git diff with each submodule's own change written out in full (--submodule=diff), 20 lines of context around each
change. Returns Patch (its text), Files (each changed path, a submodule's under its folder), Lines (added and removed lines,
counted hunk by hunk from the hunk headers, and 100 for each binary file changed), Within (at most 150 files and 6,000
lines: past that the change is audited in full), Sensitive (the changed paths that a pattern of $SensitivePaths names),
DesignChanged (the design spec or the shared design code changed) and Problems (every reason the change cannot be told in
full: then it is not a verify run's to audit).
Windows PowerShell 5.1 and PowerShell 7: git writes the patch to a file, so its bytes do not pass through the console.
#>
function Get-VerifyScope([string]$Repo, [string]$Base, [string]$Commit, [string[]]$SensitivePaths = @()) {
    $ErrorActionPreference = 'Continue'   # git's own words on stderr are read, not thrown (Windows PowerShell 5.1)
    $problems = New-Object 'Collections.Generic.List[string]'
    $files = New-Object 'Collections.Generic.List[string]'
    $out = [pscustomobject]@{ Patch = ''; Files = $files; Lines = 0; Within = $false; Sensitive = @(); DesignChanged = $false; Problems = $problems }
    $tmp = [IO.Path]::Combine([IO.Path]::GetTempPath(), "sgc-verify-scope-$([guid]::NewGuid().ToString('N')).diff")
    try {
        # a submodule's own diff takes git's settings, not this command's options: -c gives it the same context and no renames
        $err = & git -C $Repo -c core.quotepath=off -c diff.context=20 -c diff.renames=false diff --no-color --no-ext-diff --no-textconv --no-renames --ignore-submodules=none --patch --submodule=diff -U20 "--output=$tmp" $Base $Commit 2>&1
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $tmp)) { $problems.Add("git could not show the change from $Base to ${Commit}: $((@($err) | ForEach-Object { "$_" }) -join ' ')"); return $out }
        $out.Patch = [IO.File]::ReadAllText($tmp, (New-Object Text.UTF8Encoding($false)))
    } finally { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
    $old = 0; $new = 0; $lines = 0; $at = $null
    foreach ($raw in ($out.Patch -split "`n")) {
        $line = $raw.TrimEnd("`r")
        if ($old -gt 0 -or $new -gt 0) {
            # inside a hunk: every line is context, removed, added, or git's note that a file has no newline at its end
            switch -CaseSensitive ($line.Substring(0, [Math]::Min(1, $line.Length))) {
                ' ' { $old--; $new-- }
                '' { $old--; $new-- }   # a context line that was empty (some tools strip its space)
                '-' { $old--; $lines++ }
                '+' { $new--; $lines++ }
                '\' { }
                default { $problems.Add("the patch has a hunk that ends early, at '$line'"); $old = 0; $new = 0 }
            }
            continue
        }
        if ($line -match '^@@ -\d+(?:,(\d+))? \+\d+(?:,(\d+))? @@') {
            $old = if ($Matches[1]) { [int]$Matches[1] } else { 1 }
            $new = if ($Matches[2]) { [int]$Matches[2] } else { 1 }
            continue
        }
        if ($line.StartsWith('diff --git ', [StringComparison]::Ordinal)) {
            # renames are off, so the two paths are the same: a/<path> b/<path>, each in quotes when git quotes it
            $rest = $line.Substring(11)
            $path = $null
            if ($rest -match '^"a/(.*)" "b/(.*)"$' -and $Matches[1] -eq $Matches[2]) { $path = $Matches[1] }
            elseif ($rest.Length -ge 5 -and ($rest.Length - 5) % 2 -eq 0) {
                $p = $rest.Substring(2, ($rest.Length - 5) / 2)
                if ($rest -ceq "a/$p b/$p") { $path = $p }
            }
            if ($null -eq $path) { $problems.Add("the patch names a file in a way that cannot be read: '$line'"); continue }
            if ($files.Contains($path)) { $problems.Add("the patch names $path twice") } else { $files.Add($path) }
            $at = $path
            continue
        }
        if ($line -match '^Binary files .* differ$') {
            # the patch cannot show a binary file's change, so it counts as a fixed number of lines toward the limit
            $lines += $script:VerifyBinaryLines
            $type = if ($null -ne $at) { [IO.Path]::GetExtension($at).ToLowerInvariant() } else { '' }
            if ($script:VerifyBinaryTypes -notcontains $type) { $problems.Add("the patch shows $(if ($null -ne $at) { $at } else { 'a file' }) as a binary file, so its change cannot be read") }
            continue
        }
        if ($line.StartsWith('Submodule ', [StringComparison]::Ordinal)) {
            # --submodule=diff heads each submodule's change "Submodule <path> <from>..<to>:"; anything else (commits not
            # present, a submodule added or removed) means its change is not written out in full
            if ($line -notmatch '^Submodule \S+ [0-9a-f]{7,40}\.\.[0-9a-f]{7,40}:$') { $problems.Add("a submodule's change cannot be shown in full: '$line'") }
            continue
        }
        # outside a hunk git writes only a file's headings; anything else, such as the "(diff failed)" of a submodule's own diff
        # that stopped part-way (it takes no --no-textconv, so a file type with a converter that fails ends it), means files are missing
        if ($line -and $line -cnotmatch $script:PatchHeadingLine) { $problems.Add("the patch has a line that is no part of a file's change: '$line'") }
    }
    if ($old -gt 0 -or $new -gt 0) { $problems.Add('the patch ends inside a hunk') }
    $out.Lines = $lines
    $out.Within = ($problems.Count -eq 0 -and $files.Count -gt 0 -and $files.Count -le $script:VerifyMaxFiles -and $lines -le $script:VerifyMaxLines)
    $out.Sensitive = @($files | Where-Object { $f = $_; @($SensitivePaths | Where-Object { Test-PathMatch $f ([string]$_) }).Count })
    $out.DesignChanged = [bool]@($files | Where-Object { $_ -match '^(?i)(lib/sgc-shared/)?(DESIGN_SYSTEM\.md$|src/Sgc\.Shell/Design/)' }).Count
    return $out
}

# git diff from $Base to $Commit in $Repo with the given extra arguments, written to a file and read back as UTF-8: its
# text, or $null when git fails. A submodule's own diff has 20 lines of context and no renames, whatever the options.
# Windows PowerShell 5.1 and PowerShell 7.
function Get-DiffText([string]$Repo, [string]$Base, [string]$Commit, [string[]]$Extra) {
    $ErrorActionPreference = 'Continue'
    $tmp = [IO.Path]::Combine([IO.Path]::GetTempPath(), "sgc-verify-diff-$([guid]::NewGuid().ToString('N')).diff")
    try {
        $gitArgs = @('-C', $Repo, '-c', 'core.quotepath=off', '-c', 'diff.context=20', '-c', 'diff.renames=false', 'diff', '--no-color', '--no-ext-diff', '--no-textconv', '--no-renames', '--ignore-submodules=none', '--patch', "--output=$tmp") + $Extra
        $null = & git @gitArgs 2>&1
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $tmp)) { return $null }
        return [IO.File]::ReadAllText($tmp, (New-Object Text.UTF8Encoding($false)))
    } finally { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
}

<#
A patch cut into its files, in order: each with Path (read as Get-VerifyScope reads it), Head (the lines before the file's own
"diff --git" line that belong to no file, such as a submodule's "Submodule <path> <from>..<to>:"), Text (the file's lines),
Added and Removed (its lines, counted in its hunks) and Binary. Text keeps each line as the patch has it. $null when a line of the patch cannot be placed: a file's name
that cannot be read, or text before the first file that is not a submodule's heading. A patch line that starts "diff --git "
or "Submodule " always heads something: inside a hunk every line starts with a space, -, + or \ (or is an empty context line).
A submodule's heading must be followed by a file inside that submodule: one with nothing after it is $null too.
#>
function Split-PatchFiles([string]$Patch) {
    $list = New-Object 'Collections.Generic.List[object]'
    $head = New-Object 'Collections.Generic.List[string]'; $headPaths = New-Object 'Collections.Generic.List[string]'
    $cur = $null; $inHunk = $false
    $rows = $Patch -split "`n"
    $count = $rows.Count
    if ($count -and $rows[$count - 1] -eq '') { $count-- }   # the newline that ends the last line
    for ($r = 0; $r -lt $count; $r++) {
        $line = $rows[$r].TrimEnd("`r")
        if ($line -ceq '(diff failed)') { return $null }   # a submodule's own diff that stopped part-way: files are missing
        if ($line.StartsWith('diff --git ', [StringComparison]::Ordinal)) {
            $rest = $line.Substring(11)
            $path = $null
            if ($rest -match '^"a/(.*)" "b/(.*)"$' -and $Matches[1] -eq $Matches[2]) { $path = $Matches[1] }
            elseif ($rest.Length -ge 5 -and ($rest.Length - 5) % 2 -eq 0) {
                $p = $rest.Substring(2, ($rest.Length - 5) / 2)
                if ($rest -ceq "a/$p b/$p") { $path = $p }
            }
            if ($null -eq $path) { return $null }
            # a heading belongs to the file after it: one of another submodule (a heading with nothing of its own) cannot be placed
            foreach ($h in $headPaths) { if (-not $path.StartsWith("$h/", [StringComparison]::Ordinal)) { return $null } }
            $headPaths.Clear()
            $cur = [pscustomobject]@{ Path = $path; Head = ($head -join "`n"); Text = (New-Object 'Collections.Generic.List[string]'); Added = 0; Removed = 0; Binary = $false }
            $head.Clear(); $inHunk = $false
            $list.Add($cur); $cur.Text.Add($rows[$r])
            continue
        }
        if ($line.StartsWith('Submodule ', [StringComparison]::Ordinal)) {
            if ($line -notmatch '^Submodule (\S+) ') { return $null }
            $headPaths.Add($Matches[1]); $head.Add($line); $cur = $null; continue
        }
        if ($null -eq $cur) {
            if ($line.Trim()) { return $null }
            continue
        }
        $cur.Text.Add($rows[$r])   # as git wrote it, a carriage return at its end included
        if ($line.StartsWith('@@', [StringComparison]::Ordinal)) { $inHunk = $true; continue }
        if (-not $inHunk) { if ($line -match '^Binary files .* differ$') { $cur.Binary = $true }; continue }
        if ($line.StartsWith('+', [StringComparison]::Ordinal)) { $cur.Added++ } elseif ($line.StartsWith('-', [StringComparison]::Ordinal)) { $cur.Removed++ }
    }
    if ($head.Count) { return $null }   # a heading with no file after it
    foreach ($f in $list) { $f.Text = ($f.Text -join "`n") + "`n" }
    return ,$list
}

# $Text cut into pieces of at most $Bytes UTF-8 bytes each: at line ends where it can be, inside a line only when the line
# alone is longer, and never inside a character.
function Split-TextBytes([string]$Text, [int]$Bytes) {
    $utf8 = New-Object Text.UTF8Encoding($false)
    $pieces = New-Object 'Collections.Generic.List[string]'
    $buf = New-Object Text.StringBuilder; $size = 0
    foreach ($m in [regex]::Matches($Text, '[^\n]*\n|[^\n]+$')) {
        $line = $m.Value; $n = $utf8.GetByteCount($line)
        if ($size + $n -le $Bytes) { [void]$buf.Append($line); $size += $n; continue }
        if ($size) { $pieces.Add($buf.ToString()); [void]$buf.Clear(); $size = 0 }
        if ($n -le $Bytes) { [void]$buf.Append($line); $size = $n; continue }
        $i = 0
        while ($i -lt $line.Length) {
            $step = 1
            if ([char]::IsHighSurrogate($line[$i]) -and $i + 1 -lt $line.Length) { $step = 2 }
            $c = $line.Substring($i, $step); $cn = $utf8.GetByteCount($c)
            if ($size + $cn -gt $Bytes) { $pieces.Add($buf.ToString()); [void]$buf.Clear(); $size = 0 }
            [void]$buf.Append($c); $size += $cn; $i += $step
        }
    }
    if ($size) { $pieces.Add($buf.ToString()) }
    return ,$pieces
}

<#
The change a verify run hands over, as files to read: Parts (texts of at most $PartBytes UTF-8 bytes each, the most agy reads
of a file at once, cut only between files unless one file alone is longer) and Manifest (the files in the change, one line
each: lines added and removed, the part that holds it, whether it is on the security boundary, as Get-SensitivePaths lists it).
$Scope is what Get-VerifyScope returned for the same two commits: it stays the count the gate makes. Each file is shown with
5 lines of context, a Markdown file outside a submodule as a word diff (spaces count as words) when that is shorter and
both sides of every hunk read from it are exactly those of the line diff, and a submodule's files as
git writes them in $Scope.Patch. A file is shown from $Scope.Patch itself whenever the shorter diff does not have it exactly,
so every file of the change is always in a part. Problems lists every reason the change could not be cut into files: then
nothing of it may be sent.
#>
<#
The old and the new lines of each hunk of a patch of one file, one text per hunk with its @@ line; $null when a line of it
cannot be read so. With -Word the patch is a plain word diff: [-x-] is in the old only, {+x+} in the new only, any other text
in both, and a line made only of added (or only of removed) words is a line of the new (or the old) alone.
#>
function Get-HunkSides([string]$Patch, [switch]$Word) {
    $hunks = New-Object 'Collections.Generic.List[string]'
    $old = $null; $new = $null; $at = ''
    $flush = { if ($null -ne $old) { $hunks.Add($at + "`n" + ($old -join "`n") + "`n@@@@`n" + ($new -join "`n")) } }
    foreach ($line in ($Patch -split "`n")) {
        if ($line.StartsWith('@@ ', [StringComparison]::Ordinal)) { & $flush; $at = $line; $old = New-Object 'Collections.Generic.List[string]'; $new = New-Object 'Collections.Generic.List[string]'; continue }
        if ($null -eq $old) { continue }
        if ($Word) {
            if ($line.StartsWith('\', [StringComparison]::Ordinal)) { return $null }
            if ($line -cmatch '^(?:\{\+(?:(?!\+\}).)*\+\})+$') { $new.Add([regex]::Replace($line, '\{\+(.*?)\+\}', '$1')); continue }
            if ($line -cmatch '^(?:\[-(?:(?!-\]).)*-\])+$') { $old.Add([regex]::Replace($line, '\[-(.*?)-\]', '$1')); continue }
            $old.Add([regex]::Replace([regex]::Replace($line, '\{\+.*?\+\}', ''), '\[-(.*?)-\]', '$1'))
            $new.Add([regex]::Replace([regex]::Replace($line, '\[-.*?-\]', ''), '\{\+(.*?)\+\}', '$1'))
            continue
        }
        if ($line.Length -eq 0) { $old.Add(''); $new.Add(''); continue }
        switch -CaseSensitive ($line.Substring(0, 1)) {
            ' ' { $old.Add($line.Substring(1)); $new.Add($line.Substring(1)) }
            '-' { $old.Add($line.Substring(1)) }
            '+' { $new.Add($line.Substring(1)) }
            default { return $null }
        }
    }
    & $flush
    return , $hunks
}

function Get-VerifyChangeParts([string]$Repo, [string]$Base, [string]$Commit, $Scope, [int]$PartBytes = 46080) {
    $problems = New-Object 'Collections.Generic.List[string]'
    $out = [pscustomobject]@{ Parts = (New-Object 'Collections.Generic.List[string]'); Manifest = ''; Problems = $problems }
    $counted = Split-PatchFiles ([string]$Scope.Patch)
    if ($null -eq $counted -or $counted.Count -ne $Scope.Files.Count) { $problems.Add('the change cannot be cut into its files'); return $out }
    for ($i = 0; $i -lt $counted.Count; $i++) {
        if ($counted[$i].Path -cne [string]$Scope.Files[$i]) { $problems.Add("the change names $($counted[$i].Path) where $($Scope.Files[$i]) was counted"); return $out }
    }
    # the same change with 5 lines of context: each file as git writes it, matched by its name and place
    $short = New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::Ordinal)
    $u5 = Get-DiffText $Repo $Base $Commit @('--submodule=diff', '-U5', $Base, $Commit)
    if ($null -ne $u5) {
        $s = Split-PatchFiles $u5
        if ($null -ne $s) { foreach ($f in $s) { if (-not $short.ContainsKey($f.Path)) { $short[$f.Path] = $f } } }
    }
    $submodules = @(([string]$Scope.Patch -split "`n") | Where-Object { $_ -match '^Submodule (\S+) [0-9a-f]{7,40}\.\.[0-9a-f]{7,40}:' } | ForEach-Object { ($_ -split ' ')[1] + '/' })
    $utf8 = New-Object Text.UTF8Encoding($false)
    $sections = New-Object 'Collections.Generic.List[object]'
    foreach ($f in $counted) {
        $text = $f.Text; $form = ''
        $inSub = [bool]@($submodules | Where-Object { $f.Path.StartsWith($_, [StringComparison]::Ordinal) }).Count
        $s = $null
        if (-not $short.TryGetValue($f.Path, [ref]$s)) { $s = $null }
        if ($null -ne $s -and -not $inSub -and $s.Path -ceq $f.Path -and $s.Binary -eq $f.Binary -and $s.Added -eq $f.Added -and $s.Removed -eq $f.Removed) {
            $text = $s.Text
            if (-not $f.Binary -and $f.Path -match '(?i)\.md$') {
                # a word diff only when it shows the same change: both sides of every hunk, spaces and blank lines included
                $w = Get-DiffText $Repo $Base $Commit @('-U5', '--word-diff=plain', '--word-diff-regex=[^[:space:]]+|[[:space:]]+', $Base, $Commit, '--', ":(literal)$($f.Path)")
                if ($w -and $w.StartsWith('diff --git ', [StringComparison]::Ordinal) -and @(($w -split "`n") | Where-Object { $_.StartsWith('diff --git ', [StringComparison]::Ordinal) }).Count -eq 1 -and $utf8.GetByteCount($w) -lt $utf8.GetByteCount($text)) {
                    $ws = Get-HunkSides $w -Word; $ls = Get-HunkSides $s.Text
                    if ($null -ne $ws -and $null -ne $ls -and $ws.Count -gt 0 -and (($ws -join "`n%%`n") -ceq ($ls -join "`n%%`n"))) { $text = $w; $form = 'word diff' }
                }
            }
        }
        if ($f.Head) { $text = $f.Head + "`n" + $text }
        $sections.Add([pscustomobject]@{ File = $f; Text = $text; Form = $form; First = 0; Last = 0 })
    }
    # packed in order into parts of at most $PartBytes
    $parts = $out.Parts
    $buf = New-Object Text.StringBuilder; $size = 0
    foreach ($sec in $sections) {
        $n = $utf8.GetByteCount($sec.Text)
        if ($size -and $size + $n -gt $PartBytes) { $parts.Add($buf.ToString()); [void]$buf.Clear(); $size = 0 }
        if ($n -le $PartBytes) {
            [void]$buf.Append($sec.Text); $size += $n
            $sec.First = $parts.Count + 1; $sec.Last = $sec.First
            continue
        }
        $pieces = Split-TextBytes $sec.Text $PartBytes
        $sec.First = $parts.Count + 1
        for ($j = 0; $j -lt $pieces.Count - 1; $j++) { $parts.Add($pieces[$j]) }
        [void]$buf.Append($pieces[$pieces.Count - 1]); $size = $utf8.GetByteCount($pieces[$pieces.Count - 1])
        $sec.Last = $parts.Count + 1
    }
    if ($size) { $parts.Add($buf.ToString()) }
    $width = [Math]::Max(2, "$($parts.Count)".Length)
    $added = 0; $removed = 0
    $rows = foreach ($sec in $sections) {
        $f = $sec.File; $added += $f.Added; $removed += $f.Removed
        $name = if ($f.Path.Contains('`')) { $f.Path } else { "``$($f.Path)``" }
        $where = if ($sec.First -eq $sec.Last) { "part-$($sec.First.ToString().PadLeft($width, '0')).diff" } else { "part-$($sec.First.ToString().PadLeft($width, '0')).diff to part-$($sec.Last.ToString().PadLeft($width, '0')).diff" }
        $what = if ($f.Binary) { 'binary' } else { "+$($f.Added) -$($f.Removed)" }
        $tags = @($what, $where)
        if ($sec.Form) { $tags += $sec.Form }
        if (@($Scope.Sensitive) -ccontains $f.Path) { $tags += 'sensitive path' }
        "- ${name}: $($tags -join ', ')"
    }
    $out.Manifest = (@(
        '# Change manifest', '',
        "Files: $($sections.Count). Lines: +$added -$removed. Parts: $($parts.Count) (change/part-$('1'.PadLeft($width, '0')).diff to change/part-$("$($parts.Count)".PadLeft($width, '0')).diff), in this order.", ''
    ) + @($rows) + @('')) -join "`n"
    return $out
}

<#
What a rendered picture shows, read from its path in the screenshots folder (forward slashes): the state (its folder and
name without the colour set and scale, for example rendered/main-smallest-100-card for
rendered/main-smallest-100-dark-card-150.png), the state's name alone, the colour set (light, dark, high-contrast, or ''
when the name has none) and the scale (150 when the name ends in -150, otherwise 100).
#>
function Get-PictureState([string]$Path) {
    $folder = ''; $file = $Path
    $cut = $Path.LastIndexOf('/')
    if ($cut -ge 0) { $folder = $Path.Substring(0, $cut + 1); $file = $Path.Substring($cut + 1) }
    $name = [IO.Path]::GetFileNameWithoutExtension($file)
    $scale = 100
    if ($name.EndsWith('-150', [StringComparison]::Ordinal)) { $scale = 150; $name = $name.Substring(0, $name.Length - 4) }
    $mode = ''
    $all = [regex]::Matches($name, '-(light|dark|high-contrast)(?=-|$)')
    if ($all.Count) { $m = $all[0]; $mode = $m.Groups[1].Value; $name = $name.Remove($m.Index, $m.Length) }
    # a name with two colour words cannot be read with certainty: Select-AuditPictures then shows every picture
    [pscustomobject]@{ Path = $Path; State = $folder + $name; Name = $name; Mode = $mode; Scale = $scale; Unclear = ($all.Count -gt 1) }
}

<#
The states a wording file covers, in the order they first come: the text of every "## <state>" heading in it (closing #s and
spaces trimmed) to the text under it, up to the next heading of level 1 or 2, its lines' ends and the text's ends trimmed.
A heading met twice gives both parts; a state counts only when it has text. A heading of level 3 or deeper, and every line
inside a ``` or ~~~ fence, is text.
#>
function Get-WordingParts([string]$Text) {
    $parts = New-Object Collections.Specialized.OrderedDictionary ([StringComparer]::Ordinal); $at = $null; $fence = $null
    foreach ($line in ($Text -split "`r?`n")) {
        if ($null -ne $fence) {
            if ($line -match '^ {0,3}(`{3,}|~{3,})[ \t]*$' -and $Matches[1][0] -eq $fence[0] -and $Matches[1].Length -ge $fence.Length) { $fence = $null }
        } elseif ($line -match '^ {0,3}(`{3,}|~{3,})') { $fence = $Matches[1] }
        elseif ($line -match '^ {0,3}#{1,2}([ \t]|$)') {
            $at = $null
            if ($line -match '^ {0,3}##[ \t]+(.*?)(?:[ \t]+#+)?[ \t]*$' -and $Matches[1].Trim()) {
                $at = $Matches[1].Trim(); if (-not $parts.Contains($at)) { $parts[$at] = New-Object 'Collections.Generic.List[string]' }
            }
            continue
        }
        if ($null -ne $at) { $parts[$at].Add($line.TrimEnd()) }
    }
    $out = New-Object Collections.Specialized.OrderedDictionary ([StringComparer]::Ordinal)
    foreach ($k in @($parts.Keys)) { $t = ($parts[$k] -join "`n").Trim(); if ($t) { $out[$k] = $t } }
    return $out
}

<#
The states a wording file covers (Get-WordingParts), each to the SHA-256 (lower-case hex) of its text.
#>
function Get-WordingStates([string]$Text) {
    $parts = Get-WordingParts $Text
    $states = New-Object Collections.Hashtable ([StringComparer]::Ordinal)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        foreach ($k in @($parts.Keys)) { $states[$k] = -join @($sha.ComputeHash([Text.UTF8Encoding]::new($false).GetBytes([string]$parts[$k])) | ForEach-Object { $_.ToString('x2') }) }
    } finally { $sha.Dispose() }
    return $states
}

<#
The picture that stands for a state shown once, from the paths of its pictures: the first of light 100%, light 150%, no
colour set 100% and 150%, dark 100% and 150%, high contrast 100% and 150% it has, or else the first in ordinal order.
#>
function Get-StandInPicture([string[]]$Paths) {
    $ps = [string[]]@($Paths | Where-Object { $_ })
    if (-not $ps.Count) { return $null }
    [Array]::Sort($ps, [StringComparer]::Ordinal)
    $all = @($ps | ForEach-Object { Get-PictureState $_ })
    foreach ($o in 'light|100', 'light|150', '|100', '|150', 'dark|100', 'dark|150', 'high-contrast|100', 'high-contrast|150') {
        $hit = @($all | Where-Object { "$($_.Mode)|$($_.Scale)" -eq $o } | Select-Object -First 1)
        if ($hit.Count) { return $hit[0].Path }
    }
    return $ps[0]
}

<#
The pictures an audit is shown when the app says, in its committed docs/audit/layouts.json, which states stand for each of its
layouts (sgc-shared#214). $Pictures are the paths of every rendered picture from the screenshots folder, $Layouts that file
read as JSON, $Wording each wording file the file names (its name to its text, $null when it cannot be read), and $Changed
the pictures that changed since the full audit, which are always shown; with -ChangedOnly they alone are shown (a verify
whose full audit's pictures are known), with one picture, chosen as below, of each state of $WordingBefore (the states the
full audit showed by their wording alone, each to the SHA-256 of its wording then) whose wording has changed or is gone.

layouts.json holds { "notes": text, "layouts": [ { "name", "show": [states], "states": [wildcards], "text": file, "notes": text } ] },
the notes optional, for the people who keep the file, and not copied into the index; a layout's name, a heading of the
index, is a short title (a letter or digit, then letters, digits, spaces, dots, dashes and underscores, 40 at most):
- every picture of a state in show is shown, in every colour set and scale;
- any other state of the layout (its name matching a wildcard of states) is shown once, in the first of light 100%,
  light 150%, no colour set 100% and 150%, dark 100% and 150%, high contrast 100% and 150% it has; or by its wording alone
  when the layout's text file (in the screenshots folder) has a "## <state>" heading with text for it;
- a state in no layout is shown once, the same way, so a new screen is never left out;
- a state whose pictures cannot be told apart by colour set and scale (two of the same, or one with no colour set beside one
  with a colour set) is shown in every picture, and a state whose name is also a state's in another folder is never shown
  by its wording alone.
A state belongs to the first layout that names it in show, or else the first whose states match it. Returns Send (the
pictures to show, in the order of $Pictures), Wording (the wording files to send), Index (the folder's INDEX.md) and
Problems: when it is not empty the file cannot be followed, and every picture is shown instead. Also returns WordingText
(each wording file that shows a state by its wording alone, also with -ChangedOnly, to the text to send in its place: the
sections of those states alone, so nothing else in the file reaches the audit), WordingStates (the states shown by their
wording alone, each to the SHA-256 of its wording: what a full audit records for its verifies) and Reworded (the states of
$WordingBefore given a picture).
#>
function Select-AuditPictures([string[]]$Pictures, $Layouts, [hashtable]$Wording = @{}, [string[]]$Changed = @(), [switch]$ChangedOnly, [hashtable]$WordingBefore = @{}) {
    $problems = New-Object 'Collections.Generic.List[string]'
    $out = [pscustomobject]@{ Send = @(); Wording = @(); WordingText = (New-Object Collections.Hashtable ([StringComparer]::Ordinal)); Index = ''; Problems = $problems; WordingStates = (New-Object Collections.Hashtable ([StringComparer]::Ordinal)); Reworded = @() }
    $list = $null
    if ($null -ne $Layouts -and @($Layouts.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'layouts') { $list = @($Layouts.layouts) }
    if ($null -eq $list -or -not $list.Count) { $problems.Add('it lists no layouts'); return $out }
    foreach ($p in @($Layouts.PSObject.Properties | ForEach-Object { $_.Name })) { if (@('layouts', 'notes') -notcontains $p) { $problems.Add("it has the unknown key $p"); return $out } }
    if (@($Layouts.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'notes' -and $Layouts.notes -isnot [string]) { $problems.Add('its notes are not text'); return $out }
    $known = @('name', 'show', 'states', 'text', 'notes')
    foreach ($l in $list) {
        if ($l -isnot [Management.Automation.PSCustomObject]) { $problems.Add('a layout is not an object'); return $out }
        $props = @($l.PSObject.Properties | ForEach-Object { $_.Name })
        foreach ($p in $props) { if ($known -notcontains $p) { $problems.Add("a layout has the unknown key $p"); return $out } }
        if ($props -notcontains 'name' -or [string]::IsNullOrWhiteSpace([string]$l.name) -or $l.name -isnot [string]) { $problems.Add('a layout has no name'); return $out }
        # the name is a heading of the index: a short title, never text of its own for the auditor
        if ($l.name -cnotmatch '^[A-Za-z0-9][A-Za-z0-9 ._-]{0,39}\z') { $problems.Add('a layout has a name that is not a short title'); return $out }
        if ($props -notcontains 'show' -or -not @($l.show).Count) { $problems.Add("layout $($l.name) shows no state"); return $out }
        foreach ($k in 'show', 'states') {
            if ($props -contains $k) { foreach ($v in @($l.$k)) { if ($v -isnot [string] -or -not $v.Trim()) { $problems.Add("layout $($l.name) has a $k entry that is not a name"); return $out } } }
        }
        if ($props -contains 'states') {
            foreach ($v in @($l.states)) {
                $ok = $true
                try { $null = ([Management.Automation.WildcardPattern]::new($v, [Management.Automation.WildcardOptions]::None)).IsMatch('') } catch { $ok = $false }
                if (-not $ok) { $problems.Add("layout $($l.name) has a states entry that is not a wildcard: $v"); return $out }
            }
        }
        foreach ($k in 'text', 'notes') { if ($props -contains $k -and $l.$k -isnot [string]) { $problems.Add("layout $($l.name) has a $k that is not text"); return $out } }
        if ($props -contains 'text' -and ($l.text -isnot [string] -or $l.text -cnotmatch '^[A-Za-z0-9_-][A-Za-z0-9._-]*\.[mM][dD]$' -or $l.text -ieq 'INDEX.md')) { $problems.Add("layout $($l.name) names the wording file $($l.text), not the name of a .md file in the screenshots folder"); return $out }
    }
    # ordinal order, so the choice and the index are the same in every PowerShell and culture
    $Pictures = [string[]]@($Pictures | Where-Object { $_ })
    [Array]::Sort($Pictures, [StringComparer]::Ordinal)
    $pics = @($Pictures | ForEach-Object { Get-PictureState $_ })
    foreach ($p in $pics) { if ($p.Unclear) { $problems.Add("the picture $($p.Path) names more than one colour set"); return $out } }
    # each state, by its name (case counts), with its pictures and its layout
    $states = New-Object Collections.Specialized.OrderedDictionary ([StringComparer]::Ordinal)
    foreach ($p in $pics) {
        if (-not $states.Contains($p.State)) { $states[$p.State] = [pscustomobject]@{ Name = $p.Name; Pictures = (New-Object 'Collections.Generic.List[object]'); Layout = $null; Show = $false; Words = $null; WordsSha = $null; One = $null } }
        $states[$p.State].Pictures.Add($p)
    }
    foreach ($l in $list) {
        foreach ($s in @($l.show)) {
            if (-not @($states.Values | Where-Object { $_.Name -ceq $s }).Count) { $problems.Add("layout $($l.name) shows $s, which has no picture"); return $out }
        }
    }
    foreach ($st in $states.Values) {
        foreach ($l in $list) { if (@($l.show) -ccontains $st.Name) { $st.Layout = $l; $st.Show = $true; break } }
        if ($null -eq $st.Layout) {
            foreach ($l in $list) {
                if (@($l.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'states' -and @(@($l.states) | Where-Object { $st.Name -clike $_ }).Count) { $st.Layout = $l; break }
            }
        }
    }
    $send = New-Object Collections.Hashtable ([StringComparer]::Ordinal)
    foreach ($c in $Changed) { $send[$c] = $true }
    # names that differ only in case count as one: such states are never shown by their wording alone
    $named = New-Object Collections.Hashtable ([StringComparer]::OrdinalIgnoreCase)
    foreach ($st in $states.Values) { $named[$st.Name] = 1 + [int]$named[$st.Name] }
    foreach ($st in $states.Values) {
        # the one picture that stands for the state when it is shown once
        $onePath = Get-StandInPicture @($st.Pictures | ForEach-Object { $_.Path })
        $st.One = @($st.Pictures | Where-Object { $_.Path -ceq $onePath })[0]
        if ($st.Show) { foreach ($p in $st.Pictures) { $send[$p.Path] = $true }; continue }
        $keys = [string[]]@($st.Pictures | ForEach-Object { "$($_.Mode)|$($_.Scale)" })
        $plain = @($st.Pictures | Where-Object { $_.Mode -eq '' }).Count
        if (@($keys | Select-Object -Unique).Count -ne $keys.Count -or ($plain -and $plain -ne $st.Pictures.Count)) { foreach ($p in $st.Pictures) { $send[$p.Path] = $true }; continue }
        if ($named[$st.Name] -eq 1 -and $null -ne $st.Layout -and @($st.Layout.PSObject.Properties.Name) -contains 'text') {
            $t = $Wording[[string]$st.Layout.text]
            $ws = if ($null -ne $t) { Get-WordingStates $t } else { @{} }
            if ($ws.ContainsKey($st.Name)) { $st.Words = [string]$st.Layout.text; $st.WordsSha = [string]$ws[$st.Name]; $out.WordingStates[$st.Name] = $st.WordsSha; continue }
        }
        $send[$st.One.Path] = $true
    }
    foreach ($f in @($states.Values | Where-Object { $_.Words } | ForEach-Object { $_.Words } | Select-Object -Unique)) {
        $parts = Get-WordingParts ([string]$Wording[$f])
        $mine = @($states.Values | Where-Object { $_.Words -ceq $f } | ForEach-Object { $_.Name })
        $out.WordingText[$f] = @(@($parts.Keys) | Where-Object { $mine -ccontains $_ } | ForEach-Object { "## $_`n`n$($parts[$_])`n" }) -join "`n"
    }
    if ($ChangedOnly) {
        $send = New-Object Collections.Hashtable ([StringComparer]::Ordinal)
        foreach ($c in $Changed) { $send[$c] = $true }
        # a state the full audit saw only as words is seen again, as a picture, when its words changed or are gone
        $again = New-Object 'Collections.Generic.List[string]'
        foreach ($st in $states.Values) {
            if (-not $WordingBefore.ContainsKey($st.Name)) { continue }
            if ($null -ne $st.WordsSha -and $st.WordsSha -ceq ([string]$WordingBefore[$st.Name]).ToLowerInvariant()) { continue }
            $send[$st.One.Path] = $true; $again.Add($st.Name)
        }
        $out.Reworded = @($again)
        foreach ($st in $states.Values) { $st.Words = $null }
    }
    $out.Send = @($Pictures | Where-Object { $send.ContainsKey($_) })
    $files = [string[]]@($states.Values | Where-Object { $_.Words } | ForEach-Object { $_.Words } | Select-Object -Unique)
    [Array]::Sort($files, [StringComparer]::Ordinal)
    $out.Wording = $files
    # the index: what each picture is, from the names alone, and nothing more (the notes of layouts.json are for the people
    # who keep it, never the auditor: free text there would reach the audit as explanation)
    $lines = New-Object 'Collections.Generic.List[string]'
    $lines.Add('# Pictures'); $lines.Add('')
    $chosen = if ($ChangedOnly -and @($out.Reworded).Count) { 'those changed since the full audit, and one of each state the full audit was shown only by its wording whose wording has changed or is gone' } elseif ($ChangedOnly) { 'those changed since the full audit' } else { "as layouts.json in the app's repository chooses them" }
    $lines.Add("$($out.Send.Count) of the $($Pictures.Count) pictures, $chosen. A name says the window, its state and its colour set (light, dark, high-contrast) where it has one; a name ending in -150 is drawn at 150% scaling.")
    $changedHere = @($out.Send | Where-Object { $Changed -ccontains $_ })
    if ($changedHere.Count) {
        $lines.Add(''); $lines.Add('## Changed since the full audit'); $lines.Add('')
        foreach ($c in $changedHere) { $lines.Add("- $c") }
    }
    $groups = @($list) + @($null)
    foreach ($l in $groups) {
        $members = @($states.Values | Where-Object { [object]::ReferenceEquals($_.Layout, $l) })
        if (-not $members.Count) { continue }
        # a group is written only when something of it is shown
        $rows = New-Object 'Collections.Generic.List[string]'
        foreach ($st in $members) {
            $shown = @($st.Pictures | Where-Object { $send.ContainsKey($_.Path) } | ForEach-Object { $_.Path })
            if ($st.Words -and -not $shown.Count) { $rows.Add("- $($st.Name): its wording in $($st.Words)"); continue }
            if ($shown.Count -eq 1) { $rows.Add("- $($shown[0])") }
            elseif ($shown.Count) { $rows.Add("- $($st.Name): $($shown -join ', ')") }
        }
        if (-not $rows.Count) { continue }
        $lines.Add('')
        $lines.Add($(if ($null -eq $l) { '## Other states' } else { "## $($l.name)" }))
        $lines.Add('')
        foreach ($r in $rows) { $lines.Add($r) }
    }
    $out.Index = ($lines -join "`n") + "`n"
    return $out
}

<#
The commit of sgc-shared that the app in $Repo pins at $Commit (its lib/sgc-shared gitlink, 40 or 64 hex digits), or $null
when it pins none. Throws when git does not have the commit, and when its .gitmodules puts sgc-shared in another folder, where
nothing here would look for it. Reads the commit itself, whatever git replace says. Windows PowerShell 5.1 and PowerShell 7.
#>
function Get-SharedPin([string]$Repo, [string]$Commit) {
    $ErrorActionPreference = 'Continue'
    $row = @(& git --no-replace-objects -C $Repo ls-tree --full-tree $Commit -- lib/sgc-shared .gitmodules 2>$null)
    if ($LASTEXITCODE -ne 0) { throw "git cannot read the commit $Commit in $Repo, so the shared library it pins cannot be told." }
    if (@($row | Where-Object { [string]$_ -match '\t\.gitmodules$' }).Count) {
        # read whole first: the search below exits 1 both when nothing matches and when the file is broken
        $null = & git --no-replace-objects -C $Repo config --blob "${Commit}:.gitmodules" --list 2>$null
        if ($LASTEXITCODE -ne 0) { throw "The .gitmodules of the commit $Commit in $Repo cannot be read, so the shared library it pins cannot be told." }
        $names = @{}; $paths = @{}
        foreach ($l in @(& git --no-replace-objects -C $Repo config --blob "${Commit}:.gitmodules" --get-regexp '^submodule\..*\.(url|path)$' 2>$null)) {
            if ([string]$l -match '^(submodule\..*)\.url .*?([^/\\:]+?)(\.git)?/?$') { $names[$Matches[1]] = $Matches[2] }
            elseif ([string]$l -match '^(submodule\..*)\.path (.+)$') { $paths[$Matches[1]] = $Matches[2].Trim('/') }
        }
        foreach ($k in $names.Keys) {
            if ($names[$k] -eq 'sgc-shared' -and $paths[$k] -and $paths[$k] -cne 'lib/sgc-shared') { throw "The commit $Commit in $Repo keeps sgc-shared in $($paths[$k]); an audit looks for it only in lib/sgc-shared." }
        }
    }
    foreach ($l in $row) { if ([string]$l -match '^160000 commit ([0-9a-f]{40,64})\tlib/sgc-shared$') { return $Matches[1] } }
    return $null
}

<#
Why a release audit's record does not show that the auditor read the shared library its repository pins, or '' when it does or
the repository pins none (sgc-shared#162). The record names the commit it was given as sharedPin. A record without one, made
before the runner wrote it, shows nothing. Throws when git cannot read the audited commit.
#>
function Test-SharedPin($Record, [string]$Repo) {
    $pin = Get-SharedPin $Repo ([string]$Record.commit)
    if (-not $pin) { return '' }
    $what = "the audit of $(([string]$Record.commit).Substring(0, 9)) ($(Split-Path -Leaf ([string]$Record.report)))"
    $read = if (@($Record.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'sharedPin') { [string]$Record.sharedPin } else { '' }
    if (-not $read) { return "$what does not say which version of the shared library it read, and that commit pins sgc-shared at $($pin.Substring(0, 9))" }
    if ($read -cne $pin) { return "$what read the shared library at $($read.Substring(0, [Math]::Min(9, $read.Length))), and that commit pins sgc-shared at $($pin.Substring(0, 9))" }
    return ''
}

<#
The path of a folder or file with every junction and symbolic link along it followed. git reads a worktree's submodule by a
path relative to where it is, so git through a junction at another depth misses it (sgc-shared#210). A volume's mount point
stays as it is: it is the only path of what is under it. Throws when the path, or what a link names, is not there.
Windows PowerShell 5.1 and PowerShell 7.
#>
function Resolve-RealPath([string]$Path) {
    $left = 64   # links followed before the path is taken as a loop
    $full = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $Path -ErrorAction Stop).ProviderPath)
    $again = $true
    while ($again) {
        $again = $false
        $at = [IO.Path]::GetPathRoot($full)
        $names = @($full.Substring($at.Length).Split([char[]]'\/', [StringSplitOptions]::RemoveEmptyEntries))
        for ($i = 0; $i -lt $names.Count; $i++) {
            $parent = $at
            $at = [IO.Path]::Combine($at, $names[$i])
            $item = Get-Item -LiteralPath $at -Force -ErrorAction Stop
            if (@('Junction', 'SymbolicLink') -notcontains [string]$item.LinkType) { continue }
            $target = ([string]@($item.Target)[0]) -replace '^(\\\\\?\\|\\\?\?\\)(?=[A-Za-z]:)', ''
            if (-not $target -or $target -match '^(\\\\\?\\|\\\?\?\\)?Volume\{') { continue }
            if ($left-- -le 0) { throw "$Path goes round in links." }
            $rest = @($names | Select-Object -Skip ($i + 1)) -join '\'
            $full = [IO.Path]::GetFullPath([IO.Path]::Combine([IO.Path]::Combine($parent, $target), $rest))
            $again = $true; break
        }
    }
    if ($full.Length -gt [IO.Path]::GetPathRoot($full).Length) { $full = $full.TrimEnd('\') }
    return $full
}

<#
The audit records on this PC that the release gate reads, newest first by their time: the JSON files in $Repo's
docs/audit/reports, and in the main checkout's when $Repo is a worktree, each with File (its path). Invoke-AgyAudit.ps1 and
tools/Test-ReleaseGate.ps1 both read them here, so they find the same full audit for a verify.
#>
function Get-AuditRecords([string]$Repo) {
    $ErrorActionPreference = 'Continue'
    $dirs = @(Join-Path $Repo 'docs/audit/reports')
    $common = @(& git -C $Repo rev-parse --path-format=absolute --git-common-dir 2>$null)
    if ($LASTEXITCODE -eq 0 -and $common.Count -and (Split-Path -Leaf $common[0].Trim()) -eq '.git') {
        $main = Join-Path (Split-Path -Parent $common[0].Trim()) 'docs/audit/reports'
        if (($dirs | ForEach-Object { [IO.Path]::GetFullPath($_) }) -notcontains [IO.Path]::GetFullPath($main)) { $dirs += $main }
    }
    $records = @()
    foreach ($d in $dirs) {
        if (-not (Test-Path -LiteralPath $d)) { continue }
        foreach ($f in Get-ChildItem -LiteralPath $d -Filter '*.json' -File) {
            try { $r = Get-Content -LiteralPath $f.FullName -Raw | ConvertFrom-Json } catch { continue }
            if ($r.kind -and $r.commit -and $r.time) { $r | Add-Member -NotePropertyName File -NotePropertyValue $f.FullName -Force; $records += $r }
        }
    }
    return @($records | Sort-Object { [datetime]::Parse([string]$_.time, [Globalization.CultureInfo]::InvariantCulture) } -Descending)
}

# The tags reachable from $Commit, each with the commit it names (Name, Commit), but those on $Commit itself.
function Get-ReleaseTagCommits([string]$Repo, [string]$Commit) {
    $ErrorActionPreference = 'Continue'
    $target = ([string]$Commit).ToLowerInvariant()
    $tags = @()
    foreach ($t in @(& git -C $Repo tag --merged $Commit 2>$null | Where-Object { $_ })) {
        $c = @(& git -C $Repo rev-parse --verify --quiet "$t^{commit}" 2>$null)
        if ($LASTEXITCODE -ne 0 -or -not $c.Count) { continue }
        $c = $c[0].Trim().ToLowerInvariant()
        if ($c -ne $target) { $tags += [pscustomobject]@{ Name = $t; Commit = $c } }
    }
    return $tags
}

<#
The full release audit a verify of $Commit follows (Invoke-AgyAudit.ps1 -Release -Verify picks it, and Test-VerifyChain asks
for it): of all $Records (Get-AuditRecords), the newest clean release audit of the whole repository whose commit is an ancestor
of $Commit and not $Commit itself, and comes after every tag reachable from $Commit (a tag on $Commit itself aside), so that
a verify never follows an audit of an earlier release. $null when there is none. Records are taken newest first by their time.
#>
function Find-VerifyBase($Records, [string]$Repo, [string]$Commit) {
    $ErrorActionPreference = 'Continue'
    $target = ([string]$Commit).ToLowerInvariant()
    $tags = @(Get-ReleaseTagCommits $Repo $target)
    $sorted = @($Records | Where-Object { $_ } | Sort-Object { [datetime]::Parse([string]$_.time, [Globalization.CultureInfo]::InvariantCulture) } -Descending)
    foreach ($r in $sorted) {
        if ($r.kind -ne 'audit' -or $r.release -ne $true -or $r.clean -ne $true -or [string]$r.mode -ne 'baseline') { continue }
        $c = ([string]$r.commit).ToLowerInvariant()
        if (-not $c -or $c -eq $target) { continue }
        & git -C $Repo merge-base --is-ancestor $c $target 2>$null; if ($LASTEXITCODE -ne 0) { continue }
        $released = $false
        foreach ($t in $tags) { & git -C $Repo merge-base --is-ancestor $c $t.Commit 2>$null; if ($LASTEXITCODE -eq 0) { $released = $true; break } }
        if ($released) { continue }
        return $r
    }
    return $null
}

<#
Whether a verify record (mode 'verify', written by tools/Invoke-AgyAudit.ps1 -Release -Verify) stands on the full release audit it
follows, so that the gate may take it for its commit. $Records are the audit records found on this PC; $Repo is the repository.
Passes only when all of these hold: the base record is there (its commit and its report's SHA-256, as the verify record names
them), a clean release audit of the whole repository; its report is unchanged, reads with certainty and is of that commit; any
sign-off beside it counts as written; the base commit is an ancestor of the verify commit and not at or before a tag reachable
from it (a tag on the verify commit aside); the base is the one Find-VerifyBase gives, the newest such audit in $Records, so a
newer full release audit of an earlier commit is never passed over; the change between them, counted
again now, is within the limit and is the change the verify record says it audited; and the verify report's Earlier findings
section says FIXED for every BLOCKER and MAJOR of the base report that the base's sign-off does not name, and names no finding
the base report does not have. A finding the base's sign-off names may be left out, or found not fixed. Returns Passed, Problems,
Base (the base record) and Carried (the base's signed-off BLOCKER and MAJOR findings not shown FIXED: the sign-off still covers them).
#>
function Test-VerifyChain($Record, $Records, [string]$Repo) {
    $ErrorActionPreference = 'Continue'
    $problems = New-Object 'Collections.Generic.List[string]'
    $out = [pscustomobject]@{ Passed = $false; Problems = $problems; Base = $null; Carried = @() }
    $names = @($Record.PSObject.Properties.Name)
    if ([string]$Record.mode -ne 'verify') { $problems.Add('it is not a verify record'); return $out }
    if ($Record.release -ne $true -or $Record.clean -ne $true) { $problems.Add('it is not a release audit of a clean tree'); return $out }
    foreach ($k in 'base', 'baseReportSha256', 'changedFiles', 'changedLines') { if ($names -notcontains $k) { $problems.Add("the verify record has no $k"); return $out } }
    $baseCommit = ([string]$Record.base).ToLowerInvariant(); $baseHash = ([string]$Record.baseReportSha256).ToLowerInvariant()
    $base = $null
    foreach ($r in @($Records)) {
        if ($r.kind -eq 'audit' -and ([string]$r.commit).ToLowerInvariant() -eq $baseCommit -and ([string]$r.reportSha256).ToLowerInvariant() -eq $baseHash) { $base = $r; break }
    }
    if (-not $base) { $problems.Add("the full release audit it follows (commit $baseCommit, report SHA-256 $baseHash) is not on this PC"); return $out }
    $out.Base = $base
    if ($base.release -ne $true -or $base.clean -ne $true -or [string]$base.mode -ne 'baseline') { $problems.Add('the audit it follows is not a full release audit of a clean tree'); return $out }
    $baseReport = [string]$base.report
    if (-not $baseReport -or -not (Test-Path -LiteralPath $baseReport -PathType Leaf)) { $problems.Add("the report of the audit it follows ($baseReport) does not exist"); return $out }
    if ((Get-FileHash -LiteralPath $baseReport -Algorithm SHA256).Hash.ToLowerInvariant() -ne $baseHash) { $problems.Add('the report of the audit it follows has changed since it was written'); return $out }

    & git -C $Repo merge-base --is-ancestor $baseCommit ([string]$Record.commit) 2>$null
    if ($LASTEXITCODE -ne 0) { $problems.Add("the commit of the audit it follows ($($baseCommit.Substring(0, [Math]::Min(9, $baseCommit.Length)))) is not an ancestor of $([string]$Record.commit)"); return $out }
    foreach ($t in @(Get-ReleaseTagCommits $Repo ([string]$Record.commit))) {
        & git -C $Repo merge-base --is-ancestor $baseCommit $t.Commit 2>$null
        if ($LASTEXITCODE -eq 0) { $problems.Add("the audit it follows is of a commit at or before the tag $($t.Name), so of an earlier release: a verify follows a full release audit made since"); return $out }
    }
    $newest = Find-VerifyBase $Records $Repo ([string]$Record.commit)
    if (-not $newest -or ([string]$newest.commit).ToLowerInvariant() -ne $baseCommit -or ([string]$newest.reportSha256).ToLowerInvariant() -ne $baseHash) {
        $newer = if ($newest) { "$(Split-Path -Leaf ([string]$newest.report)), of commit $(([string]$newest.commit).Substring(0, [Math]::Min(9, ([string]$newest.commit).Length)))" } else { 'none found' }
        $problems.Add("the audit it follows is not the newest full release audit of an earlier commit on this PC ($newer): a verify follows the newest")
    }
    $scope = Get-VerifyScope $Repo $baseCommit ([string]$Record.commit)
    foreach ($p in $scope.Problems) { $problems.Add("the change since the audit it follows cannot be told in full: $p") }
    if (-not $scope.Problems.Count) {
        if (-not $scope.Within) { $problems.Add("the change since the audit it follows ($($scope.Files.Count) files, $($scope.Lines) lines) is past the limit of a verify run ($script:VerifyMaxFiles files, $script:VerifyMaxLines lines)") }
        if ($scope.Files.Count -ne [int]$Record.changedFiles -or $scope.Lines -ne [int]$Record.changedLines) { $problems.Add("the change since the audit it follows is $($scope.Files.Count) files and $($scope.Lines) lines, and the verify record says $($Record.changedFiles) files and $($Record.changedLines) lines") }
    }

    $earlierReport = Read-AuditReport $baseReport
    foreach ($p in $earlierReport.Problems) { $problems.Add("the report of the audit it follows cannot be read with certainty: $p") }
    if ($earlierReport.Commit -and -not $baseCommit.StartsWith($earlierReport.Commit)) { $problems.Add("the report of the audit it follows is of commit $($earlierReport.Commit), and its record of $baseCommit") }
    $signed = @()
    $approval = $baseReport -replace '\.md$', '.approved.md'
    if (Test-Path -LiteralPath $approval -PathType Leaf) {
        $sign = Read-SignOffFile $approval $baseHash $earlierReport
        foreach ($p in $sign.Problems) { $problems.Add("the sign-off of the audit it follows does not count: $p") }
        $signed = @($sign.Named)
    }
    $serious = @($earlierReport.Findings | Where-Object { $_.Severity -ne 'MINOR' })
    $verifyPath = [string]$Record.report
    if (-not $verifyPath -or -not (Test-Path -LiteralPath $verifyPath -PathType Leaf)) { $problems.Add("its report $verifyPath does not exist"); return $out }
    $verify = Read-AuditReport $verifyPath
    foreach ($p in $verify.Problems) { $problems.Add("the verify report cannot be read with certainty: $p") }
    if (-not $verify.HasEarlier) { $problems.Add('the verify report has no Earlier findings section, so whether the findings of the audit it follows are fixed cannot be told') }
    $said = @{}; foreach ($e in $verify.Earlier) { $said[$e.Id] = $e }
    foreach ($e in $verify.Earlier) {
        if (-not @($serious | Where-Object { $_.Id -eq $e.Id }).Count) { $problems.Add("the verify report's Earlier findings name $($e.Id), which is not a BLOCKER or MAJOR of the audit it follows") }
    }
    foreach ($f in $serious) {
        $st = if ($said.ContainsKey($f.Id)) { $said[$f.Id].Status } else { '' }
        if ($signed -contains $f.Id) { continue }
        if ($st -eq 'FIXED') { continue }
        if ($st) { $problems.Add("the verify report finds $($f.Id) ($($f.Title)) of the audit it follows not fixed") }
        else { $problems.Add("the verify report does not say whether $($f.Id) ($($f.Title)) of the audit it follows is fixed") }
    }
    $out.Carried = @($serious | Where-Object { $signed -contains $_.Id -and -not ($said.ContainsKey($_.Id) -and $said[$_.Id].Status -eq 'FIXED') } | ForEach-Object { $_.Id })
    $out.Passed = ($problems.Count -eq 0)
    return $out
}

<#
What agy printed in print mode with --output-format json: one line of JSON on stdout (the envelope), with what agy says on
stderr around it. Returns Read (an envelope was found), Body (its response, or what went wrong when there is none), Status,
ConversationId and Usage (input, output, thinking, cache-read and total tokens; $null when the envelope gives none). With no
envelope that can be read, Body is everything printed and Usage is $null: a run is never lost to its output format.
#>
function Read-AgyEnvelope([string[]]$Lines) {
    $Lines = @($Lines | Where-Object { $null -ne $_ })
    $out = [pscustomobject]@{ Read = $false; Body = ($Lines -join "`n"); Status = $null; ConversationId = $null; Usage = $null }
    for ($i = $Lines.Count - 1; $i -ge 0; $i--) {
        $t = $Lines[$i].Trim()
        if (-not ($t.StartsWith('{') -and $t.EndsWith('}'))) { continue }
        try { $j = ConvertFrom-Json -InputObject $t -ErrorAction Stop } catch { continue }
        if ($null -eq $j -or $j -isnot [pscustomobject]) { continue }
        $names = @($j.PSObject.Properties.Name)
        if ($names -notcontains 'status' -or ($names -notcontains 'response' -and $names -notcontains 'error')) { continue }
        $out.Read = $true
        $out.Status = [string]$j.status
        if ($names -contains 'conversation_id') { $out.ConversationId = [string]$j.conversation_id }
        $response = if ($names -contains 'response') { [string]$j.response } else { '' }
        $err = if ($names -contains 'error') { [string]$j.error } else { '' }
        $out.Body = if ($response.Trim()) { $response } else { "agy ended with status $($out.Status)$(if ($err) { ": $err" })" }
        if ($names -contains 'usage' -and $j.usage -is [pscustomobject]) {
            $u = [ordered]@{}
            foreach ($k in 'input_tokens', 'output_tokens', 'thinking_tokens', 'cache_read_tokens', 'total_tokens') {
                $v = if (@($j.usage.PSObject.Properties.Name) -contains $k) { $j.usage.$k } else { $null }
                $n = 0L
                $u[$k] = $(if ($null -ne $v -and [long]::TryParse([string]$v, [ref]$n)) { $n } else { $null })
            }
            $out.Usage = $u
        }
        break
    }
    return $out
}

Export-ModuleMember -Function Get-PictureState, Get-WordingParts, Get-StandInPicture, Get-HunkSides, Select-AuditPictures, Get-AuditVerdict, Read-AuditReport, Read-SignOffFile, Test-AuditSignOff, Resolve-RealPath, Get-SharedPin, Test-SharedPin, Get-SensitivePaths, Get-VerifyScope, Get-VerifyChangeParts, Split-PatchFiles, Split-TextBytes, Get-AuditRecords, Get-ReleaseTagCommits, Find-VerifyBase, Test-VerifyChain, Test-PathMatch, Read-AgyEnvelope
