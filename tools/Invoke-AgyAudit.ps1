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

agy runs as `agy --mode plan --agent sgc-auditor-<random> --settings '{"useG1Credits":false}' --effort high --output-format json -p` (plan mode is
read-only, and the agent, defined in the run folder, has read_file as its only tool; the setting, for this run only, stops it at the plan's quota instead of spending paid credits), from the trusted scratch
folder ($HOME/agy-scratch by default), which is emptied again afterwards. The report is the response in agy's JSON
envelope (everything agy printed when there is no envelope), saved with a header naming the commits and inputs to
<Repo>/docs/audit/reports/<time>-<repo>.md (the main checkout's when <Repo> is a worktree). Reports stay on this PC (git-ignored): they can describe weaknesses that are
not fixed yet.

No password, key or token may go to agy: keep them out of what is audited. Three kinds of content go, each copied into the
run folder first:
- every mounted repository, as an export of its committed files (each file at HEAD as git stores it, with a list of them in
  files-<repository>.md), never as the live working folder, so ignored files in it (key backups, probe output, notes, local
  settings) stay on this PC. sgc-shared beside an app is exported at the commit that app pins, which is what the app is built
  with: one folder for each commit pinned, and nothing is sent when no checkout here has that commit. A release audit of an app
  always has it, from the app's own lib/sgc-shared when no other is mounted. The record names it (sharedPin);
- without -Baseline, the diff from -Base to the working tree, which holds uncommitted changes and the whole text of new
  files that git does not ignore, and the changes in a submodule with it (uncommitted ones too; new files there must be
  added first);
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

.PARAMETER SinceRelease
With -Release: audits what changed since the audit of the last release, not the whole repository. The change folder holds the
change to every file with 5 lines of context, but for the tests off the security boundary, which MANIFEST.md only lists; the
auditor also reads in full each changed file of the product on the security boundary (tools/SgcAudit.psm1 Get-SinceReading). The
saved prompt is followed by docs/audit/agy-since-prompt.md. earlier-findings.md holds what the last release left open. The pictures
are those of an audit of the whole repository. Refused, before anything is sent, whenever the gate would not take it: without a
release tag or the audits of that release on this PC, past the limit (1,200,000 bytes to read), or after three in a row. A version
with a new first number (1.0.0) needs the whole repository: the gate refuses this one at its version bump.

.PARAMETER Verify
With -Release: a verify audit, the follow-up of a fix cycle. It audits the change since the audit before it: of the release audits
of an earlier commit made since the last release, the one newest in history (Find-VerifyBase). The change folder holds that change
commit to commit, the shared library's change written out in full, as parts of at most 46,080 bytes (the most agy reads of a file at
once) cut between files, with 5 lines of context (20 in the shared library's change) and Markdown outside a submodule as a word diff
when that is shorter, and MANIFEST.md listing each file, its lines added and removed and its part (tools/SgcAudit.psm1
Get-VerifyChangeParts; the limit and the gate still count the change as Get-VerifyScope reads it). earlier-findings.md holds every
BLOCKER and MAJOR still open after that audit, signed off or not, and does not say which are. The saved prompt is followed by
docs/audit/agy-verify-prompt.md, which asks for an Earlier findings section saying FIXED or NOT FIXED for each. Refused, before
anything is sent, whenever the gate would not take it (Test-AuditChain): among others when the change since that audit, or since the
one this release began with, is past the limit of a verify (150 files or 6,000 changed lines). Below, "the full audit" is the one
this release began with, of the whole repository or of the change since the last release.
The model, unless -Model names one: gemini-4-neon-high, or the full audit's own model when the
change touches the security boundary: a path on the family's own list (tools/SgcAudit.psm1 Get-SensitivePaths), or one that
sensitivePaths in docs/audit/release-gate.json names, at the earlier commit or the one under audit (a folder when it
ends in /, otherwise a wildcard pattern). When the change touches such a path, a -Model other than the full audit's
is refused unless -OwnerApprovedVerifyModel is given, a plain switch used only on the Product Owner's word. A verify is shown only the pictures
that changed since the full audit, as its picture manifest records them; every picture (or the chosen set below, with
every changed picture) when the change touches DESIGN_SYSTEM.md or src/Sgc.Shell/Design/ (in the repository or in
lib/sgc-shared) or docs/audit/layouts.json, or when the chosen set holds an unchanged picture the full audit was not
shown. Sent every picture with no index of the runner's own, it is also given the names of those that changed
(changed-pictures.md). Every picture when the full audit has no manifest that can be read, or its manifest has changed
since the full audit recorded it: then what changed is not known.

When docs/audit/layouts.json, committed in the commit under audit, says which states stand for each of the app's layouts,
an audit is shown a chosen set of the pictures instead of all of them (tools/SgcAudit.psm1 Select-AuditPictures): every
picture of those states, every other state once, or by its wording when the layout names a wording file in the screenshots
folder with a heading and text for it, and every picture changed since the full audit. In a release audit a wording file
counts only when tools/Update-AuditScreens.ps1 wrote it in this run: else its states are shown as pictures, and the record
names it (screenshotsWordingStale). A verify shown only what changed is also sent each of those wording files that changed, and one picture of each state the full audit was shown only by its
wording whose wording has changed or is gone; a verify whose full audit, shown a chosen set, has no wordingStates field
in its record is shown the chosen set. The runner writes the set's INDEX.md from the file and the picture names, and sends
of each wording file only the sections of the states it shows; no other .md file of the app is sent. The full set stays on
this PC. When the file cannot be read or followed, every picture is shown (a verify shown only what changed: those
pictures, the app's own .md files, and one picture of each state the full audit was shown only by its wording, chosen
as Select-AuditPictures chooses it), and the record says why.

Every finished run also writes <report>.json beside the report: the commit, whether the tree was clean, whether it was a
release audit, the verdict (read by tools/SgcAudit.psm1, as the gate reads it), the report's SHA-256 (reportSha256),
which a sign-off of the report names, the model with why it was chosen, the pictures sent and how many there were
(screenshots, screenshotsTotal), and the tokens the run used (usage: input, output, thinking, cache-read and total, from
agy's envelope; null when agy gave none) with agy's conversation id. The record of a verify, or of the change since the last release
(its kind is audit-since), also names the audit it follows (base, baseReport, baseReportSha256), the size of the change (changedFiles,
changedLines, and readBytes for the second) and the sensitive paths it touches. Every record says which pictures were sent (screenshotsChoice, and screenshotsSent: their paths, the wording
files with them); a verify's also names the pictures and .md files of the full audit's manifest that are gone
(screenshotsGone), as its prompt does. Any other run also writes <report>.screenshots.sha256, its picture manifest: the SHA-256 and path of
every picture and .md file in the screenshots folder at the time, shown or not, in the format of sha256sum; its record
holds the manifest's own SHA-256 (screenshotsManifestSha256), and the states it was shown only by their wording, each to
the SHA-256 of that wording (wordingStates); a verify's names the states it was shown again as a picture for that reason
(screenshotsReworded).

.EXAMPLE
pwsh -File lib/sgc-shared/tools/Invoke-AgyAudit.ps1 -Repo . -Base origin/main -AddDir lib/sgc-shared
.EXAMPLE
pwsh -File tools/Invoke-AgyAudit.ps1 -Repo ../PuddleJumper -Baseline -AddDir ., ../Chappaai, ../MALP
.EXAMPLE
pwsh -File lib/sgc-shared/tools/Invoke-AgyAudit.ps1 -Repo . -Release -SinceRelease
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
    [switch]$SinceRelease,
    [switch]$Verify,
    [switch]$OwnerApprovedExtraCycle,
    [switch]$OwnerApprovedVerifyModel
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3
$env:GIT_NO_REPLACE_OBJECTS = '1'   # the commits as they are, not what git replace puts in their place
# arguments reach agy as written, quotes inside them included (--settings is JSON)
$PSNativeCommandArgumentPassing = 'Standard'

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
    $m = [Collections.Hashtable]::new([StringComparer]::Ordinal)
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        if ($line -match '^([0-9a-f]{64})  (\S.*)$') { $m[$Matches[2]] = $Matches[1] } elseif ($line.Trim()) { return $null }
    }
    return $m
}

# the names in order of their characters' codes, the same on every PC whatever its language
# (it returns the array as one object, so a single name stays a list in a record: pipe it only in parentheses)
function Get-OrdinalSorted([string[]]$Names) {
    $a = [string[]]@($Names | Where-Object { $null -ne $_ })
    [Array]::Sort($a, [StringComparer]::Ordinal)
    return ,$a
}

# git run with its arguments passed one by one, its output read as bytes (a file's content is not text, and a name is
# not cut at a new line), and with no object replaced by another (git replace); $Stdin is written to its input while its output is read, so neither side can block the other.
function Invoke-GitBytes([string]$Repo, [string[]]$GitArgs, [byte[]]$Stdin = @()) {
    # by its full path: a bare name would first be looked for in the current folder, which can be the repository's own
    $psi = [Diagnostics.ProcessStartInfo]::new((Get-Command git -CommandType Application -TotalCount 1).Source)
    foreach ($a in @('--no-replace-objects', '-C', $Repo) + $GitArgs) { $psi.ArgumentList.Add($a) }
    $psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
    $p = [Diagnostics.Process]::Start($psi)
    try {
        $out = [IO.MemoryStream]::new()
        $copy = $p.StandardOutput.BaseStream.CopyToAsync($out)
        $err = $p.StandardError.ReadToEndAsync()
        if ($Stdin.Length) { $p.StandardInput.BaseStream.Write($Stdin, 0, $Stdin.Length) }
        $p.StandardInput.Close()
        $copy.Wait(); $p.WaitForExit()
        if ($p.ExitCode -ne 0) { throw "git $($GitArgs -join ' ') failed in $Repo`: $($err.Result.Trim())" }
        return ,$out.ToArray()
    } finally { $p.Dispose() }
}

# The files committed at $Commit in $Repo, written under $Dest byte for byte from git's own copy (git cat-file), so no
# attribute, filter or setting of the repository or this PC (export-ignore, export-subst, ident, eol, a smudge filter) can
# leave a file out or change what is in it. A link is written as a file holding its target; a submodule is left out (it is
# mounted on its own). Returns the paths written. Throws, writing nothing more, on a path that would land outside $Dest or
# that this PC cannot hold as it is.
function Export-CommittedFiles([string]$Repo, [string]$Commit, [string]$Dest) {
    $utf8 = [Text.UTF8Encoding]::new($false, $true)
    $tree = $utf8.GetString((Invoke-GitBytes $Repo @('ls-tree', '-r', '-z', '--full-tree', $Commit)))
    $files = [Collections.Generic.List[object]]::new()
    foreach ($e in $tree.Split([char]0)) {
        if (-not $e) { continue }
        if ($e -notmatch '(?s)^(\d{6}) (\w+) ([0-9a-f]+)\t(.+)\z') { throw "git ls-tree gave a line that cannot be read in $Repo." }
        if ($Matches[2] -eq 'commit') { continue }
        if ($Matches[2] -ne 'blob') { throw "git ls-tree gave a $($Matches[2]) at $($Matches[4]) in $Repo." }
        $files.Add([pscustomobject]@{ Id = $Matches[3]; Path = $Matches[4] })
    }
    $root = [IO.Path]::GetFullPath($Dest).TrimEnd('\') + '\'
    $bad = [IO.Path]::GetInvalidFileNameChars()
    $written = [Collections.Generic.List[string]]::new()
    New-Item -ItemType Directory -Force $root | Out-Null
    if (-not $files.Count) { return ,$written }   # a commit can hold a submodule and no file
    $data = Invoke-GitBytes $Repo @('cat-file', '--batch') ([Text.Encoding]::ASCII.GetBytes((($files | ForEach-Object Id) -join "`n") + "`n"))
    $at = 0
    foreach ($f in $files) {
        $nl = [Array]::IndexOf($data, [byte]10, $at)
        if ($nl -lt 0) { throw "git cat-file ended early in $Repo." }
        $header = [Text.Encoding]::ASCII.GetString($data, $at, $nl - $at)
        if ($header -notmatch "^$($f.Id) blob (\d+)$") { throw "git cat-file did not give the file $($f.Path) in $Repo ($header)." }
        $size = [int]$Matches[1]; $at = $nl + 1
        if ($at + $size + 1 -gt $data.Length -or $data[$at + $size] -ne 10) { throw "git cat-file ended early in $Repo." }
        $parts = $f.Path.Split('/')
        if (@($parts | Where-Object { $_ -in '', '.', '..' -or $_.IndexOfAny($bad) -ge 0 -or $_.EndsWith('.') -or $_.EndsWith(' ') -or $_ -match '^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\..*)?$' }).Count) { throw "The committed file $($f.Path) in $Repo has a name this PC cannot hold as it is. Nothing was sent." }
        $full = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $f.Path.Replace('/', '\')))
        if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "The committed file $($f.Path) in $Repo would be written outside its export. Nothing was sent." }
        if ([IO.File]::Exists($full) -or [IO.Directory]::Exists($full)) { throw "The committed file $($f.Path) in $Repo has the name of another committed file in another case, which this PC cannot hold as two. Nothing was sent." }
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($full))
        $fs = [IO.FileStream]::new($full, [IO.FileMode]::CreateNew)
        try { $fs.Write($data, $at, $size) } finally { $fs.Dispose() }
        $written.Add($f.Path); $at += $size + 1
    }
    if ($at -ne $data.Length) { throw "git cat-file gave more than was asked in $Repo." }
    return ,$written
}


# A verify run's default model: the family's everyday audit model.
$VerifyModel = 'gemini-4-neon-high'

$agy = Find-Agy
$sharedRoot = Split-Path -Parent $PSScriptRoot
$promptPath = Join-Path $sharedRoot 'docs/audit/agy-audit-prompt.md'
$verifyPromptPath = Join-Path $sharedRoot 'docs/audit/agy-verify-prompt.md'
$specPath = Join-Path $sharedRoot 'DESIGN_SYSTEM.md'
$sincePromptPath = Join-Path (Split-Path -Parent $verifyPromptPath) 'agy-since-prompt.md'
foreach ($p in $promptPath, $specPath, $verifyPromptPath, $sincePromptPath) { if (-not (Test-Path -LiteralPath $p)) { throw "Missing $p" } }
Import-Module (Join-Path $PSScriptRoot 'SgcAudit.psm1') -Force
if ($Verify -and -not $Release) { throw 'A verify audit is a release audit: use -Verify with -Release.' }
if ($SinceRelease -and -not $Release) { throw 'An audit of the change since the last release is a release audit: use -SinceRelease with -Release.' }
if ($SinceRelease -and ($Verify -or $Baseline)) { throw 'Use -SinceRelease without -Verify and -Baseline: each reads something else.' }
if ($Verify -and $Baseline) { throw 'A verify audit audits the change since the last full audit, not the whole repository: use -Verify without -Baseline.' }
# every git command runs in a repository's real folder, whatever links lead to it; the auditor sees the name it was given by
$givenPath = (Resolve-Path -LiteralPath $Repo).ProviderPath
$repoPath = Resolve-RealPath $givenPath
$repoName = Split-Path -Leaf $givenPath
$mounts = [Collections.Generic.List[string]]::new(); $mountNames = @{}
function Add-Mount([string]$Given) {
    $real = Resolve-RealPath $Given
    if ($mountNames.ContainsKey($real)) { return }
    $mountNames[$real] = Split-Path -Leaf $Given; $mounts.Add($real)
}
Add-Mount $givenPath
# sgc-shared itself, by its folder's name or, in a worktree of another name, by what it holds
function Test-IsShared([string]$Real) {
    if ($mountNames[$Real] -eq 'sgc-shared') { return $true }
    foreach ($f in 'tools/Invoke-AgyAudit.ps1', 'src/Sgc.Shell') { git -C $Real cat-file -e "HEAD:$f" 2>$null; if ($LASTEXITCODE -ne 0) { return $false } }
    return $true
}
# pwsh -File hands "a, b" over as one string, so a comma-separated list is split here
foreach ($a in @($AddDir | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })) { Add-Mount (Resolve-Path -LiteralPath $a).ProviderPath }
if ($Model -match '^claude') { throw 'Use a Gemini model: the audit is a second opinion from another company.' }
$repoHead = (git -C $repoPath rev-parse HEAD).Trim()
$isClean = @(git -C $repoPath status --porcelain --untracked-files=normal --ignore-submodules=none | Where-Object { $_ }).Count -eq 0

