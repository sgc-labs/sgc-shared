# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# AuditSignOff.Tests.ps1 - Pester tests of tools\SgcAudit.psm1: the verdict of an audit report, the reading of its findings, and
# whether a release audit may pass (what tools\Test-ReleaseGate.ps1 asks of it): a PASS whose report lists no BLOCKER or MAJOR,
# or a report whose BLOCKER and MAJOR findings the Product Owner's sign-off (<report>.approved.md) all names, whatever its
# verdict. Every refusal is tested beside the pass. Made-up reports in the formats
# agy really writes (docs\audit\agy-audit-prompt.md), in a temporary folder.
# The last part runs tools\Invoke-AgyAudit.ps1 itself with a stand-in agy: what looks like a secret is never sent, and with
# -UseApiKey (tools\AgyKey.psm1) a made-up key reaches only the stand-in's environment, never a file, its arguments or the record.
# Outside the temporary folder, those tests add a made-up key to this user's Credential Manager (SGC-Test-Gemini-<random>) and
# delete it again; the runner's settings folders are made in the temporary folder (-KeySettingsRoot), and its own place for
# them (%LOCALAPPDATA%\SGC Labs\agy-key) and this user's agy settings.json (~\.gemini\antigravity-cli\settings.json) are only
# read, to show they are left as they were; a test of the time limit starts PowerShell 7 and PING.EXE and ends them again.
# Every process a test ends is one it started, matched by its id and its start time. No real agy is run.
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

