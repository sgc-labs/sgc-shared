# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
The one reader of release-audit verdicts and of the Product Owner's sign-off of an audit (AGENTS.md sections 5 and 7), used by
tools/Invoke-AgyAudit.ps1 (the verdict it records) and tools/Test-ReleaseGate.ps1 (whether a FAIL or PASS WITH MINOR FIXES is
signed off). Windows PowerShell 5.1 and PowerShell 7.

A sign-off covers only the findings it names. Beside the Product Owner's words, <report>.approved.md holds, each on a line of its
own, at the start of the line and outside any code block:
    Report SHA-256: <the report file's SHA-256>
    Signed off: MAJOR 4
one "Signed off:" line for each finding it covers, by the severity and number the report heads it with (### 4. under ## MAJOR).
A FAIL or PASS WITH MINOR FIXES audit is signed off only when every BLOCKER and MAJOR of its report is named. Everything fails
closed: a report whose verdict, sections or findings cannot be read with certainty, a severity or count the reading cannot
account for, a duplicate finding, a sign-off naming a finding the report does not have, a malformed "Signed off:" line, a
report changed since its record was written, or a record or report of another commit.
#>
Set-StrictMode -Version 2

$script:Verdicts = 'PASS WITH MINOR FIXES|PASS|FAIL'
$script:NumberWords = @{ 'no' = 0; 'zero' = 0; 'none' = 0; 'one' = 1; 'two' = 2; 'three' = 3; 'four' = 4; 'five' = 5; 'six' = 6; 'seven' = 7; 'eight' = 8; 'nine' = 9; 'ten' = 10; 'eleven' = 11; 'twelve' = 12 }

# A heading's or line's words without Markdown emphasis or code marks.
function ConvertTo-PlainText([string]$Text) {
    return ($Text -replace '[*`]', '' -replace '\s+', ' ').Trim()
}

<#
The verdict of an audit report's body (what agy wrote, without the runner's header): among its first five non-empty lines, the
line that starts with PASS, PASS WITH MINOR FIXES or FAIL (after Markdown marks and a "Verdict:" label). UNKNOWN when no line
does, when two lines give different verdicts, or when the verdict line names a second verdict.
#>
function Get-AuditVerdict([string]$Body) {
    $found = @()
    foreach ($line in @(($Body -split "`r?`n") | Where-Object { $_.Trim() } | Select-Object -First 5)) {
        $plain = (ConvertTo-PlainText $line) -replace '^[#>\s]+', '' -replace '^(?i:(overall\s+)?verdict)\s*[:=\-]?\s*', ''
        if ($plain -cmatch "^($script:Verdicts)\b(.*)$") {
            $word = $Matches[1]; $rest = $Matches[2]
            if ($rest -cmatch '\b(PASS|FAIL)\b') { return 'UNKNOWN' }
            $found += $word
        }
    }
    $distinct = @($found | Select-Object -Unique)
    if ($distinct.Count -ne 1) { return 'UNKNOWN' }
    return $distinct[0]
}