$refreshStart = $null; $refreshEnd = $null   # when the release audit's screenshot refresh began and ended
if ($Release) {
    if (-not $isClean) { throw 'A release audit needs a clean tree: commit first, so the audit is of exactly the commit that will be released.' }
    $Baseline = -not $Verify -and -not $SinceRelease
    if (-not @($AddDir | Where-Object { $_ }).Count) {
        foreach ($n in 'sgc-shared', 'PuddleJumper', 'Chappaai', 'MALP') {
            $p = Join-Path (Split-Path -Parent $givenPath) $n
            if (Test-Path -LiteralPath (Join-Path $p '.git')) { Add-Mount $p }
        }
        $lib = Join-Path $repoPath 'lib/sgc-shared'
        if ($mounts.Count -eq 1 -and (Test-Path -LiteralPath (Join-Path $lib '.git'))) { Add-Mount $lib }
    }
    # an app's release is audited with the shared library it ships, so the library is always there
    if ((Get-SharedPin $repoPath $repoHead) -and -not @($mounts | Where-Object { Test-IsShared $_ }).Count) {
        $lib = Join-Path $repoPath 'lib/sgc-shared'
        if (-not (Test-Path -LiteralPath (Join-Path $lib '.git'))) { throw "$repoName pins sgc-shared, and no checkout of it is mounted or in lib/sgc-shared: fetch it (git submodule update --init) and run again. Nothing was sent." }
        Add-Mount $lib
    }
    # the cycle cap: the release audits since the last release tag, from the one list the base of a verify is chosen from: this
    # checkout's records and, from a worktree, the main checkout's (a record copied from one to the other is one audit)
    $counted = [Collections.Generic.HashSet[string]]::new()
    foreach ($r in @(Get-ReleaseAudits @(Get-AuditRecords $repoPath) $repoPath $repoHead -Aside)) { [void]$counted.Add("$($r.commit) $($r.time)") }
    $since = $counted.Count
    if ($since -ge 3 -and -not $OwnerApprovedExtraCycle) {
        throw "$since release audits have run since the last release: the first and two fix-and-audit-again cycles. Stop and bring the open BLOCKER and MAJOR findings to the Product Owner; only with their word, run again with -OwnerApprovedExtraCycle."
    }
    if (-not $Verify -and -not $SinceRelease) {
        # another audit of this commit whose findings cannot be told: the gate would take no second one, so nothing is spent on it
        $stuck = (Test-OtherRuns ([pscustomobject]@{ kind = 'audit'; mode = 'baseline'; release = $true; commit = $repoHead; time = [DateTime]::UtcNow; reportSha256 = 'none yet' }) @(Get-AuditRecords $repoPath) -Unreadable).Why
        if ($stuck) { throw "The release gate would not take this audit: $stuck. Nothing was sent." }
    }
    $shotScript = Join-Path $repoPath 'tools/Update-AuditScreens.ps1'
    if (Test-Path -LiteralPath $shotScript) {
        Write-Host 'Refreshing the screenshots (tools/Update-AuditScreens.ps1)...'
        $refreshStart = [DateTime]::UtcNow
        & pwsh -NoProfile -File $shotScript
        if ($LASTEXITCODE -ne 0) { throw "tools/Update-AuditScreens.ps1 failed (exit $LASTEXITCODE): no release audit without fresh screenshots." }
        $refreshEnd = [DateTime]::UtcNow
    }
}

