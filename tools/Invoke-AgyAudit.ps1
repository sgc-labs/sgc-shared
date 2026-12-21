# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
#Requires -Version 7
<#
.SYNOPSIS
Runs the family's independent audit: Antigravity CLI (agy), read-only, on a repository's changes or the whole repository.

.DESCRIPTION
Hands agy exactly four things and nothing else: the saved audit prompt (docs/audit/agy-audit-prompt.md, verbatim), the
change under audit (a git diff, or the whole repository with -Baseline), the shared design spec (DESIGN_SYSTEM.md) and
the screenshots in <Repo>/docs/audit/screenshots/. Sibling or shared repositories are mounted with -AddDir (as exports of their committed
files) so agy can compare them side by side. No explanation of the change is added: the audit sees only what the user and the code show.

agy runs as `agy --mode plan --effort high --output-format json -p` (plan mode is read-only), from the trusted scratch
folder ($HOME/agy-scratch by default), which is emptied again afterwards. The report is the response in agy's JSON
envelope (everything agy printed when there is no envelope), saved with a header naming the commits and inputs to
<Repo>/docs/audit/reports/<time>-<repo>.md. Reports stay on this PC (git-ignored): they can describe weaknesses that are
not fixed yet.

No password, key or token may go to agy: keep them out of what is audited. Three kinds of content go, each copied into the
run folder first:
- every mounted repository, as an export of its committed files (git archive HEAD), never as the live working folder, so
  ignored files in it (key backups, probe output, notes, local settings) stay on this PC;
- without -Baseline, the diff from -Base to the working tree, which holds uncommitted changes and the whole text of new
  files that git does not ignore;
- the pictures and .md files in docs/audit/screenshots, copied from the working tree, git-ignored ones included.
Just before agy starts, every file in the run folder is tested, in every folder of it: its name against $SecretNames and
its content against $SecretText (private keys, and the access tokens of GitHub, npm, Anthropic, Amazon and Google). On a match nothing is sent, and
the run says which file. That is a test for known names and formats: a password in plain words, text inside a picture and
text inside an archive are not recognised.

.PARAMETER Repo
The repository under audit.
.PARAMETER AddDir
Sibling or shared repositories to mount beside it (repeatable).
.PARAMETER Baseline
Audit the whole repository instead of a diff.
.PARAMETER Base
Diff from this ref to the working tree (default HEAD: the uncommitted changes). For a branch: -Base origin/main.
.PARAMETER Model
An agy model with its level (for example gemini-4-carbon-high); replaces --effort high. Default: agy's own default
model at effort high. Never a Claude model: the point is another company's view.
.PARAMETER TimeoutMinutes
How long agy may take (default 60).
.PARAMETER Release
The pre-release gate's audit (AGENTS.md section 7): needs a clean tree, audits the whole repository at HEAD, first
refreshes the screenshots with <Repo>/tools/Update-AuditScreens.ps1 when the repository has one, and mounts the family's
other repositories found beside it when -AddDir names none. Its record is what tools/Test-ReleaseGate.ps1 reads. At most
three release audits run between two releases (the first and two fix-and-audit-again cycles); a fourth needs
-OwnerApprovedExtraCycle, given only on the Product Owner's word. The count is of the records on this PC and the switch is
a plain one: the cap is a convention and a reminder, not a lock.

.PARAMETER Verify
With -Release: a verify audit, the follow-up of a fix cycle. It audits the change since the newest full release audit
(-Release without -Verify) of an ancestor of HEAD, not the whole repository: change.diff holds that change commit to commit,
the shared library's change written out in full, and earlier-findings.md the BLOCKER and MAJOR findings of that audit that
its sign-off does not name. The saved prompt is followed by docs/audit/agy-verify-prompt.md, which asks for an Earlier
findings section saying FIXED or NOT FIXED for each. Refused when there is no such full audit, when its report has changed
or cannot be read with certainty, and when the change is past the limit of a verify (150 files or 6,000 changed lines):
then run the full audit. The model, unless -Model names one: gemini-4-neon-high, or the full audit's own model when the
change touches a path that sensitivePaths in docs/audit/release-gate.json names (a folder when it ends in /, otherwise a
wildcard pattern), the security boundary. When the change touches such a path, a -Model other than the full audit's
is refused unless -OwnerApprovedVerifyModel is given, a plain switch used only on the Product Owner's word. The gate
takes a verify for its commit only as tools/SgcAudit.psm1 Test-VerifyChain allows. A verify is shown only the pictures
that changed since the full audit, as its picture manifest records them, with INDEX.md; every picture when the change
touches DESIGN_SYSTEM.md or src/Sgc.Shell/Design/ (in the repository or in lib/sgc-shared), or when the full audit has no
manifest that can be read.

