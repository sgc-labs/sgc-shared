# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
The pre-release gate in code (AGENTS.md section 7): says whether a commit may have its version bumped, be tagged or be released.

.DESCRIPTION
A commit passes when the newest release audit that covers it (made by tools/Invoke-AgyAudit.ps1 -Release) says PASS and
its report lists no BLOCKER or MAJOR, or when the Product Owner's sign-off recorded beside its report, as
<report>.approved.md, names every BLOCKER and MAJOR in it (a PASS that lists one, a PASS WITH MINOR FIXES, a FAIL). A
sign-off covers only the findings it names, each on a line of its own beside the Product Owner's words ("Signed off: MAJOR
<number>"), and names the report by its SHA-256 ("Report SHA-256: <hex>"). The report's SHA-256 must be the one in the audit
record, whatever the verdict; tools/SgcAudit.psm1 (Test-AuditSignOff) reads the report and the sign-off and refuses anything
it cannot read with certainty.
An audit covers a commit when it was made on a clean tree at that commit, or at an earlier commit from which only version
lines in the repository's version files have changed: so the audit comes before the version bump, and the bump needs no
second audit. A version file that changed as binary, or an edit of docs/audit/release-gate.json itself, is never only a
version line.
An audit that did not read the whole repository counts only while it stands on an unbroken line of audits back to one that did
(tools/SgcAudit.psm1, Test-AuditChain, which holds every rule). There are two: a verify (Invoke-AgyAudit.ps1 -Release -Verify),
which read the change since the audit before it, and an audit of the change since the last release (-Release -SinceRelease). Every
record and report in the line is unchanged and as written, each change is within its limit and as recorded, no audit in between is
passed over, and every BLOCKER and MAJOR on the way is shown FIXED or is named in the sign-off beside the newest audit ("Signed
off: earlier MAJOR <number>"). One that leans on a sign-off is attested SIGNED-OFF. At most three audits in a row may read only
the change since a release, and a version with a new first number (1.0.0) needs one of the whole repository. The newest release
audit covering the commit decides: one that does not stand is refused, never passed over for an older audit. One of the whole repository
stands only when every other release audit of its commit passed or is signed off: a second run does not take back what another found.

In a repository that pins sgc-shared (lib/sgc-shared), the audit's record must name that very commit as the one the auditor
read (sharedPin), and so must each audit of this release it stands on, each for its own commit. A record that names none is refused.
Stage Build, which also gates a change to the notes of a release that is already out, does not ask this, nor about another audit of the
same commit, and takes an earlier finding signed off beside the audit that found it. So a package it lets through may still be refused at
its tag and its release, which ask for all of it.

Three stages. Bump (a version change) and Build (a final release package is made) need the audit only: an installer can
be tested only once it is built. Release (a tag, a GitHub release) needs the audit and the installer test. For -Stage
Release, in a repository whose docs/audit/release-gate.json says it ships an installer, the newest lifecycle
record of that very commit (not of an earlier one) must also say PASS: install, repair, upgrade and uninstall passed, on
every Windows the app ships for (installerWindows, "10" and "11" when it names none). Upgrade is n/a only when the app's
docs/audit/lifecycle.json names no previous release, and then only when no earlier release is tagged, or the Product
Owner's sign-off is recorded beside the record as <record>.approved.md. Every installer file must have the SHA-256 that was
tested and must not be a trial build (Get-LifecycleTrialProblem), and there must be one: the files given with -Installer or, when none is (a tag push), those the repository's git
setting sgc.releaseInstaller names (git config --add sgc.releaseInstaller <path>, from the top of the work tree).

The records are JSON files in <repo>/docs/audit/reports/ (git-ignored; this PC only), the main checkout's when this is a
worktree. An audit record is written by Invoke-AgyAudit.ps1. A lifecycle record is written only by
tools/Invoke-InstallerLifecycle.ps1 (docs/installer-lifecycle.md), beside the evidence folder it names:
  { "kind": "lifecycle", "tool": "Invoke-InstallerLifecycle", "commit": "<full id>", "time": "<ISO 8601>", "verdict": "PASS",
    "install": "pass", "repair": "pass", "upgrade": "pass" | "n/a", "uninstall": "pass", "windows": ["10", "11"],
    "installers": [ { "name": "<file>", "sha256": "<hex>" } ], "evidence": "<folder>", "manifestSha256": "<hex>", "steps": [...] }
The gate re-derives such a record from its evidence with tools/SgcLifecycle.psm1 (Test-LifecycleRecord) and refuses one that
was written or changed by hand, or whose evidence, commit, config or version does not match it.

docs/audit/release-gate.json, read as it is in the commit (with -StagedBump, in HEAD), never from the work tree:
  { "versionFiles": ["Directory.Build.props"], "versionLine": "<regex that matches a whole version line, ^ to $>",
    "installer": true, "installerWindows": ["10", "11"] }
A line that only mentions a version element still counts as a bump (-StagedBump); it does not count as only a version line. Whatever
versionLine says, that takes a line that holds one version, bare or in its element, and nothing else.
-StagedBump also compares the version lines and whole version elements of each version file as stored in HEAD and in the index,
whatever its encoding or git's attributes. A commit that removes the rules, drops a version file from them or changes versionLine
is gated like a bump, and one whose rules are broken (versionLine not a valid pattern included) is refused. When HEAD's rules are
broken, a commit that mends them is read by its own, and counts as a bump if it touches a version file.

Called by .githooks/pre-commit (-StagedBump), .githooks/pre-push (tags) and the Claude Code hook
(tools/Test-ReleaseHook.ps1). Windows PowerShell 5.1 and PowerShell 7.
Exit code: 0 the gate passes, 1 refused, 2 the gate could not be checked (also a refusal).

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test-ReleaseGate.ps1 -Repo . -Stage Release -Commit HEAD
#>
param(
    [string]$Repo = '.',
    [ValidateSet('Bump', 'Build', 'Release')][string]$Stage = 'Release',
    [string]$Commit = 'HEAD',
    [string[]]$Installer = @(),
    # pre-commit: passes at once unless the staged change alters a version line; if it does, HEAD is gated at -Stage Bump
    [switch]$StagedBump,
    # on a pass, writes { commit, audited, verdict } here: what tools/Start-ReleaseAttestation.ps1 hands the Audit workflow (tools/Test-AuditAttestation.ps1)
    [string]$AttestationFile = ''
)
$ErrorActionPreference = 'Stop'
$env:GIT_NO_REPLACE_OBJECTS = '1'   # the commits as they are, not what git replace puts in their place
# Windows PowerShell reached from PowerShell 7 through another program (git's pre-push hook runs in sh) inherits PowerShell 7's module folders, looks there
# first and cannot load what it finds: Get-FileHash is then "not recognized". The gate needs only the modules that come with Windows PowerShell.
if ($PSVersionTable.PSEdition -ne 'Core') { $env:PSModulePath = Join-Path $PSHOME 'Modules' }
# powershell -File passes a list as one string, so several installers come as one argument separated by ;
$Installer = @($Installer | ForEach-Object { ([string]$_) -split ';' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

function Write-Refusal([string]$Why) {
    Write-Host "Release gate: REFUSED. $Why"
    Write-Host 'The pre-release gate (AGENTS.md section 7): refresh the screenshots, run tools/Invoke-AgyAudit.ps1 -Repo <repo> -Release, fix every BLOCKER and MAJOR and audit again. A finding the Product Owner signs off is recorded in <report>.approved.md, in their words, and named there on a line of its own (Signed off: MAJOR <number>).'
    exit 1
}
function Write-Broken([string]$Why) { Write-Host "Release gate: could not be checked, so REFUSED. $Why"; exit 2 }

function Invoke-Git([string[]]$GitArgs) {
    $ErrorActionPreference = 'Continue'   # Windows PowerShell makes a program's error text an error; the exit code decides here
    $out = @(& git -C $script:Root @GitArgs 2>$null | ForEach-Object { [string]$_ })
    $script:GitCode = $LASTEXITCODE
    return , $out
}

# Every line a diff adds or removes, file by file (hunk lines only, never the file headers). The a/ and b/ before a file's name
# are asked for, because the user's git settings can change them.
function Get-ChangedLines([string[]]$DiffArgs) {
    $result = @(); $file = ''; $inHunk = $false
    $diff = Invoke-Git (@('-c', 'core.quotepath=off', 'diff', '-U0', '--text', '--no-textconv', '--no-renames', '--no-color', '--no-ext-diff', '--ignore-submodules=none', '--src-prefix=a/', '--dst-prefix=b/') + $DiffArgs)
    if ($script:GitCode -ne 0) { Write-Broken 'git could not show the change.' }
    foreach ($l in $diff) {
        if ($l.StartsWith('diff --git ')) { $inHunk = $false; $file = ''; continue }
        if (-not $inHunk) {
            if ($l.StartsWith('+++ b/')) { $file = $l.Substring(6) }
            elseif ($l.StartsWith('--- a/')) { $file = $l.Substring(6) }   # a deleted file keeps this name
            if ($l.StartsWith('@@')) { $inHunk = $true }
            continue
        }
        if ($l.StartsWith('@@')) { continue }
        if ($l.StartsWith('\')) { continue }   # "\ No newline at end of file"
        # anything else is the rest of a changed line that holds a lone carriage return: a change of its own
        $result += [pscustomobject]@{ File = $file; Text = $(if ($l.StartsWith('+') -or $l.StartsWith('-')) { $l.Substring(1) } else { $l }) }
    }
    return , $result
}

# The files a diff changes as binary: git shows no lines of them, so nothing about them can be read.
function Get-BinaryChanges([string[]]$DiffArgs) {
    $result = @()
    $diff = Invoke-Git (@('-c', 'core.quotepath=off', 'diff', '--numstat', '--no-renames', '--no-ext-diff', '--ignore-submodules=none') + $DiffArgs)
    if ($script:GitCode -ne 0) { Write-Broken 'git could not show the change.' }
    foreach ($l in $diff) {
        if ($l -match '^-\t-\t(.+)$') { $result += $Matches[1] }
    }
    return $result
}

# A file as git holds it (HEAD:<path>, :<path> for the index), read as bytes and decoded by its byte order mark (UTF-8 when it has
# none); $null when there is no such file. Whatever git's attributes, filters or the console's code page say.
function Get-GitText([string]$Spec) {
    [void](Invoke-Git @('cat-file', '-e', $Spec))
    if ($script:GitCode -ne 0) { return $null }
    $p = New-Object Diagnostics.ProcessStartInfo $script:Git, ('-C "{0}" cat-file blob "{1}"' -f $script:Root, $Spec)
    $p.UseShellExecute = $false; $p.RedirectStandardOutput = $true
    $proc = [Diagnostics.Process]::Start($p)
    $bytes = New-Object IO.MemoryStream
    $proc.StandardOutput.BaseStream.CopyTo($bytes); $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) { Write-Broken "git could not read $Spec." }
    $bytes.Position = 0
    return (New-Object IO.StreamReader($bytes, (New-Object Text.UTF8Encoding $false), $true)).ReadToEnd()
}

# The version lines of a file's text, in order: those versionLine matches, and any line with a version element.
function Get-VersionLines([string]$Text) {
    $t = $Text -replace "`r", ''
    $lines = @(($t -split "`n") | Where-Object { $_ -match $script:VersionLine -or $_ -match '</?Version(Prefix|Suffix)?\b' })
    # and every version element whole, for one written over several lines
    $elements = @([regex]::Matches($t, '(?is)<Version(Prefix|Suffix)?\b.*?</Version(Prefix|Suffix)?\s*>') | ForEach-Object { $_.Value })
    return ($lines + @('--') + $elements) -join "`n"
}

# The first number of every version in the version lines of the file $At names (<commit>:<path>, or :<path> for the staged one).
function Get-FirstNumbers([string]$At) {
    $text = Get-GitText $At
    if (-not $text) { return }
    [regex]::Matches((Get-VersionLines $text), '(?<![\d.])(\d+)\.\d+') | ForEach-Object { $_.Groups[1].Value.TrimStart('0').PadLeft(1, '0') } | Select-Object -Unique
}

# The rules, or $null when they are not valid JSON, name no versionFiles or versionLine, or versionLine is not a pattern.
function Read-Rules($Raw) {
    try {
        $c = ($Raw -join "`n") | ConvertFrom-Json
        if ($null -eq $c -or @($c.versionFiles | Where-Object { [string]$_ }).Count -eq 0 -or -not [string]$c.versionLine) { return $null }
        [void]('' -match [string]$c.versionLine)
    } catch { return $null }
    return $c
}

# a line that is a version and nothing else, whatever versionLine lets through (the same in tools/Test-AuditAttestation.ps1)
$script:OnlyVersion = '^\s*(?:<(Version(?:Prefix|Suffix)?)>[0-9A-Za-z.+-]*</\1>|v?[0-9]+(?:\.[0-9]+)+(?:[-+][0-9A-Za-z.+-]*)?)\s*\z'
function Test-VersionOnly($Lines) {
    foreach ($c in $Lines) {
        if ($script:VersionFiles -cnotcontains $c.File) { return $false }
        if ($c.Text -notmatch $script:VersionLine -or $c.Text -cnotmatch $script:OnlyVersion) { return $false }
    }
    return $true
}

# True when the changed file $Name holds, at one of the two commits, a carriage return that ends no line of git's: PowerShell and XML read a
# new line there, and git shows none, so the lines of a diff cannot be told from it. True too when it can be read at neither
function Test-LoneReturn([string]$Name, [string]$From, [string]$Target) {
    $texts = @(foreach ($c in $From, $Target) { $x = Get-GitText "${c}:$Name"; if ($null -ne $x) { [string]$x } })
    return ($texts.Count -eq 0 -or @($texts | Where-Object { $_ -match "`r(?!`n)" }).Count -gt 0)
}

# True when a record made at $From covers $Target: the same commit, or an ancestor from which only version lines changed.
function Test-Covers([string]$From, [string]$Target) {
    if (-not $From) { return $false }
    if ($From -eq $Target) { return $true }
    [void](Invoke-Git @('merge-base', '--is-ancestor', $From, $Target))
    if ($script:GitCode -ne 0) { return $false }
    $names = Invoke-Git @('-c', 'core.quotepath=off', 'diff', '--name-only', '--no-renames', '--no-ext-diff', '--ignore-submodules=none', $From, $Target)
    if ($script:GitCode -ne 0) { return $false }
    foreach ($n in $names) { if ($script:VersionFiles -cnotcontains $n -or $n -eq $script:ConfigFile) { return $false } }
    if (@(Get-BinaryChanges @($From, $Target)).Count) { return $false }
    foreach ($n in @($names | Where-Object { $_ })) { if (Test-LoneReturn $n $From $Target) { return $false } }
    return (Test-VersionOnly (Get-ChangedLines @($From, $Target)))
}

# by its full path: a program started by its bare name is looked for in the current folder first
$script:Git = @(Get-Command git -CommandType Application -ErrorAction SilentlyContinue)[0].Source
$top = @(& git -C $Repo rev-parse --show-toplevel 2>$null)
if ($LASTEXITCODE -ne 0 -or $top.Count -eq 0) { Write-Broken "$Repo is not a git repository." }
$script:Root = $top[0].Trim()
$script:ConfigFile = 'docs/audit/release-gate.json'
if ($StagedBump) {
    [void](Invoke-Git @('rev-parse', '--verify', '-q', 'HEAD'))
    if ($script:GitCode -ne 0) { exit 0 }   # the first commit of a repository: there is nothing to have audited
    $Stage = 'Bump'; $Commit = 'HEAD'
}
$resolved = Invoke-Git @('rev-parse', '--verify', '-q', "$Commit^{commit}")
if ($script:GitCode -ne 0 -or $resolved.Count -eq 0) { Write-Broken "$Commit is not a commit in $($script:Root)." }
$target = $resolved[0].Trim()
$short = $target.Substring(0, 9)

# the rules are the commit's own, so an edit in the work tree changes nothing
$raw = Invoke-Git @('show', "${target}:$($script:ConfigFile)")
$headHasRules = $script:GitCode -eq 0
if ($script:GitCode -ne 0 -and $StagedBump) {
    $raw = Invoke-Git @('show', ":$($script:ConfigFile)")   # the commit that adds the file
    if ($script:GitCode -ne 0) { exit 0 }   # a repository that has not opted in has no version lines to watch
}
if ($script:GitCode -ne 0) { Write-Refusal "$short has no docs/audit/release-gate.json, so nothing says how it is released." }
$rulesLoosened = ''; $mending = $false
if ($StagedBump) {
    # a commit may not switch the gate off: removing or loosening the rules is gated like a bump, and broken rules are refused
    $stagedRaw = Invoke-Git @('show', ":$($script:ConfigFile)")
    $headRules = Read-Rules $raw
    if ($script:GitCode -ne 0) { $rulesLoosened = 'removes' }
    elseif (-not ($stagedRules = Read-Rules $stagedRaw)) { Write-Broken 'the docs/audit/release-gate.json this commit holds is not valid JSON, names no versionFiles or versionLine, or its versionLine is not a valid pattern.' }
    elseif (-not $headRules) { $raw = $stagedRaw; $mending = $true }   # HEAD's rules are broken: this commit mends them, and may not touch a version file
    elseif ($headHasRules) {
        $now = @($stagedRules.versionFiles | ForEach-Object { ([string]$_).Replace('\', '/') })
        $was = @($headRules.versionFiles | ForEach-Object { ([string]$_).Replace('\', '/') })
        if ([string]$stagedRules.versionLine -cne [string]$headRules.versionLine -or @($was | Where-Object { $now -cnotcontains $_ }).Count) { $rulesLoosened = 'loosens' }
    }
}
try { $config = ($raw -join "`n") | ConvertFrom-Json } catch { Write-Broken "docs/audit/release-gate.json is not valid JSON: $($_.Exception.Message)" }
$script:VersionFiles = @($config.versionFiles | ForEach-Object { ([string]$_).Replace('\', '/') })
$script:VersionLine = [string]$config.versionLine
if ($script:VersionFiles.Count -eq 0 -or -not $script:VersionLine) { Write-Broken 'docs/audit/release-gate.json must name versionFiles and versionLine.' }

if ($StagedBump) {
    # wider than versionLine on purpose: a version element with anything beside it on its line is still a bump
    $staged = Get-ChangedLines @('--cached', '--')
    $bump = @($staged | Where-Object { $script:VersionFiles -contains $_.File -and ($_.Text -match $script:VersionLine -or $_.Text -match '</?Version(Prefix|Suffix)?\b') } | ForEach-Object { $_.File })
    $bump += @(Get-BinaryChanges @('--cached', '--') | Where-Object { $script:VersionFiles -contains $_ })
    # and the files themselves, as stored: a diff can hide a bump (git attributes, UTF-16 marked as text, a byte order mark)
    $named = Invoke-Git @('-c', 'core.quotepath=off', 'diff', '--cached', '--name-only', '--no-renames', '--ignore-submodules=none', '--')
    if ($script:GitCode -ne 0) { Write-Broken 'git could not show the change.' }
    foreach ($f in @($named | Where-Object { $script:VersionFiles -contains $_ })) {
        $old = Get-GitText "HEAD:$f"; $new = Get-GitText ":$f"
        if ($mending -or "$old$new".Contains([string][char]0) -or (Get-VersionLines $old) -cne (Get-VersionLines $new)) { $bump += $f }
    }
    if ($rulesLoosened) { $bump += $script:ConfigFile }
    if ($bump.Count -eq 0) { exit 0 }
    if ($rulesLoosened) { Write-Host "Release gate: this commit $rulesLoosened the rules in $($script:ConfigFile) (a version file dropped, or versionLine changed), so HEAD must have passed the release audit first." }
    else { Write-Host "Release gate: this commit changes a version line ($($bump[0])), so HEAD must have passed the release audit first." }
}

$auditModule = Join-Path $PSScriptRoot 'SgcAudit.psm1'
if (-not (Test-Path -LiteralPath $auditModule)) { Write-Broken "$auditModule is missing, so the audit report cannot be checked." }
Import-Module $auditModule -Force

# the records: this checkout's, and the main checkout's when this is a worktree (tools/SgcAudit.psm1, Get-AuditRecords: the
# runner reads the same ones, so it picks the full audit a verify follows from them too)
$records = try { @(Get-AuditRecords $script:Root) } catch { Write-Broken $_.Exception.Message }

# A verify (Invoke-AgyAudit.ps1 -Release -Verify) audited only the change since the audit before it, and an audit since the last
# release (-Release -SinceRelease) only the change since that, so either counts only while it stands on an unbroken line of audits back
# to one of the whole repository (tools/SgcAudit.psm1, Test-AuditChain, which holds every rule of it). The newest release audit
# covering the commit decides, whatever it read: one that does not stand is refused with the reason, never passed over for an older one.
$audit = $null
$chain = $null
foreach ($r in $records) {
    if (-not (Test-IsReleaseAudit $r)) { continue }
    if (-not (Test-Covers ([string]$r.commit) $target)) { continue }
    $audit = $r; break
}
if (-not $audit) {
    Write-Refusal "No release audit covers $short (none made on a clean tree at it, or at an earlier commit that differs from it only in version lines)."
}
if ($audit.clean -ne $true) { Write-Refusal "The newest release audit covering $short ($(Split-Path -Leaf ([string]$audit.report))) was not made on a clean tree, or the tree changed while it ran, so it does not count, and no older one is taken in its place." }
$mode = Get-AuditMode $audit
if (-not $mode) { Write-Refusal "The record of the newest release audit covering $short ($(Split-Path -Leaf ([string]$audit.report))) does not say what it read (the whole repository, a follow-up, or the change since the last release)." }
if ($mode -cne 'baseline') {
    # at -Stage Build, which also gates a change to the notes of a release that is already out, a release is judged as it was then:
    # it is held to today's rules at its version bump and again at its tag
    # fails closed: a line of audits the check cannot even read through is refused like a broken one
    $chain = try { Test-AuditChain $audit $records $script:Root -Released:($Stage -eq 'Build') } catch { [pscustomobject]@{ Passed = $false; Problems = @("it could not be checked ($($_.Exception.Message))"); Base = $null; Root = $null; Links = @(); Carried = @() } }
    if (-not $chain.Passed) {
        $kind = if ($mode -ceq 'verify') { 'a verify' } else { 'of the change since the last release' }
        Write-Refusal "The newest release audit covering $short is $kind ($(Split-Path -Leaf ([string]$audit.report))), and it does not stand: $(@($chain.Problems) -join '; ')."
    }
    if ((Get-AuditMode $chain.Root) -ceq 'since') {
        # a new first number (1.0.0) is released on an audit of the whole repository
        $last = Get-LastRelease $script:Root ([string]$chain.Root.commit)
        foreach ($f in $script:VersionFiles) {
            # both read from the file, the last release's at its commit: a tag's name can say anything
            $firsts = @(Get-FirstNumbers $(if ($StagedBump) { ":$f" } else { "${target}:$f" }))
            $was = @(if ($last) { Get-FirstNumbers "$($last.Commit):$f" })
            if (-not $firsts.Count -or $was.Count -ne 1) { Write-Refusal "The version in $f of $short, or of the last release, cannot be read, so whether it may stand on an audit of the change since the last release cannot be told: run the audit of the whole repository (Invoke-AgyAudit.ps1 -Release)." }
            foreach ($n in $firsts) { if ($n -cne $was[0] -or $n -cne $last.Major) { Write-Refusal "$f says version $n.x, and the last release is $($last.Name): a new first number needs an audit of the whole repository (Invoke-AgyAudit.ps1 -Release), and this one stands on the change since that release." } }
        }
    }
}
# an audit of the whole repository run again on the same commit answers for what the other runs found. Not asked at -Stage Build, like the next
$otherSigned = @()
if ($mode -ceq 'baseline' -and $Stage -ne 'Build') {
    $runs = try { Test-OtherRuns $audit $records } catch { [pscustomobject]@{ Why = "another audit of the same commit could not be checked ($($_.Exception.Message))"; SignedOff = @() } }
    if ($runs.Why) { Write-Refusal "The newest release audit covering $short does not stand alone: $($runs.Why)." }
    $otherSigned = @($runs.SignedOff)
}
# an app is audited with the shared library it ships: this audit, and each of this release it stands on, each at its own commit.
# Not asked at -Stage Build, which also gates a change to the notes of a release that is already out: a release is held to it
# at its version bump and again at its tag
foreach ($r in @(if ($Stage -ne 'Build') { if ($chain) { $chain.Links } else { $audit } })) {
    $why = try { Test-SharedPin $r $script:Root } catch { "the shared library it read could not be checked ($($_.Exception.Message))" }
    if ($why) { Write-Refusal "The newest release audit covering $short does not count: $why. With that commit checked out, run the full audit again with $(Join-Path $PSScriptRoot 'Invoke-AgyAudit.ps1') -Repo <repo> -Release: it reads the version the commit pins and records it. An older copy of that script does not." }
}
$reportName = Split-Path -Leaf ([string]$audit.report)
if ($audit.verdict -cin @('PASS', 'PASS WITH MINOR FIXES', 'FAIL')) {
    # The report is read whatever the verdict (tools/SgcAudit.psm1, the one reader of verdicts and sign-offs): a PASS passes only
    # when its report is the one recorded, reads with certainty and lists no BLOCKER or MAJOR; any BLOCKER or MAJOR, under any
    # verdict, passes only when the Product Owner's sign-off names it.
    # fails closed: a report or sign-off the check cannot even read through is refused like a missing one
    $signOff = try { Test-AuditSignOff $audit } catch { [pscustomobject]@{ Passed = $false; SignOffNeeded = $true; Problems = @("it could not be checked ($($_.Exception.Message))"); Unnamed = @(); Named = @(); Approval = ''; ReportSha256 = '' } }
    if (-not $signOff.Passed) {
        if (-not $signOff.SignOffNeeded) {
            Write-Refusal "The newest release audit covering $short says PASS ($($audit.report)), and it cannot be taken as a pass: $(@($signOff.Problems) -join '; ')."
        }
        $approvalName = if ($signOff.Approval) { Split-Path -Leaf $signOff.Approval } else { '<report>.approved.md' }
        $why = "The newest release audit covering $short says $($audit.verdict) ($($audit.report)), and the Product Owner's sign-off does not cover it: $(@($signOff.Problems) -join '; ')."
        if (@($signOff.Unnamed).Count) { $why += " Not signed off: $(@($signOff.Unnamed) -join '; ')." }
        $why += " A sign-off covers only the findings it names: in $approvalName, beside the Product Owner's words, each on a line of its own, 'Report SHA-256: $(if ($signOff.ReportSha256) { $signOff.ReportSha256 } else { '<the report file''s SHA-256>' })' once, and 'Signed off: MAJOR <number>' for each BLOCKER and MAJOR they sign off (the severity and number the report heads it with), or 'Signed off: earlier MAJOR <number>' for one its Earlier findings section calls NOT FIXED."
        Write-Refusal $why
    }
    $auditSays = if (-not $signOff.SignOffNeeded) { "the release audit $reportName says PASS and lists no BLOCKER or MAJOR" } else { "the release audit $reportName says $($audit.verdict), signed off by the Product Owner in $(Split-Path -Leaf $signOff.Approval) finding by finding ($(if (@($signOff.Named).Count) { @($signOff.Named) -join ', ' } else { 'no BLOCKER or MAJOR in it' }))" }
    if ($otherSigned.Count) { $auditSays += "; what other audits of the same commit found is signed off by the Product Owner beside $($otherSigned -join ', ')" }
    if ($chain) {
        $rootName = Split-Path -Leaf ([string]$chain.Root.report)
        $whole = (Get-AuditMode $chain.Root) -cne 'since'
        if ($mode -ceq 'verify') { $auditSays += ", a verify that stands on the release audit $rootName of $(if ($whole) { 'the whole repository' } else { 'the change since the last release' })" }
        else { $auditSays += ', an audit of the change since the last release' }
        $auditSays += "; every BLOCKER and MAJOR before it is shown fixed$(if (@($chain.Carried).Count) { " but $(@($chain.Carried) -join ', '), signed off by the Product Owner" })"
    }
} else {
    Write-Refusal "The newest release audit covering $short says $($audit.verdict) ($($audit.report)), which neither passes nor can be signed off."
}

if ($Stage -eq 'Release' -and $config.installer -eq $true) {
    # The installer test must be of this very commit: a record of an earlier commit tested another build, even when only the
    # version lines changed since (the installer to publish is built from this commit, and its version is in it).
    $life = $null
    foreach ($r in $records) { if ($r.kind -eq 'lifecycle' -and [string]$r.commit -eq $target) { $life = $r; break } }
    if (-not $life) { Write-Refusal "No installer test record is of ${short}: run tools/Invoke-InstallerLifecycle.ps1 on the release installer built from it first." }
    $lifeName = Split-Path -Leaf $life.File
    # The record counts only as tools/Invoke-InstallerLifecycle.ps1 wrote it: re-derived from its evidence, for the commit's config.
    $module = Join-Path $PSScriptRoot 'SgcLifecycle.psm1'
    if (-not (Test-Path -LiteralPath $module)) { Write-Broken "$module is missing, so the installer test record cannot be checked." }
    Import-Module $module -Force
    # fails closed: a record the check cannot even read through is refused like a wrong one
    $problems = try { @(Test-LifecycleRecord ([string]$life.File) $script:Root) } catch { @("it could not be checked ($($_.Exception.Message))") }
    if ($problems.Count) {
        Write-Refusal "The newest installer test record of $short ($lifeName) is not what tools/Invoke-InstallerLifecycle.ps1 wrote from its evidence: $((@($problems | Select-Object -First 3)) -join '; ')$(if ($problems.Count -gt 3) { "; and $($problems.Count - 3) more" })."
    }
    if ($life.verdict -ne 'PASS' -or $life.install -ne 'pass' -or $life.repair -ne 'pass' -or $life.uninstall -ne 'pass' -or $life.upgrade -notin @('pass', 'n/a')) {
        Write-Refusal "The newest installer test of $short ($lifeName) says $($life.verdict): install $($life.install), repair $($life.repair), upgrade $($life.upgrade), uninstall $($life.uninstall)."
    }
    # every Windows the app ships for was tested (release-gate.json installerWindows; Windows 10 and 11 when it names none)
    $wantWindows = @(if ($config.PSObject.Properties.Name -contains 'installerWindows') { @($config.installerWindows | ForEach-Object { [string]$_ }) } else { @('10', '11') })
    $haveWindows = @($life.windows | ForEach-Object { [string]$_ })
    $missing = @($wantWindows | Where-Object { $haveWindows -notcontains $_ })
    if ($missing.Count) { Write-Refusal "The installer test of $short ($lifeName) ran on Windows $($haveWindows -join ' and ') only, not on Windows $($missing -join ' and ')." }
    # upgrade n/a: only for a first release. When an earlier release is tagged, the test must upgrade from it (lifecycle.json
    # previous), unless the Product Owner signed off the record without it, in <record>.approved.md.
    $lifeApproval = ([string]$life.File) -replace '\.json$', '.approved.md'
    if ($life.upgrade -eq 'n/a') {
        # Invoke-Git returns its lines as one array: take it whole, then filter its lines
        $merged = Invoke-Git @('tag', '--merged', $target)
        $onTarget = Invoke-Git @('tag', '--points-at', $target)
        $earlier = @(@($merged) | Where-Object { $_ -match '(^|[-_/])v?\d+\.\d+' -and @($onTarget) -notcontains $_ })
        if ($earlier.Count -and -not (Test-Path -LiteralPath $lifeApproval)) {
            Write-Refusal "The installer test of $short ($lifeName) tested no upgrade, and an earlier release is tagged ($($earlier[-1])): name it as previous in docs/audit/lifecycle.json, or record the Product Owner's sign-off in $(Split-Path -Leaf $lifeApproval)."
        }
    }
    if (-not $Installer.Count) {
        $Installer = @(@(Invoke-Git @('config', '--get-all', 'sgc.releaseInstaller')) | ForEach-Object { $_ } | Where-Object { $_ } | ForEach-Object { if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $script:Root $_ } })
        if (-not $Installer.Count) { Write-Refusal "No installer was named, so it cannot be told whether the one to release is the one tested in ${lifeName}: pass it with -Installer, or for a tag push name it once with git config --add sgc.releaseInstaller <path>." }
    }
    $tested = @($life.installers | ForEach-Object { ([string]$_.sha256).ToUpperInvariant() })
    foreach ($i in $Installer) {
        if (-not (Test-Path -LiteralPath $i)) { Write-Broken "The installer $i does not exist." }
        $trial = Get-LifecycleTrialProblem $i
        if ($trial) { Write-Refusal "${trial}: it is never released." }
        $h = (Get-FileHash -LiteralPath $i -Algorithm SHA256).Hash.ToUpperInvariant()
        if ($tested -notcontains $h) { Write-Refusal "$(Split-Path -Leaf $i) is not the installer that was tested in $lifeName (its SHA-256 is not in the record)." }
    }
    $passed = if ($life.upgrade -ne 'n/a') { 'install, repair, upgrade and uninstall' } elseif (Test-Path -LiteralPath $lifeApproval) { "install, repair and uninstall (no upgrade, signed off by the Product Owner in $(Split-Path -Leaf $lifeApproval))" } else { 'install, repair and uninstall (no earlier release to upgrade from)' }
    $auditSays += "; the installer test $lifeName passed $passed on Windows $($haveWindows -join ' and ')"
    $auditSays += ", on these exact files"
}
if ($AttestationFile) {
    # PASS only for a clean PASS; a PASS whose BLOCKER or MAJOR findings the Product Owner signed off is SIGNED-OFF, like the rest,
    # and so is one that leans on a sign-off for an earlier finding it does not show fixed, or beside another audit of the same commit
    $verdictWord = if (-not $signOff.SignOffNeeded -and -not $otherSigned.Count -and -not ($chain -and @($chain.Carried).Count)) { 'PASS' } else { 'SIGNED-OFF' }
    [IO.File]::WriteAllText($AttestationFile, ([ordered]@{ commit = $target; audited = ([string]$audit.commit).ToLowerInvariant(); verdict = $verdictWord } | ConvertTo-Json -Compress))
}
Write-Host "Release gate: PASS for $short ($Stage): $auditSays."
exit 0
