# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# AuditSignOff.Tests.ps1 - Pester tests of tools\SgcAudit.psm1: the verdict of an audit report, the reading of its findings, and
# whether the Product Owner's sign-off (<report>.approved.md) names every BLOCKER and MAJOR (what tools\Test-ReleaseGate.ps1
# asks of a FAIL or PASS WITH MINOR FIXES release audit). Every refusal is tested beside the pass. Made-up reports in the formats
# agy really writes (docs\audit\agy-audit-prompt.md); nothing outside a temporary folder is touched.
#   powershell -NoProfile -Command "Import-Module Pester -MaximumVersion 4.99; Invoke-Pester tests\AuditSignOff.Tests.ps1"
$root = Split-Path -Parent $PSScriptRoot
$module = @((Join-Path $root 'tools\SgcAudit.psm1'), (Join-Path $root 'lib\sgc-shared\tools\SgcAudit.psm1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
Import-Module $module -Force

$TestCommit = 'abcdef0123456789abcdef0123456789abcdef01'
$TestDir = Join-Path $env:TEMP "sgc-test-signoff-$PID"

# A report as Invoke-AgyAudit.ps1 writes it: the runner's header, the --- line, then agy's body.
function New-Report([string]$Body, [string]$Commit = $TestCommit, [string]$Repo = 'App') {
    New-Item -ItemType Directory -Force -Path $TestDir | Out-Null
    $path = Join-Path $TestDir ("{0}-App.md" -f [guid]::NewGuid().ToString('N'))
    $header = "# Audit of $Repo, 1 Jan 2026 00:00`n`n- Tool: agy 1.5.26, default model, effort high, plan mode; 20 min; exit 0`n- Under audit: the whole repository $Repo`n- Screenshots: 3`n- Folders:`n- $Repo at commit $($Commit.Substring(0, 9)) (committed files only), in the folder $Repo`n- sgc-shared at commit 123456789 (committed files only), in the folder sgc-shared`n`n---`n"
    [IO.File]::WriteAllText($path, $header + $Body)
    return $path
}
function Get-Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
# The audit record Invoke-AgyAudit.ps1 writes beside it (as the gate reads it back: an object).
function New-Record([string]$Report, [string]$Verdict = 'FAIL', [hashtable]$Change = @{}) {
    $r = [ordered]@{ kind = 'audit'; repo = 'App'; commit = $TestCommit; clean = $true; release = $true; verdict = $Verdict; report = $Report; reportSha256 = (Get-Hash $Report); time = '2026-01-01T00:00:00Z' }
    foreach ($k in $Change.Keys) { if ($null -eq $Change[$k]) { $r.Remove($k) } else { $r[$k] = $Change[$k] } }
    return ([pscustomobject]$r | ConvertTo-Json | ConvertFrom-Json)
}
function Set-SignOff([string]$Report, [string]$Text) { [IO.File]::WriteAllText(($Report -replace '\.md$', '.approved.md'), $Text) }
function Get-Ids($Report) { @((Read-AuditReport $Report).Findings | ForEach-Object { $_.Id }) -join ', ' }
function Get-Problems($Report) { @((Read-AuditReport $Report).Problems) -join ' | ' }

# the shape of the 13 Dec release report: findings numbered on across the sections, each with its fields
$FailBody = @'
FAIL

## BLOCKER

### 1. Modeless window allows focus theft
- **Category:** UX
- **Exact location:** `MainWindow.xaml.cs:120`
- **What is wrong:** it can be closed mid-run.
- **Concrete fix:** make it modal.

### 2. Restart outcomes are hidden
- **Category:** Installer
- **Exact location:** `Setup.cs:40`
- **What is wrong:** 3010 shows a green Done.
- **Concrete fix:** say a restart is needed.

## MAJOR

### 3. Scroll viewer is unstyled
- **Category:** Visual Craft
- **Exact location:** `MainWindow.xaml:12`
- **What is wrong:** the stock scroll bar.
- **Concrete fix:** use Brand.Style.ScrollViewer.

## MINOR

### 4. Spacing is uneven
- **Category:** Visual Craft
- **Exact location:** `About.xaml:9`
- **What is wrong:** 6 px, not 8 px.
- **Concrete fix:** use the spacing token.
'@

Describe 'Get-AuditVerdict' {
    It 'reads <Expected> from <Body>' -TestCases @(
        @{ Body = 'FAIL'; Expected = 'FAIL' }
        @{ Body = '`FAIL`'; Expected = 'FAIL' }
        @{ Body = '**Verdict:** PASS WITH MINOR FIXES'; Expected = 'PASS WITH MINOR FIXES' }
        @{ Body = '# PASS'; Expected = 'PASS' }
        @{ Body = "I read the repository.`n`nFAIL (2 BLOCKER, 3 MAJOR)"; Expected = 'FAIL' }
        @{ Body = "FAIL`n`n## BLOCKER`n`nFAIL"; Expected = 'FAIL' }
    ) {
        param($Body, $Expected)
        Get-AuditVerdict $Body | Should Be $Expected
    }
    It 'is UNKNOWN for <Why>' -TestCases @(
        @{ Why = 'a line naming two verdicts'; Body = 'PASS or FAIL' }
        @{ Why = 'two lines giving different verdicts'; Body = "PASS`nFAIL" }
        @{ Why = 'a verdict that is not at the start of its line'; Body = 'The result is PASS' }
        @{ Why = 'a verdict after the first five lines'; Body = "a`nb`nc`nd`ne`nFAIL" }
        @{ Why = 'a verdict in lower case'; Body = 'fail' }
        @{ Why = 'no verdict'; Body = 'error: quota exhausted' }
        @{ Why = 'an empty body'; Body = '' }
    ) {
        param($Why, $Body)
        Get-AuditVerdict $Body | Should Be 'UNKNOWN'
    }
}

Describe 'Read-AuditReport: what agy really writes' {
    It 'reads findings numbered on across the sections, with the repository and commit from the header' {
        $p = New-Report $FailBody
        $r = Read-AuditReport $p
        Get-Problems $p | Should Be ''
        $r.Verdict | Should Be 'FAIL'
        $r.Repo | Should Be 'App'
        $r.Commit | Should Be $TestCommit.Substring(0, 9)
        Get-Ids $p | Should Be 'BLOCKER 1, BLOCKER 2, MAJOR 3, MINOR 4'
        ($r.Findings | Where-Object { $_.Id -eq 'MAJOR 3' }).Title | Should Be 'Scroll viewer is unstyled'
    }
    It 'reads numbering that starts again in each section as separate findings' {
        $p = New-Report "``FAIL```n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. One`n`n### 2. Two`n`n## MINOR`n`n### 1. Small`n"
        Get-Problems $p | Should Be ''
        Get-Ids $p | Should Be 'MAJOR 1, MAJOR 2, MINOR 1'
    }
    It 'reads "No findings" after a blank line, in italics, and without a MINOR section' {
        $p = New-Report "PASS WITH MINOR FIXES`n`n## BLOCKER`n`n*No findings.*`n`n## MAJOR`n`n_None_`n"
        Get-Problems $p | Should Be ''
        Get-Ids $p | Should Be ''
    }
    It 'accepts counts that match, sub-headings inside a finding, a trailing summary and headings in a code block' {
        $p = New-Report ("FAIL (1 BLOCKER, 1 MAJOR)`n`n## BLOCKER (1)`n`n### 1. One`n#### Evidence`n``````text`n## MAJOR`n### 9. not a heading`n```````n`n## MAJOR`n`n### 2. Two`n- **Severity:** MAJOR`n`n## MINOR`n`nNo findings`n`n## Summary`n`nOne blocker and 1 MAJOR; no other issues.`n")
        Get-Problems $p | Should Be ''
        Get-Ids $p | Should Be 'BLOCKER 1, MAJOR 2'
    }
    It 'accepts the words major and blocker in ordinary sentences inside a BLOCKER or MAJOR finding' {
        $p = New-Report "FAIL`n`n## BLOCKER`n`n### 1. A major redesign`nThis was MINOR in the last audit and is a blocker now.`n`n## MAJOR`n`nNo findings`n"
        Get-Problems $p | Should Be ''
    }
}

Describe 'Read-AuditReport: what it cannot read with certainty' {
    It 'refuses <Why>' -TestCases @(
        @{ Why = 'a verdict it cannot read'; Body = "The audit is done.`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n"; Says = 'verdict is not one clear' }
        @{ Why = 'two findings with the same id'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n### 1. Again`n`n## MAJOR`n`nNo findings`n"; Says = 'two findings BLOCKER 1' }
        @{ Why = 'two sections of one severity'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n`n## MAJOR`n`n### 2. Two`n"; Says = 'two MAJOR sections' }
        @{ Why = 'a numbered finding outside the severity sections'; Body = "FAIL`n`n### 1. Loose`n`n## BLOCKER`n`n### 2. One`n`n## MAJOR`n`nNo findings`n"; Says = 'not under a BLOCKER, MAJOR or MINOR heading' }
        @{ Why = 'findings listed as a list, not as headings'; Body = "FAIL`n`n## BLOCKER`n`n1. **One** is wrong`n`n## MAJOR`n`nNo findings`n"; Says = 'BLOCKER section has text that is not under a numbered finding heading' }
        @{ Why = 'a heading in the MAJOR section that is not numbered'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`n### Wording problem`ntext`n"; Says = 'MAJOR section has text' }
        @{ Why = 'no BLOCKER section'; Body = "FAIL`n`n## MAJOR`n`n### 1. One`n"; Says = 'no BLOCKER section' }
        @{ Why = 'no MAJOR section'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n"; Says = 'no MAJOR section' }
        @{ Why = 'an empty BLOCKER section'; Body = "FAIL`n`n## BLOCKER`n`n## MAJOR`n`n### 1. One`n"; Says = 'BLOCKER section neither lists findings nor says it has none' }
        @{ Why = '"No findings" and findings in one section'; Body = "FAIL`n`n## BLOCKER`n`nNo findings`n`n### 1. One`n`n## MAJOR`n`nNo findings`n"; Says = 'says it has no findings, and then has BLOCKER 1' }
        @{ Why = 'a MINOR finding headed MAJOR'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`n### 2. [MAJOR] Two`n"; Says = 'finding MINOR 2 is headed MAJOR' }
        @{ Why = 'a finding whose Severity field differs from its section'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`n### 2. Two`n- **Severity:** Blocker`n"; Says = 'finding MINOR 2 says it is severity Blocker' }
        @{ Why = 'a MINOR finding that says MAJOR'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`n### 2. Two`nThis is really MAJOR.`n"; Says = 'under MINOR, says MAJOR' }
        @{ Why = 'a heading count that does not match'; Body = "FAIL`n`n## BLOCKER (2)`n`n### 1. One`n`n## MAJOR`n`nNo findings`n"; Says = 'BLOCKER heading counts 2 findings, and 1 are listed' }
        @{ Why = 'a verdict count that does not match'; Body = "FAIL (1 BLOCKER, 3 MAJOR)`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`n### 2. Two`n"; Says = 'it counts 3 MAJOR, and 1 are listed' }
        @{ Why = 'a summary count that does not match'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n`n## Summary`n`nTwo blockers remain.`n"; Says = 'it counts 2 BLOCKER, and 1 are listed' }
        @{ Why = 'a mention of a severity outside a finding that is not a count'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n`n## Summary`n`nThe blocker in the installer is the worst.`n"; Says = 'mentions blocker outside a finding' }
        @{ Why = 'a FAIL with no BLOCKER or MAJOR'; Body = "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`n### 1. Small`n"; Says = 'says FAIL and lists no BLOCKER or MAJOR' }
    ) {
        param($Why, $Body, $Says)
        Get-Problems (New-Report $Body) | Should Match ([regex]::Escape($Says))
    }
    It 'refuses a report with no header' {
        $p = Join-Path $TestDir 'no-header.md'
        [IO.File]::WriteAllText($p, $FailBody)
        Get-Problems $p | Should Match 'has no header'
    }
    It 'refuses a header that names no commit' {
        $p = Join-Path $TestDir 'old-header.md'
        [IO.File]::WriteAllText($p, "# Audit`n`n- Folders:`nSystem.Collections.Generic.List``1[System.String]`n`n---`n" + $FailBody)
        Get-Problems $p | Should Match 'names no folder at a commit'
    }
    It 'refuses a report that does not exist' {
        Get-Problems (Join-Path $TestDir 'missing.md') | Should Match 'does not exist'
    }
}

Describe 'Test-AuditSignOff: a sign-off covers only the findings it names' {
    It 'passes a sign-off that names every BLOCKER and MAJOR beside the Product Owner''s words' {
        $p = New-Report $FailBody
        Set-SignOff $p "I accept these three for 0.9.0, in my words.`n`nReport SHA-256: $(Get-Hash $p)`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`n"
        $s = Test-AuditSignOff (New-Record $p)
        @($s.Problems) -join ' | ' | Should Be ''
        $s.Passed | Should Be $true
        @($s.Named) -join ', ' | Should Be 'BLOCKER 1, BLOCKER 2, MAJOR 3'
    }
    It 'passes when a MINOR is named too, the lines end in CRLF and the file starts with a byte order mark' {
        $p = New-Report $FailBody
        $text = "Words.`r`nReport SHA-256: $(Get-Hash $p)`r`nSigned off: MAJOR 3`r`nSigned off: BLOCKER 2`r`nSigned off: BLOCKER 1`r`nSigned off: MINOR 4`r`n"
        [IO.File]::WriteAllText(($p -replace '\.md$', '.approved.md'), $text, (New-Object Text.UTF8Encoding $true))
        (Test-AuditSignOff (New-Record $p)).Passed | Should Be $true
    }
    It 'passes PASS WITH MINOR FIXES with no BLOCKER or MAJOR when the sign-off names the report' {
        $p = New-Report "PASS WITH MINOR FIXES`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`n### 1. Small`n"
        Set-SignOff $p "Fine.`nReport SHA-256: $(Get-Hash $p)`n"
        (Test-AuditSignOff (New-Record $p 'PASS WITH MINOR FIXES')).Passed | Should Be $true
    }
    It 'passes PASS WITH MINOR FIXES that has a MAJOR only when the MAJOR is named' {
        $p = New-Report "PASS WITH MINOR FIXES`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. Big`n"
        Set-SignOff $p "Fine.`nReport SHA-256: $(Get-Hash $p)`n"
        $s = Test-AuditSignOff (New-Record $p 'PASS WITH MINOR FIXES')
        $s.Passed | Should Be $false
        @($s.Unnamed) -join '; ' | Should Be 'MAJOR 1 (Big)'
        Set-SignOff $p "Fine.`nReport SHA-256: $(Get-Hash $p)`nSigned off: MAJOR 1`n"
        (Test-AuditSignOff (New-Record $p 'PASS WITH MINOR FIXES')).Passed | Should Be $true
    }

    It 'refuses <Why>' -TestCases @(
        @{ Why = 'a sign-off in words alone'; Text = 'I sign off BLOCKER 1, BLOCKER 2 and MAJOR 3.'; Says = 'does not name the report it covers'; Unnamed = 'BLOCKER 1 (Modeless window allows focus theft); BLOCKER 2 (Restart outcomes are hidden); MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a sign-off that leaves one out'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: MAJOR 3"; Says = 'does not name 1 of'; Unnamed = 'BLOCKER 2 (Restart outcomes are hidden)' }
        @{ Why = 'a finding the report does not have'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`nSigned off: MAJOR 9"; Says = 'names MAJOR 9, which the report does not have'; Unnamed = '' }
        @{ Why = 'a finding named under the wrong severity'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: BLOCKER 3"; Says = 'names BLOCKER 3, which the report does not have'; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a finding named twice'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`nSigned off: MAJOR 3"; Says = 'names MAJOR 3 twice'; Unnamed = '' }
        @{ Why = 'a Signed off line in lower case'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: major 3"; Says = "not in the form 'Signed off: MAJOR 4': 'Signed off: major 3'"; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'several findings on one Signed off line'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1, BLOCKER 2, MAJOR 3"; Says = 'not in the form'; Unnamed = 'BLOCKER 1 (Modeless window allows focus theft); BLOCKER 2 (Restart outcomes are hidden); MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'an indented Signed off line'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`n    Signed off: MAJOR 3"; Says = 'not in the form'; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a Signed off line that is not followed by a finding'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`nSigned off: no upgrade from v0.8.0."; Says = "'Signed off: no upgrade from v0.8.0.'"; Unnamed = '' }
        @{ Why = 'a finding only quoted'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`n> Signed off: MAJOR 3"; Says = 'does not name 1 of'; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a finding only in a code block'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`n``````n Signed off: MAJOR 3`nSigned off: MAJOR 3`n``````"; Says = 'does not name 1 of'; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a finding the sign-off says is not accepted'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nMAJOR 3 is not accepted."; Says = 'does not name 1 of'; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a copy of the whole report'; Text = "Report SHA-256: {hash}`n{report}"; Says = 'does not name 3 of'; Unnamed = 'BLOCKER 1 (Modeless window allows focus theft); BLOCKER 2 (Restart outcomes are hidden); MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a sign-off with no Report SHA-256'; Text = "Signed off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3"; Says = 'does not name the report it covers'; Unnamed = '' }
        @{ Why = 'a sign-off of another report'; Text = "Report SHA-256: $('0' * 64)`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3"; Says = 'is of another report'; Unnamed = '' }
        @{ Why = 'a Report SHA-256 given twice'; Text = "Report SHA-256: {hash}`nReport SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3"; Says = 'more than once'; Unnamed = '' }
        @{ Why = 'a malformed Report SHA-256'; Text = "Report SHA-256: abc`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3"; Says = "not in the form 'Report SHA-256: <64 hex digits>'"; Unnamed = '' }
    ) {
        param($Why, $Text, $Says, $Unnamed)
        $p = New-Report $FailBody
        Set-SignOff $p ($Text.Replace('{hash}', (Get-Hash $p)).Replace('{report}', [IO.File]::ReadAllText($p)))
        $s = Test-AuditSignOff (New-Record $p)
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match ([regex]::Escape($Says))
        @($s.Unnamed) -join '; ' | Should Be $Unnamed
    }

    It 'refuses when no sign-off is recorded, and lists every BLOCKER and MAJOR' {
        $p = New-Report $FailBody
        $s = Test-AuditSignOff (New-Record $p)
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match 'no sign-off is recorded beside it'
        @($s.Unnamed).Count | Should Be 3
    }
    It 'refuses a report changed after its record was written, even with a sign-off of the changed report' {
        $p = New-Report $FailBody
        $rec = New-Record $p
        [IO.File]::WriteAllText($p, ([IO.File]::ReadAllText($p) -replace '### 2\. Restart outcomes are hidden', 'Restart outcomes are hidden'))
        Set-SignOff $p "Report SHA-256: $(Get-Hash $p)`nSigned off: BLOCKER 1`nSigned off: MAJOR 3`n"
        $s = Test-AuditSignOff $rec
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match 'changed since its record was written'
    }
    It 'refuses a record without reportSha256 (written before sign-offs named findings)' {
        $p = New-Report $FailBody
        Set-SignOff $p "Report SHA-256: $(Get-Hash $p)`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`n"
        $s = Test-AuditSignOff (New-Record $p 'FAIL' @{ reportSha256 = $null })
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match 'has no reportSha256'
    }
    It 'refuses <Why>' -TestCases @(
        @{ Why = 'a record whose verdict differs from the report'; Verdict = 'PASS WITH MINOR FIXES'; Change = @{}; Says = 'the report says FAIL and its record says PASS WITH MINOR FIXES' }
        @{ Why = 'a record of another commit'; Verdict = 'FAIL'; Change = @{ commit = '0123456789abcdef0123456789abcdef01234567' }; Says = 'the report is of commit abcdef012' }
        @{ Why = 'a record of another repository'; Verdict = 'FAIL'; Change = @{ repo = 'Other' }; Says = 'the report is of App, and its record of Other' }
        @{ Why = 'a PASS record, which no sign-off covers'; Verdict = 'PASS'; Change = @{}; Says = 'which no sign-off covers' }
        @{ Why = 'an UNKNOWN record'; Verdict = 'UNKNOWN'; Change = @{}; Says = 'which no sign-off covers' }
        @{ Why = 'a record whose report is missing'; Verdict = 'FAIL'; Change = @{ report = 'C:\nowhere\none.md' }; Says = 'does not exist' }
    ) {
        param($Why, $Verdict, $Change, $Says)
        $p = New-Report $FailBody
        Set-SignOff $p "Report SHA-256: $(Get-Hash $p)`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`n"
        $s = Test-AuditSignOff (New-Record $p $Verdict $Change)
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match ([regex]::Escape($Says))
    }
    It 'refuses a report it cannot read with certainty, even when the sign-off names everything it found' {
        $p = New-Report "FAIL`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`n1. **Two** is a list item`n"
        Set-SignOff $p "Report SHA-256: $(Get-Hash $p)`nSigned off: BLOCKER 1`n"
        $s = Test-AuditSignOff (New-Record $p)
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match 'cannot be read with certainty'
    }
    It 'refuses a sign-off moved beside another report of the same findings' {
        $a = New-Report $FailBody
        $b = New-Report ($FailBody + "`n")
        Set-SignOff $b "Report SHA-256: $(Get-Hash $a)`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`n"
        $s = Test-AuditSignOff (New-Record $b)
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match 'is of another report'
    }
}

Remove-Item -LiteralPath $TestDir -Recurse -Force -ErrorAction SilentlyContinue
