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

agy runs as `agy --mode plan --effort high -p` (plan mode is read-only), from the trusted scratch folder
($HOME/agy-scratch by default), which is emptied again afterwards. The report is saved, with a header naming the commits
and inputs, to <Repo>/docs/audit/reports/<time>-<repo>.md. Reports stay on this PC (git-ignored): they can describe
weaknesses that are not fixed yet.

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
How long agy may take (default 60). agy is told this limit; if it has not ended two minutes after it, the runner ends agy and
every process agy started, and saves no report or record. Ctrl+C, or closing the window, ends them too.
.PARAMETER Release
The pre-release gate's audit (AGENTS.md section 7): needs a clean tree, audits the whole repository at HEAD, first
refreshes the screenshots with <Repo>/tools/Update-AuditScreens.ps1 when the repository has one, and mounts the family's
other repositories found beside it when -AddDir names none. Its record is what tools/Test-ReleaseGate.ps1 reads. At most
three release audits run between two releases (the first and two fix-and-audit-again cycles); a fourth needs
-OwnerApprovedExtraCycle, given only on the Product Owner's word. The count is of the records on this PC and the switch is
a plain one: the cap is a convention and a reminder, not a lock.

.PARAMETER UseApiKey
Run agy with a Gemini API key instead of the account agy is signed in to, for this run only. The key is read from Windows
Credential Manager (a generic credential, target -ApiKeyTarget) after the secret test has passed, and given only to the agy
process, as GEMINI_API_KEY in its own environment (which also loses the other ways agy can sign in, GOOGLE_API_KEY,
AGY_ADC_AUTH and GOOGLE_APPLICATION_CREDENTIALS, and the moves of its folder, GEMINI_HOME and ANTIGRAVITY_APP_DATA_DIR, and has
agy's self-update off), with agy's per-session `--settings` (never saved: a file holding only {"modelProvider":"gemini"}, in
a folder of its own under %LOCALAPPDATA%\SGC Labs\agy-key, deleted after the run, or named if it cannot be, with agy's log
for the run) and `--no-server`. It is never put on a command line, in the prompt, a file, the report or the record. Needs
-Model. The run is refused, before anything is sent, with no key stored; unless agy runs on its own (no shared or remote
session) in plan mode, approving nothing itself, with a settings.json that allows no tool but reading files; and unless
`agy models`, run first with the key (and ended if it takes more than two minutes), says in agy's log that it signed in
with the key and lists the model. After the run, also when it was stopped or ran out of time, agy's output, the report and
every file written during the run in the run folder, the settings folder and agy's own folder (~\.gemini) are searched for
the key: on a find, the output is discarded, no report or record is saved, the files are deleted (agy's settings.json is
only named) and the run exits with code 3. A file written during the run that cannot be opened (another program holds it),
and a folder that cannot be looked in, is named as not checked for the key: in agy's own folder it is left as it is; in the
run or settings folder it goes when that folder is deleted or, if that fails, is named to be deleted by hand. The report,
whose own text and agy's output are checked directly, is still saved. It exits with code 4, also saving nothing, when
agy's log does not say it signed in with the key for the audit.
agy's settings.json is never changed. Off by default: without it, agy is given no GEMINI_API_KEY at all. What this relies on in
agy and in Windows, and how each fact was checked: docs/audit/agy-runner.md.
.PARAMETER ApiKeyTarget
The Credential Manager target that holds the key (default SGC-Gemini-API-Key): a generic credential whose password is the
key, as Credential Manager's "Add a generic credential" or `cmdkey /generic:SGC-Gemini-API-Key /user:gemini-api /pass` stores it
(with /pass and no value, cmdkey asks for the key, so it stays out of the command line and the shell's history).

Every finished run also writes <report>.json beside the report: the commit, whether the tree was clean, whether it was a
release audit, how agy signed in (provider: "plan" for the signed-in account, "api key" with -UseApiKey), the verdict
(read by tools/SgcAudit.psm1, as the gate reads it) and the report's SHA-256 (reportSha256), which a sign-off of the report names.

.EXAMPLE
pwsh -File lib/sgc-shared/tools/Invoke-AgyAudit.ps1 -Repo . -Base origin/main -AddDir lib/sgc-shared
.EXAMPLE
pwsh -File tools/Invoke-AgyAudit.ps1 -Repo ../PuddleJumper -Baseline -AddDir ., ../Chappaai, ../MALP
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
    [switch]$OwnerApprovedExtraCycle,
    [switch]$UseApiKey,
    [string]$ApiKeyTarget = 'SGC-Gemini-API-Key',
    # agy's own folder: its settings.json is read (never changed) and, with -UseApiKey, what agy wrote there is searched for the key (the tests give a stand-in)
    [Parameter(DontShow)][string]$AgyHome = (Join-Path $HOME '.gemini'),
    # with -UseApiKey, where the run's settings folder is made, one folder per run (the tests give a folder of their own)
    [Parameter(DontShow)][string]$KeySettingsRoot = (Join-Path (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SGC Labs') 'agy-key'),
    # when set, the limit in seconds for both `agy models` and the run, in place of 2 minutes and TimeoutMinutes plus 2 minutes (the tests' short limit)
    [Parameter(DontShow)][ValidateRange(0, 86400)][int]$KillAfterSeconds = 0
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

$agy = Find-Agy
$sharedRoot = Split-Path -Parent $PSScriptRoot
$promptPath = Join-Path $sharedRoot 'docs/audit/agy-audit-prompt.md'
$specPath = Join-Path $sharedRoot 'DESIGN_SYSTEM.md'
foreach ($p in $promptPath, $specPath) { if (-not (Test-Path -LiteralPath $p)) { throw "Missing $p" } }
$repoPath = (Resolve-Path -LiteralPath $Repo).Path
$repoName = Split-Path -Leaf $repoPath
$mounts = [Collections.Generic.List[string]]::new(); $mounts.Add($repoPath)
# pwsh -File hands "a, b" over as one string, so a comma-separated list is split here
foreach ($a in @($AddDir | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })) { $r = (Resolve-Path -LiteralPath $a).Path; if (-not $mounts.Contains($r)) { $mounts.Add($r) } }
if ($Model -match '^claude') { throw 'Use a Gemini model: the audit is a second opinion from another company.' }
Import-Module (Join-Path $PSScriptRoot 'AgyKey.psm1') -Force
# with -UseApiKey the key must be there before any work: it is read again, for agy only, after the secret test
if ($UseApiKey -and -not $Model) { throw '-UseApiKey needs -Model: one of the models agy lists with the API key (the run checks it). Nothing was sent.' }
if ($UseApiKey -and -not (Get-AgyApiKey -Target $ApiKeyTarget)) {
    throw "-UseApiKey: Windows Credential Manager holds no Gemini API key under $ApiKeyTarget (a generic credential). Nothing was sent."
}
$provider = if ($UseApiKey) { 'api key' } else { 'plan' }
$repoHead = (git -C $repoPath rev-parse HEAD).Trim()
$isClean = @(git -C $repoPath status --porcelain --untracked-files=normal | Where-Object { $_ }).Count -eq 0
$reportsDir = Join-Path $repoPath 'docs/audit/reports'

if ($Release) {
    if (-not $isClean) { throw 'A release audit needs a clean tree: commit first, so the audit is of exactly the commit that will be released.' }
    $Baseline = $true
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

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = Join-Path $Scratch "audit-$stamp"
$keyDir = $null
$unchecked = @(); $unlisted = @()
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
    if ($Baseline) {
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
    $shots = @()
    if (Test-Path -LiteralPath $shotsDir) {
        New-Item -ItemType Directory -Force (Join-Path $run 'screenshots') | Out-Null
        $shots = @(Get-ChildItem -LiteralPath $shotsDir -Recurse -File | Where-Object { $_.Extension -in '.png', '.jpg', '.jpeg', '.md' })
        foreach ($s in $shots) {
            $rel = [IO.Path]::GetRelativePath($shotsDir, $s.FullName)
            $dest = Join-Path (Join-Path $run 'screenshots') $rel
            New-Item -ItemType Directory -Force (Split-Path -Parent $dest) | Out-Null
            Copy-Item -LiteralPath $s.FullName -Destination $dest
        }
    }
    $images = @($shots | Where-Object { $_.Extension -ne '.md' })

    # 4. the prompt: the saved audit prompt verbatim, then the list of inputs (facts only, no explanation)
    $inputs = @(
        '', '--- Inputs ---',
        "Under audit: $what.",
        "Shared design spec: DESIGN_SYSTEM.md in the current folder.",
        $(if ($images.Count) { "Screenshots: $($images.Count) images in the screenshots folder of the current folder$(if ($shots | Where-Object Extension -eq '.md') { ', with INDEX.md naming what each one shows' })." } else { 'Screenshots: none.' }),
        "Mounted repositories (read them directly):", ($commits -join "`n"),
        'This is a read-only audit: do not edit any file and do not run any command.'
    ) -join "`n"
    $prompt = [IO.File]::ReadAllText($promptPath).TrimEnd() + "`n" + $inputs

    # 5. nothing that looks like a secret goes out: every file agy is given (the exports, the diff, the spec and the pictures) and the prompt
    $secrets = @(Find-Secrets $run)
    if ($prompt -match $SecretText) { $secrets += 'the prompt (its content)' }
    if ($secrets.Count) { throw ("These files look like they hold a password, key or token. Nothing was sent:`n  " + ($secrets -join "`n  ")) }

    # 6. run agy, read-only. With -UseApiKey: the key provider for this session only (--settings is never saved), standalone
    # (--no-server: never a shared agy server started with another sign-in), the key only in agy's own environment, the model
    # checked against agy's list with the key first, and afterwards every place agy wrote to searched for the key
    $agyArgs = @('--mode', 'plan', '--print-timeout', "$($TimeoutMinutes * 60)s")
    if ($UseApiKey) {
        # the settings for this session: a file that holds only the provider, in a folder of its own outside what agy is
        # given (agy's --settings takes a file path, so no JSON has to pass through Windows quoting), deleted after the run
        # (under this user's own local app data, never a TEMP that may have been pointed somewhere shared)
        $keyDir = Join-Path $KeySettingsRoot ('sgc-agy-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Force $keyDir | Out-Null
        $settingsFile = Join-Path $keyDir 'settings.json'
        [IO.File]::WriteAllText($settingsFile, '{"modelProvider":"gemini"}')
        # agy's log for this run in that folder too: it says how agy signed in, and goes with the folder
        $runLog = Join-Path $keyDir 'agy.log'
        $agyArgs += @('--no-server', '--settings', $settingsFile, '--log-file', $runLog)
    }
    if ($Model) { $agyArgs += @('--model', $Model) } else { $agyArgs += @('--effort', 'high') }
    foreach ($e in $exports) { $agyArgs += @('--add-dir', $e) }
    $agyArgs += @('-p', $prompt)
    $key = $null
    if ($UseApiKey) {
        # with the key, agy runs only read-only: plan mode, approving nothing itself, and its settings allowing no tool but reading files
        $unsafe = @(Test-AgyKeyModeSafe -ArgumentList $agyArgs -SettingsPath (Join-Path $AgyHome 'antigravity-cli/settings.json'))
        if ($unsafe.Count) { throw ("-UseApiKey: agy may not have the API key for this run. Nothing was sent:`n  " + ($unsafe -join "`n  ")) }
        $key = Get-AgyApiKey -Target $ApiKeyTarget
        if (-not $key) { throw "-UseApiKey: Windows Credential Manager holds no Gemini API key under $ApiKeyTarget (a generic credential). Nothing was sent." }
    }
    # how long agy may take: `agy models` sends no prompt and answers in seconds; the run has agy's own --print-timeout, and
    # is ended two minutes after it if agy has not ended itself
    $modelsLimit = $(if ($KillAfterSeconds) { $KillAfterSeconds } else { 120 })
    $runLimit = $(if ($KillAfterSeconds) { $KillAfterSeconds } else { $TimeoutMinutes * 60 + 120 })
    $started = Get-Date
    $refusal = $null; $leaks = @(); $ran = $null; $reportText = $null; $signedIn = $null
    try {
        if ($UseApiKey) {
            # first `agy models` with the key, which sends no prompt: agy's log must say it signed in with the key (a build
            # that applied --settings only after signing in with the account would say keyring), and the model must be
            # listed (the models agy has with the key can differ from the plan's, and an unknown --model only fails once agy runs)
            $modelsLog = Join-Path $keyDir 'models.log'
            $listed = Invoke-AgyProcess -FilePath $agy -ArgumentList @('--no-server', '--settings', $settingsFile, '--log-file', $modelsLog, 'models') -WorkingDirectory $keyDir -ApiKey $key -TimeoutSeconds $modelsLimit
            $ids = @(Get-AgyModelId $listed.Output)
            $via = Get-AgySignIn $modelsLog
            if ($listed.KeyInOutput) { $leaks += 'the output of agy models' }
            elseif ($listed.TimedOut) { $refusal = "-UseApiKey: agy models did not finish in $modelsLimit seconds and was stopped. Nothing was sent." }
            elseif ($listed.ExitCode -ne 0) { $refusal = "-UseApiKey: agy could not list its models with the API key (exit $($listed.ExitCode)): $(@($listed.Output | Where-Object { $_ }) -join ' '). Nothing was sent." }
            elseif ($via -ne 'gemini_api_key') { $refusal = "-UseApiKey: agy did not sign in with the API key (its log says: $(if ($via) { $via } else { 'nothing about signing in' })). Nothing was sent." }
            elseif ($ids -notcontains $Model) { $refusal = "-UseApiKey: agy has no model $Model with the API key. Its models: $($ids -join ', '). Nothing was sent." }
        }
        if (-not $refusal -and -not $leaks.Count) {
            Write-Host "agy is auditing $repoName ($(if ($Baseline) { 'baseline' } else { "diff from $Base" }); $($images.Count) screenshots; $($exports.Count) repositories; signed in with: $provider). Up to $TimeoutMinutes minutes."
            $ran = Invoke-AgyProcess -FilePath $agy -ArgumentList $agyArgs -WorkingDirectory $run -ApiKey $key -TimeoutSeconds $runLimit
            if ($ran.KeyInOutput) { $leaks += "agy's output" }
            if ($ran.TimedOut) { $refusal = "agy did not finish in $(if ($runLimit % 60) { "$runLimit seconds" } else { "$($runLimit / 60) minutes" }) and was stopped, with every process it started. Its output was discarded and no report or record was saved." }
        }
        if (-not $refusal -and -not $leaks.Count) {
            if ($UseApiKey) { $signedIn = Get-AgySignIn $runLog }
            $code = $ran.ExitCode
            $body = ($ran.Output | Where-Object { $_ -notmatch 'You are not logged into Antigravity' }) -join "`n"
            $verdict = ($body -split "`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
            $header = @(
                "# Audit of $repoName, $(Get-Date -Format 'd MMM yyyy HH:mm')", '',
                "- Tool: agy $((& $agy --version) -join ' '), $(if ($Model) { "model $Model" } else { 'default model, effort high' }), plan mode; $([int]((Get-Date) - $started).TotalMinutes) min; exit $code",
                "- Signed in with: $provider",
                "- Under audit: $what",
                "- Screenshots: $($images.Count)",
                '- Folders:', ($commits -join "`n"), '', '---', ''
            ) -join "`n"
            $reportText = $header + $body
            if ($key -and $reportText.Contains($key)) { $leaks += 'the report' }
        }
    } finally {
        # this also runs when the run is stopped (Ctrl+C) or fails, after Invoke-AgyProcess has ended agy and all it started.
        # With the key: anything agy wrote during the run (the run folder, the settings folder, agy's own folder) is searched for it
        if ($key) {
            $found = @(Find-AgyKeyCopy -ApiKey $key -Path @($run, $keyDir, $AgyHome) -Since $started.AddSeconds(-2))
            $leaks += @($found | Where-Object Result -EQ 'key' | ForEach-Object Path)
            $unchecked = @($found | Where-Object Result -EQ 'unreadable' | ForEach-Object Path)
            $unlisted = @($found | Where-Object Result -EQ 'unlisted' | ForEach-Object Path)
        }
        $key = $null
        if ($leaks.Count) {
            $ran = $null; $body = $null; $reportText = $null
            # every file that holds the key is deleted, except agy's settings.json, which this runner never changes
            $userSettings = [IO.Path]::GetFullPath((Join-Path $AgyHome 'antigravity-cli/settings.json'))
            $listedLeaks = foreach ($l in $leaks) {
                if (-not [IO.Path]::IsPathRooted($l) -or -not (Test-Path -LiteralPath $l -PathType Leaf)) { $l; continue }
                if ([IO.Path]::GetFullPath($l) -eq $userSettings) { "$l (agy's settings.json: take the key out by hand)"; continue }
                Remove-Item -LiteralPath $l -Force -ErrorAction SilentlyContinue
                if (Test-Path -LiteralPath $l) { "$l (could not be deleted: delete it by hand)" } else { "$l (deleted)" }
            }
            Write-Host ("The API key was found where it must never be. agy's output was discarded and no report or record was saved:`n  " + ($listedLeaks -join "`n  ") + "`nReplace the key: a new key in Google AI Studio, then cmdkey /generic:$ApiKeyTarget /user:gemini-api /pass.")
        }
    }
    if ($leaks.Count) { if ($refusal) { Write-Host $refusal }; exit 3 }
    if ($refusal) { throw $refusal }
    if ($UseApiKey -and $signedIn -ne 'gemini_api_key') {
        Write-Host "agy's log does not say it signed in with the API key for the audit (it says: $(if ($signedIn) { $signedIn } else { 'nothing about signing in' })). agy's output was discarded and no report or record was saved."
        exit 4
    }

    # 7. save the report
    $reports = Join-Path $repoPath 'docs/audit/reports'
    New-Item -ItemType Directory -Force $reports | Out-Null
    $report = Join-Path $reports "$stamp-$repoName.md"
    Set-Content -LiteralPath $report -Value $reportText -Encoding utf8NoBOM
    Write-Host "Report: $report"
    Write-Host "Verdict: $verdict"
    if ($code -ne 0) { exit 2 }
    # the record the release gate reads (tools/Test-ReleaseGate.ps1): only for a finished run
    # the verdict, read as the gate reads it (tools/SgcAudit.psm1); the report's SHA-256 binds a sign-off to this very report
    Import-Module (Join-Path $PSScriptRoot 'SgcAudit.psm1') -Force
    $word = Get-AuditVerdict $body
    $stillClean = $isClean -and ((git -C $repoPath rev-parse HEAD).Trim() -eq $repoHead)
    $record = [ordered]@{
        kind = 'audit'; repo = $repoName; commit = $repoHead; clean = $stillClean; release = [bool]$Release; provider = $provider
        mode = $(if ($Baseline) { 'baseline' } else { "diff from $Base" }); verdict = $word; report = $report
        reportSha256 = (Get-FileHash -LiteralPath $report -Algorithm SHA256).Hash.ToLowerInvariant()
        time = (Get-Date).ToString('o'); screenshots = $images.Count; mounted = @($commits)
    }
    Set-Content -LiteralPath ($report -replace '\.md$', '.json') -Value ($record | ConvertTo-Json -Depth 4) -Encoding utf8NoBOM
    if ($word -eq 'UNKNOWN') { Write-Host 'The report does not start with PASS, PASS WITH MINOR FIXES or FAIL: the release gate counts it as not passed.' }
    if ($verdict -match '\bFAIL\b') { exit 1 }
    exit 0
} finally {
    # the scratch folder is trusted by agy and must stay empty between runs
    $own = [ordered]@{ 'the run folder' = $run }
    if ($keyDir) { $own['the settings folder'] = $keyDir }
    foreach ($o in $own.GetEnumerator()) {
        Remove-Item -LiteralPath $o.Value -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $o.Value) { Write-Host "Not all of $($o.Name) ($($o.Value)) could be deleted: delete it by hand before the next run." }
    }
    # with the key: what could not be opened, or looked in, was not checked for it, so it is neither called a copy of the key
    # nor deleted on its own; what was in the run's own folders went with them, unless they could not be deleted
    function Get-UncheckedLine([string]$Path, [string]$Outside) {
        $full = [IO.Path]::GetFullPath($Path)
        foreach ($o in $own.GetEnumerator()) {
            $in = [IO.Path]::GetFullPath($o.Value).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
            if (-not $full.StartsWith($in, [StringComparison]::OrdinalIgnoreCase)) { continue }
            if (Test-Path -LiteralPath $full) { return "$Path (in $($o.Name), which could not be deleted: delete it by hand)" }
            return "$Path (deleted with $($o.Name))"
        }
        "$Path (left as it is: $Outside)"
    }
    if ($unchecked.Count) {
        Write-Host ("These were written during the run but could not be opened, so they were not checked for the API key:`n  " + (@($unchecked | ForEach-Object { Get-UncheckedLine $_ 'look at it by hand' }) -join "`n  "))
    }
    if ($unlisted.Count) {
        Write-Host ("These folders could not be looked in, so what is in them was not checked for the API key:`n  " + (@($unlisted | ForEach-Object { Get-UncheckedLine $_ 'look in it by hand' }) -join "`n  "))
    }
}
