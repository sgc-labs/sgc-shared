# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# AuditSignOff.Tests.ps1 - Pester tests of tools\SgcAudit.psm1: the verdict of an audit report, the reading of its findings, and
# whether a release audit may pass (what tools\Test-ReleaseGate.ps1 asks of it): a PASS whose report lists no BLOCKER or MAJOR,
# or a report whose BLOCKER and MAJOR findings the Product Owner's sign-off (<report>.approved.md) all names, whatever its
# verdict. Every refusal is tested beside the pass. Made-up reports in the formats
# agy really writes (docs\audit\agy-audit-prompt.md); nothing outside a temporary folder is touched.
# The last part runs tools\Invoke-AgyAudit.ps1 itself with a stand-in agy: what looks like a secret is never sent.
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
        @{ Body = 'fail'; Expected = 'FAIL' }
        @{ Body = 'PASS With Minor Fixes'; Expected = 'PASS WITH MINOR FIXES' }
        @{ Body = '**Verdict:** PASS with minor fixes'; Expected = 'PASS WITH MINOR FIXES' }
        @{ Body = 'Final verdict: FAIL'; Expected = 'FAIL' }
        @{ Body = '- **Audit result** - FAIL (BLOCKER: 1, MAJOR: 2).'; Expected = 'FAIL' }
        @{ Body = '> **Verdict:** PASS (no BLOCKER, no MAJOR, 2 MINOR)'; Expected = 'PASS' }
        @{ Body = "PASS`n`nThe repository is in good order."; Expected = 'PASS' }
    ) {
        param($Body, $Expected)
        Get-AuditVerdict $Body | Should Be $Expected
    }
    It 'is UNKNOWN for <Why>' -TestCases @(
        @{ Why = 'a line naming two verdicts'; Body = 'PASS or FAIL' }
        @{ Why = 'two lines giving different verdicts'; Body = "PASS`nFAIL" }
        @{ Why = 'a verdict that is not at the start of its line'; Body = 'The result is PASS' }
        @{ Why = 'a verdict after the first five lines'; Body = "a`nb`nc`nd`ne`nFAIL" }
        @{ Why = 'a verdict that is not one of the three'; Body = 'PASSED' }
        @{ Why = 'PASS WITH MINOR FIXES in brackets'; Body = 'PASS (WITH MINOR FIXES)' }
        @{ Why = 'PASS with other fixes'; Body = 'PASS WITH FIXES' }
        @{ Why = 'PASS WITH MINOR FIX'; Body = 'PASS WITH MINOR FIX' }
        @{ Why = 'PASS with a condition'; Body = 'PASS (conditional on the 2 MAJOR findings below)' }
        @{ Why = 'PASS with a mark and a note'; Body = 'PASS* (see BLOCKER 1)' }
        @{ Why = 'PASS followed by other words'; Body = 'Verdict: PASS, with minor fixes required' }
        @{ Why = 'a FAIL, then a line that starts with PASS'; Body = "**Audit result: FAIL**`nPASS is not possible while the BLOCKER below stands." }
        @{ Why = 'a FAIL, then PASS as a label'; Body = "Result: FAIL`nPASS criteria: no BLOCKER and no MAJOR." }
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
    It 'accepts counts that match, sub-headings inside a finding, a trailing summary and code blocks' {
        $p = New-Report ("FAIL (1 BLOCKER, 1 MAJOR)`n`n## BLOCKER (1)`n`n### 1. One`n#### Evidence`n``````text`n## Notes`nanything at all`n```````n`n## MAJOR`n`n### 2. Two`n- **Severity:** MAJOR`n~~~`n# comment`n~~~`n`n## MINOR`n`nNo findings`n`n## Summary`n`nOne blocker and 1 MAJOR; no other issues.`n")
        Get-Problems $p | Should Be ''
        Get-Ids $p | Should Be 'BLOCKER 1, MAJOR 2'
    }
    It 'reads past a code block by the CommonMark rule: <Why>' -TestCases @(
        @{ Why = 'a four-backtick fence holding a three-backtick line'; Block = "````````md`n```````n````````" }
        @{ Why = 'a backtick fence holding a ~~~ line'; Block = "``````ps1`n~~~`n``````" }
        @{ Why = 'a tilde fence holding a backtick line'; Block = "~~~`n``````text`n~~~~" }
        @{ Why = 'a prose line that starts with inline triple backticks'; Block = "``````On=1`````` is set in the file." }
        @{ Why = 'an indented fence closed by a longer one'; Block = "  ``````text`n  x`n  ````````" }
        @{ Why = 'a backtick line indented four spaces, which is code and opens no fence'; Block = "`n    ``````text" }
    ) {
        param($Why, $Block)
        $p = New-Report "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. One`n$Block`n`n### 2. Two`ntext`n"
        Get-Problems $p | Should Be ''
        Get-Ids $p | Should Be 'MAJOR 1, MAJOR 2'
    }
    It 'accepts numbered steps and bold labels inside a finding, as real reports write them' {
        $p = New-Report "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. One`n- **Steps:**`n1. Open the window.`n2. Press Tab twice.`n  1. **Keyboard focus:** moves to the hidden pane.`n  2. **Expected:** it stays.`n**Concrete fix:** set the tab order. Use ``<!-- -->`` in XAML.`n"
        Get-Problems $p | Should Be ''
        Get-Ids $p | Should Be 'MAJOR 1'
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
        @{ Why = 'a report that ends inside a code block'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n``````text`n`n## MAJOR`n`nNo findings`n"; Says = 'ends inside a code block' }
        @{ Why = 'a report whose four-backtick fence a three-backtick line does not close'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n`````````n```````n`n## MAJOR`n`nNo findings`n"; Says = 'ends inside a code block' }
        @{ Why = 'a report whose fence a line indented four spaces does not close'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n``````text`n    ```````n`n## MAJOR`n`nNo findings`n"; Says = 'ends inside a code block' }
        @{ Why = 'a severity heading in a code block'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n``````md`n## MAJOR`n```````n`n## MAJOR`n`nNo findings`n"; Says = "a line in a code block shaped like a severity or finding heading: '## MAJOR'" }
        @{ Why = 'a finding heading in a code block'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n~~~`n   ### 2. Two`n~~~`n`n## MAJOR`n`nNo findings`n"; Says = "shaped like a severity or finding heading: '### 2. Two'" }
        @{ Why = 'an HTML comment'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n<!--`n### 2. Hidden`n-->`n`n## MAJOR`n`nNo findings`n"; Says = 'has an HTML comment' }
        @{ Why = 'an indented heading in a MAJOR finding'; Body = "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. One`n ### 2. Two`n"; Says = "indented heading in its MAJOR section: '### 2. Two'" }
        @{ Why = 'a heading indented by a tab in a MAJOR finding'; Body = "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. One`n`t# Two`n"; Says = 'indented heading in its MAJOR section' }
        @{ Why = 'an indented heading outside any section'; Body = "FAIL`n`n  ## MAJOR`n`n## BLOCKER`n`n### 1. One`n`n## MAJOR`n`nNo findings`n"; Says = "indented heading: '## MAJOR'" }
        @{ Why = 'a bold numbered title in a MAJOR finding'; Body = "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. One`ntext`n**2. Second, in bold**`nmore`n"; Says = "reads as the title of another finding, not as a heading: '**2. Second, in bold**'" }
        @{ Why = 'a list item with a bold title in a BLOCKER finding'; Body = "FAIL`n`n## BLOCKER`n`n### 1. One`n2. **Second as a list item**`n`n## MAJOR`n`nNo findings`n"; Says = "reads as the title of another finding, not as a heading: '2. **Second as a list item**'" }
        @{ Why = 'a severity heading deeper than its section'; Body = "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. One`n#### Minor`n### 2. Two`n"; Says = "MINOR heading inside its MAJOR section, in finding MAJOR 1: '#### Minor'" }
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
        @{ Why = 'a Signed off line in lower case'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: major 3"; Says = "not in the form 'Signed off: MAJOR <number>': 'Signed off: major 3'"; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'the example line copied from the refusal'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR <number>"; Says = "not in the form 'Signed off: MAJOR <number>': 'Signed off: MAJOR <number>'"; Unnamed = 'MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a Signed off line hidden in an HTML comment'; Text = "Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: MAJOR 3`n<!--`nSigned off: BLOCKER 2`n-->"; Says = "Signed off or Report SHA-256 line inside an HTML comment, where it is hidden: 'Signed off: BLOCKER 2'"; Unnamed = 'BLOCKER 2 (Restart outcomes are hidden)' }
        @{ Why = 'a sign-off whose every line is in one HTML comment'; Text = "<!-- Report SHA-256: {hash}`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3 -->"; Says = 'inside an HTML comment'; Unnamed = 'BLOCKER 1 (Modeless window allows focus theft); BLOCKER 2 (Restart outcomes are hidden); MAJOR 3 (Scroll viewer is unstyled)' }
        @{ Why = 'a Report SHA-256 hidden in an HTML comment beside a visible one'; Text = "Report SHA-256: {hash}`n<!-- Report SHA-256: {hash} -->`nSigned off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3"; Says = 'inside an HTML comment'; Unnamed = '' }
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
        @{ Why = 'a PASS record of a FAIL report'; Verdict = 'PASS'; Change = @{}; Says = 'the report says FAIL and its record says PASS' }
        @{ Why = 'an UNKNOWN record'; Verdict = 'UNKNOWN'; Change = @{}; Says = 'neither passes nor can be signed off' }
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

# a clean PASS as the audit prompt asks for it: the verdict, then every severity with "No findings" or its findings
$CleanPass = "**Verdict:** PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`n### 1. Spacing is uneven`n- **Category:** Visual Craft`n- **Exact location:** ``About.xaml:9```n`n## Summary`n`nNo blocker and no major findings.`n"

Describe 'Test-AuditSignOff: a PASS passes only when its report lists no BLOCKER or MAJOR' {
    It 'passes a clean PASS with no sign-off' {
        $p = New-Report $CleanPass
        $s = Test-AuditSignOff (New-Record $p 'PASS')
        @($s.Problems) -join ' | ' | Should Be ''
        $s.Passed | Should Be $true
        $s.SignOffNeeded | Should Be $false
    }
    It 'passes a clean PASS whose MINOR section says it has none' {
        $p = New-Report "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`nNo findings`n"
        (Test-AuditSignOff (New-Record $p 'PASS')).Passed | Should Be $true
    }
    It 'refuses a PASS that lists a <Severity> without a sign-off, and passes it once the sign-off names it' -TestCases @(
        @{ Severity = 'MAJOR'; Body = "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. Big`n"; Id = 'MAJOR 1'; Title = 'Big' }
        @{ Severity = 'BLOCKER'; Body = "PASS`n`n## BLOCKER`n`n### 1. Crash on start`n`n## MAJOR`n`nNo findings`n"; Id = 'BLOCKER 1'; Title = 'Crash on start' }
    ) {
        param($Severity, $Body, $Id, $Title)
        $p = New-Report $Body
        $s = Test-AuditSignOff (New-Record $p 'PASS')
        $s.Passed | Should Be $false
        $s.SignOffNeeded | Should Be $true
        @($s.Problems) -join ' | ' | Should Match 'no sign-off is recorded beside it'
        @($s.Unnamed) -join '; ' | Should Be "$Id ($Title)"
        Set-SignOff $p "Accepted for this release.`nReport SHA-256: $(Get-Hash $p)`n"
        (Test-AuditSignOff (New-Record $p 'PASS')).Passed | Should Be $false
        Set-SignOff $p "Accepted for this release.`nReport SHA-256: $(Get-Hash $p)`nSigned off: $Id`n"
        $s = Test-AuditSignOff (New-Record $p 'PASS')
        @($s.Problems) -join ' | ' | Should Be ''
        $s.Passed | Should Be $true
        $s.SignOffNeeded | Should Be $true
    }
    It 'refuses a clean PASS <Why>, with no sign-off asked for' -TestCases @(
        @{ Why = 'whose report changed since its record was written'; Change = @{}; Edit = $true; Says = 'changed since its record was written' }
        @{ Why = 'whose record has no reportSha256'; Change = @{ reportSha256 = $null }; Edit = $false; Says = 'has no reportSha256' }
        @{ Why = 'whose report is missing'; Change = @{ report = 'C:\nowhere\none.md' }; Edit = $false; Says = 'does not exist' }
        @{ Why = 'of another commit'; Change = @{ commit = '0123456789abcdef0123456789abcdef01234567' }; Edit = $false; Says = 'the report is of commit abcdef012' }
    ) {
        param($Why, $Change, $Edit, $Says)
        $p = New-Report $CleanPass
        $rec = New-Record $p 'PASS' $Change
        if ($Edit) { [IO.File]::AppendAllText($p, "`nOne more line.`n") }
        $s = Test-AuditSignOff $rec
        $s.Passed | Should Be $false
        $s.SignOffNeeded | Should Be $false
        @($s.Problems) -join ' | ' | Should Match ([regex]::Escape($Says))
    }
    It 'refuses a PASS whose report cannot be read with certainty: <Why>' -TestCases @(
        @{ Why = 'a MAJOR hidden in a code block that never closes'; Body = "PASS`n`n## BLOCKER`n`nNo findings`n`n``````text`n## MAJOR`n### 1. Big`n" }
        @{ Why = 'no MAJOR section'; Body = "PASS`n`n## BLOCKER`n`nNo findings`n" }
        @{ Why = 'a MAJOR in an HTML comment'; Body = "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n<!-- ### 1. Big -->`n" }
        @{ Why = 'a verdict that is PASS with other words'; Body = "PASS with minor fixes to come`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n" }
    ) {
        param($Why, $Body)
        $p = New-Report $Body
        $s = Test-AuditSignOff (New-Record $p 'PASS')
        $s.Passed | Should Be $false
        @($s.Problems) -join ' | ' | Should Match 'cannot be read with certainty'
    }
}

# A verify report (docs\audit\agy-verify-prompt.md): its Earlier findings section says which findings of the audit it follows are fixed.
Describe 'Read-AuditReport and Earlier findings' {
    It 'reads each line of an Earlier findings section' {
        $p = New-Report "PASS`n`n## Earlier findings`n`n- MAJOR 3: FIXED (MainWindow.xaml:12 uses the style)`n- **BLOCKER 1**: fixed (modal now (see Main.cs))`n* BLOCKER 2: FIXED.`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $r = Read-AuditReport $p
        @($r.Problems).Count | Should Be 0
        $r.HasEarlier | Should Be $true
        @($r.Earlier | ForEach-Object { "$($_.Id)=$($_.Status)" }) -join ', ' | Should Be 'MAJOR 3=FIXED, BLOCKER 1=FIXED, BLOCKER 2=FIXED'
        ($r.Earlier | Where-Object Id -eq 'MAJOR 3').Note | Should Be '(MainWindow.xaml:12 uses the style)'
        $r.Findings.Count | Should Be 0
    }
    It 'takes the two forms exactly as the verify prompt shows them, and the prompt asks for nothing after the brackets' {
        $prompt = Get-Content -LiteralPath (Join-Path $root 'docs/audit/agy-verify-prompt.md') -Raw
        $forms = @([regex]::Matches($prompt, '(?m)^- `((?:BLOCKER|MAJOR) \d+: [^`]+)`\s*$') | ForEach-Object { $_.Groups[1].Value })
        $forms.Count | Should Be 2
        $prompt | Should Match '(?m)^Put any note inside the brackets, and nothing after them\.\s*$'
        $r = Read-AuditReport (New-Report "FAIL`n`n## Earlier findings`n`n$($forms[0] -replace '3:', '1:')`n$($forms[1])`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n")
        @($r.Problems).Count | Should Be 0
        @($r.Earlier | ForEach-Object { "$($_.Id)=$($_.Status)" }) -join ', ' | Should Be 'MAJOR 1=FIXED, MAJOR 3=NOT FIXED'
    }
    It 'agrees with AGENTS.md: a verify names the earlier findings that are not signed off, and a signed-off one stays covered by its sign-off' {
        $rules = (Get-Content -LiteralPath (Join-Path $root 'AGENTS.md') -Raw) -replace '\s+', ' '
        $rules | Should Match 'every earlier `BLOCKER` and `MAJOR` that is not signed off named as fixed or not'
        $rules | Should Match 'and accounts for every `BLOCKER` and `MAJOR` of that audit that is not signed off\.'
        $rules | Should Not Match 'every earlier `BLOCKER` and `MAJOR` named as fixed'
        $rules | Should Not Match 'every `BLOCKER` and `MAJOR` of that audit\.'
    }
    It 'takes a FAIL whose only failure is an earlier finding not fixed' {
        $p = New-Report "FAIL`n`n## Earlier findings`n`nMAJOR 3: NOT FIXED (the stock scroll bar is still there)`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $r = Read-AuditReport $p
        @($r.Problems).Count | Should Be 0
        $r.Earlier[0].Status | Should Be 'NOT FIXED'
    }
    It 'takes an empty Earlier findings section that says so' {
        $r = Read-AuditReport (New-Report "PASS`n`n## Earlier findings`n`nNo findings`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n")
        @($r.Problems).Count | Should Be 0
        $r.HasEarlier | Should Be $true
        $r.Earlier.Count | Should Be 0
    }
    It 'does not take the Earlier findings heading for the verdict' {
        Get-AuditVerdict "## Earlier findings`n`nMAJOR 1: FIXED`n`nPASS" | Should Be 'UNKNOWN'
    }
    It 'refuses <Why>' -TestCases @(
        @{ Why = 'a PASS with an earlier finding not fixed'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: NOT FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not fixed' }
        @{ Why = 'a PASS WITH MINOR FIXES with an earlier finding not fixed'; Body = "PASS WITH MINOR FIXES`n`n## Earlier findings`n`nMAJOR 3: NOT FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not fixed' }
        @{ Why = 'a line in another form'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3 is fixed`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a status that is neither'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: PARTLY FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a status with more words run on'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXEDISH`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a note after FIXED that is not in brackets'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED - but it is still broken`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a note after FIXED after a colon'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED: not in the dialog`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a note after FIXED after a comma'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED, mostly`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a note after FIXED after a dash'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED $([char]0x2014) not really`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'words after the bracketed note'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED (in Main.cs) but still broken (in Setup.cs)`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a bracket left open'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED (in Main.cs`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a note after NOT FIXED that is not in brackets'; Body = "FAIL`n`n## Earlier findings`n`nMAJOR 3: NOT FIXED - the scroll bar`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'not in the form' }
        @{ Why = 'a finding named twice'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED`nMAJOR 3: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'twice' }
        @{ Why = 'a heading inside the section'; Body = "PASS`n`n## Earlier findings`n`n### MAJOR 3`n`nFIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'heading inside' }
        @{ Why = 'two Earlier findings sections'; Body = "PASS`n`n## Earlier findings`n`nMAJOR 3: FIXED`n`n## Earlier findings`n`nMAJOR 4: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'two Earlier' }
        @{ Why = 'none and a finding in one section'; Body = "PASS`n`n## Earlier findings`n`nNo findings`nMAJOR 3: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'also says it has none' }
        @{ Why = 'an Earlier findings heading inside a MAJOR section'; Body = "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n`n### Earlier findings`n`nMAJOR 3: FIXED`n"; Says = 'inside its MAJOR section' }
    ) {
        param($Why, $Body, $Says)
        Get-Problems (New-Report $Body) | Should Match $Says
    }
    It 'gives each finding its whole text, to the next heading of its level' {
        $r = Read-AuditReport (New-Report $FailBody)
        $t = ($r.Findings | Where-Object Id -eq 'BLOCKER 1').Text
        $t | Should Match '^### 1\. Modeless window allows focus theft'
        $t | Should Match 'make it modal\.$'
        $t | Should Not Match 'Restart outcomes'
        ($r.Findings | Where-Object Id -eq 'MAJOR 3').Text | Should Not Match 'Spacing'
    }
}

# A throwaway repository for the change between two commits; a stand-in for the app with the shared library in it.
$ScopeRepo = Join-Path $TestDir 'scope'
function New-ScopeRepo {
    Remove-Item -LiteralPath $ScopeRepo -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $ScopeRepo | Out-Null
    & git init -q $ScopeRepo
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', 'none'), @('core.autocrlf', 'false'))) { & git -C $ScopeRepo config $kv[0] $kv[1] }
    Set-ScopeFile 'readme.md' "An app.`n"
    return (Save-Scope)
}
function Set-ScopeFile([string]$Path, $Text) {
    $p = Join-Path $ScopeRepo $Path
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $p) | Out-Null
    if ($Text -is [byte[]]) { [IO.File]::WriteAllBytes($p, $Text) } else { [IO.File]::WriteAllText($p, $Text, (New-Object Text.UTF8Encoding($false))) }
}
function Save-Scope { & git -C $ScopeRepo add -A; & git -C $ScopeRepo commit -q -m 'a commit' --allow-empty; return ((& git -C $ScopeRepo rev-parse HEAD) | Out-String).Trim() }

Describe 'Get-VerifyScope' {
    It 'counts the files and the added and removed lines git counts' {
        $a = New-ScopeRepo
        Set-ScopeFile 'readme.md' "An app.`nIt shares.`n"
        Set-ScopeFile 'src/One.cs' ((1..30 | ForEach-Object { "line $_" }) -join "`n")
        Set-ScopeFile 'docs/a file with spaces.md' "text`n"
        Set-ScopeFile "docs/caf$([char]0xE9).md" "text`n"
        $b = Save-Scope
        Set-ScopeFile 'src/One.cs' ((1..30 | ForEach-Object { if ($_ % 7) { "line $_" } else { "changed $_" } }) -join "`n")
        $c = Save-Scope
        $s = Get-VerifyScope $ScopeRepo $a $b
        @($s.Problems).Count | Should Be 0
        @($s.Files) -join ', ' | Should Be "docs/a file with spaces.md, docs/caf$([char]0xE9).md, readme.md, src/One.cs"
        $s.Lines | Should Be 33
        $s.Within | Should Be $true
        $s.Patch | Should Match 'diff --git a/readme\.md b/readme\.md'
        $s2 = Get-VerifyScope $ScopeRepo $b $c
        $s2.Lines | Should Be 8
        @($s2.Files).Count | Should Be 1
        $s3 = Get-VerifyScope $ScopeRepo $a $c
        $s3.Lines | Should Be 33
    }
    It 'counts a binary file as 100 lines toward the limit' {
        $a = New-ScopeRepo
        Set-ScopeFile 'art/mark.png' ([byte[]](0, 1, 2, 0, 255, 0))
        Set-ScopeFile 'docs/note.md' "A note.`n"
        $b = Save-Scope
        $s = Get-VerifyScope $ScopeRepo $a $b
        @($s.Problems).Count | Should Be 0
        @($s.Files) -join ', ' | Should Be 'art/mark.png, docs/note.md'
        $s.Lines | Should Be 101
    }
    It 'counts binary files toward the line limit, past which the change is audited in full' {
        $a = New-ScopeRepo
        foreach ($i in 1..61) { Set-ScopeFile "art/mark$i.png" ([byte[]](0, 1, 2, 0, 255, $i)) }
        $b = Save-Scope
        $s = Get-VerifyScope $ScopeRepo $a $b
        @($s.Problems).Count | Should Be 0
        $s.Lines | Should Be 6100
        $s.Within | Should Be $false
    }
    It 'names the changed paths a sensitive pattern covers' {
        $a = New-ScopeRepo
        Set-ScopeFile 'src/App.Elevated/Helper.cs' "x`n"
        Set-ScopeFile 'lib/sgc-shared/src/Sgc.Core/ElevatedRunner.cs' "x`n"
        Set-ScopeFile 'src/App/Main.cs' "x`n"
        $b = Save-Scope
        $s = Get-VerifyScope $ScopeRepo $a $b @('src/app.elevated/', 'lib/sgc-shared/src/Sgc.Core/Elevated*', 'installer/')
        @($s.Sensitive) -join ', ' | Should Be 'lib/sgc-shared/src/Sgc.Core/ElevatedRunner.cs, src/App.Elevated/Helper.cs'
        (Get-VerifyScope $ScopeRepo $a $b).Sensitive.Count | Should Be 0
    }
    It 'tells when the design changed: <Path>' -TestCases @(
        @{ Path = 'DESIGN_SYSTEM.md'; Expected = $true }
        @{ Path = 'lib/sgc-shared/DESIGN_SYSTEM.md'; Expected = $true }
        @{ Path = 'lib/sgc-shared/src/Sgc.Shell/Design/Tokens.xaml'; Expected = $true }
        @{ Path = 'src/Sgc.Shell/Design/Tokens.xaml'; Expected = $true }
        @{ Path = 'src/Sgc.Shell/Windows/About.xaml'; Expected = $false }
        @{ Path = 'docs/DESIGN_SYSTEM.md.bak'; Expected = $false }
    ) {
        param($Path, $Expected)
        $a = New-ScopeRepo
        Set-ScopeFile $Path "x`n"
        $b = Save-Scope
        (Get-VerifyScope $ScopeRepo $a $b).DesignChanged | Should Be $Expected
    }
    It 'is past the limit at 151 files' {
        $a = New-ScopeRepo
        1..151 | ForEach-Object { Set-ScopeFile "many/f$_.txt" "x`n" }
        $b = Save-Scope
        $s = Get-VerifyScope $ScopeRepo $a $b
        @($s.Files).Count | Should Be 151
        $s.Within | Should Be $false
    }
    It 'is past the limit at 6,001 lines' {
        $a = New-ScopeRepo
        Set-ScopeFile 'big.txt' (((1..6001) | ForEach-Object { "l$_" }) -join "`n")
        $b = Save-Scope
        $s = Get-VerifyScope $ScopeRepo $a $b
        $s.Lines | Should Be 6001
        $s.Within | Should Be $false
        Set-ScopeFile 'big.txt' (((1..6000) | ForEach-Object { "l$_" }) -join "`n")
        $c = Save-Scope
        (Get-VerifyScope $ScopeRepo $a $c).Within | Should Be $true
    }
    It 'is not within when nothing changed, or git cannot show the change' {
        $a = New-ScopeRepo
        (Get-VerifyScope $ScopeRepo $a $a).Within | Should Be $false
        $s = Get-VerifyScope $ScopeRepo ('1' * 40) $a
        $s.Within | Should Be $false
        @($s.Problems) -join ' ' | Should Match 'git could not show'
    }
    It 'shows a submodule''s change in full, and refuses one it cannot show' {
        $lib = Join-Path $TestDir 'scope-lib'
        Remove-Item -LiteralPath $lib -Recurse -Force -ErrorAction SilentlyContinue
        & git init -q $lib
        foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', 'none'))) { & git -C $lib config $kv[0] $kv[1] }
        [IO.File]::WriteAllText((Join-Path $lib 'Lib.cs'), "one`n"); & git -C $lib add -A; & git -C $lib commit -q -m 'lib'
        $a = New-ScopeRepo
        & git -C $ScopeRepo -c protocol.file.allow=always submodule add -q $lib lib/sgc-shared 2>$null
        $b = Save-Scope
        [IO.File]::WriteAllText((Join-Path $ScopeRepo 'lib/sgc-shared/Lib.cs'), "one`ntwo`n"); & git -C (Join-Path $ScopeRepo 'lib/sgc-shared') -c user.name=Test -c user.email=gate-test -c commit.gpgsign=false commit -q -am 'two'
        $c = Save-Scope
        $s = Get-VerifyScope $ScopeRepo $b $c
        @($s.Problems).Count | Should Be 0
        @($s.Files) -join ', ' | Should Be 'lib/sgc-shared/Lib.cs'
        $s.Lines | Should Be 1
        # a submodule added: its change is not written out as a diff of its files
        $s2 = Get-VerifyScope $ScopeRepo $a $b
        $s2.Within | Should Be $false
        @($s2.Problems) -join ' ' | Should Match 'cannot be shown in full'
        # its commits gone from this PC
        Remove-Item -LiteralPath (Join-Path $ScopeRepo '.git/modules') -Recurse -Force
        Remove-Item -LiteralPath (Join-Path $ScopeRepo 'lib/sgc-shared') -Recurse -Force
        $s3 = Get-VerifyScope $ScopeRepo $b $c
        $s3.Within | Should Be $false
        @($s3.Problems) -join ' ' | Should Match 'cannot be shown in full'
    }
}

# A full release audit of commit $Base, and the verify record of a later commit that follows it.
function New-BaseAudit([string]$Commit, [string]$Body = $FailBody, [string]$SignOff) {
    $p = New-Report $Body $Commit
    if ($SignOff) { Set-SignOff $p ($SignOff + "`nReport SHA-256: $(Get-Hash $p)`n") }
    return (New-Record $p 'FAIL' @{ commit = $Commit; mode = 'baseline' })
}
function New-VerifyRecord($BaseRecord, [string]$Commit, [string]$Body, [hashtable]$Change = @{}) {
    $p = New-Report $Body $Commit
    $s = Get-VerifyScope $ScopeRepo $BaseRecord.commit $Commit
    $c = @{ commit = $Commit; mode = 'verify'; base = $BaseRecord.commit; baseReport = $BaseRecord.report; baseReportSha256 = $BaseRecord.reportSha256; changedFiles = @($s.Files).Count; changedLines = $s.Lines }
    foreach ($k in $Change.Keys) { $c[$k] = $Change[$k] }
    return (New-Record $p ((Get-AuditVerdict $Body)) $c)
}
$AllFixed = "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED (modal)`n- BLOCKER 2: FIXED (3010 says restart)`n- MAJOR 3: FIXED (styled)`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"

Describe 'Test-VerifyChain' {
    BeforeEach {
        $script:A = New-ScopeRepo
        Set-ScopeFile 'src/Main.cs' "fixed`n"
        $script:B = Save-Scope
    }
    It 'passes a verify that finds every earlier BLOCKER and MAJOR fixed' {
        $base = New-BaseAudit $A
        $v = New-VerifyRecord $base $B $AllFixed
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        @($t.Problems) -join ' | ' | Should BeNullOrEmpty
        $t.Passed | Should Be $true
        @($t.Carried).Count | Should Be 0
        $t.Base.commit | Should Be $A
        (Test-AuditSignOff $v).Passed | Should Be $true
    }
    It 'carries a signed-off earlier finding the verify does not name' {
        $base = New-BaseAudit $A -SignOff "Signed off: MAJOR 3"
        $v = New-VerifyRecord $base $B "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED`n- BLOCKER 2: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        @($t.Problems) -join ' | ' | Should BeNullOrEmpty
        $t.Passed | Should Be $true
        @($t.Carried) -join ', ' | Should Be 'MAJOR 3'
    }
    It 'carries nothing when the verify finds the signed-off finding fixed too' {
        $base = New-BaseAudit $A -SignOff "Signed off: MAJOR 3"
        $v = New-VerifyRecord $base $B $AllFixed
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        $t.Passed | Should Be $true
        @($t.Carried).Count | Should Be 0
    }
    It 'refuses <Why>' -TestCases @(
        @{ Why = 'an earlier BLOCKER not fixed'; Body = "FAIL`n`n## Earlier findings`n`n- BLOCKER 1: NOT FIXED (still modeless)`n- BLOCKER 2: FIXED`n- MAJOR 3: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'finds BLOCKER 1 .* not fixed' }
        @{ Why = 'an earlier MAJOR left out'; Body = "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED`n- BLOCKER 2: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'does not say whether MAJOR 3' }
        @{ Why = 'a finding the earlier audit does not have'; Body = "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED`n- BLOCKER 2: FIXED`n- MAJOR 3: FIXED`n- MAJOR 9: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'name MAJOR 9' }
        @{ Why = 'an earlier MINOR named'; Body = "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED`n- BLOCKER 2: FIXED`n- MAJOR 3: FIXED`n- MINOR 4: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'name MINOR 4' }
        @{ Why = 'no Earlier findings section'; Body = "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'no Earlier findings section' }
    ) {
        param($Why, $Body, $Says)
        $base = New-BaseAudit $A
        $v = New-VerifyRecord $base $B $Body
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match $Says
    }
    It 'refuses when <Why>' -TestCases @(
        @{ Why = 'the base record is not on this PC'; Do = { param($base, $v, $recs) @($v) } ; Says = 'is not on this PC' }
        @{ Why = 'the base report has changed'; Do = { param($base, $v, $recs) Add-Content -LiteralPath $base.report 'x'; $recs }; Says = 'changed since it was written' }
        @{ Why = 'the base report is gone'; Do = { param($base, $v, $recs) Remove-Item -LiteralPath $base.report; $recs }; Says = 'does not exist' }
        @{ Why = 'the base is not a release audit'; Do = { param($base, $v, $recs) $base.release = $false; $recs }; Says = 'not a full release audit' }
        @{ Why = 'the base is a diff audit'; Do = { param($base, $v, $recs) $base.mode = 'diff from main'; $recs }; Says = 'not a full release audit' }
        @{ Why = 'the base is itself a verify'; Do = { param($base, $v, $recs) $base.mode = 'verify'; $recs }; Says = 'not a full release audit' }
        @{ Why = 'the base is of a dirty tree'; Do = { param($base, $v, $recs) $base.clean = $false; $recs }; Says = 'not a full release audit' }
        @{ Why = 'the record counts another change'; Do = { param($base, $v, $recs) $v.changedLines = 0; $recs }; Says = 'the verify record says' }
        @{ Why = 'the record names another base report'; Do = { param($base, $v, $recs) $v.baseReportSha256 = '0' * 64; $recs }; Says = 'is not on this PC' }
        @{ Why = 'the base sign-off is of another report'; Do = { param($base, $v, $recs) Set-SignOff $base.report "Signed off: MAJOR 3`nReport SHA-256: $('0' * 64)`n"; $recs }; Says = 'sign-off of the audit it follows does not count' }
        @{ Why = 'the record is not a verify'; Do = { param($base, $v, $recs) $v.mode = 'baseline'; $recs }; Says = 'not a verify record' }
        @{ Why = 'the verify is of a dirty tree'; Do = { param($base, $v, $recs) $v.clean = $false; $recs }; Says = 'not a release audit of a clean tree' }
        @{ Why = 'the verify is not a release audit'; Do = { param($base, $v, $recs) $v.release = $false; $recs }; Says = 'not a release audit of a clean tree' }
    ) {
        param($Why, $Do, $Says)
        $base = New-BaseAudit $A
        $v = New-VerifyRecord $base $B $AllFixed
        $recs = & $Do $base $v @($v, $base)
        $t = Test-VerifyChain $v $recs $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match $Says
    }
    It 'refuses a base that is not an ancestor' {
        & git -C $ScopeRepo checkout -q -b side $A
        Set-ScopeFile 'src/Side.cs' "side`n"
        $side = Save-Scope
        $base = New-BaseAudit $side
        $v = New-VerifyRecord $base $B $AllFixed @{ changedFiles = 1; changedLines = 1 }
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match 'not an ancestor'
    }
    It 'refuses a change past the limit since the base' {
        1..151 | ForEach-Object { Set-ScopeFile "many/f$_.txt" "x`n" }
        $c = Save-Scope
        $base = New-BaseAudit $A
        $v = New-VerifyRecord $base $c $AllFixed
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match 'past the limit'
    }
    It 'refuses a verify that follows an older full audit when a newer one of a later earlier commit is on this PC' {
        $old = New-BaseAudit $A $FailBody; $old.time = '2026-01-01T01:00:00Z'
        $newer = New-BaseAudit $B $FailBody; $newer.time = '2026-01-01T02:00:00Z'
        Set-ScopeFile 'src/More.cs' "more`n"
        $c = Save-Scope
        $v = New-VerifyRecord $old $c $AllFixed @{ time = '2026-01-01T03:00:00Z' }
        $t = Test-VerifyChain $v @($v, $old, $newer) $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match "not the newest full release audit of an earlier commit on this PC \($([regex]::Escape((Split-Path -Leaf $newer.report))), of commit $($B.Substring(0, 9))\)"
        (Find-VerifyBase @($v, $old, $newer) $ScopeRepo $c).report | Should Be $newer.report
    }
    It 'passes a verify that follows the newest full audit, whatever the order of the records' {
        $old = New-BaseAudit $A $FailBody; $old.time = '2026-01-01T01:00:00Z'
        $newer = New-BaseAudit $B $FailBody; $newer.time = '2026-01-01T02:00:00Z'
        Set-ScopeFile 'src/More.cs' "more`n"
        $c = Save-Scope
        $v = New-VerifyRecord $newer $c $AllFixed @{ time = '2026-01-01T03:00:00Z' }
        $t = Test-VerifyChain $v @($old, $v, $newer) $ScopeRepo
        @($t.Problems) -join ' | ' | Should BeNullOrEmpty
        $t.Passed | Should Be $true
    }
    It 'refuses a verify that follows a full audit at or before a release tag: <Why>' -TestCases @(
        @{ Why = 'a tag on the audited commit'; Tag = { param($a, $b) & git -C $ScopeRepo tag 'v0.9.0' $a } }
        @{ Why = 'a tag on a later commit'; Tag = { param($a, $b) & git -C $ScopeRepo tag 'v0.9.0' $b } }
        @{ Why = 'an annotated tag'; Tag = { param($a, $b) & git -C $ScopeRepo -c tag.gpgSign=false tag -a -m 'v0.9.0' 'v0.9.0' $b } }
    ) {
        param($Why, $Tag)
        & $Tag $A $B
        Set-ScopeFile 'src/More.cs' "more`n"
        $c = Save-Scope
        $base = New-BaseAudit $A
        $v = New-VerifyRecord $base $c $AllFixed
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match 'at or before the tag v0\.9\.0, so of an earlier release'
        Find-VerifyBase @($v, $base) $ScopeRepo $c | Should BeNullOrEmpty
    }
    It 'takes a full audit made after a release tag, and a tag on the verified commit itself' {
        & git -C $ScopeRepo tag 'v0.8.0' $A
        $base = New-BaseAudit $A
        $v = New-VerifyRecord $base $B $AllFixed
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match 'tag v0\.8\.0'
        Set-ScopeFile 'src/More.cs' "more`n"
        $c = Save-Scope
        & git -C $ScopeRepo tag 'v0.9.1' $c
        $after = New-BaseAudit $B
        $v2 = New-VerifyRecord $after $c "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED`n- BLOCKER 2: FIXED`n- MAJOR 3: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $t2 = Test-VerifyChain $v2 @($v2, $after) $ScopeRepo
        @($t2.Problems) -join ' | ' | Should BeNullOrEmpty
        $t2.Passed | Should Be $true
    }
    It 'refuses a base report that cannot be read with certainty' {
        $base = New-BaseAudit $A "FAIL`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $v = New-VerifyRecord $base $B "PASS`n`n## Earlier findings`n`nNo findings`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $t = Test-VerifyChain $v @($v, $base) $ScopeRepo
        $t.Passed | Should Be $false
        @($t.Problems) -join ' | ' | Should Match 'the audit it follows cannot be read with certainty'
    }
}

Describe 'Read-AgyEnvelope: what agy prints with --output-format json' {
    $usage = '"usage":{"input_tokens":1200,"output_tokens":300,"thinking_tokens":450,"cache_read_tokens":800,"total_tokens":1950}'
    It 'takes the report from the response and the tokens from the usage, past what agy says on stderr' {
        $e = Read-AgyEnvelope @('Signed in.', "{""conversation_id"":""c1"",""status"":""SUCCESS"",""response"":""PASS\n\n## BLOCKER\n\nNo findings"",""duration_seconds"":3.2,""num_turns"":1,$usage}")
        $e.Read | Should Be $true
        $e.Status | Should Be 'SUCCESS'
        $e.ConversationId | Should Be 'c1'
        $e.Body | Should Be "PASS`n`n## BLOCKER`n`nNo findings"
        $e.Usage.input_tokens | Should Be 1200
        $e.Usage.output_tokens | Should Be 300
        $e.Usage.thinking_tokens | Should Be 450
        $e.Usage.cache_read_tokens | Should Be 800
        $e.Usage.total_tokens | Should Be 1950
    }
    It 'says what went wrong when a run ended in an error' {
        $e = Read-AgyEnvelope @('{"conversation_id":"","status":"ERROR","response":"","error":"unknown model"}')
        $e.Read | Should Be $true
        $e.Status | Should Be 'ERROR'
        $e.Body | Should Be 'agy ended with status ERROR: unknown model'
        $e.Usage | Should BeNullOrEmpty
    }
    It 'keeps everything printed, and no count, when there is no envelope' {
        $e = Read-AgyEnvelope @('PASS', '', '## BLOCKER', '{ not json }', 'No findings')
        $e.Read | Should Be $false
        $e.Body | Should Be "PASS`n`n## BLOCKER`n{ not json }`nNo findings"
        $e.Usage | Should BeNullOrEmpty
        $e.ConversationId | Should BeNullOrEmpty
    }
    It 'takes no other JSON for the envelope' {
        $e = Read-AgyEnvelope @('{"note":"a line of JSON that is not the envelope"}')
        $e.Read | Should Be $false
    }
    It 'leaves out a count that is not a number' {
        $e = Read-AgyEnvelope @('{"status":"SUCCESS","response":"PASS","usage":{"input_tokens":"many","total_tokens":9}}')
        $e.Usage.input_tokens | Should BeNullOrEmpty
        $e.Usage.total_tokens | Should Be 9
        $e.Usage.output_tokens | Should BeNullOrEmpty
    }
}

# The audit runner, in PowerShell 7 on a throwaway repository, with a stand-in agy first on the PATH that only notes that it was started and what it was given.
$runner = Join-Path (Split-Path -Parent $module) 'Invoke-AgyAudit.ps1'
$RunDir = Join-Path $TestDir 'runner'
$RunRepo = Join-Path $RunDir 'App'
$AgyLog = Join-Path $RunDir 'agy.log'
function New-RunRepo {
    Remove-Item -LiteralPath $RunDir -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path (Join-Path $RunDir 'bin'), $RunRepo | Out-Null
    [IO.File]::WriteAllText((Join-Path $RunDir 'bin\agy.ps1'), @'
if ($args -contains '--version') { 'stand-in'; exit 0 }
[IO.File]::WriteAllText($env:SGC_TEST_AGY_LOG, ((Get-ChildItem -Recurse -File -Force -Name) -join "`n"))
[IO.File]::WriteAllText("$env:SGC_TEST_AGY_LOG.args", (($args | Select-Object -SkipLast 1) -join ' '))
[IO.File]::WriteAllText("$env:SGC_TEST_AGY_LOG.prompt", $args[-1])
if (Test-Path -LiteralPath 'earlier-findings.md') { Copy-Item -LiteralPath 'earlier-findings.md' -Destination "$env:SGC_TEST_AGY_LOG.earlier" }
$body = if ($env:SGC_TEST_AGY_BODY) { $env:SGC_TEST_AGY_BODY } else { "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings" }
# as agy prints with --output-format json: a notice on stderr, then the envelope on one line of stdout
[Console]::Error.WriteLine('Signed in.')
if ($env:SGC_TEST_AGY_RAW) { $body; exit 0 }
$status = if ($env:SGC_TEST_AGY_STATUS) { $env:SGC_TEST_AGY_STATUS } else { 'SUCCESS' }
[ordered]@{ conversation_id = 'c0ffee'; status = $status; response = $body; duration_seconds = 12.5; num_turns = 1
    usage = [ordered]@{ input_tokens = 1200; output_tokens = 300; thinking_tokens = 450; cache_read_tokens = 800; total_tokens = 1950 } } | ConvertTo-Json -Compress
exit $(if ($status -eq 'SUCCESS') { 0 } else { 1 })
'@)
    & git init -q $RunRepo
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', 'none'), @('core.autocrlf', 'false'))) { & git -C $RunRepo config $kv[0] $kv[1] }
    Add-RunFile '.gitignore' "docs/audit/`n"
    Add-RunFile 'readme.md' 'An app.'
    Add-RunFile 'docs/audit/screenshots/INDEX.md' 'one.png: the main window.'
    Add-RunFile 'docs/audit/screenshots/one.png' 'not really a picture'
}
function Add-RunFile([string]$Path, [string]$Text, $Encoding = (New-Object Text.UTF8Encoding($false))) {
    $p = Join-Path $RunRepo $Path
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $p) | Out-Null
    [IO.File]::WriteAllText($p, $Text, $Encoding)
}
function Invoke-Runner([string[]]$More = @('-Baseline'), [string]$Body) {
    $ErrorActionPreference = 'Continue'
    & git -C $RunRepo add -A; & git -C $RunRepo commit -q -m 'a commit'
    if ($script:After) { & $script:After }
    foreach ($f in $AgyLog, "$AgyLog.args", "$AgyLog.prompt", "$AgyLog.earlier") { Remove-Item -LiteralPath $f -ErrorAction SilentlyContinue }
    $savedPath = $env:Path
    $env:SGC_TEST_AGY_LOG = $AgyLog; $env:SGC_TEST_AGY_BODY = $Body
    $env:Path = (Join-Path $RunDir 'bin') + ';' + $env:Path
    try { $out = @(& pwsh -NoProfile -File $runner -Repo $RunRepo -Scratch (Join-Path $RunDir 'scratch') @More 2>&1 | ForEach-Object { [string]$_ }) -join "`n" }
    finally { $env:Path = $savedPath; $env:SGC_TEST_AGY_LOG = $null; $env:SGC_TEST_AGY_BODY = $null; $env:SGC_TEST_AGY_RAW = $null; $env:SGC_TEST_AGY_STATUS = $null; $script:After = $null }
    $code = $LASTEXITCODE
    $out = $out -replace '\x1b\[[0-9;]*m', '' -replace '\r?\n\s*\|\s*', ' '   # PowerShell 7 colours an error and folds it over several lines
    $read = { param($p) if (Test-Path -LiteralPath $p) { [IO.File]::ReadAllText($p) } }
    $newest = Get-ChildItem -LiteralPath (Join-Path $RunRepo 'docs/audit/reports') -Filter '*.json' -File -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
    [pscustomobject]@{
        Code = $code; Out = $out; Sent = (& $read $AgyLog); Args = (& $read "$AgyLog.args"); Prompt = (& $read "$AgyLog.prompt"); Earlier = (& $read "$AgyLog.earlier")
        Record = $(if ($newest) { Get-Content -LiteralPath $newest.FullName -Raw | ConvertFrom-Json })
    }
}
# made here in two pieces, so that no file of the repository holds text that looks like a secret
$Token = 'ghp_' + ('a1B2' * 9)
$PrivateKey = '-----BEGIN OPENSSH ' + 'PRIVATE KEY-----'
$PgpKey = '-----BEGIN PGP ' + 'PRIVATE KEY BLOCK-----'
$Ssh2Key = '---- BEGIN SSH2 ENCRYPTED ' + 'PRIVATE KEY ----'
$PuttyKey = 'PuTTY-User-' + 'Key-File-3: ssh-ed25519'
$ServerToken = 'ghs' + '_' + ('a1B2' * 9)
$NpmToken = 'npm' + '_' + ('a1B2' * 9)

Describe 'Invoke-AgyAudit.ps1 and secrets' {
    It 'sends a clean repository and its pictures' {
        New-RunRepo
        $r = Invoke-Runner
        $r.Code | Should Be 0
        $r.Sent | Should Match 'App.readme\.md'
        $r.Sent | Should Match 'screenshots.one\.png'
    }
    It 'sends nothing when <What>' -TestCases @(
        @{ What = 'a committed file holds a token'; File = 'notes/plan.txt'; Text = "first`nkey: $Token`n"; Says = 'App.notes.plan\.txt \(its content\)' }
        @{ What = 'a committed file holds a private key'; File = 'plan.txt'; Text = "$PrivateKey`nabc`n"; Says = 'App.plan\.txt \(its content\)' }
        @{ What = 'a committed file holds a PGP private key'; File = 'plan.txt'; Text = "$PgpKey`nabc`n"; Says = 'App.plan\.txt \(its content\)' }
        @{ What = 'a committed file holds an SSH2 private key'; File = 'plan.txt'; Text = "$Ssh2Key`nabc`n"; Says = 'App.plan\.txt \(its content\)' }
        @{ What = 'a committed file holds a PuTTY private key'; File = 'plan.txt'; Text = "$PuttyKey`nabc`n"; Says = 'App.plan\.txt \(its content\)' }
        @{ What = 'a committed file has the name of a PuTTY private key'; File = 'build/host.ppk'; Text = 'x'; Says = 'App.build.host\.ppk \(its name\)' }
        @{ What = 'a committed file holds a GitHub token of another kind'; File = 'plan.txt'; Text = "key: $ServerToken"; Says = 'App.plan\.txt \(its content\)' }
        @{ What = 'a committed file holds an npm token'; File = 'plan.txt'; Text = "key: $NpmToken"; Says = 'App.plan\.txt \(its content\)' }
        @{ What = 'a committed UTF-16 file holds a token'; File = 'plan.txt'; Text = "key: $Token"; Says = 'App.plan\.txt \(its content\)'; Encoding = [Text.Encoding]::Unicode }
        @{ What = 'a committed file in a folder named dist has the name of a key'; File = 'dist/release.pfx'; Text = 'x'; Says = 'App.dist.release\.pfx \(its name\)' }
        @{ What = 'an ignored text beside the pictures holds a token'; File = 'docs/audit/screenshots/INDEX.md'; Text = "one.png: $Token"; Says = 'screenshots.INDEX\.md \(its content\)' }
        @{ What = 'an ignored picture holds a token'; File = 'docs/audit/screenshots/rendered/two.png'; Text = "tEXt $Token"; Says = 'screenshots.rendered.two\.png \(its content\)' }
        @{ What = 'a text beside the pictures has the name of a secret'; File = 'docs/audit/screenshots/.env.md'; Text = 'x'; Says = 'screenshots.\.env\.md \(its name\)' }
    ) {
        param($What, $File, $Text, $Says, $Encoding)
        New-RunRepo
        if ($Encoding) { Add-RunFile $File $Text $Encoding } else { Add-RunFile $File $Text }
        $r = Invoke-Runner
        $r.Code | Should Not Be 0
        $r.Sent | Should BeNullOrEmpty
        $r.Out | Should Match 'Nothing was sent'
        $r.Out | Should Match $Says
        $r.Out.Contains($Token) | Should Be $false
        @(Get-ChildItem -LiteralPath (Join-Path $RunDir 'scratch') -Force).Count | Should Be 0
    }
    It 'sends no diff that holds a token in a new file' {
        New-RunRepo
        $script:After = { Add-RunFile 'new.txt' "key: $Token" }
        $r = Invoke-Runner @('-Base', 'HEAD')
        $r.Code | Should Not Be 0
        $r.Sent | Should BeNullOrEmpty
        $r.Out | Should Match 'Nothing was sent'
    }
}

Describe 'Invoke-AgyAudit.ps1 and what agy prints' {
    It 'saves the response as the report and the tokens in the record' {
        New-RunRepo
        $r = Invoke-Runner
        $r.Code | Should Be 0
        $r.Args | Should Match '--output-format json'
        $r.Record.verdict | Should Be 'PASS'
        $r.Record.usage.total_tokens | Should Be 1950
        $r.Record.usage.thinking_tokens | Should Be 450
        $r.Record.conversationId | Should Be 'c0ffee'
        $text = [IO.File]::ReadAllText($r.Record.report)
        $text | Should Match 'exit 0, status SUCCESS'
        $text | Should Match '(?m)^---\r?\nPASS\r?\n'
        $text | Should Not Match 'conversation_id|Signed in'
        $r.Out | Should Match 'Tokens: 1950 in all'
    }
    It 'saves what agy printed, and no count, when it is not an envelope' {
        New-RunRepo
        $env:SGC_TEST_AGY_RAW = '1'
        $r = Invoke-Runner
        $r.Code | Should Be 0
        $r.Record.verdict | Should Be 'PASS'
        $r.Record.usage | Should BeNullOrEmpty
        [IO.File]::ReadAllText($r.Record.report) | Should Match 'output not read as JSON'
        $r.Out | Should Match 'Tokens: agy gave no count'
    }
    It 'writes no record when the run ended in an error' {
        New-RunRepo
        $env:SGC_TEST_AGY_STATUS = 'ERROR'
        $r = Invoke-Runner
        $r.Code | Should Be 2
        $r.Record | Should BeNullOrEmpty
    }
}

$VerifyPass = "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED (MainWindow.xaml.cs)`n- BLOCKER 2: FIXED (Setup.cs)`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
# a full release audit of the first commit that finds $FailBody's findings, MAJOR 3 signed off; then a fix on top of it
$GateRules = '{ "versionFiles": ["version.txt"], "versionLine": "^v[0-9.]+$", "installer": false }'
function New-VerifyRepo([string]$GateConfig, [string[]]$More = @('-Release')) {
    New-RunRepo
    if ($GateConfig) { Add-RunFile 'docs/audit/release-gate.json' $GateConfig; & git -C $RunRepo add -f 'docs/audit/release-gate.json' }
    Add-RunFile 'src/Main.cs' "modeless`n"
    $full = Invoke-Runner $More $FailBody
    $full.Record.mode | Should Be 'baseline'
    Set-SignOff $full.Record.report "Signed off: MAJOR 3`nReport SHA-256: $($full.Record.reportSha256)`n"
    return $full
}
Describe 'Invoke-AgyAudit.ps1 -Verify' {
    It 'sends the change since the full audit and its findings not signed off, and the gate takes the answer' {
        $full = New-VerifyRepo
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Out | Should Match 'The release gate takes this verify .*signed off there and not shown fixed: MAJOR 3'
        $r.Code | Should Be 0
        $r.Sent | Should Match 'change\.diff'
        $r.Sent | Should Match 'earlier-findings\.md'
        $r.Sent | Should Match 'App.src.Main\.cs'
        $r.Earlier | Should Match '## BLOCKER 1'
        $r.Earlier | Should Match 'Modeless window allows focus theft'
        $r.Earlier | Should Match '## BLOCKER 2'
        $r.Earlier | Should Not Match 'MAJOR 3|Scroll viewer|MINOR 4|Spacing'
        $r.Prompt | Should Match 'This run is a follow-up audit'
        $r.Prompt | Should Match 'Earlier findings: earlier-findings\.md in the current folder \(2\)'
        $r.Args | Should Match '--model gemini-4-neon-high'
        $v = $r.Record
        $v.mode | Should Be 'verify'
        $v.base | Should Be $full.Record.commit
        $v.baseReportSha256 | Should Be $full.Record.reportSha256
        $v.changedFiles | Should Be 1
        $v.changedLines | Should Be 2
        $v.model | Should Be 'gemini-4-neon-high'
        $v.modelReason | Should Be "a verify's default model"
        @($v.sensitive).Count | Should Be 0
        $full.Record.model | Should Be 'default model, effort high'
    }
    It 'asks nothing of a finding the sign-off names, and says so when none are left' {
        $null = New-VerifyRepo
        $report = (Get-ChildItem -LiteralPath (Join-Path $RunRepo 'docs/audit/reports') -Filter '*.md' | Where-Object Name -NotMatch 'approved' | Select-Object -First 1).FullName
        Set-SignOff $report "Signed off: BLOCKER 1`nSigned off: BLOCKER 2`nSigned off: MAJOR 3`nReport SHA-256: $(Get-Hash $report)`n"
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') "PASS`n`n## Earlier findings`n`nNo findings`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $r.Code | Should Be 0
        $r.Earlier | Should Match 'No findings\.'
        $r.Prompt | Should Match '\(0\)'
        $r.Out | Should Match 'The release gate takes this verify'
    }
    It 'says when the gate will not take the answer' {
        $null = New-VerifyRepo
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"
        $r.Out | Should Match 'The release gate will not take this verify: .*BLOCKER 2'
    }
    It "uses the full audit's model when the change touches a sensitive path" {
        $null = New-VerifyRepo '{ "sensitivePaths": ["src/Elevated/"] }' @('-Release', '-Model', 'gemini-4-carbon-high')
        Add-RunFile 'src/Elevated/Helper.cs' "checked`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Code | Should Be 0
        $r.Args | Should Match '--model gemini-4-carbon-high'
        $r.Record.model | Should Be 'gemini-4-carbon-high'
        $r.Record.modelReason | Should Match 'security boundary \(src/Elevated/Helper\.cs\)'
        @($r.Record.sensitive) -join ',' | Should Be 'src/Elevated/Helper.cs'
    }
    It "uses agy's default at effort high when the full audit did, for a sensitive path" {
        $null = New-VerifyRepo '{ "sensitivePaths": ["src/*.cs"] }'
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Code | Should Be 0
        $r.Args | Should Match '--effort high'
        $r.Args | Should Not Match '--model'
        $r.Record.model | Should Be 'default model, effort high'
    }
    It 'takes the model -Model names when the change does not touch the security boundary' {
        $null = New-VerifyRepo '{ "sensitivePaths": ["tools/"] }'
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify', '-Model', 'gemini-4-carbon-medium') $VerifyPass
        $r.Args | Should Match '--model gemini-4-carbon-medium'
        $r.Record.modelReason | Should Be 'named with -Model'
    }
    It 'refuses, sending nothing, a -Model other than the full audit''s when the change touches the security boundary' {
        $null = New-VerifyRepo '{ "sensitivePaths": ["src/"] }' @('-Release', '-Model', 'gemini-4-carbon-high')
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify', '-Model', 'gemini-4-neon-high') $VerifyPass
        $r.Code | Should Not Be 0
        $r.Out | Should Match 'security boundary \(src/Main\.cs\), so a verify runs on the full audit''s model \(gemini-4-carbon-high\), not gemini-4-neon-high'
        $r.Out | Should Match '-OwnerApprovedVerifyModel'
        $r.Sent | Should BeNullOrEmpty
        $r.Record.mode | Should Be 'baseline'
    }
    It 'refuses a -Model on the security boundary when the full audit ran on agy''s default model' {
        $null = New-VerifyRepo '{ "sensitivePaths": ["src/"] }'
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify', '-Model', 'gemini-4-neon-high') $VerifyPass
        $r.Code | Should Not Be 0
        $r.Out | Should Match "full audit's model \(agy's default model at effort high\)"
        $r.Sent | Should BeNullOrEmpty
    }
    It 'takes the full audit''s own model named with -Model on the security boundary' {
        $null = New-VerifyRepo '{ "sensitivePaths": ["src/"] }' @('-Release', '-Model', 'gemini-4-carbon-high')
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify', '-Model', 'gemini-4-carbon-high') $VerifyPass
        $r.Code | Should Be 0
        $r.Args | Should Match '--model gemini-4-carbon-high'
        $r.Record.modelReason | Should Be 'named with -Model'
    }
    It 'takes another -Model on the security boundary with -OwnerApprovedVerifyModel, and records why' {
        $null = New-VerifyRepo '{ "sensitivePaths": ["src/"] }' @('-Release', '-Model', 'gemini-4-carbon-high')
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify', '-Model', 'gemini-4-neon-high', '-OwnerApprovedVerifyModel') $VerifyPass
        $r.Code | Should Be 0
        $r.Args | Should Match '--model gemini-4-neon-high'
        $r.Record.model | Should Be 'gemini-4-neon-high'
        $r.Record.modelReason | Should Match "on the Product Owner's word, in place of the full audit's model on the security boundary \(src/Main\.cs\)"
    }
    It 'reads the model of an older full audit from its report' {
        $full = New-VerifyRepo '{ "sensitivePaths": ["src/"] }' @('-Release', '-Model', 'gemini-4-carbon-high')
        # a record written before records named their model
        $j = Get-Content -LiteralPath ($full.Record.report -replace '\.md$', '.json') -Raw | ConvertFrom-Json
        $j.PSObject.Properties.Remove('model'); $j.PSObject.Properties.Remove('modelReason')
        Set-Content -LiteralPath ($full.Record.report -replace '\.md$', '.json') -Value ($j | ConvertTo-Json -Depth 4)
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Args | Should Match '--model gemini-4-carbon-high'
    }
    It 'notes every picture a full audit was shown, and a verify sends only those changed since' {
        $full = New-VerifyRepo
        $manifest = $full.Record.report -replace '\.md$', '.screenshots.sha256'
        [IO.File]::ReadAllText($manifest) | Should Be "$(Get-Hash (Join-Path $RunRepo 'docs/audit/screenshots/one.png'))  one.png`n"
        Add-RunFile 'docs/audit/screenshots/rendered/two.png' 'a new picture'
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Code | Should Be 0
        $r.Sent | Should Match 'screenshots.rendered.two\.png'
        $r.Sent | Should Match 'screenshots.INDEX\.md'
        $r.Sent | Should Not Match 'screenshots.one\.png'
        $r.Prompt | Should Match 'Screenshots: 1 images in the screenshots folder of the current folder, those changed since the full audit \(1 others unchanged\), with INDEX\.md'
        $r.Record.screenshots | Should Be 1
        $r.Record.screenshotsTotal | Should Be 2
        $r.Record.screenshotsChoice | Should Be 'changed since the full audit'
        Test-Path -LiteralPath ($r.Record.report -replace '\.md$', '.screenshots.sha256') | Should Be $false
    }
    It 'says when no picture changed' {
        $null = New-VerifyRepo
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Sent | Should Not Match 'one\.png'
        $r.Prompt | Should Match 'Screenshots: none changed since the full audit \(1 unchanged\)\.'
        $r.Record.screenshots | Should Be 0
    }
    It 'sends every picture when <Why>' -TestCases @(
        @{ Why = 'the full audit has no picture manifest'; After = { param($f) Remove-Item -LiteralPath ($f.Record.report -replace '\.md$', '.screenshots.sha256') }; Choice = 'all: the full audit has no picture manifest' }
        @{ Why = 'its manifest cannot be read'; After = { param($f) Set-Content -LiteralPath ($f.Record.report -replace '\.md$', '.screenshots.sha256') -Value 'one.png' }; Choice = "all: the full audit's picture manifest cannot be read" }
        @{ Why = 'the design spec changed'; After = { param($f) Add-RunFile 'DESIGN_SYSTEM.md' "# Design`n" }; Choice = 'all: the design spec or the shared design code changed' }
        @{ Why = 'the shared design code changed'; After = { param($f) Add-RunFile 'lib/sgc-shared/src/Sgc.Shell/Design/Colours.xaml' "<x/>`n" }; Choice = 'all: the design spec or the shared design code changed' }
    ) {
        param($Why, $After, $Choice)
        $full = New-VerifyRepo
        & $After $full
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Code | Should Be 0
        $r.Sent | Should Match 'screenshots.one\.png'
        $r.Prompt | Should Match 'Screenshots: 1 images in the screenshots folder of the current folder, with INDEX\.md'
        $r.Record.screenshots | Should Be 1
        $r.Record.screenshotsChoice | Should Be $Choice
    }
    It 'refuses, sending nothing, when <Why>' -TestCases @(
        @{ Why = 'there is no full audit'; Setup = { New-RunRepo; Add-RunFile 'src/Main.cs' "x`n" }; Says = 'No full release audit of an earlier commit' }
        @{ Why = 'the full audit is of this very commit'; Setup = { $null = New-VerifyRepo }; NoChange = $true; Says = 'No full release audit of an earlier commit' }
        @{ Why = 'the full audit report has changed'; Setup = { $f = New-VerifyRepo; Add-Content -LiteralPath $f.Record.report 'x'; Add-RunFile 'src/Main.cs' "modal`n" }; Says = 'has changed since it was written' }
        @{ Why = 'the sign-off does not count'; Setup = { $f = New-VerifyRepo; Set-SignOff $f.Record.report "Signed off: MAJOR 3`nReport SHA-256: $('0' * 64)`n"; Add-RunFile 'src/Main.cs' "modal`n" }; Says = 'sign-off .* does not count as written' }
        @{ Why = 'the change is past the limit'; Setup = { $null = New-VerifyRepo; 1..151 | ForEach-Object { Add-RunFile "many/f$_.txt" "x`n" } }; Says = '151 files .* past the limit of a verify' }
        @{ Why = 'a changed file has the name of a secret'; Setup = { $null = New-VerifyRepo; Add-RunFile 'keys/app.pfx' 'x' }; Says = 'looks like a secret file' }
        @{ Why = 'the change holds a token'; Setup = { $null = New-VerifyRepo; Add-RunFile 'src/Main.cs' "key: $Token`n" }; Says = 'Nothing was sent' }
    ) {
        param($Why, $Setup, $Says, $NoChange)
        & $Setup
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Code | Should Not Be 0
        $r.Sent | Should BeNullOrEmpty
        $r.Out | Should Match $Says
        $r.Out.Contains($Token) | Should Be $false
    }
    It 'passes the release gate <As> when <Why>' -TestCases @(
        @{ Why = 'the full audit''s sign-off still covers a finding'; As = 'SIGNED-OFF'; Body = $VerifyPass; Says = 'shows every BLOCKER and MAJOR of it fixed but MAJOR 3, signed off' }
        @{ Why = 'every finding of the full audit is fixed'; As = 'PASS'; Body = $VerifyPass.Replace('- BLOCKER 2: FIXED (Setup.cs)', "- BLOCKER 2: FIXED (Setup.cs)`n- MAJOR 3: FIXED (List.xaml)"); Says = 'shows every BLOCKER and MAJOR of it fixed\.' }
    ) {
        param($Why, $As, $Body, $Says)
        $null = New-VerifyRepo $GateRules
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $Body
        $r.Code | Should Be 0
        $att = Join-Path $TestDir 'attestation.json'
        Remove-Item -LiteralPath $att -ErrorAction SilentlyContinue
        $out = & pwsh -NoProfile -File (Join-Path $root 'tools/Test-ReleaseGate.ps1') -Repo $RunRepo -Stage Bump -AttestationFile $att 2>&1 | Out-String
        $LASTEXITCODE | Should Be 0
        $out | Should Match "Release gate: PASS .*$Says"
        $a = Get-Content -LiteralPath $att -Raw | ConvertFrom-Json
        $a.verdict | Should Be $As
        $a.audited | Should Be $r.Record.commit
    }
    It 'refuses at the release gate a verify that <Why>' -TestCases @(
        @{ Why = 'does not say a finding is fixed'; Body = "PASS`n`n## Earlier findings`n`n- BLOCKER 1: FIXED`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n"; Says = 'does not say whether BLOCKER 2' }
        @{ Why = 'finds a finding not fixed'; Body = $VerifyPass.Replace('BLOCKER 2: FIXED (Setup.cs)', 'BLOCKER 2: NOT FIXED (Setup.cs still opens it)'); Says = 'finds BLOCKER 2 .* not fixed' }
        @{ Why = 'follows a full audit whose report changed since'; Body = $VerifyPass; After = { param($f) Add-Content -LiteralPath $f.Record.report 'x' }; Says = 'has changed since it was written' }
        @{ Why = 'follows a full audit that is gone'; Body = $VerifyPass; After = { param($f) Remove-Item -LiteralPath ($f.Record.report -replace '\.md$', '.json') }; Says = 'is not on this PC' }
    ) {
        param($Why, $Body, $After, $Says)
        $full = New-VerifyRepo $GateRules
        Add-RunFile 'src/Main.cs' "modal`n"
        $null = Invoke-Runner @('-Release', '-Verify') $Body
        if ($After) { & $After $full }
        $out = & pwsh -NoProfile -File (Join-Path $root 'tools/Test-ReleaseGate.ps1') -Repo $RunRepo -Stage Bump 2>&1 | Out-String
        $LASTEXITCODE | Should Be 1
        $out | Should Match 'is a verify .*does not stand on a full release audit'
        $out | Should Match $Says
    }
    It 'refuses at the release gate a newer verify that <Why>, over an older full audit of the same commit that says PASS' -TestCases @(
        @{ Why = 'finds a finding not fixed'; Body = $VerifyPass.Replace('BLOCKER 2: FIXED (Setup.cs)', 'BLOCKER 2: NOT FIXED (Setup.cs still opens it)'); Says = 'finds BLOCKER 2 .* not fixed' }
        @{ Why = 'follows a full audit whose report changed since'; Body = $VerifyPass; After = { param($f) Add-Content -LiteralPath $f.Record.report 'x' }; Says = 'has changed since it was written' }
    ) {
        param($Why, $Body, $After, $Says)
        $full = New-VerifyRepo $GateRules
        Add-RunFile 'src/Main.cs' "modal`n"
        $pass = Invoke-Runner @('-Release')
        $pass.Record.verdict | Should Be 'PASS'
        $v = Invoke-Runner @('-Release', '-Verify') $Body
        $v.Record.commit | Should Be $pass.Record.commit
        $v.Record.base | Should Be $full.Record.commit
        if ($After) { & $After $full }
        $out = & pwsh -NoProfile -File (Join-Path $root 'tools/Test-ReleaseGate.ps1') -Repo $RunRepo -Stage Bump 2>&1 | Out-String
        $LASTEXITCODE | Should Be 1
        $out | Should Match 'The newest release audit covering .* is a verify .*does not stand on a full release audit'
        $out | Should Match $Says
    }
    It 'passes the release gate on a newer full audit that says PASS, over an older verify of the same commit that fails' {
        $null = New-VerifyRepo $GateRules
        Add-RunFile 'src/Main.cs' "modal`n"
        $null = Invoke-Runner @('-Release', '-Verify') $VerifyPass.Replace('BLOCKER 2: FIXED (Setup.cs)', 'BLOCKER 2: NOT FIXED (Setup.cs)')
        $pass = Invoke-Runner @('-Release')
        $out = & pwsh -NoProfile -File (Join-Path $root 'tools/Test-ReleaseGate.ps1') -Repo $RunRepo -Stage Bump 2>&1 | Out-String
        $LASTEXITCODE | Should Be 0
        $out | Should Match "Release gate: PASS .*the release audit $([regex]::Escape((Split-Path -Leaf $pass.Record.report))) says PASS and lists no BLOCKER or MAJOR\."
        $out | Should Not Match 'a verify'
    }
    It '<What> a version-only bump after a verify that <Why>' -TestCases @(
        @{ What = 'passes'; Why = 'stands on its full audit'; Body = $VerifyPass; Code = 0; Says = 'Release gate: PASS .*a verify of the change since the full release audit' }
        @{ What = 'refuses'; Why = 'finds a finding not fixed'; Body = $VerifyPass.Replace('BLOCKER 2: FIXED (Setup.cs)', 'BLOCKER 2: NOT FIXED (Setup.cs)'); Code = 1; Says = 'is a verify .*finds BLOCKER 2 .* not fixed' }
    ) {
        param($What, $Why, $Body, $Code, $Says)
        $null = New-VerifyRepo $GateRules
        Add-RunFile 'src/Main.cs' "modal`n"
        Add-RunFile 'version.txt' "v0.1.0`n"
        $v = Invoke-Runner @('-Release', '-Verify') $Body
        Add-RunFile 'version.txt' "v0.2.0`n"
        & git -C $RunRepo commit -q -am 'the bump'
        (& git -C $RunRepo rev-parse HEAD) | Should Not Be $v.Record.commit
        $out = & pwsh -NoProfile -File (Join-Path $root 'tools/Test-ReleaseGate.ps1') -Repo $RunRepo -Stage Build 2>&1 | Out-String
        $LASTEXITCODE | Should Be $Code
        $out | Should Match $Says
    }
    It 'refuses at the release gate a verify when a newer full audit of a later earlier commit lists a BLOCKER' {
        $full = New-VerifyRepo $GateRules
        Add-RunFile 'src/Other.cs' "other`n"
        & git -C $RunRepo add -A; & git -C $RunRepo commit -q -m 'a later commit'
        $middle = ((& git -C $RunRepo rev-parse HEAD) | Out-String).Trim()
        Add-RunFile 'src/Main.cs' "modal`n"
        $v = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $v.Record.base | Should Be $full.Record.commit
        $branch = ((& git -C $RunRepo rev-parse --abbrev-ref HEAD) | Out-String).Trim()
        & git -C $RunRepo checkout -q $middle
        $newer = Invoke-Runner @('-Release') $FailBody
        $newer.Record.commit | Should Be $middle
        & git -C $RunRepo checkout -q $branch
        $out = & pwsh -NoProfile -File (Join-Path $root 'tools/Test-ReleaseGate.ps1') -Repo $RunRepo -Stage Bump 2>&1 | Out-String
        $LASTEXITCODE | Should Be 1
        $out | Should Match "is a verify .*not the newest full release audit of an earlier commit on this PC \($([regex]::Escape((Split-Path -Leaf $newer.Record.report)))"
    }
    It 'refuses, sending nothing, a verify whose only full audit is of a commit at or before a release tag' {
        $null = New-VerifyRepo $GateRules
        & git -C $RunRepo tag 'v0.9.0'
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Code | Should Not Be 0
        $r.Sent | Should BeNullOrEmpty
        $r.Out | Should Match 'No full release audit of an earlier commit on this line of history, since the last release tag'
    }
    It 'finds, from a worktree, the full audit in the main checkout, as the gate does' {
        $full = New-VerifyRepo $GateRules
        $wt = Join-Path $RunDir 'wt/App'
        & git -C $RunRepo worktree add -q -b fix $wt 2>$null
        $RunRepo = $wt   # Invoke-Runner reads it from here
        Add-RunFile 'src/Main.cs' "modal`n"
        $r = Invoke-Runner @('-Release', '-Verify') $VerifyPass
        $r.Code | Should Be 0
        $r.Record.mode | Should Be 'verify'
        $r.Record.base | Should Be $full.Record.commit
        $r.Out | Should Match 'The release gate takes this verify'
        $out = & pwsh -NoProfile -File (Join-Path $root 'tools/Test-ReleaseGate.ps1') -Repo $wt -Stage Bump 2>&1 | Out-String
        $LASTEXITCODE | Should Be 0
        $out | Should Match 'Release gate: PASS .*a verify of the change since the full release audit'
    }
    It 'refuses <Flags>' -TestCases @(
        @{ Flags = '-Verify without -Release'; More = @('-Verify'); Says = 'use -Verify with -Release' }
        @{ Flags = '-Verify with -Baseline'; More = @('-Release', '-Verify', '-Baseline'); Says = 'use -Verify without -Baseline' }
    ) {
        param($Flags, $More, $Says)
        New-RunRepo
        $r = Invoke-Runner $More
        $r.Code | Should Not Be 0
        $r.Sent | Should BeNullOrEmpty
        $r.Out | Should Match $Says
    }
}

Remove-Item -LiteralPath $TestDir -Recurse -Force -ErrorAction SilentlyContinue
