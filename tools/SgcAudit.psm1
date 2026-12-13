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
        if ($null -ne $heading -and $heading -match $script:SeverityHeading) { break }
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
"MAJOR 4", Title) and Problems: every reason the report cannot be read with certainty. Findings are the numbered headings under the
## BLOCKER, ## MAJOR and ## MINOR headings, as docs/audit/agy-audit-prompt.md asks for them.
#>
function Read-AuditReport([string]$Path) {
    $problems = New-Object 'Collections.Generic.List[string]'
    $findings = New-Object 'Collections.Generic.List[object]'
    $result = [pscustomobject]@{ Verdict = 'UNKNOWN'; Repo = ''; Commit = ''; Findings = $findings; Problems = $problems }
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
    $section = $null; $finding = $null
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
        if ($heading) {
            $level = $heading[1].Length; $text = ConvertTo-PlainText $heading[2]
            $plain = $text -replace '[:.]+$', ''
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
                $findings.Add([pscustomobject]@{ Severity = $section.Severity; Number = $num; Id = $id; Title = $title })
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
    if ($result.Verdict -eq 'FAIL' -and -not @($findings | Where-Object { $_.Severity -ne 'MINOR' }).Count) {
        $problems.Add('it says FAIL and lists no BLOCKER or MAJOR, so what failed cannot be told')
    }
    return $result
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
    $named = New-Object 'Collections.Generic.List[string]'
    $hashes = @()
    $signLines = @([IO.File]::ReadAllText($out.Approval) -split "`r?`n")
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
    elseif ($hashes[0] -ne $hash) { $problems.Add('the sign-off is of another report, or of this report before it changed (its Report SHA-256 differs)') }
    foreach ($n in $named) {
        if (-not @($report.Findings | Where-Object { $_.Id -eq $n }).Count) { $problems.Add("the sign-off names $n, which the report does not have") }
    }
    $out.Named = @($named)
    $out.Unnamed = @($needed | Where-Object { -not $named.Contains($_.Id) } | ForEach-Object { "$($_.Id) ($($_.Title))" })
    if ($out.Unnamed.Count) { $problems.Add("the sign-off does not name $($out.Unnamed.Count) of the report's BLOCKER and MAJOR findings") }
    $out.Passed = ($problems.Count -eq 0)
    return $out
}

Export-ModuleMember -Function Get-AuditVerdict, Read-AuditReport, Test-AuditSignOff