# Every BLOCKER or MAJOR word in text outside a finding must be part of a count ("2 BLOCKER", "MAJOR: 3", "no major"): those counts
# are returned in $Counts; any other mention is returned as a problem.
function Test-SeverityMentions([string]$Line, [hashtable]$Counts, [Collections.Generic.List[string]]$Problems) {
    $words = 'no|zero|none|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve'
    $covered = @()
    foreach ($m in [regex]::Matches($Line, "(?i)\b(\d+|$words)\s+(blocker|major)s?\b")) {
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

    $sections = @{}          # severity -> @{ Level; Empty; Claimed }
    $claims = @{ BLOCKER = @(); MAJOR = @() }
    $section = $null; $finding = $null; $inFence = $false
    foreach ($line in $body) {
        if ($line -match '^\s*(```|~~~)') { $inFence = -not $inFence }
        $heading = if (-not $inFence -and $line -match '^(#{1,6})\s+(.*?)\s*#*\s*$') { $Matches } else { $null }
        if ($heading) {
            $level = $heading[1].Length; $text = ConvertTo-PlainText $heading[2]
            $plain = $text -replace '[:.]+$', ''
            if ($plain -match '^(?i)(blocker|major|minor)s?(?:\s+(?:findings?|issues?))?(?:\s*[(\[]\s*(\d+)\s*[)\]])?$') {
                $sev = $Matches[1].ToUpperInvariant()
                if ($sections.ContainsKey($sev)) { $problems.Add("it has two $sev sections") }
                $claimed = if ($Matches[2]) { [int]$Matches[2] } else { -1 }
                $section = @{ Severity = $sev; Level = $level; Empty = $false; Claimed = $claimed; Found = 0 }
                $sections[$sev] = $section; $finding = $null
                continue
            }
            if ($text -match '^(?i:finding\s+)?#?(\d+)\s*[.):]?\s+(\S.*)$') {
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
Whether a release audit record that says FAIL or PASS WITH MINOR FIXES is signed off by the Product Owner, finding by finding.
$Record is the audit record Invoke-AgyAudit.ps1 wrote (report, reportSha256, verdict, repo, commit). Returns Passed, Problems,
Unnamed (the BLOCKER and MAJOR findings the sign-off does not name, as "MAJOR 4 (title)"), Named, Approval (the sign-off's
path) and ReportSha256 (the report file's, for the form).
#>
function Test-AuditSignOff($Record) {
    $problems = New-Object 'Collections.Generic.List[string]'
    $out = [pscustomobject]@{ Passed = $false; Problems = $problems; Unnamed = @(); Named = @(); Approval = ''; ReportSha256 = '' }
    $reportPath = [string]$Record.report
    $verdict = [string]$Record.verdict
    if ($verdict -notin @('FAIL', 'PASS WITH MINOR FIXES')) { $problems.Add("its verdict is $verdict, which no sign-off covers"); return $out }
    if (-not $reportPath -or -not (Test-Path -LiteralPath $reportPath -PathType Leaf)) { $problems.Add("its report $reportPath does not exist"); return $out }
    $out.Approval = $reportPath -replace '\.md$', '.approved.md'
    $hash = (Get-FileHash -LiteralPath $reportPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $out.ReportSha256 = $hash
    $recorded = if ($Record.PSObject.Properties.Name -contains 'reportSha256') { ([string]$Record.reportSha256).ToLowerInvariant() } else { '' }
    if (-not $recorded) { $problems.Add('its record has no reportSha256 (written by Invoke-AgyAudit.ps1 since the sign-off names findings), so the report cannot be shown unchanged: audit again') }
    elseif ($recorded -ne $hash) { $problems.Add('the report has changed since its record was written') }

    $report = Read-AuditReport $reportPath
    foreach ($p in $report.Problems) { $problems.Add("the report cannot be read with certainty: $p") }
    if ($report.Verdict -ne $verdict) { $problems.Add("the report says $($report.Verdict) and its record says $verdict") }
    $commit = ([string]$Record.commit).ToLowerInvariant()
    if ($report.Commit -and -not ($commit.StartsWith($report.Commit))) { $problems.Add("the report is of commit $($report.Commit), and its record of $commit") }
    if ($report.Repo -and $Record.PSObject.Properties.Name -contains 'repo' -and [string]$Record.repo -and $report.Repo -ne [string]$Record.repo) { $problems.Add("the report is of $($report.Repo), and its record of $($Record.repo)") }

    $needed = @($report.Findings | Where-Object { $_.Severity -ne 'MINOR' })
    if (-not (Test-Path -LiteralPath $out.Approval -PathType Leaf)) {
        $problems.Add("no sign-off is recorded beside it ($(Split-Path -Leaf $out.Approval))")
        $out.Unnamed = @($needed | ForEach-Object { "$($_.Id) ($($_.Title))" })
        return $out
    }
    $named = New-Object 'Collections.Generic.List[string]'
    $hashes = @(); $inFence = $false
    foreach ($line in @([IO.File]::ReadAllText($out.Approval) -split "`r?`n")) {
        if ($line -match '^\s*(```|~~~)') { $inFence = -not $inFence; continue }
        if ($inFence) { continue }
        $l = $line.TrimEnd()
        if ($l -cmatch '^Signed off: (BLOCKER|MAJOR|MINOR) (\d+)$') {
            $id = "$($Matches[1]) $([int]$Matches[2])"
            if ($named.Contains($id)) { $problems.Add("the sign-off names $id twice") } else { $named.Add($id) }
            continue
        }
        if ($l -match '^\s*(?i:signed off)\b') { $problems.Add("the sign-off has a line that is not in the form 'Signed off: MAJOR 4': '$($l.Trim())'"); continue }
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