# The audit runner, in PowerShell 7 on a throwaway repository, with a stand-in agy first on the PATH that only notes that it was started and what it was given.
$runner = Join-Path (Split-Path -Parent $module) 'Invoke-AgyAudit.ps1'
$RunDir = Join-Path $TestDir 'runner'
$RunRepo = Join-Path $RunDir 'App'
$AgyLog = Join-Path $RunDir 'agy.log'
$AgyEnvLog = Join-Path $RunDir 'agy-env.log'
$AgyModelsLog = Join-Path $RunDir 'agy-models.log'
$AgyHomeDir = Join-Path $RunDir 'agy-home'
function New-RunRepo {
    Remove-Item -LiteralPath $RunDir -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path (Join-Path $RunDir 'bin'), $RunRepo, (Join-Path $AgyHomeDir 'antigravity-cli') | Out-Null
    # a stand-in for agy's own folder, with a settings.json like this PC's: reading files in one folder allowed, nothing more
    [IO.File]::WriteAllText((Join-Path $AgyHomeDir 'antigravity-cli\settings.json'), '{"permissions":{"allow":["read_file(/Users/someone/agy-scratch)"]},"trustedWorkspaces":[]}')
    # the stand-in for agy: `models` lists two models and notes the key and the settings file it was given; a run notes the
    # files it sees, the key and its arguments. SGC_TEST_AGY_LEAK makes it put the key somewhere it must never be. Like agy,
    # it writes to its --log-file how it signed in: with the key when the key and a settings file naming the gemini provider
    # are given, unless SGC_TEST_AGY_AUTH says this step (models or run) signs in with the keyring after all.
    [IO.File]::WriteAllText((Join-Path $RunDir 'bin\agy.ps1'), @'
if ($args -contains '--version') { 'stand-in'; exit 0 }
$seen = if ($env:GEMINI_API_KEY) { $env:GEMINI_API_KEY } else { '(none)' }
$i = [array]::IndexOf($args, '--settings')
$l = [array]::IndexOf($args, '--log-file')
$step = if ($args -contains 'models') { 'models' } else { 'run' }
if ($env:SGC_TEST_AGY_HANG -eq $step) {
    # never ends: starts a program of its own that holds agy's output open, notes both process ids with their start times, and waits
    if ($step -eq 'run') { [IO.File]::WriteAllText((Join-Path (Get-Location) 'notes.txt'), "env: GEMINI_API_KEY=$env:GEMINI_API_KEY") }
    $psi = New-Object Diagnostics.ProcessStartInfo((Join-Path ([Environment]::SystemDirectory) 'PING.EXE'), '-n 600 127.0.0.1')
    $psi.UseShellExecute = $false
    $g = [Diagnostics.Process]::Start($psi)
    $me = [Diagnostics.Process]::GetCurrentProcess()
    [IO.File]::WriteAllText($env:SGC_TEST_AGY_PIDS, "$PID $($me.StartTime.ToFileTimeUtc()) $($g.Id) $($g.StartTime.ToFileTimeUtc())")
    Start-Sleep -Seconds 600
    exit 0
}
if ($l -ge 0) {
    $provider = ($i -ge 0) -and (Test-Path -LiteralPath $args[$i + 1]) -and ([IO.File]::ReadAllText($args[$i + 1]) -match '"modelProvider":"gemini"')
    $via = if ($env:GEMINI_API_KEY -and $provider -and $env:SGC_TEST_AGY_AUTH -ne $step) { 'gemini_api_key' } else { 'keyring' }
    $line = "I1219 cli.go:1] ChainedAuth: authenticated via $via (effective: $via)"
    if ($env:SGC_TEST_AGY_LEAK -eq 'log' -and $step -eq 'run') { $line += " key=$env:GEMINI_API_KEY" }
    [IO.File]::WriteAllText($args[$l + 1], "I1219 cli.go:1] starting`n$line`n")
}
if ($args -contains 'models') {
    $s = if ($i -ge 0) { $args[$i + 1] } else { '' }
    $text = if ($s -and (Test-Path -LiteralPath $s)) { [IO.File]::ReadAllText($s) } else { '(no file)' }
    [IO.File]::WriteAllText($env:SGC_TEST_AGY_MODELS, "KEY<$seen>`nPATH<$s>`nSETTINGS<$text>")
    "gemini-test-high`tGemini Test (High)"
    "gemini-test-low`tGemini Test (Low)"
    if ($env:SGC_TEST_AGY_LEAK -eq 'models') { "key: $env:GEMINI_API_KEY" }
    exit 0
}
[IO.File]::WriteAllText($env:SGC_TEST_AGY_LOG, ((Get-ChildItem -Recurse -File -Force -Name) -join "`n"))
[IO.File]::WriteAllText($env:SGC_TEST_AGY_ENV, ("KEY<$seen>`n" + ($args -join "`n")))
"PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings"
$brain = Join-Path $env:SGC_TEST_AGY_HOME 'antigravity-cli\brain\one'
switch ($env:SGC_TEST_AGY_LEAK) {
    'output' { [Console]::Error.WriteLine("seen: $env:GEMINI_API_KEY") }
    'run' { [IO.File]::WriteAllText((Join-Path (Get-Location) 'notes.txt'), "env: GEMINI_API_KEY=$env:GEMINI_API_KEY") }
    'home' { New-Item -ItemType Directory -Force $brain | Out-Null; [IO.File]::WriteAllText((Join-Path $brain 'transcript.jsonl'), "{`"text`":`"$env:GEMINI_API_KEY`"}") }
    'home16' { New-Item -ItemType Directory -Force $brain | Out-Null; [IO.File]::WriteAllText((Join-Path $brain 'chat.db'), "x$env:GEMINI_API_KEY", [Text.Encoding]::Unicode) }
    'settings' { [IO.File]::WriteAllText((Join-Path $env:SGC_TEST_AGY_HOME 'antigravity-cli\settings.json'), "{`"apiKey`":`"$env:GEMINI_API_KEY`"}") }
    'unchecked' {
        # what this user may not read (as a file another program holds open) or look in, so cannot be checked: in agy's
        # folder a file and a folder; in the run folder a file that can still be deleted (reading its data denied, nothing
        # else); in the settings folder one that cannot (all reading denied)
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        New-Item -ItemType Directory -Force $brain | Out-Null
        $held = Join-Path $brain 'held.db'
        [IO.File]::WriteAllText($held, 'nothing secret')
        & icacls $held /deny "*${sid}:(R)" | Out-Null
        $shut = Join-Path $env:SGC_TEST_AGY_HOME 'antigravity-cli\brain\shut'
        New-Item -ItemType Directory -Force $shut | Out-Null
        [IO.File]::WriteAllText((Join-Path $shut 'inner.txt'), 'nothing secret')
        & icacls $shut /deny "*${sid}:(RD)" | Out-Null
        $gone = Join-Path (Get-Location) 'gone.db'
        [IO.File]::WriteAllText($gone, 'nothing secret')
        & icacls $gone /deny "*${sid}:(RD)" | Out-Null
        $stuck = Join-Path (Split-Path -Parent $args[$i + 1]) 'stuck.db'
        [IO.File]::WriteAllText($stuck, 'nothing secret')
        & icacls $stuck /deny "*${sid}:(R)" | Out-Null
    }
}
exit 0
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
$AgyPids = Join-Path $RunDir 'agy-pids.txt'
# The processes a stand-in agy that never ends noted ("agy its-start its-program its-start": ids and start times), of those
# still running after a few seconds' grace; each is then ended, being this test's own. A process counts only when its id and
# its start time both match, so one that has ended and whose id Windows has given to another program is never touched.
function Get-AgyLeftRunning([string]$PidFile) {
    if (-not (Test-Path -LiteralPath $PidFile)) { return 'no process ids were noted' }
    $noted = @([IO.File]::ReadAllText($PidFile).Trim() -split ' ')
    if ($noted.Count % 2) { return "the process ids were not noted in pairs: $($noted -join ' ')" }
    function Get-Ours {
        for ($n = 0; $n -lt $noted.Count; $n += 2) {
            $p = Get-Process -Id ([int]$noted[$n]) -ErrorAction SilentlyContinue
            $start = $null
            if ($p) { try { $start = $p.StartTime.ToFileTimeUtc() } catch { } }
            if ($null -ne $start -and [string]$start -eq $noted[$n + 1]) { $p }
        }
    }
    $until = (Get-Date).AddSeconds(5)
    do {
        $alive = @(Get-Ours)
        if (-not $alive.Count) { return }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $until)
    $alive = @(Get-Ours)
    foreach ($p in $alive) { try { $p.Kill() } catch { } }
    "still running: $(@($alive | ForEach-Object Id) -join ' ')"
}
# Where a key run's settings folders are made in the tests (-KeySettingsRoot), and what is in it: nothing, after every run
$KeyRoot = Join-Path $RunDir 'key-settings'
function Get-KeySettingsLeft { @(Get-ChildItem -LiteralPath $KeyRoot -Force -ErrorAction SilentlyContinue | ForEach-Object Name) -join ',' }
# The runner's own settings folder in this user's local app data, as it stands: the tests add nothing there
$RealKeyRoot = Join-Path (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SGC Labs') 'agy-key'
function Get-RealKeyRootState { "$(Test-Path -LiteralPath $RealKeyRoot): " + (@(Get-ChildItem -LiteralPath $RealKeyRoot -Force -ErrorAction SilentlyContinue | ForEach-Object Name) -join ',') }
# Stands in for Ctrl+C: runs the runner in a PowerShell of its own, stops it (as Ctrl+C does) once the stand-in agy has
# noted its process ids, then writes what the runner wrote, and the runner's state
$StopDriver = Join-Path $RunDir 'stop-runner.ps1'
$StopDriverText = @'
$runner = $args[0]; $pidFile = $args[1]; $rest = @($args | Select-Object -Skip 2)
$quoted = foreach ($a in $rest) { if ($a -match '^-[A-Za-z]+$') { $a } else { "'" + $a.Replace("'", "''") + "'" } }
$ps = [powershell]::Create().AddScript("& '" + $runner.Replace("'", "''") + "' " + ($quoted -join ' '))
$handle = $ps.BeginInvoke()
$until = (Get-Date).AddSeconds(90)
while (-not (Test-Path -LiteralPath $pidFile) -and (Get-Date) -lt $until -and -not $handle.IsCompleted) { Start-Sleep -Milliseconds 100 }
Start-Sleep -Milliseconds 500
$ps.Stop()
foreach ($i in $ps.Streams.Information) { [string]$i.MessageData }
foreach ($e in $ps.Streams.Error) { [string]$e }
"STATE<$($ps.InvocationStateInfo.State)>"
'@
function Invoke-Runner([string[]]$More = @('-Baseline'), [string]$Leak, [string]$Auth, [string]$Hang, [switch]$Stop) {
    $ErrorActionPreference = 'Continue'
    & git -C $RunRepo add -A; & git -C $RunRepo commit -q -m 'a commit'
    if ($script:After) { & $script:After }
    $savedPath = $env:Path
    $env:SGC_TEST_AGY_LOG = $AgyLog; $env:SGC_TEST_AGY_ENV = $AgyEnvLog; $env:SGC_TEST_AGY_MODELS = $AgyModelsLog
    $env:SGC_TEST_AGY_HOME = $AgyHomeDir; $env:SGC_TEST_AGY_LEAK = $Leak; $env:SGC_TEST_AGY_AUTH = $Auth
    $env:SGC_TEST_AGY_HANG = $Hang; $env:SGC_TEST_AGY_PIDS = $AgyPids
    $env:Path = (Join-Path $RunDir 'bin') + ';' + $env:Path
    $runArgs = @('-Repo', $RunRepo, '-Scratch', (Join-Path $RunDir 'scratch')) + $More
    try {
        if ($Stop) { [IO.File]::WriteAllText($StopDriver, $StopDriverText); $out = @(& pwsh -NoProfile -File $StopDriver $runner $AgyPids @runArgs 2>&1 | ForEach-Object { [string]$_ }) -join "`n" }
        else { $out = @(& pwsh -NoProfile -File $runner @runArgs 2>&1 | ForEach-Object { [string]$_ }) -join "`n" }
    }
    finally {
        $env:Path = $savedPath; $env:SGC_TEST_AGY_LOG = $null; $env:SGC_TEST_AGY_ENV = $null; $env:SGC_TEST_AGY_MODELS = $null
        $env:SGC_TEST_AGY_HOME = $null; $env:SGC_TEST_AGY_LEAK = $null; $env:SGC_TEST_AGY_AUTH = $null; $script:After = $null
        $env:SGC_TEST_AGY_HANG = $null; $env:SGC_TEST_AGY_PIDS = $null
    }
    $code = $LASTEXITCODE
    $out = $out -replace '\x1b\[[0-9;]*m', '' -replace '\r?\n\s*\|\s*', ' '   # PowerShell 7 colours an error and folds it over several lines
    $reports = Join-Path $RunRepo 'docs\audit\reports'
    $md = @(Get-ChildItem -LiteralPath $reports -Filter '*.md' -File -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1)
    [pscustomobject]@{
        Code = $code; Out = $out; Sent = $(if (Test-Path -LiteralPath $AgyLog) { [IO.File]::ReadAllText($AgyLog) })
        Agy = $(if (Test-Path -LiteralPath $AgyEnvLog) { [IO.File]::ReadAllText($AgyEnvLog) })
        Models = $(if (Test-Path -LiteralPath $AgyModelsLog) { [IO.File]::ReadAllText($AgyModelsLog) })
        Report = $(if ($md.Count) { [IO.File]::ReadAllText($md[0].FullName) })
        Record = $(if ($md.Count -and (Test-Path -LiteralPath ($md[0].FullName -replace '\.md$', '.json'))) { [IO.File]::ReadAllText(($md[0].FullName -replace '\.md$', '.json')) })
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

# -UseApiKey (tools\AgyKey.psm1): a made-up key in a temporary generic credential of this user (cmdkey, deleted again), never a
# real key, and stand-ins for agy that only note what they were given; agy itself is never started. The made-up key is not in
# the form of a Google key, so the secret test above would not catch it by its form: the tests show it never reaches a file.
$FakeKey = 'fake-test-key-not-real-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$KeyTarget = 'SGC-Test-Gemini-' + [guid]::NewGuid().ToString('N')
$SettingsFile = Join-Path $HOME '.gemini\antigravity-cli\settings.json'
function Get-SettingsHash { if (Test-Path -LiteralPath $SettingsFile) { Get-Hash $SettingsFile } else { 'none' } }
# A console program in C# that writes each argument it was given and the GEMINI_API_KEY it sees, then echoes the key on stderr.
$FakeAgySource = @'
using System;
using System.IO;
using System.Text;
public static class FakeAgy
{
    public static int Main(string[] args)
    {
        string k = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        StringBuilder sb = new StringBuilder();
        sb.Append("KEY<" + (k ?? "(none)") + ">\n");
        foreach (string a in args) sb.Append("ARG<" + a + ">\n");
        File.WriteAllText(Environment.GetEnvironmentVariable("SGC_TEST_AGY_ENV"), sb.ToString(), new UTF8Encoding(false));
        Console.Out.WriteLine("PASS");
        Console.Error.WriteLine("seen: " + (k ?? ""));
        return 3;
    }
}
'@

Describe 'AgyKey.psm1 in Windows PowerShell 5.1' {
    Import-Module (Join-Path $root 'tools\AgyKey.psm1') -Force
    $fakeExe = Join-Path $TestDir 'fake-agy.exe'
    $envLog = Join-Path $TestDir 'fake-agy-env.log'
    New-Item -ItemType Directory -Force -Path $TestDir | Out-Null
    Add-Type -TypeDefinition $FakeAgySource -Language CSharp -OutputAssembly $fakeExe -OutputType ConsoleApplication

    It 'runs in Windows PowerShell 5.1 here' {
        $PSVersionTable.PSVersion.Major | Should Be 5
    }
    It 'reads a generic credential and returns nothing for a missing one' {
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try {
            Get-AgyApiKey -Target $KeyTarget | Should BeExactly $FakeKey
            Get-AgyApiKey -Target ($KeyTarget + '-missing') | Should BeNullOrEmpty
        } finally { & cmdkey "/delete:$KeyTarget" | Out-Null }
    }
    It 'gives the key to agy alone, never on its command line, and hands every argument over unchanged' {
        $savedKey = $env:GEMINI_API_KEY; $savedLog = $env:SGC_TEST_AGY_ENV
        $env:GEMINI_API_KEY = 'the-parent-value'; $env:SGC_TEST_AGY_ENV = $envLog
        $odd = @('--settings', '{"modelProvider":"gemini"}', 'two words', 'a "quoted" word', 'ends in a slash ' + [char]92, ([char]92 + [char]92 + '"x'), '', "line one`nline two")
        try { $r = Invoke-AgyProcess -FilePath $fakeExe -ArgumentList $odd -WorkingDirectory $TestDir -ApiKey $FakeKey }
        finally { $after = $env:GEMINI_API_KEY; $env:GEMINI_API_KEY = $savedKey; $env:SGC_TEST_AGY_ENV = $savedLog }
        $after | Should BeExactly 'the-parent-value'
        $seen = [IO.File]::ReadAllText($envLog)
        $seen | Should Match ([regex]::Escape("KEY<$FakeKey>"))
        $expected = "KEY<$FakeKey>`n" + (($odd | ForEach-Object { "ARG<$_>" }) -join "`n") + "`n"
        $seen | Should BeExactly $expected
        ($seen -split "`n" | Where-Object { $_ -like 'ARG<*' }) -join "`n" | Should Not Match ([regex]::Escape($FakeKey))
        $r.ExitCode | Should Be 3
        $r.TimedOut | Should Be $false
        $r.Output[0] | Should BeExactly 'PASS'
        ($r.Output -join "`n") | Should Not Match ([regex]::Escape($FakeKey))
        ($r.Output -join "`n") | Should Match 'seen: \[the API key, removed\]'
        $r.KeyInOutput | Should Be $true
    }
    It 'gives agy no GEMINI_API_KEY without a key, even when this process has one' {
        $savedKey = $env:GEMINI_API_KEY; $savedLog = $env:SGC_TEST_AGY_ENV
        $env:GEMINI_API_KEY = 'the-parent-value'; $env:SGC_TEST_AGY_ENV = $envLog
        try { $r = Invoke-AgyProcess -FilePath $fakeExe -ArgumentList @('-p', 'hello') -WorkingDirectory $TestDir }
        finally { $after = $env:GEMINI_API_KEY; $env:GEMINI_API_KEY = $savedKey; $env:SGC_TEST_AGY_ENV = $savedLog }
        $after | Should BeExactly 'the-parent-value'
        [IO.File]::ReadAllText($envLog) | Should BeExactly "KEY<(none)>`nARG<-p>`nARG<hello>`n"
        $r.KeyInOutput | Should Be $false
    }
    It 'with the key, leaves agy no other way to sign in, no other folder and no self-update; without it, changes nothing else' {
        $names = @('GOOGLE_API_KEY', 'AGY_ADC_AUTH', 'GOOGLE_APPLICATION_CREDENTIALS', 'GEMINI_HOME', 'ANTIGRAVITY_APP_DATA_DIR')
        $probe = Join-Path $TestDir 'env-probe.ps1'
        [IO.File]::WriteAllText($probe, ('foreach ($n in ''' + ($names -join ''',''') + ''') { "$n=" + [bool][Environment]::GetEnvironmentVariable($n) }; "UPDATE=" + $env:AGY_CLI_DISABLE_AUTO_UPDATE'))
        $saved = @{}; foreach ($n in $names) { $saved[$n] = [Environment]::GetEnvironmentVariable($n); [Environment]::SetEnvironmentVariable($n, 'a-made-up-value') }
        $savedUpdate = $env:AGY_CLI_DISABLE_AUTO_UPDATE; $env:AGY_CLI_DISABLE_AUTO_UPDATE = $null
        try {
            $with = Invoke-AgyProcess -FilePath $probe -WorkingDirectory $TestDir -ApiKey $FakeKey
            $without = Invoke-AgyProcess -FilePath $probe -WorkingDirectory $TestDir
            $parent = @($names | ForEach-Object { [Environment]::GetEnvironmentVariable($_) })
            $parentUpdate = $env:AGY_CLI_DISABLE_AUTO_UPDATE
        } finally { foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $saved[$n]) }; $env:AGY_CLI_DISABLE_AUTO_UPDATE = $savedUpdate }
        ($with.Output | Where-Object { $_ }) -join ',' | Should BeExactly ((@($names | ForEach-Object { "$_=False" }) + 'UPDATE=true') -join ',')
        ($without.Output | Where-Object { $_ }) -join ',' | Should BeExactly ((@($names | ForEach-Object { "$_=True" }) + 'UPDATE=') -join ',')
        ($parent | Sort-Object -Unique) | Should BeExactly 'a-made-up-value'
        $parentUpdate | Should BeNullOrEmpty
    }

    $readOnly =@('--mode', 'plan', '--print-timeout', '60s', '--no-server', '--settings', 'C:\s.json', '--model', 'm', '-p', 'the prompt')
    $guardSettings = Join-Path $TestDir 'agy-settings.json'
    It 'lets agy have the key only read-only: <What>' -TestCases @(
        @{ What = 'plan mode and settings that allow reading files'; ArgList = $readOnly; Settings = '{"permissions":{"allow":["read_file(/a)"],"deny":["run_command(*)"]}}'; Says = '' }
        @{ What = 'no settings.json'; ArgList = $readOnly; Settings = $null; Says = '' }
        @{ What = 'settings with no permissions'; ArgList = $readOnly; Settings = '{"trustedWorkspaces":[]}'; Says = '' }
        @{ What = 'a prompt that names a switch'; ArgList = @('--no-server', '--mode', 'plan', '-p', '--mode'); Settings = $null; Says = '' }
        @{ What = 'a shared session'; ArgList = @('--mode', 'plan', '--no-server', '--server', '-p', 'x'); Settings = $null; Says = 'shared or remote session, which may be signed in another way \(--server\)' }
        @{ What = 'remote control'; ArgList = @('--mode', 'plan', '--no-server', '--remote-control', '-p', 'x'); Settings = $null; Says = 'shared or remote session.*\(--remote-control\)' }
        @{ What = 'remote agents'; ArgList = @('--mode', 'plan', '--no-server', '--remote-agent', '-p', 'x'); Settings = $null; Says = 'shared or remote session.*\(--remote-agent\)' }
        @{ What = 'no --no-server'; ArgList = @('--mode', 'plan', '-p', 'x'); Settings = $null; Says = 'not run on its own \(--no-server\)' }
        @{ What = 'no mode'; ArgList = @('--model', 'm', '-p', 'x'); Settings = $null; Says = 'not run in read-only plan mode' }
        @{ What = 'auto mode'; ArgList = @('--mode', 'auto', '-p', 'x'); Settings = $null; Says = 'not run in read-only plan mode' }
        @{ What = 'two modes'; ArgList = @('--mode', 'plan', '--mode=accept-edits', '-p', 'x'); Settings = $null; Says = 'not run in read-only plan mode' }
        @{ What = 'approving its own tools'; ArgList = @('--mode', 'plan', '--dangerously-skip-permissions', '-p', 'x'); Settings = $null; Says = 'approve its own tool use' }
        @{ What = 'settings that allow a command'; ArgList = $readOnly; Settings = '{"permissions":{"allow":["read_file(/a)","run_command(*)"]}}'; Says = 'allows a tool other than reading files \(run_command\(\*\)\)' }
        @{ What = 'an unknown permission setting'; ArgList = $readOnly; Settings = '{"permissions":{"defaultMode":"auto"}}'; Says = 'does not know \(permissions\.defaultMode\)' }
        @{ What = 'unreadable settings'; ArgList = $readOnly; Settings = '{not json'; Says = 'could not be read' }
    ) {
        param($What, $ArgList, $Settings, $Says)
        Remove-Item -LiteralPath $guardSettings -Force -ErrorAction SilentlyContinue
        if ($null -ne $Settings) { [IO.File]::WriteAllText($guardSettings, $Settings) }
        $why = @(Test-AgyKeyModeSafe -ArgumentList $ArgList -SettingsPath $guardSettings) -join ' | '
        if ($Says) { $why | Should Match $Says } else { $why | Should BeNullOrEmpty }
    }
    It 'finds the key in files written since a time, as UTF-8 or UTF-16, and names only the files' {
        $dir = Join-Path $TestDir 'key-copies'
        New-Item -ItemType Directory -Force -Path (Join-Path $dir 'sub') | Out-Null
        [IO.File]::WriteAllText((Join-Path $dir 'clean.txt'), 'nothing here')
        [IO.File]::WriteAllText((Join-Path $dir 'sub\a.jsonl'), "{`"k`":`"$FakeKey`"}")
        [IO.File]::WriteAllText((Join-Path $dir 'sub\b.db'), "x$FakeKey", [Text.Encoding]::Unicode)
        [IO.File]::WriteAllText((Join-Path $dir 'old.txt'), $FakeKey)
        (Get-Item -LiteralPath (Join-Path $dir 'old.txt')).LastWriteTime = (Get-Date).AddDays(-1)
        $found = @(Find-AgyKeyCopy -ApiKey $FakeKey -Path @($dir, (Join-Path $TestDir 'not-there')) -Since (Get-Date).AddHours(-1) | ForEach-Object { (Split-Path -Leaf $_.Path) + '=' + $_.Result } | Sort-Object)
        $found -join ', ' | Should BeExactly 'a.jsonl=key, b.db=key'
        @(Find-AgyKeyCopy -ApiKey $FakeKey -Path @($dir)).Count | Should Be 3
        @(Find-AgyKeyCopy -ApiKey 'another-made-up-key' -Path @($dir)).Count | Should Be 0
    }
    It 'names a file it cannot open as not checked, never as a copy of the key, and changes nothing in it' {
        $dir = Join-Path $TestDir 'key-held'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $held = Join-Path $dir 'held.db'
        [IO.File]::WriteAllText($held, $FakeKey)
        $fs = [IO.File]::Open($held, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        try { $found = @(Find-AgyKeyCopy -ApiKey $FakeKey -Path @($dir)) } finally { $fs.Dispose() }
        $found.Count | Should Be 1
        $found[0].Path | Should BeExactly $held
        $found[0].Result | Should BeExactly 'unreadable'
        [IO.File]::ReadAllText($held) | Should BeExactly $FakeKey
        @(Find-AgyKeyCopy -ApiKey $FakeKey -Path @($dir))[0].Result | Should BeExactly 'key'
    }
    It 'names a folder it cannot look in as not looked in, whatever its age, and changes nothing in it' {
        $dir = Join-Path $TestDir 'key-shut'
        $shut = Join-Path $dir 'shut'
        New-Item -ItemType Directory -Force -Path $shut | Out-Null
        [IO.File]::WriteAllText((Join-Path $shut 'inner.txt'), $FakeKey)
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        & icacls $shut /deny "*${sid}:(RD)" | Out-Null
        try { $found = @(Find-AgyKeyCopy -ApiKey $FakeKey -Path @($dir) -Since (Get-Date).AddDays(1)) }
        finally { & icacls $shut /remove:d "*$sid" | Out-Null }
        $found.Count | Should Be 1
        $found[0].Path | Should BeExactly $shut
        $found[0].Result | Should BeExactly 'unlisted'
        [IO.File]::ReadAllText((Join-Path $shut 'inner.txt')) | Should BeExactly $FakeKey
        @(Find-AgyKeyCopy -ApiKey $FakeKey -Path @($dir))[0].Result | Should BeExactly 'key'
    }
    It 'ends agy, and every process it started, at the time limit, <How>' -TestCases @(
        @{ How = 'in a job'; NoJob = $false; Seven = $false }
        @{ How = 'without a job (by its process tree, taskkill)'; NoJob = $true; Seven = $false }
        @{ How = 'without a job, in PowerShell 7 (by its process tree, Process.Kill)'; NoJob = $true; Seven = $true }
    ) {
        param($How, $NoJob, $Seven)
        $probe = Join-Path $TestDir 'hang-probe.ps1'
        $pids = Join-Path $TestDir 'hang-pids.txt'
        Remove-Item -LiteralPath $pids -Force -ErrorAction SilentlyContinue
        # starts a program that holds its output open, notes both process ids with their start times, and never ends
        [IO.File]::WriteAllText($probe, @'
$psi = New-Object Diagnostics.ProcessStartInfo((Join-Path ([Environment]::SystemDirectory) 'PING.EXE'), '-n 600 127.0.0.1')
$psi.UseShellExecute = $false
$g = [Diagnostics.Process]::Start($psi)
$me = [Diagnostics.Process]::GetCurrentProcess()
[IO.File]::WriteAllText($args[0], "$PID $($me.StartTime.ToFileTimeUtc()) $($g.Id) $($g.StartTime.ToFileTimeUtc())")
'started'
Start-Sleep -Seconds 600
'@)
        $clock = [Diagnostics.Stopwatch]::StartNew()
        try {
            if ($Seven) {
                # the same call from PowerShell 7, where the probe also runs in PowerShell 7
                $driver = Join-Path $TestDir 'hang-driver.ps1'
                [IO.File]::WriteAllText($driver, @'
param($Module, $Probe, $Pids, $Dir)
Import-Module $Module -Force
$r = Invoke-AgyProcess -FilePath $Probe -ArgumentList @($Pids) -WorkingDirectory $Dir -TimeoutSeconds 5 -NoJob
"SEVEN=$($PSVersionTable.PSVersion.Major)"; "TIMEDOUT=$($r.TimedOut)"; "EXIT=$($r.ExitCode)"; "STARTED=$($r.Output -contains 'started')"
'@)
                $o = @(& pwsh -NoProfile -File $driver (Join-Path $root 'tools\AgyKey.psm1') $probe $pids $TestDir 2>&1 | ForEach-Object { [string]$_ })
                $o -contains 'SEVEN=7' | Should Be $true
                $r = [pscustomobject]@{ TimedOut = $o -contains 'TIMEDOUT=True'; ExitCode = $(if ($o -contains 'EXIT=-1') { -1 } else { $o -join ' ' }); Output = $(if ($o -contains 'STARTED=True') { 'started' }) }
            } else { $r = Invoke-AgyProcess -FilePath $probe -ArgumentList @($pids) -WorkingDirectory $TestDir -TimeoutSeconds 5 -NoJob:$NoJob }
        } finally { $clock.Stop(); $left = Get-AgyLeftRunning $pids }
        $left | Should BeNullOrEmpty
        $r.TimedOut | Should Be $true
        $r.ExitCode | Should Be -1
        $r.Output -contains 'started' | Should Be $true
        $clock.Elapsed.TotalSeconds | Should BeLessThan 30
    }
    It 'counts and ends a noted process only when its start time matches too' {
        $pids = Join-Path $TestDir 'match-pids.txt'
        $psi = New-Object Diagnostics.ProcessStartInfo((Join-Path ([Environment]::SystemDirectory) 'PING.EXE'), '-n 600 127.0.0.1')
        $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true; $psi.RedirectStandardOutput = $true
        $g = [Diagnostics.Process]::Start($psi)
        $id = $g.Id
        try {
            # the same id with another start time: as if Windows had given the id to another program
            [IO.File]::WriteAllText($pids, "$($g.Id) $($g.StartTime.ToFileTimeUtc() - 1)")
            $wrong = Get-AgyLeftRunning $pids
            $g.HasExited | Should Be $false
            [IO.File]::WriteAllText($pids, "$($g.Id) $($g.StartTime.ToFileTimeUtc())")
            $right = Get-AgyLeftRunning $pids
            $g.WaitForExit(5000) | Should Be $true
        } finally { if (-not $g.HasExited) { $g.Kill() }; $g.Dispose() }
        $wrong | Should BeNullOrEmpty
        $right | Should BeExactly "still running: $id"
    }
    It 'reads from agy''s log how it signed in' {
        $log = Join-Path $TestDir 'agy-signin.log'
        [IO.File]::WriteAllText($log, "I1219 a.go:1] start`nI1219 auth.go:9] ChainedAuth: authenticated via keyring (effective: keyring)`nI1219 auth.go:9] ChainedAuth: authenticated via gemini_api_key (effective: gemini_api_key)`n")
        Get-AgySignIn $log | Should BeExactly 'gemini_api_key'
        [IO.File]::WriteAllText($log, "I1219 auth.go:9] ChainedAuth: authenticated via keyring (effective: keyring)`n")
        Get-AgySignIn $log | Should BeExactly 'keyring'
        [IO.File]::WriteAllText($log, "I1219 a.go:1] nothing about it`n")
        Get-AgySignIn $log | Should BeNullOrEmpty
        Get-AgySignIn (Join-Path $TestDir 'no-such.log') | Should BeNullOrEmpty
    }
    It 'reads the model ids agy models lists' {
        $ids = @(Get-AgyModelId @("gemini-4-neon-high`tGemini 4 Neon (High)", "gemini-3.8-flash-low`tGemini 3.8 Flash (Low)", 'Fetching available models...', ''))
        $ids -join ', ' | Should BeExactly 'gemini-4-neon-high, gemini-3.8-flash-low'
    }
}

Describe 'Invoke-AgyAudit.ps1 -UseApiKey' {
    $KeyArgs = @('-UseApiKey', '-ApiKeyTarget', $KeyTarget, '-Model', 'gemini-test-high', '-AgyHome', $AgyHomeDir, '-KeySettingsRoot', $KeyRoot)
    $RealKeyRootBefore = Get-RealKeyRootState
    It 'gives agy no key by default and records the plan' {
        New-RunRepo
        $saved = $env:GEMINI_API_KEY; $env:GEMINI_API_KEY = 'the-parent-value'
        try { $r = Invoke-Runner } finally { $env:GEMINI_API_KEY = $saved }
        $r.Code | Should Be 0
        $r.Agy | Should Match '^KEY<\(none\)>'
        $r.Agy | Should Not Match 'modelProvider'
        $r.Agy | Should Not Match '--no-server'
        $r.Report | Should Match '- Signed in with: plan'
        ($r.Record | ConvertFrom-Json).provider | Should BeExactly 'plan'
    }
    It 'gives agy the key for that run only, and writes it nowhere' {
        New-RunRepo
        $before = Get-SettingsHash
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline') + $KeyArgs) } finally { & cmdkey "/delete:$KeyTarget" | Out-Null }
        $r.Code | Should Be 0
        $r.Agy | Should Match ([regex]::Escape("KEY<$FakeKey>"))
        $agyArgs = ($r.Agy -split "`n" | Select-Object -Skip 1) -join "`n"
        $agyArgs | Should Not Match ([regex]::Escape($FakeKey))
        $agyArgs | Should Match '--no-server'
        $agyArgs | Should Match "--mode`nplan"
        $agyArgs | Should Match "--model`ngemini-test-high"
        # agy's log for the run beside the session's settings, gone with them
        $runLog = [regex]::Match($agyArgs, "--log-file`n([^`n]+)").Groups[1].Value
        $runLog | Should Match 'sgc-agy-[0-9a-f-]+[\\/]agy\.log$'
        Test-Path -LiteralPath $runLog | Should Be $false
        # the session's settings: a file of its own that holds only the provider, outside the run and gone afterwards
        $sessionSettings = [regex]::Match($agyArgs, "--settings`n([^`n]+)").Groups[1].Value
        $sessionSettings | Should Match 'sgc-agy-[0-9a-f-]+[\\/]settings\.json$'
        $sessionSettings.StartsWith((Join-Path $RunDir 'scratch')) | Should Be $false
        $sessionSettings.StartsWith($KeyRoot + [IO.Path]::DirectorySeparatorChar) | Should Be $true
        Test-Path -LiteralPath (Split-Path -Parent $sessionSettings) | Should Be $false
        Get-KeySettingsLeft | Should BeNullOrEmpty
        # the model list was asked for first, with the key and the same settings file
        $r.Models | Should Match ([regex]::Escape("KEY<$FakeKey>"))
        $r.Models | Should Match ([regex]::Escape("PATH<$sessionSettings>"))
        $r.Models | Should Match ([regex]::Escape('SETTINGS<{"modelProvider":"gemini"}>'))
        $r.Sent | Should Not Match ([regex]::Escape($FakeKey))
        $r.Report | Should Match '- Signed in with: api key'
        $r.Report | Should Not Match ([regex]::Escape($FakeKey))
        $r.Record | Should Not Match ([regex]::Escape($FakeKey))
        ($r.Record | ConvertFrom-Json).provider | Should BeExactly 'api key'
        $r.Out | Should Not Match ([regex]::Escape($FakeKey))
        Get-SettingsHash | Should BeExactly $before
        @(Get-ChildItem -LiteralPath (Join-Path $RunDir 'scratch') -Force).Count | Should Be 0
    }
    It 'at the time limit for <What>, ends agy and all it started, still searches for the key, and saves nothing' -TestCases @(
        @{ What = 'the model list'; Hang = 'models'; Code = 1; Says = 'agy models did not finish in 8 seconds and was stopped\. Nothing was sent' }
        @{ What = 'the audit'; Hang = 'run'; Code = 3; Says = '(?s)notes\.txt \(deleted\).*agy did not finish in 8 seconds and was stopped, with every process it started' }
    ) {
        param($What, $Hang, $Code, $Says)
        New-RunRepo
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline', '-KillAfterSeconds', '8') + $KeyArgs) -Hang $Hang }
        finally { & cmdkey "/delete:$KeyTarget" | Out-Null; $left = Get-AgyLeftRunning $AgyPids }
        $left | Should BeNullOrEmpty
        $r.Code | Should Be $Code
        $r.Out | Should Match $Says
        $r.Out | Should Not Match ([regex]::Escape($FakeKey))
        if ($Hang -eq 'models') { $r.Agy | Should BeNullOrEmpty }
        $r.Report | Should BeNullOrEmpty
        $r.Record | Should BeNullOrEmpty
        @(Get-ChildItem -LiteralPath (Join-Path $RunDir 'scratch') -Force).Count | Should Be 0
        Get-KeySettingsLeft | Should BeNullOrEmpty
    }
    It 'when stopped (Ctrl+C) during the audit, ends agy and all it started, still searches for the key, and cleans up' {
        New-RunRepo
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline') + $KeyArgs) -Hang 'run' -Stop }
        finally { & cmdkey "/delete:$KeyTarget" | Out-Null; $left = Get-AgyLeftRunning $AgyPids }
        $r.Out | Should Match 'STATE<Stopped>'
        $left | Should BeNullOrEmpty
        $r.Out | Should Match 'The API key was found where it must never be'
        $r.Out | Should Match 'notes\.txt \(deleted\)'
        $r.Out | Should Not Match ([regex]::Escape($FakeKey))
        $r.Report | Should BeNullOrEmpty
        $r.Record | Should BeNullOrEmpty
        @(Get-ChildItem -LiteralPath (Join-Path $RunDir 'scratch') -Force).Count | Should Be 0
        Get-KeySettingsLeft | Should BeNullOrEmpty
    }
    It 'names what it could not open or look in as not checked, never as a copy of the key, says where each is, and still saves the report' {
        New-RunRepo
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        $held = Join-Path $AgyHomeDir 'antigravity-cli\brain\one\held.db'
        $shut = Join-Path $AgyHomeDir 'antigravity-cli\brain\shut'
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try {
            $r = Invoke-Runner (@('-Baseline') + $KeyArgs) -Leak 'unchecked'
            $stuck = @(Get-ChildItem -LiteralPath $KeyRoot -Recurse -Force -Filter 'stuck.db' -ErrorAction SilentlyContinue | ForEach-Object FullName)
            $shutLeft = Test-Path -LiteralPath $shut
        } finally {
            & cmdkey "/delete:$KeyTarget" | Out-Null
            foreach ($p in @($held, $shut) + @(Get-ChildItem -LiteralPath $KeyRoot -Recurse -Force -Filter 'stuck.db' -ErrorAction SilentlyContinue | ForEach-Object FullName)) {
                if (Test-Path -LiteralPath $p) { & icacls $p /remove:d "*$sid" | Out-Null }
            }
            Remove-Item -LiteralPath $shut -Recurse -Force -ErrorAction SilentlyContinue
            Get-ChildItem -LiteralPath $KeyRoot -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        }
        $heldText = [IO.File]::ReadAllText($held)
        $r.Code | Should Be 0
        $r.Out | Should Not Match 'found where it must never be'
        $r.Out | Should Not Match 'Nothing was changed in them'
        $r.Out | Should Match '(?s)were written during the run but could not be opened, so they were not checked for the API key:.*held\.db \(left as it is: look at it by hand\)'
        $r.Out | Should Match 'gone\.db \(deleted with the run folder\)'
        $r.Out | Should Match 'stuck\.db \(in the settings folder, which could not be deleted: delete it by hand\)'
        $r.Out | Should Match 'Not all of the settings folder \(.+\) could be deleted: delete it by hand before the next run'
        $r.Out | Should Match '(?s)These folders could not be looked in, so what is in them was not checked for the API key:.*shut \(left as it is: look in it by hand\)'
        $r.Out | Should Not Match 'Not all of the run folder'
        $heldText | Should BeExactly 'nothing secret'
        $shutLeft | Should Be $true
        $stuck.Count | Should Be 1
        $r.Report | Should Match '- Signed in with: api key'
        @(Get-ChildItem -LiteralPath (Join-Path $RunDir 'scratch') -Force).Count | Should Be 0
        Get-KeySettingsLeft | Should BeNullOrEmpty
    }
    It 'saves nothing, deletes and names the copies when the key turns up <Where>' -TestCases @(
        @{ Where = 'in agy''s output'; Leak = 'output'; Names = 'agy.s output'; File = $null }
        @{ Where = 'in agy''s model list'; Leak = 'models'; Names = 'the output of agy models'; File = $null }
        @{ Where = 'in a file agy wrote in the run'; Leak = 'run'; Names = 'notes\.txt \(deleted\)'; File = $null }
        @{ Where = 'in agy''s log for the run'; Leak = 'log'; Names = 'agy\.log \(deleted\)'; File = $null }
        @{ Where = 'in agy''s own folder'; Leak = 'home'; Names = 'transcript\.jsonl \(deleted\)'; File = 'antigravity-cli\brain\one\transcript.jsonl' }
        @{ Where = 'in agy''s own folder, as UTF-16'; Leak = 'home16'; Names = 'chat\.db \(deleted\)'; File = 'antigravity-cli\brain\one\chat.db' }
    ) {
        param($Where, $Leak, $Names, $File)
        New-RunRepo
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline') + $KeyArgs) -Leak $Leak } finally { & cmdkey "/delete:$KeyTarget" | Out-Null }
        $r.Code | Should Be 3
        $r.Out | Should Match 'The API key was found where it must never be'
        $r.Out | Should Match $Names
        $r.Out | Should Match 'Replace the key'
        $r.Out | Should Not Match ([regex]::Escape($FakeKey))
        $r.Report | Should BeNullOrEmpty
        $r.Record | Should BeNullOrEmpty
        if ($File) { Test-Path -LiteralPath (Join-Path $AgyHomeDir $File) | Should Be $false }
        @(Get-ChildItem -LiteralPath (Join-Path $RunDir 'scratch') -Force).Count | Should Be 0
    }
    It 'names, and leaves alone, agy''s settings.json when the key turns up in it' {
        New-RunRepo
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline') + $KeyArgs) -Leak 'settings' } finally { & cmdkey "/delete:$KeyTarget" | Out-Null }
        $r.Code | Should Be 3
        $r.Out | Should Match 'settings\.json \(agy.s settings\.json: take the key out by hand\)'
        $r.Out | Should Not Match ([regex]::Escape($FakeKey))
        Test-Path -LiteralPath (Join-Path $AgyHomeDir 'antigravity-cli\settings.json') | Should Be $true
        $r.Report | Should BeNullOrEmpty
    }
    It 'sends nothing when agy signs in with its account, not the key, for the model list' {
        New-RunRepo
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline') + $KeyArgs) -Auth 'models' } finally { & cmdkey "/delete:$KeyTarget" | Out-Null }
        $r.Code | Should Not Be 0
        $r.Out | Should Match 'agy did not sign in with the API key \(its log says: keyring\)\. Nothing was sent'
        $r.Agy | Should BeNullOrEmpty
        $r.Report | Should BeNullOrEmpty
    }
    It 'saves no report or record when agy''s log does not show the key sign-in for the audit' {
        New-RunRepo
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline') + $KeyArgs) -Auth 'run' } finally { & cmdkey "/delete:$KeyTarget" | Out-Null }
        $r.Code | Should Be 4
        $r.Out | Should Match 'does not say it signed in with the API key for the audit \(it says: keyring\)'
        $r.Report | Should BeNullOrEmpty
        $r.Record | Should BeNullOrEmpty
        @(Get-ChildItem -LiteralPath (Join-Path $RunDir 'scratch') -Force).Count | Should Be 0
    }
    It 'refuses the key, sending nothing, when <What>' -TestCases @(
        @{ What = 'agy''s settings allow a command'; Settings = '{"permissions":{"allow":["read_file(/a)","run_command(*)"]}}'; Model = 'gemini-test-high'; Says = 'allows a tool other than reading files' }
        @{ What = 'agy''s settings set a permission mode'; Settings = '{"permissions":{"defaultMode":"auto"}}'; Model = 'gemini-test-high'; Says = 'does not know \(permissions\.defaultMode\)' }
        @{ What = 'the model is not in agy''s list with the key'; Settings = $null; Model = 'gemini-test-xhigh'; Says = 'has no model gemini-test-xhigh with the API key\. Its models: gemini-test-high, gemini-test-low.*Nothing was sent' }
    ) {
        param($What, $Settings, $Model, $Says)
        New-RunRepo
        if ($Settings) { [IO.File]::WriteAllText((Join-Path $AgyHomeDir 'antigravity-cli\settings.json'), $Settings) }
        & cmdkey "/generic:$KeyTarget" /user:test "/pass:$FakeKey" | Out-Null
        try { $r = Invoke-Runner (@('-Baseline') + ($KeyArgs -replace '^gemini-test-high$', $Model)) } finally { & cmdkey "/delete:$KeyTarget" | Out-Null }
        $r.Code | Should Not Be 0
        $r.Out | Should Match $Says
        $r.Agy | Should BeNullOrEmpty
        $r.Report | Should BeNullOrEmpty
        $r.Out | Should Not Match ([regex]::Escape($FakeKey))
    }
    It 'asks for a model with the key' {
        New-RunRepo
        $r = Invoke-Runner @('-Baseline', '-UseApiKey', '-ApiKeyTarget', $KeyTarget, '-AgyHome', $AgyHomeDir, '-KeySettingsRoot', $KeyRoot)
        $r.Code | Should Not Be 0
        $r.Out | Should Match '-UseApiKey needs -Model'
        $r.Sent | Should BeNullOrEmpty
        $r.Agy | Should BeNullOrEmpty
    }
    It 'sends nothing when the key is missing' {
        New-RunRepo
        $r = Invoke-Runner @('-Baseline', '-UseApiKey', '-ApiKeyTarget', ($KeyTarget + '-missing'), '-Model', 'gemini-test-high', '-AgyHome', $AgyHomeDir, '-KeySettingsRoot', $KeyRoot)
        $r.Code | Should Not Be 0
        $r.Out | Should Match 'holds no Gemini API key under SGC-Test-Gemini-[0-9a-f]+-missing .*Nothing was sent'
        $r.Sent | Should BeNullOrEmpty
        $r.Agy | Should BeNullOrEmpty
        $r.Report | Should BeNullOrEmpty
    }
    It 'made its settings folders only in the tests'' own folder, and left nothing there' {
        Get-KeySettingsLeft | Should BeNullOrEmpty
        Get-RealKeyRootState | Should BeExactly $RealKeyRootBefore
    }
}

Remove-Item -LiteralPath $TestDir -Recurse -Force -ErrorAction SilentlyContinue