$modelReason = if ($Model) { 'named with -Model' } else { "agy's default model at effort high" }
$scope = $null; $reading = $null; $followed = $null; $earlier = @()
if ($Verify -or $SinceRelease) {
    # the audit it follows, and whether the gate would take this one: asked of the gate's own check before anything is spent
    # (tools/SgcAudit.psm1, Test-AuditChain), with the change counted as the record will say it
    $records = @(Get-AuditRecords $repoPath)
    $followed = if ($Verify) { Find-VerifyBase $records $repoPath $repoHead } else { Find-SinceBase $records $repoPath $repoHead }
    if (-not $followed) {
        throw $(if ($Verify) { 'No release audit of an earlier commit on this line of history, since the last release tag, is on this PC, or no one of them follows all the others: run the full audit (-Release without -Verify).' }
            else { 'The last release cannot be told, or no audit of it is on this PC: run the audit of the whole repository (-Release without -SinceRelease).' })
    }
    $baseShort = ([string]$followed.commit).Substring(0, 9)
    $scope = Get-VerifyScope $repoPath ([string]$followed.commit) $repoHead @(Get-SensitivePaths $repoPath @([string]$followed.commit, $repoHead))
    if ($SinceRelease) { $reading = Get-SinceReading $repoPath ([string]$followed.commit) $repoHead $scope }
    $draft = [pscustomobject]@{
        kind = $(if ($Verify) { 'audit' } else { 'audit-since' }); mode = $(if ($Verify) { 'verify' } else { 'since' }); release = $true; clean = $true; commit = $repoHead
        base = [string]$followed.commit; baseReportSha256 = [string]$followed.reportSha256; changedFiles = $scope.Files.Count; changedLines = $scope.Lines
        readBytes = $(if ($reading) { $reading.Bytes } else { $null })
    }
    $line = Test-AuditChain $draft $records $repoPath -Draft
    $why = @($line.Problems)
    if ($line.Passed) { $why = @($line.Links | Where-Object { $_ -ne $draft } | ForEach-Object { Test-SharedPin $_ $repoPath } | Where-Object { $_ }) }
    if ($why.Count) { throw "The release gate would not take this $(if ($Verify) { 'verify' } else { 'audit' }): $($why -join '; '). Run the full audit (-Release without $(if ($Verify) { '-Verify' } else { '-SinceRelease' })). Nothing was sent." }
    $earlier = @($line.Asked)
}
if ($Verify) {
    # the audit this release began with: its model reads the security boundary again, and the pictures are compared with those it saw
    $fullAudit = $line.Root
    $baseReport = [string]$fullAudit.report
    $sinceFull = if ([string]$fullAudit.commit -eq [string]$followed.commit) { $scope } else { Get-VerifyScope $repoPath ([string]$fullAudit.commit) $repoHead }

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
            if ($null -eq $fullModel) { throw "The change touches the security boundary ($($scope.Sensitive[0])), and the model of the full audit cannot be told: name it with -Model." }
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
    # 1. each repository goes in as an export of its committed files only (as git stores them), never the live folder: a
    # working folder can hold ignored files (backups of keys, probe output, notes, settings) that must not leave this PC
    $exports = [Collections.Generic.List[string]]::new(); $commits = [Collections.Generic.List[string]]::new()
    # what is exported: each repository at its last commit, but sgc-shared beside an app at the commit each app pins, which is
    # what that app is built with, one folder for each pin (sgc-shared#162). When sgc-shared itself is under audit, at its last commit
    $plan = [Collections.Generic.List[object]]::new(); $sharedPin = $null
    $sharedMounts = @($mounts | Where-Object { Test-IsShared $_ })
    $pins = [ordered]@{}   # each pinned commit, with the apps that pin it
    foreach ($m in $mounts) {
        if ($sharedMounts -contains $m) { continue }
        git -C $m rev-parse --verify --quiet 'HEAD^{commit}' >$null 2>$null
        if ($LASTEXITCODE -ne 0) { throw "$m is not a git repository with a commit: only committed files are ever sent." }
        $pin = Get-SharedPin $m 'HEAD'
        $plan.Add([pscustomobject]@{ From = $m; Commit = 'HEAD'; Name = $mountNames[$m]; Note = $(if ($pin) { "; it pins sgc-shared at commit $($pin.Substring(0, 9))" } else { '' }) })
        if ($pin) { if (-not $pins.Contains($pin)) { $pins[$pin] = @() }; $pins[$pin] += $mountNames[$m] }
    }
    if ($sharedMounts.Count) {
        if ($sharedMounts -contains $repoPath -or -not $pins.Count) {
            foreach ($m in $sharedMounts) { $plan.Add([pscustomobject]@{ From = $m; Commit = 'HEAD'; Name = $mountNames[$m]; Note = '' }) }
        } else {
            $first = $true
            foreach ($pin in $pins.Keys) {
                # from any checkout that has the commit: a mounted one, or an app's own lib/sgc-shared; never another commit instead
                $from = $null
                foreach ($c in $sharedMounts + @($mounts | Where-Object { $sharedMounts -notcontains $_ } | ForEach-Object { Join-Path $_ 'lib/sgc-shared' })) {
                    if (-not (Test-Path -LiteralPath (Join-Path $c '.git'))) { continue }
                    git -C $c cat-file -e "$pin^{commit}" 2>$null
                    if ($LASTEXITCODE -eq 0) { $from = $c; break }
                }
                if (-not $from) { throw "$($pins[$pin] -join ' and ') pins sgc-shared at commit $pin, which no checkout here has: fetch it (git -C $($sharedMounts[0]) fetch) and run again. Nothing was sent." }
                $plan.Add([pscustomobject]@{ From = $from; Commit = $pin; Name = $(if ($first) { 'sgc-shared' } else { "sgc-shared-$($pin.Substring(0, 9))" }); Note = "; the commit $($pins[$pin] -join ' and ') pins" })
                $first = $false
                if ($pins[$pin] -contains $repoName) { $sharedPin = $pin }
            }
        }
    }
    foreach ($x in $plan) {
        $m = $x.From; $name = $x.Name
        if (Test-Path -LiteralPath (Join-Path $run $name)) { throw "Two of the repositories are named $name`: the auditor could not tell them apart. Nothing was sent." }
        $head = git -C $m rev-parse --verify --quiet "$($x.Commit)^{commit}" 2>$null
        if (-not $head) { throw "$m is not a git repository with a commit: only committed files are ever sent." }
        $short = git -C $m rev-parse --short $head
        $dest = Join-Path $run $name
        $written = Export-CommittedFiles $m $head $dest
        # the export must hold every committed file, no more: what is in the folder is checked against what was written
        $committed = [Collections.Generic.HashSet[string]]::new([string[]]$written, [StringComparer]::Ordinal)
        $exported = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($f in [IO.Directory]::EnumerateFiles($dest, '*', [IO.EnumerationOptions]@{ RecurseSubdirectories = $true; AttributesToSkip = 0 })) { [void]$exported.Add([IO.Path]::GetRelativePath($dest, $f).Replace('\', '/')) }
        if (-not $committed.SetEquals($exported)) {
            $left = @($committed | Where-Object { -not $exported.Contains($_) } | Sort-Object -CaseSensitive)
            $more = @($exported | Where-Object { -not $committed.Contains($_) } | Sort-Object -CaseSensitive)
            throw "The export of $name does not hold exactly its committed files$(if ($left.Count) { "; left out: $($left -join ', ')" })$(if ($more.Count) { "; not committed: $($more -join ', ')" }). Nothing was sent."
        }
        # the list of its files, so an auditor that can only read files can find them
        $sorted = [string[]]@($written); [Array]::Sort($sorted, [StringComparer]::Ordinal)
        $listText = (@("# The committed files of $name at commit $short, one per line", '') + $sorted) -join "`n"
        # checked whole as well as in its parts, since a cut between parts could split a token in a file's name
        if ($listText -match $SecretText) { throw "A committed file name in $name looks like a private key or an access token. Nothing was sent." }
        $lists = Split-TextBytes $listText 46080   # a list of its parts (never wrapped again: @() would make it one part)
        $listNames = for ($i = 0; $i -lt $lists.Count; $i++) { $ln = if ($lists.Count -eq 1) { "files-$name.md" } else { "files-$name-$($i + 1).md" }; [IO.File]::WriteAllText((Join-Path $run $ln), $lists[$i], [Text.UTF8Encoding]::new($false)); $ln }
        $exports.Add($dest); $commits.Add("- $name at commit $short (committed files only), in the folder $name; its files are listed in $(@($listNames) -join ', ')$($x.Note)")
    }

    # 2. the change under audit
    if ($Verify -or $SinceRelease) {
        foreach ($n in $scope.Files) { foreach ($p in $SecretNames) { if ((Split-Path -Leaf $n) -like $p) { throw "The change touches $n, which looks like a secret file. Nothing was sent." } } }
        if ($scope.Patch -match $SecretText) { throw 'The change contains text that looks like a private key or an access token. Nothing was sent.' }
        # the change as files of at most agy's read of one file, cut between files, with a manifest of them (tools/SgcAudit.psm1)
        $change = Get-VerifyChangeParts $repoPath ([string]$followed.commit) $repoHead $scope -Reading $reading
        if ($change.Problems.Count) { throw "The change since the audit of $baseShort cannot be cut into its files ($($change.Problems -join '; ')): run the full audit." }
        # a part may end inside a long line, so the whole of what is sent is checked here as well as file by file before agy starts
        if ((($change.Parts -join '') + "`n" + $change.Manifest) -match $SecretText) { throw 'The change contains text that looks like a private key or an access token. Nothing was sent.' }
        $changeDir = Join-Path $run 'change'
        New-Item -ItemType Directory -Force $changeDir | Out-Null
        $width = [Math]::Max(2, "$($change.Parts.Count)".Length)
        for ($i = 0; $i -lt $change.Parts.Count; $i++) {
            [IO.File]::WriteAllText((Join-Path $changeDir "part-$("$($i + 1)".PadLeft($width, '0')).diff"), $change.Parts[$i], [Text.UTF8Encoding]::new($false))
        }
        [IO.File]::WriteAllText((Join-Path $changeDir 'MANIFEST.md'), $change.Manifest, [Text.UTF8Encoding]::new($false))
        # the earlier findings: each one's whole text from the report, under its name, and nothing else
        $earlierText = @('# Earlier findings', '', "BLOCKER and MAJOR findings of earlier audits of $repoName, up to commit $baseShort, that no audit since has found fixed.", '')
        if ($earlier.Count) { foreach ($f in $earlier) { $earlierText += @("## $($f.Id)", '', ($f.Text -replace '^#{1,6}\s+(?i:finding\s+)?#?\d+\s*[.):]?\s+', ''), '') } }
        else { $earlierText += @('No findings.', '') }
        Set-Content -LiteralPath (Join-Path $run 'earlier-findings.md') -Value ($earlierText -join "`n") -Encoding utf8NoBOM
        $what = "the change in $repoName from commit $baseShort ($(if ($Verify) { 'the audit before this one' } else { 'the audit of the last release' })) to commit $($repoHead.Substring(0, 9)), in the change folder of the current folder: MANIFEST.md lists its $(if ($scope.Files.Count -eq 1) { 'file' } else { "$($scope.Files.Count) files" }) and the lines each adds and removes, and " + $(if (-not $change.Parts.Count) { 'there are no parts' } elseif ($change.Parts.Count -eq 1) { "part-$('1'.PadLeft($width, '0')).diff holds the diff" } else { "$($change.Parts.Count) parts hold the diff (part-$('1'.PadLeft($width, '0')).diff to part-$("$($change.Parts.Count)".PadLeft($width, '0')).diff)" })
    } elseif ($Baseline) {
        $what = "the whole repository $repoName at its last commit (baseline: no diff), in the folder $repoName"
    } else {
        $names = @(git -C $repoPath diff --name-only --ignore-submodules=none $Base)
        $untracked = @(git -C $repoPath ls-files --others --exclude-standard)
        foreach ($n in $names + $untracked) { foreach ($p in $SecretNames) { if ((Split-Path -Leaf $n) -like $p) { throw "The change touches $n, which looks like a secret file. Nothing was sent." } } }
        # a submodule's change as the files it changes, so a new pin of sgc-shared shows what it brings in; no setting may hide it
        $diff = (git -C $repoPath diff --no-ext-diff --no-textconv --ignore-submodules=none --stat --patch --submodule=diff $Base) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "git could not show the change against $Base in $repoPath. Nothing was sent." }
        # git goes on, and says it worked, when it cannot show a submodule's files: a heading with none of them under it
        if ($diff -cmatch '(?m)^(\(diff failed\)|Submodule .*\((commits not present|diff failed)\):?)\r?$' -or $diff -cmatch '(?m)^Submodule .*\(new submodule\):?\r?$(?!\r?\ndiff --git )') { throw "The change against $Base in $repoPath cannot be shown in full: a submodule's commits are not here. Fetch them (git submodule update --init) and run again. Nothing was sent." }
        if ($diff -cmatch '(?m)^Submodule (.+) contains untracked content\r?$') { throw "$($Matches[1]) holds new files that git does not track yet, which the diff would leave out: add or remove them, and run again. Nothing was sent." }
        # the names inside a submodule are not in the list above
        foreach ($row in ($diff -split "`n")) {
            if (-not $row.StartsWith('diff --git ', [StringComparison]::Ordinal)) { continue }
            $leaf = $row.TrimEnd("`r", '"').Split('/')[-1]
            foreach ($p in $SecretNames) { if ($leaf -like $p) { throw "The change touches $leaf, which looks like a secret file. Nothing was sent." } }
        }
        foreach ($u in $untracked) { $diff += "`n" + ((git -C $repoPath diff --no-index --patch -- /dev/null $u 2>$null) -join "`n") }
        if ($diff -match $SecretText) { throw 'The diff contains text that looks like a private key or an access token. Nothing was sent.' }
        if (-not $diff.Trim()) { throw "No changes against $Base in $repoPath. Use -Baseline to audit the whole repository, or -Base <ref>." }
        Set-Content -LiteralPath (Join-Path $run 'change.diff') -Value $diff -Encoding utf8NoBOM
        $what = "the git diff of $repoName from $Base to the working tree, in change.diff ($($names.Count + $untracked.Count) files)"
    }

    # a release audit is also told which tests and which files that say what is checked changed (sgc-labs/sgc-shared#186): the lists of
    # tools/Test-WeakenedTests.ps1 since the audit it follows, or since the last release, without its verdict or its advice
    $testsLine = $null
    if ($Release) {
        $testsFrom = if ($followed) { [string]$followed.commit } else { $last = Get-LastRelease $repoPath $repoHead; if ($last) { [string]$last.Commit } }
        $testsText = @('# Changed tests and checks', '')
        if ($testsFrom) {
            $guardOut = @(& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot 'Test-WeakenedTests.ps1') -Repo $repoPath -Base $testsFrom -Head $repoHead 2>&1 | ForEach-Object { [string]$_ })
            if (-not $guardOut.Count -or $guardOut[0] -cnotmatch '^(Weakened tests: none found|Stopped: tests or checks were made weaker) \(') { throw "tools/Test-WeakenedTests.ps1 could not list the changed tests: $($guardOut | Select-Object -First 3). Nothing was sent." }
            # not the rows about a line of a commit's message: they quote it, or say what to do about it. Nor anyone's reason for a loss: only that none replaces it
            $testsRows = @($guardOut | Where-Object { $_.StartsWith('  ', [StringComparison]::Ordinal) -and $_ -cnotmatch '^  [0-9a-f]{7}(: this line cannot be read: | (says|has a comma) .*correct the line or take it out$)' } | ForEach-Object { '- ' + ($_.Trim() -creplace "\. Put them back, or say why in that commit's message: .*$", '' -creplace '(is skipped and names no issue): .*$', '$1' -creplace '\)\. None: .*$', '). Nothing named in their place') })
            $testsText += @("In $repoName, commit by commit, from $($testsFrom.Substring(0, 9)) to $($repoHead.Substring(0, 9)).", '') + $(if ($testsRows.Count) { $testsRows } else { 'None.' })
            $testsParts = Split-TextBytes (($testsText -join "`n") + "`n") 46080   # a list of its parts, never wrapped again
            $testsNames = for ($i = 0; $i -lt $testsParts.Count; $i++) { $tn = if ($testsParts.Count -eq 1) { 'tests-and-checks.md' } else { "tests-and-checks-$($i + 1).md" }; [IO.File]::WriteAllText((Join-Path $run $tn), $testsParts[$i], [Text.UTF8Encoding]::new($false)); $tn }
            $testsLine = "Changed tests and checks since commit $($testsFrom.Substring(0, 9)): $(@($testsNames) -join ', ') in the current folder ($($testsRows.Count))."
        }
    }

    # 3. the spec and the screenshots, copied into the trusted run folder
    # beside an app, the design rules of the library it pins, not of the checkout this script is in, which can be another version
    if ($sharedPin) {
        $specPath = Join-Path (Join-Path $run @($plan | Where-Object { $_.Commit -eq $sharedPin })[0].Name) 'DESIGN_SYSTEM.md'
        if (-not (Test-Path -LiteralPath $specPath)) { throw "sgc-shared at commit $sharedPin, which $repoName pins, has no DESIGN_SYSTEM.md to audit against. Nothing was sent." }
    }
    Copy-Item -LiteralPath $specPath -Destination (Join-Path $run 'DESIGN_SYSTEM.md')
    $shotsDir = Join-Path $repoPath 'docs/audit/screenshots'
    $shots = @(); $hashes = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
    if (Test-Path -LiteralPath $shotsDir) {
        # a link on the way to the folder, or a linked folder inside it, could hand over files from elsewhere
        $hops = @('docs', 'docs/audit', 'docs/audit/screenshots' | ForEach-Object { [IO.DirectoryInfo]::new((Join-Path $repoPath $_)) })
        $hops += @(Get-ChildItem -LiteralPath $shotsDir -Recurse -Directory -Force)
        $linked = @($hops | Where-Object { $_.Exists -and ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) } | ForEach-Object { [IO.Path]::GetRelativePath($repoPath, $_.FullName).Replace('\', '/') })
        if ($linked.Count) { throw "The way to the screenshots holds links, not folders: $($linked -join ', '). Nothing was sent." }
        # hidden files too: a hidden picture is still in the folder, so it is sent and checked like any other
        $shots = @(Get-ChildItem -LiteralPath $shotsDir -Recurse -File -Force | Where-Object { $_.Extension -in '.png', '.jpg', '.jpeg', '.md' } | Sort-Object FullName)
        # a link could hand over a file from outside the folder: a symbolic link or junction, or a hard link (a file with
        # more than one name, which PowerShell 7 reports as LinkType HardLink); a render writes each picture new
        $links = @($shots | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $_.LinkType -eq 'HardLink' } | ForEach-Object { Get-ShotPath $shotsDir $_ })
        if ($links.Count) { throw "The screenshots folder holds links, not pictures: $($links -join ', '). Nothing was sent." }
        foreach ($s in $shots) { $hashes[(Get-ShotPath $shotsDir $s)] = (Get-FileHash -LiteralPath $s.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    }
    $images = @($shots | Where-Object { $_.Extension -ne '.md' })
    $send = $shots; $shotsChoice = 'all'; $changed = @(); $gone = @(); $changedOnly = $false
    if ($Verify) {
        # a verify is shown the pictures that changed since the full audit, unless the design itself changed or the full audit has no manifest
        $known = $null; $manifestMoved = $false
        $earlierManifest = $baseReport -replace '\.md$', '.screenshots.sha256'
        if (Test-Path -LiteralPath $earlierManifest -PathType Leaf) {
            # a full audit that recorded its manifest's SHA-256 is held to it
            $boundTo = if ($fullAudit.PSObject.Properties.Name -contains 'screenshotsManifestSha256') { ([string]$fullAudit.screenshotsManifestSha256).ToLowerInvariant() } else { $null }
            if ([string]::IsNullOrEmpty($boundTo) -or (Get-FileHash -LiteralPath $earlierManifest -Algorithm SHA256).Hash.ToLowerInvariant() -ne $boundTo) { $manifestMoved = $true }
            else { $known = Read-PictureManifest $earlierManifest }
        }
        if ($null -ne $known) {
            $changed = @($shots | ForEach-Object { Get-ShotPath $shotsDir $_ } | Where-Object { -not $known.ContainsKey($_) -or $known[$_] -ne $hashes[$_] })
            $gone = Get-OrdinalSorted @($known.Keys | Where-Object { -not $hashes.Contains($_) })
        }
        if ($manifestMoved) { $shotsChoice = $(if ([string]::IsNullOrEmpty($boundTo)) { "all: the full audit's record holds no SHA-256 of its picture manifest" } else { "all: the full audit's picture manifest has changed since it was recorded" }) }
        elseif (-not (Test-Path -LiteralPath $earlierManifest -PathType Leaf)) { $shotsChoice = 'all: the full audit has no picture manifest' }
        elseif ($null -eq $known) { $shotsChoice = "all: the full audit's picture manifest cannot be read" }
        elseif ($sinceFull.DesignChanged) { $shotsChoice = 'all: the design spec or the shared design code changed' }
        # a new choice can ask for pictures that have not changed and that the full audit was not shown
        elseif (@($sinceFull.Files) -ccontains 'docs/audit/layouts.json') { $shotsChoice = 'all: docs/audit/layouts.json changed since the full audit' }
        elseif ($fullAudit.PSObject.Properties.Name -notcontains 'wordingStates' -and ([string]$fullAudit.screenshotsChoice) -like 'the chosen set*') {
            # which states it saw only as words is not known, so neither is what changed
            $shotsChoice = 'all: no record of the states the full audit was shown only by their wording'
        } else {
            $shotsChoice = 'changed since the full audit'; $changedOnly = $true
            $send = @($shots | Where-Object { $_.Extension -eq '.md' -or $changed -ccontains (Get-ShotPath $shotsDir $_) })
        }
    }
    $changedImages = @($changed | Where-Object { $_ -notmatch '(?i)\.md$' })
    # the app's choice of pictures (sgc-shared#214): every layout in every colour set and scale, every other state once,
    # and every picture changed since the full audit; the index is written here and the app's own .md files stay on this PC.
    # The choice is the committed docs/audit/layouts.json of the commit under audit, never a file of the working tree; a
    # verify that cannot tell what changed since the full audit is shown every picture.
    $index = $null; $wordingNames = @(); $wordingText = [Collections.Hashtable]::new([StringComparer]::Ordinal); $wordingStates = [ordered]@{}; $reworded = @(); $wordingStale = @()
    # the states the full audit was shown only by their wording, each to the SHA-256 of its wording then
    $wordingBefore = [Collections.Hashtable]::new([StringComparer]::Ordinal)
    if ($changedOnly -and $fullAudit.PSObject.Properties.Name -contains 'wordingStates' -and $null -ne $fullAudit.wordingStates) {
        foreach ($p in $fullAudit.wordingStates.PSObject.Properties) { $wordingBefore[$p.Name] = [string]$p.Value }
    }
    $layoutsText = $null; $layoutsProblem = $null
    if ($images.Count -and -not ($Verify -and $shotsChoice -like 'all: the full audit*')) {
        $blob = git -C $repoPath rev-parse --verify --quiet "$($repoHead):docs/audit/layouts.json" 2>$null
        if ($LASTEXITCODE -eq 0 -and $blob -and (git -C $repoPath cat-file -t ([string]$blob).Trim() 2>$null) -cne 'blob') { $layoutsProblem = 'docs/audit/layouts.json is not a file' }
        elseif ($LASTEXITCODE -eq 0 -and $blob) {
            $wasEncoding = [Console]::OutputEncoding
            try {
                [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
                $lines = @(git -C $repoPath cat-file blob ([string]$blob).Trim())
                if ($LASTEXITCODE -eq 0) { $layoutsText = $lines -join "`n" } else { $layoutsProblem = 'docs/audit/layouts.json cannot be read' }
            } finally { [Console]::OutputEncoding = $wasEncoding }
        }
    }
    $layouts = $null
    if ($null -ne $layoutsText) {
        # a value that looks like a date stays the text it is written as
        $asJson = @{ ErrorAction = 'Stop' }; if ((Get-Command ConvertFrom-Json).Parameters.ContainsKey('DateKind')) { $asJson.DateKind = 'String' }
        try { $layouts = $layoutsText | ConvertFrom-Json @asJson } catch { $layoutsText = $null; $layoutsProblem = 'docs/audit/layouts.json is not JSON that can be read' }
    }
    if ($null -ne $layoutsProblem) {
        $shotsChoice = if ($changedOnly) { "changed since the full audit; layouts.json cannot be followed ($layoutsProblem)" } else { "all: layouts.json cannot be followed ($layoutsProblem)" }
    }
    if ($null -ne $layoutsText) {
        $wording = [Collections.Hashtable]::new([StringComparer]::Ordinal)
        if ($null -ne $layouts -and $layouts -is [Management.Automation.PSCustomObject] -and @($layouts.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'layouts') {
            foreach ($l in @($layouts.layouts)) {
                if ($l -is [Management.Automation.PSCustomObject] -and @($l.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'text' -and $l.text -is [string] -and $l.text -cmatch '^[A-Za-z0-9_-][A-Za-z0-9._-]*\.[mM][dD]$' -and $l.text -ine 'INDEX.md') {
                    # the file of exactly that name, case included: a name that differs only in case is no wording, so its states are shown
                    $wordingPath = Join-Path $shotsDir $l.text
                    $fresh = $hashes.Contains($l.text)
                    # it is git-ignored, so in a release audit only the refresh of this run vouches for it: a file left from
                    # an earlier render could hold words the pictures no longer show, and then its states are shown
                    # (a time after the refresh is no better: the file came from elsewhere, or under another clock)
                    $written = if ($fresh) { [IO.File]::GetLastWriteTimeUtc($wordingPath) }
                    if ($fresh -and $Release -and ($null -eq $refreshEnd -or $written -lt $refreshStart -or $written -gt $refreshEnd)) {
                        $fresh = $false; $wordingStale += $l.text
                        Write-Host "$($l.text) was not written by tools/Update-AuditScreens.ps1 in this run: its states are shown as pictures."
                    }
                    $wording[$l.text] = $(if ($fresh) { [IO.File]::ReadAllText($wordingPath) } else { $null })
                }
            }
        }
        $imagePaths = @($images | ForEach-Object { Get-ShotPath $shotsDir $_ })
        if ($changedOnly) {
            # a chosen picture that has not changed but that the full audit was not shown (its stand-in was taken away, so
            # another stands for the state) would be seen by neither audit: then the whole chosen set is shown
            $whole = Select-AuditPictures $imagePaths $layouts $wording $changedImages -WordingBefore $wordingBefore
            $sentBefore = @($fullAudit.screenshotsSent)
            $unseen = @($whole.Send | Where-Object { $changedImages -cnotcontains $_ -and $sentBefore -cnotcontains $_ -and -not $wordingBefore.ContainsKey((Get-PictureState $_).Name) })
            if (-not $whole.Problems.Count -and $unseen.Count) { $changedOnly = $false; $shotsChoice = 'all: the chosen set holds a picture the full audit was not shown' }
        }
        $pick = Select-AuditPictures $imagePaths $layouts $wording $changedImages -ChangedOnly:$changedOnly -WordingBefore $wordingBefore
        if ($pick.Problems.Count) {
            $shotsChoice = if ($changedOnly) { "changed since the full audit; layouts.json cannot be followed ($($pick.Problems -join '; '))" } else { "all: layouts.json cannot be followed ($($pick.Problems -join '; '))" }
        } else {
            $index = $pick.Index; $reworded = @($pick.Reworded)
            foreach ($k in (Get-OrdinalSorted @($pick.WordingStates.Keys))) { $wordingStates[$k] = $pick.WordingStates[$k] }
            # each wording file that shows a state by its wording alone (with only what changed: of those, each that changed
            # since the full audit), as only the sections of those states, written below: nothing else in it is sent
            $wordingNames = Get-OrdinalSorted @($pick.WordingText.Keys | Where-Object { -not $changedOnly -or $changed -ccontains $_ })
            foreach ($n in $wordingNames) { $wordingText[$n] = [string]$pick.WordingText[$n] }
            $send = @($images | Where-Object { $pick.Send -ccontains (Get-ShotPath $shotsDir $_) })
            if (-not $changedOnly) {
                $shotsChoice = if (-not $Verify) { 'the chosen set' }
                elseif ($changed.Count) { "the chosen set and every picture changed since the full audit ($($shotsChoice -replace '^all: ', ''))" }
                else { "the chosen set ($($shotsChoice -replace '^all: ', ''))" }
            }
        }
    }
    # a verify that could not follow layouts.json shows only what changed: a state the full audit saw only as words is then
    # shown once, as a picture, so a change to its words is never left unseen
    if ($changedOnly -and $null -eq $index -and $wordingBefore.Count) {
        $named = @($send | ForEach-Object { Get-ShotPath $shotsDir $_ })
        foreach ($st in (Get-OrdinalSorted @($wordingBefore.Keys))) {
            # the picture the chosen set would show for it
            $first = Get-StandInPicture @($images | ForEach-Object { Get-ShotPath $shotsDir $_ } | Where-Object { (Get-PictureState $_).Name -ceq $st })
            if ($first -and $named -cnotcontains $first) { $send = @($send) + @($images | Where-Object { (Get-ShotPath $shotsDir $_) -ceq $first }); $named += $first; $reworded += $st }
        }
    }
    if (-not @($send | Where-Object { $_.Extension -ne '.md' }).Count) { $index = $null }
    if ($send.Count -or $null -ne $index -or $wordingNames.Count) {
        New-Item -ItemType Directory -Force (Join-Path $run 'screenshots') | Out-Null
        foreach ($s in $send) {
            $dest = Join-Path (Join-Path $run 'screenshots') (Get-ShotPath $shotsDir $s)
            New-Item -ItemType Directory -Force (Split-Path -Parent $dest) | Out-Null
            Copy-Item -LiteralPath $s.FullName -Destination $dest
        }
        foreach ($n in $wordingNames) { [IO.File]::WriteAllText((Join-Path (Join-Path $run 'screenshots') $n), $wordingText[$n], [Text.UTF8Encoding]::new($false)) }
        if ($null -ne $index) { [IO.File]::WriteAllText((Join-Path (Join-Path $run 'screenshots') 'INDEX.md'), $index, [Text.UTF8Encoding]::new($false)) }
    }
    $sentImages = @($send | Where-Object { $_.Extension -ne '.md' })
    $unchanged = $images.Count - $sentImages.Count
    $wordingNamed = $wordingNames -join ', '
    $words = if (-not $wordingNames.Count) { '' } elseif ($changedOnly) { "; the wording that changed since the full audit is in $wordingNamed" } else { ", and the wording of other states in $wordingNamed" }
    $shotsText = if ($sentImages.Count) {
        $from = if ($changedOnly -and $reworded.Count) { ", those changed since the full audit and one of each state the full audit was shown only by its wording$(if ($null -ne $index) { ' whose wording has changed or is gone' }) ($unchanged others unchanged)" } elseif ($changedOnly) { ", those changed since the full audit ($unchanged others unchanged)" } elseif ($unchanged) { ", chosen from $($images.Count)" } else { '' }
        # the index the auditor gets: the runner's own, or the app's INDEX.md files (an app may keep one in rendered/)
        $indexNamed = if ($null -ne $index) { 'INDEX.md' } else { (Get-OrdinalSorted @($send | ForEach-Object { Get-ShotPath $shotsDir $_ } | Where-Object { $_ -cmatch '(^|/)INDEX\.md$' })) -join ' and ' }
        $named = if ($indexNamed) { ", with $indexNamed naming what each one shows" } else { '' }
        "Screenshots: $($sentImages.Count) images in the screenshots folder of the current folder$from$named$words."
    } elseif ($images.Count) { "Screenshots: no picture changed since the full audit ($($images.Count) unchanged)$(if ($wordingNames.Count) { "; the wording that changed since the full audit is in $wordingNamed in the screenshots folder of the current folder" })." } else { 'Screenshots: none.' }
    # a picture or wording file of the full audit that is no longer there is named, so a screen taken away is not missed
    if ($gone.Count) { $shotsText += " Gone from the screenshots folder since the full audit: $($gone -join ', ')." }
    # sent every picture with no index of the runner's own, a verify is still told which of them changed, in files of at most
    # agy's read of one file
    if ($Verify -and -not $changedOnly -and $null -eq $index -and $changedImages.Count) {
        $changedLists = Split-TextBytes ((@('# The pictures changed since the full audit, one per line', '') + @(Get-OrdinalSorted $changedImages | ForEach-Object { $_ })) -join "`n") 46080
        $changedNames = for ($i = 0; $i -lt $changedLists.Count; $i++) { $cn = if ($changedLists.Count -eq 1) { 'changed-pictures.md' } else { "changed-pictures-$($i + 1).md" }; [IO.File]::WriteAllText((Join-Path $run $cn), $changedLists[$i], [Text.UTF8Encoding]::new($false)); $cn }
        $shotsText += " $($changedImages.Count) of them changed since the full audit, listed in $(@($changedNames) -join ', ') in the current folder."
    }
    $shotsLine = if ($unchanged) { "$($sentImages.Count) of $($images.Count) ($shotsChoice)" } else { "$($sentImages.Count)" }

    # 4. the prompt: the saved audit prompt verbatim, then the list of inputs (facts only, no explanation)
    $inputs = @(
        '', '--- Inputs ---',
        "Under audit: $what.",
        $(if ($Verify -or $SinceRelease) { "Earlier findings: earlier-findings.md in the current folder ($($earlier.Count))." }),
        $testsLine,
        "Shared design spec: DESIGN_SYSTEM.md in the current folder.",
        $shotsText,
        "Mounted repositories (read them directly):", ($commits -join "`n"),
        'This is a read-only audit: do not edit any file and do not run any command.'
    ) | Where-Object { $null -ne $_ }
    $inputs = $inputs -join "`n"
    $prompt = [IO.File]::ReadAllText($promptPath).TrimEnd() + "`n"
    if ($Verify -or $SinceRelease) { $prompt += "`n" + [IO.File]::ReadAllText($(if ($Verify) { $verifyPromptPath } else { $sincePromptPath })).TrimEnd() + "`n" }
    $prompt += $inputs

    # the auditor runs as an agent whose only tool is read_file: agy then offers no tool that writes or runs a command, and turn 1 is
    # smaller. A definition agy cannot read is not offered, so --agent stops the run (unknown agent) rather than fall back to the default tools.
    # Its name is new for each run, so no agent of the same name elsewhere (a mounted repository, the user's own) can stand in for it.
    $agentName = "sgc-auditor-$([guid]::NewGuid().ToString('N').Substring(0, 12))"
    $agentDir = Join-Path $run '.agents/agents'
    New-Item -ItemType Directory -Force $agentDir | Out-Null
    [IO.File]::WriteAllText((Join-Path $agentDir "$agentName.md"), "---`nname: $agentName`ndescription: Read-only auditor for SGC Labs release audits.`ntools: [read_file]`nsubagent: false`n---`nYou audit the files in this folder. You only read.`n")

    # 5. nothing that looks like a secret goes out: every file agy is given (the exports, the diff, the spec and the pictures) and the prompt
    $secrets = @(Find-Secrets $run)
    if ($prompt -match $SecretText) { $secrets += 'the prompt (its content)' }
    if ($secrets.Count) { throw ("These files look like they hold a password, key or token. Nothing was sent:`n  " + ($secrets -join "`n  ")) }

    # 6. run agy, read-only
    # --settings overrides agy's settings for this run only: the run stops at the plan's quota and never spends paid credits
    $agyArgs = @('--mode', 'plan', '--agent', $agentName, '--settings', '{"useG1Credits":false}', '--print-timeout', "$($TimeoutMinutes * 60)s", '--output-format', 'json')
    if ($Model) { $agyArgs += @('--model', $Model) } else { $agyArgs += @('--effort', 'high') }
    foreach ($e in $exports) { $agyArgs += @('--add-dir', $e) }
    $agyArgs += @('-p', $prompt)
    $modeText = if ($Verify) { "verify since $baseShort" } elseif ($SinceRelease) { "the change since the last release, from $baseShort; $($reading.Bytes) bytes to read" } elseif ($Baseline) { 'baseline' } else { "diff from $Base" }
    Write-Host "agy is auditing $repoName ($modeText; $shotsLine screenshots; $($exports.Count) repositories; $(if ($Model) { "model $Model" } else { 'default model, effort high' }): $modelReason). Up to $TimeoutMinutes minutes."
    $started = Get-Date
    Push-Location -LiteralPath $run
    try { $out = & $agy @agyArgs 2>&1 | ForEach-Object { "$_" } } finally { Pop-Location }
    $code = $LASTEXITCODE
    # the envelope of --output-format json: the report is its response; the tokens it used go in the record
    $envelope = Read-AgyEnvelope @($out | Where-Object { $_ -notmatch 'You are not logged into Antigravity' })
    $body = $envelope.Body
    $finished = $code -eq 0 -and (-not $envelope.Read -or $envelope.Status -eq 'SUCCESS')

    # 7. save the report
    $reports = @(Get-ReportFolders $repoPath)[-1]   # the main checkout's, also from a worktree
    New-Item -ItemType Directory -Force $reports | Out-Null
    $report = Join-Path $reports "$stamp-$repoName.md"
    $verdict = ($body -split "`n" | Where-Object { $_.Trim() } | Select-Object -First 1)
    $header = @(
        "# Audit of $repoName, $(Get-Date -Format 'd MMM yyyy HH:mm')", '',
        "- Tool: agy $((& $agy --version) -join ' '), $(if ($Model) { "model $Model" } else { 'default model, effort high' }), plan mode; $([int]((Get-Date) - $started).TotalMinutes) min; exit $code$(if ($envelope.Read) { ", status $($envelope.Status)" } else { ', output not read as JSON' })",
        "- Under audit: $what",
        "- Screenshots: $shotsLine",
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
        kind = $(if ($SinceRelease) { 'audit-since' } else { 'audit' }); repo = $repoName; commit = $repoHead; clean = $stillClean; release = [bool]$Release
        mode = $(if ($Verify) { 'verify' } elseif ($SinceRelease) { 'since' } elseif ($Baseline) { 'baseline' } else { "diff from $Base" }); verdict = $word; report = $report
        reportSha256 = (Get-FileHash -LiteralPath $report -Algorithm SHA256).Hash.ToLowerInvariant()
        time = (Get-Date).ToString('o'); screenshots = $sentImages.Count; screenshotsTotal = $images.Count; mounted = @($commits)
        model = $(if ($Model) { $Model } else { 'default model, effort high' }); modelReason = $modelReason
        usage = $envelope.Usage; conversationId = $envelope.ConversationId
    }
    # the commit of sgc-shared exported for the app under audit: the one it pins (null when it pins none, or none was mounted)
    $record.sharedPin = $sharedPin
    $record.screenshotsChoice = $shotsChoice
    $record.screenshotsSent = Get-OrdinalSorted (@($send | ForEach-Object { Get-ShotPath $shotsDir $_ }) + @($wordingNames))
    if ($wordingStale.Count) { $record.screenshotsWordingStale = Get-OrdinalSorted $wordingStale }
    if ($Verify) { $record.screenshotsGone = @($gone) }
    if ($Verify -and $reworded.Count) { $record.screenshotsReworded = Get-OrdinalSorted $reworded }
    if (-not $Verify) {
        # the states shown only by their wording, for the verify runs that follow it
        $record.wordingStates = $wordingStates
        # every picture and text there was at this audit, shown or not, for the verify runs that follow it
        $manifest = @((Get-OrdinalSorted @($hashes.Keys)) | ForEach-Object { "$($hashes[$_])  $_" })
        $manifestPath = $report -replace '\.md$', '.screenshots.sha256'
        [IO.File]::WriteAllText($manifestPath, $(if ($manifest.Count) { ($manifest -join "`n") + "`n" } else { '' }))
        $record.screenshotsManifestSha256 = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    if ($Verify -or $SinceRelease) {
        $record.base = [string]$followed.commit; $record.baseReport = [string]$followed.report; $record.baseReportSha256 = ([string]$followed.reportSha256).ToLowerInvariant()
        $record.changedFiles = $scope.Files.Count; $record.changedLines = $scope.Lines; $record.sensitive = @($scope.Sensitive)
        if ($SinceRelease) { $record.readBytes = $reading.Bytes }
    }
    $recordPath = $report -replace '\.md$', '.json'
    Set-Content -LiteralPath $recordPath -Value ($record | ConvertTo-Json -Depth 4) -Encoding utf8NoBOM
    if ($word -eq 'UNKNOWN') { Write-Host 'The report does not start with PASS, PASS WITH MINOR FIXES or FAIL: the release gate counts it as not passed.' }
    if ($Verify -or $SinceRelease) {
        # whether the gate will take it: the same check the gate makes (tools/SgcAudit.psm1 Test-AuditChain)
        $chain = Test-AuditChain (Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json) @(Get-AuditRecords $repoPath) $repoPath
        if ($chain.Passed) { Write-Host "This audit stands on the audit of ${baseShort}: the release gate takes the line back to one of the whole repository." }
        else { Write-Host "The release gate does not take this audit as it is: $($chain.Problems -join '; ')." }
    } elseif ($Release) {
        $others = (Test-OtherRuns (Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json) @(Get-AuditRecords $repoPath)).Why
        if ($others) { Write-Host "The release gate does not take this audit alone: $others." }
    }
    if ($verdict -match '\bFAIL\b') { exit 1 }
    exit 0
} finally {
    # the scratch folder is trusted by agy and must stay empty between runs
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