Every finished run also writes <report>.json beside the report: the commit, whether the tree was clean, whether it was a
release audit, the verdict (read by tools/SgcAudit.psm1, as the gate reads it), the report's SHA-256 (reportSha256),
which a sign-off of the report names, the model with why it was chosen, the pictures sent and how many there were
(screenshots, screenshotsTotal), and the tokens the run used (usage: input, output, thinking, cache-read and total, from
agy's envelope; null when agy gave none) with agy's conversation id. A verify's record also names the full audit it
follows (base, baseReport, baseReportSha256), the size of the change (changedFiles, changedLines), the sensitive paths it
touches and which pictures it was sent (screenshotsChoice). Any other run also writes <report>.screenshots.sha256, its
picture manifest: the SHA-256 and path of every picture it was shown, in the format of sha256sum.

.EXAMPLE
pwsh -File lib/sgc-shared/tools/Invoke-AgyAudit.ps1 -Repo . -Base origin/main -AddDir lib/sgc-shared
.EXAMPLE
pwsh -File tools/Invoke-AgyAudit.ps1 -Repo ../PuddleJumper -Baseline -AddDir ., ../Chappaai, ../MALP
.EXAMPLE
pwsh -File lib/sgc-shared/tools/Invoke-AgyAudit.ps1 -Repo . -Release -Verify
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Repo,
    [string[]]$AddDir = @(),
    [switch]$Baseline,
    [string]$Base = 'HEAD',
    [string]$Model = '',
    [ValidateRange(5, 240)][int]$TimeoutMinutes = 60,
    [string]$Scratch = (Join-Path $HOME 'agy-scratch'),
    [switch]$Release,
    [switch]$Verify,
    [switch]$OwnerApprovedExtraCycle,
    [switch]$OwnerApprovedVerifyModel
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3

# File names that may hold a password, key or token. Matched against every file in the run folder (all that agy is given) and every path in the diff.
$SecretNames = @('*.pfx', '*.p12', '*.pem', '*.key', '*.snk', '*.ppk', '*.kdbx', '*.clixml', '.env', '*.env', '.env.*', 'id_rsa*', 'id_ed25519*',
    'secret_id_key*', 'secret_onion_key*', '*_secret_key', 'authorized_clients', '.npmrc', '.netrc', '.git-credentials', 'credentials.json', 'secrets.json', '*.publishsettings')
$SecretText = '---- ?BEGIN [A-Z0-9 ]*PRIVATE KEY( BLOCK)? ?----|PuTTY-User-Key-File-[0-9]+:|sk-ant-[A-Za-z0-9_-]{10,}|gh[pousr]_[A-Za-z0-9_]{30,}|npm_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{30,}'

function Find-Agy {
    $cmd = Get-Command agy -ErrorAction SilentlyContinue
    if (-not $cmd) {
        # a shell opened before agy was installed has the old PATH
        $env:Path = [Environment]::GetEnvironmentVariable('Path', 'User') + ';' + $env:Path
        $cmd = Get-Command agy -ErrorAction SilentlyContinue
    }
    if (-not $cmd) { throw 'agy is not installed. Install the Antigravity CLI (winget install Google.AntigravityCLI), sign in once with agy, then run this again.' }
    $cmd.Source
}

# Every file under a folder, hidden ones and every subfolder included, whose name or content looks like a secret: its path from the folder and which of
# the two, never the text found. The bytes are read one character each and zero bytes are left out, so UTF-8 and UTF-16 text are both seen.
function Find-Secrets([string]$Root) {
    foreach ($f in [IO.Directory]::EnumerateFiles($Root, '*', [IO.EnumerationOptions]@{ RecurseSubdirectories = $true; AttributesToSkip = 0; IgnoreInaccessible = $false })) {
        $name = [IO.Path]::GetFileName($f)
        $why = $null
        foreach ($p in $SecretNames) { if ($name -like $p) { $why = 'its name'; break } }
        if (-not $why -and [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($f)).Replace("`0", '') -match $SecretText) { $why = 'its content' }
        if ($why) { "$([IO.Path]::GetRelativePath($Root, $f)) ($why)" }
    }
}

# The model a full audit ran on, from its record, or for an older record from its report's header: '' for agy's default at
# effort high. $null when neither says.
function Get-AuditModel($Record) {
    if ($Record.PSObject.Properties.Name -contains 'model') { return $(if ([string]$Record.model -eq 'default model, effort high') { '' } else { [string]$Record.model }) }
    foreach ($line in [IO.File]::ReadLines([string]$Record.report)) {
        if ($line.Trim() -eq '---') { break }
        if ($line -match '^- Tool: .*, default model, effort high, plan mode;') { return '' }
        if ($line -match '^- Tool: .*, model (\S+), plan mode;') { return $Matches[1] }
    }
    return $null
}

# A picture's path from the screenshots folder, with forward slashes: its name in a picture manifest and in the run folder.
function Get-ShotPath([string]$Folder, $File) { [IO.Path]::GetRelativePath($Folder, $File.FullName).Replace('\', '/') }

# A picture manifest, written beside a full audit's report as <report>.screenshots.sha256: one line per picture it was
# shown, "<SHA-256>  <path>" (the format of sha256sum). Returns path -> hash, or $null when a line is not in that format.
function Read-PictureManifest([string]$Path) {
    $m = @{}
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        if ($line -match '^([0-9a-f]{64})  (\S.*)$') { $m[$Matches[2]] = $Matches[1] } elseif ($line.Trim()) { return $null }
    }
    return $m
}

# A verify run's default model: the family's everyday audit model.
$VerifyModel = 'gemini-4-neon-high'

$agy = Find-Agy
$sharedRoot = Split-Path -Parent $PSScriptRoot
$promptPath = Join-Path $sharedRoot 'docs/audit/agy-audit-prompt.md'
$verifyPromptPath = Join-Path $sharedRoot 'docs/audit/agy-verify-prompt.md'
$specPath = Join-Path $sharedRoot 'DESIGN_SYSTEM.md'
foreach ($p in $promptPath, $specPath, $verifyPromptPath) { if (-not (Test-Path -LiteralPath $p)) { throw "Missing $p" } }
Import-Module (Join-Path $PSScriptRoot 'SgcAudit.psm1') -Force
if ($Verify -and -not $Release) { throw 'A verify audit is a release audit: use -Verify with -Release.' }
if ($Verify -and $Baseline) { throw 'A verify audit audits the change since the last full audit, not the whole repository: use -Verify without -Baseline.' }
$repoPath = (Resolve-Path -LiteralPath $Repo).Path
$repoName = Split-Path -Leaf $repoPath
$mounts = [Collections.Generic.List[string]]::new(); $mounts.Add($repoPath)
# pwsh -File hands "a, b" over as one string, so a comma-separated list is split here
foreach ($a in @($AddDir | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })) { $r = (Resolve-Path -LiteralPath $a).Path; if (-not $mounts.Contains($r)) { $mounts.Add($r) } }
if ($Model -match '^claude') { throw 'Use a Gemini model: the audit is a second opinion from another company.' }
$repoHead = (git -C $repoPath rev-parse HEAD).Trim()
$isClean = @(git -C $repoPath status --porcelain --untracked-files=normal | Where-Object { $_ }).Count -eq 0
$reportsDir = Join-Path $repoPath 'docs/audit/reports'

if ($Release) {
    if (-not $isClean) { throw 'A release audit needs a clean tree: commit first, so the audit is of exactly the commit that will be released.' }
    $Baseline = -not $Verify
    if (-not @($AddDir | Where-Object { $_ }).Count) {
        foreach ($n in 'sgc-shared', 'PuddleJumper', 'Chappaai', 'MALP') {
            $p = Join-Path (Split-Path -Parent $repoPath) $n
            if ((Test-Path -LiteralPath (Join-Path $p '.git')) -and -not $mounts.Contains($p)) { $mounts.Add($p) }
        }
        $lib = Join-Path $repoPath 'lib/sgc-shared'
        if ($mounts.Count -eq 1 -and (Test-Path -LiteralPath (Join-Path $lib '.git'))) { $mounts.Add($lib) }
    }
    # the cycle cap: release audits since the last release tag on this line of history
    $lastTag = @(git -C $repoPath describe --tags --abbrev=0 HEAD 2>$null)
    $since = 0
    if (Test-Path -LiteralPath $reportsDir) {
        foreach ($f in Get-ChildItem -LiteralPath $reportsDir -Filter '*.json' -File) {
            $r = try { Get-Content -LiteralPath $f.FullName -Raw | ConvertFrom-Json } catch { $null }
            if (-not $r -or $r.kind -ne 'audit' -or $r.release -ne $true) { continue }
            git -C $repoPath merge-base --is-ancestor $r.commit HEAD 2>$null; if ($LASTEXITCODE -ne 0) { continue }
            if ($lastTag.Count) { git -C $repoPath merge-base --is-ancestor $r.commit $lastTag[0] 2>$null; if ($LASTEXITCODE -eq 0) { continue } }
            $since++
        }
    }
    if ($since -ge 3 -and -not $OwnerApprovedExtraCycle) {
        throw "$since release audits have run since the last release: the first and two fix-and-audit-again cycles. Stop and bring the open BLOCKER and MAJOR findings to the Product Owner; only with their word, run again with -OwnerApprovedExtraCycle."
    }
    $shotScript = Join-Path $repoPath 'tools/Update-AuditScreens.ps1'
    if (Test-Path -LiteralPath $shotScript) {
        Write-Host 'Refreshing the screenshots (tools/Update-AuditScreens.ps1)...'
        & pwsh -NoProfile -File $shotScript
        if ($LASTEXITCODE -ne 0) { throw "tools/Update-AuditScreens.ps1 failed (exit $LASTEXITCODE): no release audit without fresh screenshots." }
    }
}

$modelReason = if ($Model) { 'named with -Model' } else { "agy's default model at effort high" }
if ($Verify) {
    # the full release audit it follows: the newest one on this PC (this checkout's reports and, from a worktree, the main
    # checkout's, as the release gate reads them) of an earlier commit on this line of history, made since the last release tag
    # reachable from HEAD; tools/SgcAudit.psm1, Find-VerifyBase, which the gate asks for the same audit
    $fullAudit = Find-VerifyBase @(Get-AuditRecords $repoPath) $repoPath $repoHead
    if (-not $fullAudit) { throw 'No full release audit of an earlier commit on this line of history, since the last release tag, is on this PC: run the full audit (-Release without -Verify).' }
    $baseShort = ([string]$fullAudit.commit).Substring(0, 9)
    $baseReport = [string]$fullAudit.report
    if (-not (Test-Path -LiteralPath $baseReport -PathType Leaf)) { throw "The report of the full audit of $baseShort ($baseReport) is not on this PC: run the full audit." }
    if ((Get-FileHash -LiteralPath $baseReport -Algorithm SHA256).Hash.ToLowerInvariant() -ne ([string]$fullAudit.reportSha256).ToLowerInvariant()) { throw "The report of the full audit of $baseShort has changed since it was written: run the full audit." }
    $earlierReading = Read-AuditReport $baseReport
    if ($earlierReading.Problems.Count) { throw "The report of the full audit of $baseShort cannot be read with certainty ($($earlierReading.Problems -join '; ')): run the full audit." }
    $signed = @()
    $approval = $baseReport -replace '\.md$', '.approved.md'
    if (Test-Path -LiteralPath $approval -PathType Leaf) {
        # the findings its sign-off names are not asked about again (the gate still counts them as signed off)
        $s = Read-SignOffFile $approval ([string]$fullAudit.reportSha256).ToLowerInvariant() $earlierReading
        if ($s.Problems.Count) { throw "The sign-off beside the report of the full audit of $baseShort does not count as written ($($s.Problems -join '; ')): the gate would not take a verify that follows it." }
        $signed = @($s.Named)
    }
    $earlier = @($earlierReading.Findings | Where-Object { $_.Severity -ne 'MINOR' -and $signed -notcontains $_.Id })

    # the change since then, in full: within the limit of a verify, or the full audit again
    $gateConfig = (git -C $repoPath show HEAD:docs/audit/release-gate.json 2>$null) -join "`n"
    $sensitivePaths = @()
    if ($gateConfig) { $c = $gateConfig | ConvertFrom-Json; if ($c.PSObject.Properties.Name -contains 'sensitivePaths') { $sensitivePaths = @($c.sensitivePaths | ForEach-Object { [string]$_ }) } }
    $scope = Get-VerifyScope $repoPath ([string]$fullAudit.commit) $repoHead $sensitivePaths
    if ($scope.Problems.Count) { throw "The change since the full audit of $baseShort cannot be shown in full ($($scope.Problems -join '; ')): run the full audit." }
    if (-not $scope.Within) { throw "The change since the full audit of $baseShort is $($scope.Files.Count) files and $($scope.Lines) changed lines, past the limit of a verify (150 files, 6,000 lines): run the full audit." }

    if ($Model -and $scope.Sensitive.Count) {
        # the security boundary is read again by the model that read it in full, unless the Product Owner says otherwise
        $fullModel = Get-AuditModel $fullAudit
        $where = "$(@($scope.Sensitive | Select-Object -First 3) -join ', ')$(if ($scope.Sensitive.Count -gt 3) { ', ...' })"
        if ($Model -ne $fullModel) {
            if (-not $OwnerApprovedVerifyModel) {
                $shown = if ($null -eq $fullModel) { 'which cannot be told' } elseif ($fullModel) { $fullModel } else { "agy's default model at effort high" }
                throw "The change touches the security boundary ($where), so a verify runs on the full audit's model ($shown), not $Model. Leave -Model out$(if ($fullModel) { ' or name that model' }); only with the Product Owner's word, run again with -OwnerApprovedVerifyModel."
            }
            $modelReason = "named with -Model, on the Product Owner's word, in place of the full audit's model on the security boundary ($where)"
        }
    }
    if (-not $Model) {
        if ($scope.Sensitive.Count) {
            $fullModel = Get-AuditModel $fullAudit
            if ($null -eq $fullModel) { throw "The change touches the security boundary ($($scope.Sensitive[0])), and the model of the full audit of $baseShort cannot be told: name it with -Model." }
            $Model = $fullModel
            $modelReason = "the change touches the security boundary ($(@($scope.Sensitive | Select-Object -First 3) -join ', ')$(if ($scope.Sensitive.Count -gt 3) { ', ...' })): the full audit's model"
        } else {
            $Model = $VerifyModel
            $modelReason = "a verify's default model"
        }
    }
}

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = Join-Path $Scratch "audit-$stamp"
New-Item -ItemType Directory -Force $run | Out-Null
try {
    # 1. each repository goes in as an export of its committed files only (git archive HEAD), never the live folder: a
    # working folder can hold ignored files (backups of keys, probe output, notes, settings) that must not leave this PC
    $exports = [Collections.Generic.List[string]]::new(); $commits = [Collections.Generic.List[string]]::new()
    foreach ($m in $mounts) {
        $name = Split-Path -Leaf $m
        $head = git -C $m rev-parse --short HEAD 2>$null
        if (-not $head) { throw "$m is not a git repository with a commit: only committed files are ever sent." }
        $zip = Join-Path $run "$name.zip"; $dest = Join-Path $run $name
        git -C $m archive --format=zip -o $zip HEAD
        if ($LASTEXITCODE -ne 0) { throw "git archive failed in $m" }
        Expand-Archive -LiteralPath $zip -DestinationPath $dest; Remove-Item -LiteralPath $zip
        $exports.Add($dest); $commits.Add("- $name at commit $head (committed files only), in the folder $name")
    }

    # 2. the change under audit
    if ($Verify) {
        foreach ($n in $scope.Files) { foreach ($p in $SecretNames) { if ((Split-Path -Leaf $n) -like $p) { throw "The change touches $n, which looks like a secret file. Nothing was sent." } } }
        if ($scope.Patch -match $SecretText) { throw 'The change contains text that looks like a private key or an access token. Nothing was sent.' }
        Set-Content -LiteralPath (Join-Path $run 'change.diff') -Value $scope.Patch -Encoding utf8NoBOM
        # the earlier findings: each one's whole text from the report, under its name, and nothing else
        $earlierText = @('# Earlier findings', '', "BLOCKER and MAJOR findings of the audit of $repoName at commit $baseShort, not signed off.", '')
        if ($earlier.Count) { foreach ($f in $earlier) { $earlierText += @("## $($f.Id)", '', ($f.Text -replace '^#{1,6}\s+', ''), '') } }
        else { $earlierText += @('No findings.', '') }
        Set-Content -LiteralPath (Join-Path $run 'earlier-findings.md') -Value ($earlierText -join "`n") -Encoding utf8NoBOM
        $what = "the change in $repoName from commit $baseShort (the last full audit) to commit $($repoHead.Substring(0, 9)), in change.diff ($($scope.Files.Count) files, $($scope.Lines) changed lines)"
    } elseif ($Baseline) {
        $what = "the whole repository $repoName at its last commit (baseline: no diff), in the folder $repoName"
    } else {
        $names = @(git -C $repoPath diff --name-only $Base)
        $untracked = @(git -C $repoPath ls-files --others --exclude-standard)
        foreach ($n in $names + $untracked) { foreach ($p in $SecretNames) { if ((Split-Path -Leaf $n) -like $p) { throw "The change touches $n, which looks like a secret file. Nothing was sent." } } }
        $diff = (git -C $repoPath diff --stat --patch $Base) -join "`n"
        foreach ($u in $untracked) { $diff += "`n" + ((git -C $repoPath diff --no-index --patch -- /dev/null $u 2>$null) -join "`n") }
        if ($diff -match $SecretText) { throw 'The diff contains text that looks like a private key or an access token. Nothing was sent.' }
        if (-not $diff.Trim()) { throw "No changes against $Base in $repoPath. Use -Baseline to audit the whole repository, or -Base <ref>." }
        Set-Content -LiteralPath (Join-Path $run 'change.diff') -Value $diff -Encoding utf8NoBOM
        $what = "the git diff of $repoPath from $Base to the working tree, in change.diff ($($names.Count + $untracked.Count) files)"
    }

    # 3. the spec and the screenshots, copied into the trusted run folder
    Copy-Item -LiteralPath $specPath -Destination (Join-Path $run 'DESIGN_SYSTEM.md')
    $shotsDir = Join-Path $repoPath 'docs/audit/screenshots'
    $shots = @(); $hashes = [ordered]@{}
    if (Test-Path -LiteralPath $shotsDir) {
        $shots = @(Get-ChildItem -LiteralPath $shotsDir -Recurse -File | Where-Object { $_.Extension -in '.png', '.jpg', '.jpeg', '.md' } | Sort-Object FullName)
        foreach ($s in $shots) { if ($s.Extension -ne '.md') { $hashes[(Get-ShotPath $shotsDir $s)] = (Get-FileHash -LiteralPath $s.FullName -Algorithm SHA256).Hash.ToLowerInvariant() } }
    }
    $images = @($shots | Where-Object { $_.Extension -ne '.md' })
    $send = $shots; $shotsChoice = 'all'
    if ($Verify) {
        # a verify is shown the pictures that changed since the full audit, unless the design itself changed or the full audit has no manifest
        $known = $null
        $earlierManifest = $baseReport -replace '\.md$', '.screenshots.sha256'
        if (Test-Path -LiteralPath $earlierManifest -PathType Leaf) { $known = Read-PictureManifest $earlierManifest }
        if ($scope.DesignChanged) { $shotsChoice = 'all: the design spec or the shared design code changed' }
        elseif (-not (Test-Path -LiteralPath $earlierManifest -PathType Leaf)) { $shotsChoice = 'all: the full audit has no picture manifest' }
        elseif ($null -eq $known) { $shotsChoice = "all: the full audit's picture manifest cannot be read" }
        else {
            $shotsChoice = 'changed since the full audit'
            $send = @($shots | Where-Object { $_.Extension -eq '.md' -or $known[(Get-ShotPath $shotsDir $_)] -ne $hashes[(Get-ShotPath $shotsDir $_)] })
        }
    }
    if ($send.Count) {
        New-Item -ItemType Directory -Force (Join-Path $run 'screenshots') | Out-Null
        foreach ($s in $send) {
            $dest = Join-Path (Join-Path $run 'screenshots') (Get-ShotPath $shotsDir $s)
            New-Item -ItemType Directory -Force (Split-Path -Parent $dest) | Out-Null
            Copy-Item -LiteralPath $s.FullName -Destination $dest
        }
    }
    $sentImages = @($send | Where-Object { $_.Extension -ne '.md' })
    $unchanged = $images.Count - $sentImages.Count
    $shotsText = if ($sentImages.Count) {
        "Screenshots: $($sentImages.Count) images in the screenshots folder of the current folder$(if ($unchanged) { ", those changed since the full audit ($unchanged others unchanged)" })$(if ($send | Where-Object Extension -eq '.md') { ', with INDEX.md naming what each one shows' })."
    } elseif ($images.Count) { "Screenshots: none changed since the full audit ($($images.Count) unchanged)." } else { 'Screenshots: none.' }

    # 4. the prompt: the saved audit prompt verbatim, then the list of inputs (facts only, no explanation)
    $inputs = @(
        '', '--- Inputs ---',
        "Under audit: $what.",
        $(if ($Verify) { "Earlier findings: earlier-findings.md in the current folder ($($earlier.Count))." }),
        "Shared design spec: DESIGN_SYSTEM.md in the current folder.",
        $shotsText,
        "Mounted repositories (read them directly):", ($commits -join "`n"),
        'This is a read-only audit: do not edit any file and do not run any command.'
    ) | Where-Object { $null -ne $_ }
    $inputs = $inputs -join "`n"
    $prompt = [IO.File]::ReadAllText($promptPath).TrimEnd() + "`n"
    if ($Verify) { $prompt += "`n" + [IO.File]::ReadAllText($verifyPromptPath).TrimEnd() + "`n" }
    $prompt += $inputs

    # 5. nothing that looks like a secret goes out: every file agy is given (the exports, the diff, the spec and the pictures) and the prompt
    $secrets = @(Find-Secrets $run)
    if ($prompt -match $SecretText) { $secrets += 'the prompt (its content)' }
    if ($secrets.Count) { throw ("These files look like they hold a password, key or token. Nothing was sent:`n  " + ($secrets -join "`n  ")) }

    # 6. run agy, read-only
    $agyArgs = @('--mode', 'plan', '--print-timeout', "$($TimeoutMinutes * 60)s", '--output-format', 'json')
    if ($Model) { $agyArgs += @('--model', $Model) } else { $agyArgs += @('--effort', 'high') }
    foreach ($e in $exports) { $agyArgs += @('--add-dir', $e) }
    $agyArgs += @('-p', $prompt)
    $modeText = if ($Verify) { "verify since $baseShort" } elseif ($Baseline) { 'baseline' } else { "diff from $Base" }
    Write-Host "agy is auditing $repoName ($modeText; $($sentImages.Count) screenshots$(if ($unchanged) { " of $($images.Count)" }); $($exports.Count) repositories; $(if ($Model) { "model $Model" } else { 'default model, effort high' }): $modelReason). Up to $TimeoutMinutes minutes."
    $started = Get-Date
    Push-Location -LiteralPath $run
    try { $out = & $agy @agyArgs 2>&1 | ForEach-Object { "$_" } } finally { Pop-Location }
    $code = $LASTEXITCODE
    # the envelope of --output-format json: the report is its response; the tokens it used go in the record
    $envelope = Read-AgyEnvelope @($out | Where-Object { $_ -notmatch 'You are not logged into Antigravity' })
    $body = $envelope.Body
    $finished = $code -eq 0 -and (-not $envelope.Read -or $envelope.Status -eq 'SUCCESS')

    # 7. save the report
    $reports = Join-Path $repoPath 'docs/audit/reports'
    New-Item -ItemType Directory -Force $reports | Out-Null
    $report = Join-Path $reports "$stamp-$repoName.md"
    $verdict = ($body -split "`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
    $header = @(
        "# Audit of $repoName, $(Get-Date -Format 'd MMM yyyy HH:mm')", '',
        "- Tool: agy $((& $agy --version) -join ' '), $(if ($Model) { "model $Model" } else { 'default model, effort high' }), plan mode; $([int]((Get-Date) - $started).TotalMinutes) min; exit $code$(if ($envelope.Read) { ", status $($envelope.Status)" } else { ', output not read as JSON' })",
        "- Under audit: $what",
        "- Screenshots: $(if ($unchanged) { "$($sentImages.Count) of $($images.Count) (the others unchanged since the full audit)" } else { $sentImages.Count })",
        '- Folders:', ($commits -join "`n"), '', '---', ''
    ) -join "`n"
    Set-Content -LiteralPath $report -Value ($header + $body) -Encoding utf8NoBOM
    Write-Host "Report: $report"
    Write-Host "Verdict: $verdict"
    if ($envelope.Usage) { Write-Host "Tokens: $($envelope.Usage.total_tokens) in all ($($envelope.Usage.input_tokens) in, $($envelope.Usage.output_tokens) out, $($envelope.Usage.thinking_tokens) thinking, $($envelope.Usage.cache_read_tokens) read from cache)." }
    else { Write-Host 'Tokens: agy gave no count.' }
    if (-not $finished) { exit 2 }
    # the record the release gate reads (tools/Test-ReleaseGate.ps1): only for a finished run
    # the verdict, read as the gate reads it (tools/SgcAudit.psm1); the report's SHA-256 binds a sign-off to this very report
    $word = Get-AuditVerdict $body
    $stillClean = $isClean -and ((git -C $repoPath rev-parse HEAD).Trim() -eq $repoHead)
    $record = [ordered]@{
        kind = 'audit'; repo = $repoName; commit = $repoHead; clean = $stillClean; release = [bool]$Release
        mode = $(if ($Verify) { 'verify' } elseif ($Baseline) { 'baseline' } else { "diff from $Base" }); verdict = $word; report = $report
        reportSha256 = (Get-FileHash -LiteralPath $report -Algorithm SHA256).Hash.ToLowerInvariant()
        time = (Get-Date).ToString('o'); screenshots = $sentImages.Count; screenshotsTotal = $images.Count; mounted = @($commits)
        model = $(if ($Model) { $Model } else { 'default model, effort high' }); modelReason = $modelReason
        usage = $envelope.Usage; conversationId = $envelope.ConversationId
    }
    if ($Verify) { $record.screenshotsChoice = $shotsChoice }
    else {
        # the pictures this audit was shown, for the verify runs that follow it
        $manifest = @($hashes.Keys | Sort-Object | ForEach-Object { "$($hashes[$_])  $_" })
        [IO.File]::WriteAllText(($report -replace '\.md$', '.screenshots.sha256'), $(if ($manifest.Count) { ($manifest -join "`n") + "`n" } else { '' }))
    }
    if ($Verify) {
        $record.base = [string]$fullAudit.commit; $record.baseReport = $baseReport; $record.baseReportSha256 = ([string]$fullAudit.reportSha256).ToLowerInvariant()
        $record.changedFiles = $scope.Files.Count; $record.changedLines = $scope.Lines; $record.sensitive = @($scope.Sensitive)
    }
    $recordPath = $report -replace '\.md$', '.json'
    Set-Content -LiteralPath $recordPath -Value ($record | ConvertTo-Json -Depth 4) -Encoding utf8NoBOM
    if ($word -eq 'UNKNOWN') { Write-Host 'The report does not start with PASS, PASS WITH MINOR FIXES or FAIL: the release gate counts it as not passed.' }
    if ($Verify) {
        # whether the gate will take it: the same check the gate makes (tools/SgcAudit.psm1 Test-VerifyChain)
        $all = @(Get-AuditRecords $repoPath)
        $chain = Test-VerifyChain (Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json) $all $repoPath
        if ($chain.Passed) {
            Write-Host "The release gate takes this verify as following the full audit of $baseShort$(if ($chain.Carried.Count) { "; signed off there and not shown fixed: $($chain.Carried -join ', ')" })."
        } else {
            Write-Host "The release gate will not take this verify: $($chain.Problems -join '; '). Run the full audit."
        }
    }
    if ($verdict -match '\bFAIL\b') { exit 1 }
    exit 0
} finally {
    # the scratch folder is trusted by agy and must stay empty between runs
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
