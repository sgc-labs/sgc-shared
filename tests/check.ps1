# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# check.ps1 - the routine before a push, in one go, for Windows PowerShell 5.1:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1 [-Ps] [-NoSmoke] [-Push] [-Publish] [-Pack] [-Visible] [-Serial] [-Quick] [-EmulateAll] [-FullLog] [-All]
# The same script is in every repository (the one that holds everything, and after the split Chappa'ai, Puddle Jumper, MALP and the shared library): it
# runs the solution that is in the repository root, and each step that belongs to an app that is not in this repository says so and is skipped.
# The steps after the build run side by side, each one on a desktop of its own (tests\Run-Hidden.ps1), as the units of
# tests\Sgc-CheckSteps.ps1; their lines are printed when the last one ends, in the order below, whatever order they ended in. -Visible, or -Serial, runs the
# same steps one at a time and prints the same lines. A step that ended without a result, said nothing, ran no test or ran past its time limit is a FAIL.
# 0. the checks GitHub's Build makes that need no network, made here first so a push cannot pass here and fail there: the shared files are the
#    library's copies (tools\Sync-Shared.ps1, in an app's repository; the library holds the masters, so it says SKIP there), and the personal-data check's generic
#    rules over every tracked file (tools\Test-PersonalData.ps1 -GenericOnly, as the Build runs it; the commit hook checks only what is staged); and no commit that
#    is not on origin/main yet takes tests away without saying so (tools\Test-WeakenedTests.ps1; before the stamp the number of tests that ran is compared too);
# 1. builds the solution (Chappaai.sln, PuddleJumper.sln, MALP.sln or Sgc.sln) with the user-level .NET SDK (the dotnet on PATH has none) as GitHub's Build does,
#    Release with warnings as errors, so a warning only a Release build gives fails here too, and tests that build, as the Build does; a failed
#    build is one FAIL line and no test is run. The tests include the apps' AssetOwnershipTests: a project names only its own app's assets folder, and
#    every assets\logo-<app> path of that app written anywhere in the repository exists. Each test project of the solution runs as a step of its own, and
#    one line is printed for each; a project with a class marked [Trait("Tier", "Window")] gets a lane of its own, and tests\check-parts.json may split a long
#    project into parts that run side by side: a last check then says every one of its test methods ran in exactly one part;
#    -Quick leaves out the tests marked Tier=Slow (matrix-heavy window checks and the real publishes) and the parts, for a look while working; the default run
#    runs the full set, and -Quick together with -Push is turned off, with a line that says so, so a push always follows the full set; the names of failing
#    tests, and the first lines of what each one said, are printed under the summary line;
# 1b. then the classes marked [Trait("Screen", "Size")] (the window tests whose answer depends on the screen) a second time with the small screen of GitHub's
#    runner emulated (SGC_EMULATE_SMALL_SCREEN=1, Sgc.TestSupport's ScreenLimits, set for that step only) and at its 100% scaling (__COMPAT_LAYER=DPIUNAWARE, the
#    same), on the build just made: a few seconds each, and a test that passes on a big monitor or at 150% and fails on the runner shows here; -EmulateAll runs every test of the solution that way instead (the way to find a
#    size-dependent test nobody marked);
# 1c. builds Debug, which keeps real paths, and runs the DebugBuildStillNamesItsFolder tests there, the only place they run (the Release build is mapped to /_/ and
#    they skip on it): the build-output checks must still see a real path, or they are blind (-Quick leaves it out);
# 2. -Ps also parses every PowerShell file git tracks here with Windows PowerShell 5.1's parser (one FAIL line naming the first errors), and runs
#    tests\Test-Chappaai.ps1 where a repository still has it; a full run needs -Ps wherever git tracks a PowerShell file, which is every repository of the family;
# 2b. the code checkers (tools\checkers) on what is not on origin/main yet, when every other step has ended: golangci-lint, zizmor,
#    PSScriptAnalyzer and InspectCode, each only where a file it reads changed (-Quick leaves them out). Get-CodeCheckers.ps1 there downloads them;
# 3. smoke-runs each WPF app that has an exe, on the SDK's own runtime: it must stay up for 6 seconds with .NET started in it, then it is stopped
#    (-NoSmoke skips this; a second copy of Puddle Jumper must exit by itself);
# 4. -Push pushes main, then checks that every pushed commit is Verified on GitHub, clears away finished worktrees and puts any open issue missing from the
#    roadmap board on it (tools\Add-IssuesToBoard.ps1; neither can fail the push);
# 5. -Publish publishes Puddle Jumper as an installer will take it (docs\packaging-puddle-jumper.md) into
#    .publish-check\ (git ignores it), checks the layout, runs the published app for 6 seconds and the
#    published helper with a made-up DOTNET_ROOT, then deletes the folder. It needs snowflake\sgc-snowflake.exe
#    (snowflake\build.ps1 makes it); PublishLayoutTests runs the same publish with stand-ins in every test run.
# 5b. -Pack does what -Publish does, then builds Puddle Jumper's setup program from the result with WiX (tools\PjPack,
#    docs\packaging-puddle-jumper.md) into .pack-check\ (git ignores it), reads it back with WiX's own tool and checks the setup window, the MSI's
#    tables and what the setup program registers: where it installs, what it runs, what it changes. It installs nothing. It needs
#    WiX's packages in this PC's NuGet cache (restored with the projects) and snowflake\sgc-snowflake.exe.
# 6. the push gate: when every step passed with -Ps and -Publish (and without -Quick or -NoSmoke), on a tree with no uncommitted or untracked
#    changes at the start and the end and the same HEAD throughout, a pass stamp is written to <git common dir>\sgc-check\passed\<full commit id>;
#    .githooks\pre-push refuses a push to main whose tip has none (docs-only pushes marked [skip ci] excepted). -Publish builds sgc-launcher.exe (src\Sgc.Launcher, here or in lib\sgc-shared) and
#    snowflake\sgc-snowflake.exe itself when they are missing. A run that does smoke runs takes a machine-wide lock (the second waits and says which worktree
#    holds it); the helpers are in tests\Sgc-CheckGate.ps1, their tests in tests\Test-PushGate.ps1.
#    The library's run also takes the tests of its review tools (tools\claude), on the Python those tools use: with no Python that step fails.
#    A script test is left out, and named, when nothing it covers has changed since it last passed (an app: the library's own; the library: its audit tests); -All runs every one.
# Prints one line per step (PASS, FAIL, or SKIP for a step whose app is not in this repository), then a TIME line (how long each part of the run took), and a
# last DONE line: pass or fail, the tests run and failed, the time and the folder of this run's logs (<git common dir>\sgc-check\logs, the newest five kept). A
# failing step's line is followed by the path of its whole output; -FullLog prints every step's whole output. Exits with the number of FAIL lines (a SKIP is not
# one). Changes nothing but build output, the logs and the stamp. tests\fast.ps1 gives a quicker answer while working; it never stands in for this check.
param(
[switch]$Visible,
[switch]$Ps,
[switch]$NoSmoke,
[switch]$Push,
[switch]$Publish,
[switch]$Pack,
[switch]$Quick,
[switch]$EmulateAll,
[switch]$Serial,
[switch]$FullLog,
[switch]$All,       # leave no script test out
[string]$Repo,      # the repository to check, given by an app's own tests\check.ps1 (stubs\tests\check.ps1); without it, the one this file is in
[switch]$Inner,     # set by this script when it starts itself on a desktop of its own: run the steps side by side
[string]$Step,      # set by this script for one of its steps (tests\Sgc-CheckSteps.ps1): run that step alone and write its result into -StepDir
[string]$StepDir
)
$ErrorActionPreference = 'Continue'   # git and gh write progress to stderr; every step here checks its own result
# Started through another program from PowerShell 7 this inherits its module folders, whose modules Windows PowerShell cannot load: Get-FileHash is then "not
# recognized". So Windows PowerShell's own come first; the others stay, for Pester
if ($PSVersionTable.PSEdition -ne 'Core') { $own = Join-Path $PSHOME 'Modules'; if (([string]$env:PSModulePath -split ';')[0] -ne $own) { $env:PSModulePath = "$own;$env:PSModulePath" } }
if (-not $Repo) { $Repo = Split-Path -Parent $PSScriptRoot }   # ($Repo and $repo are one name to PowerShell)
$repo = [IO.Path]::GetFullPath($Repo).TrimEnd('\')
# -Repo is for an app's stub, which runs the library that app carries. From any other checkout of the library nothing would vouch for these scripts
if ($repo -ne (Split-Path -Parent $PSScriptRoot) -and -not ([IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') -eq (Join-Path $repo 'lib\sgc-shared\tests'))) { Write-Host "FAIL  -Repo $repo does not run this copy of the library: run that repository's own tests\check.ps1"; exit 1 }
$fail = 0
function Say([bool]$ok, [string]$text) { if (-not $ok) { $script:fail++ }; ('{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $text) }
# one step, started by the check itself: it writes its lines to result.txt and the tool's whole output to output.log, takes no lock and writes no stamp (by design: the run that started it holds the lock for it, and writes the stamp once every step has passed)
if ($Step) {
    if (-not $StepDir) { Write-Host 'FAIL  -Step needs -StepDir'; exit 1 }
    $env:SGC_VISIBLE_TESTS = '1'
    $env:DOTNET_CLI_UI_LANGUAGE = 'en-US'
    Set-Location -LiteralPath $repo
    [Environment]::CurrentDirectory = $repo
    . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
    $slnStep = @(Get-ChildItem -LiteralPath $repo -Filter '*.sln' -File)
    $dotnetStep = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'
    $n = @(Invoke-CheckUnit $Step $StepDir $repo $dotnetStep $(if ($slnStep.Count -eq 1) { $slnStep[0].FullName } else { '' }) $Quick.IsPresent $EmulateAll.IsPresent)[-1]
    exit ([int]$n)
}
# a push must never follow the quick set, however the script was started (-Visible included): drop -Quick first of all, and from the arguments passed on
if ($Quick -and $Push) { $Quick = $false; [void]$PSBoundParameters.Remove('Quick'); Say $true '-Quick is ignored with -Push: a push runs the full set' }
# a step whose app is not in this repository: said, never counted as a failure
function Skip([string]$text) { 'SKIP  ' + $text }
function Push-Main {
    if ((& git rev-parse --abbrev-ref HEAD) -ne 'main') { Say $false 'not pushed: this is not the main branch'; return }
    # a run may pass and write no stamp (no network, -NoSmoke): then there is nothing to push on
    . (Join-Path $PSScriptRoot 'Sgc-CheckGate.ps1')
    if (-not (Test-Path -LiteralPath (Join-Path (Get-CheckCommon $repo) "sgc-check\passed\$(([string](& git rev-parse HEAD)).Trim())"))) { Say $false 'not pushed: this run wrote no pass stamp'; return }
    $slug = ((& git remote get-url origin) -replace '^.*github\.com[:/]', '' -replace '\.git$', '').Trim()   # this repository's own, such as sgc-labs/PuddleJumper
    & git fetch origin main 2>&1 | Out-Null
    $before = (& git rev-parse origin/main).Trim()
    $said = @(& git push origin main 2>&1 | ForEach-Object { [string]$_ })
    if ($LASTEXITCODE -ne 0) { Say $false "push: $($said -join ' ')"; return }
    $shas = @(& git rev-list "$before..main")
    $bad = @()
    foreach ($s in $shas) { if ((& gh api "repos/$slug/commits/$s" --jq '.commit.verification.verified') -ne 'true') { $bad += $s.Substring(0, 7) } }
    Say (-not $bad.Count) "pushed $($shas.Count) commit(s); not Verified: $($bad -join ', ')"
    # clear away the worktrees and branches whose work is now all in main, so finished work never piles up; it keeps anything
    # with work not in main, uncommitted or untracked files, use in the last two hours, or unpushed library commits, and a failure here never fails the push
    $cleaner = @((Join-Path $repo 'tools\Remove-FinishedWork.ps1'), (Join-Path $repo 'lib\sgc-shared\tools\Remove-FinishedWork.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($cleaner) {
        $powershell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
        & $powershell -NoProfile -ExecutionPolicy Bypass -File $cleaner -Repo $repo 2>&1 | ForEach-Object { "      $_" }
    }
    # the roadmap board has no workflow that adds new issues, so every open issue missing from it is put on it here; it never fails the push
    $board = @((Join-Path $repo 'tools\Add-IssuesToBoard.ps1'), (Join-Path $repo 'lib\sgc-shared\tools\Add-IssuesToBoard.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($board) {
        $powershell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
        & $powershell -NoProfile -ExecutionPolicy Bypass -File $board -Repo $repo 2>&1 | ForEach-Object { "      $_" }
    }
}
# all of it but the push on a desktop of its own (tests\Run-Hidden.ps1): the windows the tests and the smoke runs open do not flash on the screen or
# take the keyboard, and the steps after the build run side by side, each on a desktop of its own (-Inner). -Visible runs it in view, one step at a time.
if (-not $Visible) {
    $powershell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
    # a check that could not be started at all is a FAIL, not the exit code of whatever ran before it
    $global:LASTEXITCODE = 1
    try { & $powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Run-Hidden.ps1') $powershell -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -Visible -Inner @($PSBoundParameters.Keys | Where-Object { $PSBoundParameters[$_] -and $_ -notin 'Push', 'Inner', 'Step', 'StepDir', 'Repo' } | ForEach-Object { "-$_" }) -Repo $repo }
    catch { Write-Host "FAIL  the check could not be started: $($_.Exception.Message)"; $global:LASTEXITCODE = 1 }
    $fail = $LASTEXITCODE
    if ($Push) { Set-Location -LiteralPath $repo; if ($fail) { Say $false 'not pushed: something above failed' } else { Push-Main } }   # in view: git may ask to sign in
    exit $fail
}
$env:SGC_VISIBLE_TESTS = '1'   # the tests stay on the desktop this script is on, in view or not
Set-Location -LiteralPath $repo
[Environment]::CurrentDirectory = $repo   # Windows PowerShell's Set-Location leaves the process's own folder, which .NET reads relative paths from, where the run was started
. (Join-Path $PSScriptRoot 'Sgc-CheckGate.ps1')
. (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
# a missing or broken helper file would leave the steps undefined, and each would fail as an unknown command: one FAIL that names the file instead
foreach ($f in 'Get-CheckCommon', 'Invoke-CheckLanes') { if (-not (Get-Command $f -ErrorAction SilentlyContinue)) { Write-Host "FAIL  the check's helpers did not load (tests\Sgc-CheckGate.ps1, tests\Sgc-CheckSteps.ps1): $f is missing"; exit 1 } }
if (Test-InPlace $repo $PSScriptRoot) { $why = Get-LibraryProblem $repo; if ($why) { Write-Host "FAIL  the shared library: $why"; exit 1 } }
$startedAt = Get-Date
$common = Get-CheckCommon $repo
$needs = Get-RepoNeeds $repo   # which app steps this repository has; the pass stamp at the end is told the same
# one full check at a time on this PC: two at once made the smoke run fail (Puddle Jumper allows one copy per account); a run without smoke runs does not need it
$lock = $null
if (-not $NoSmoke) {
    # SGC_CHECK_LOCK_NAME: only tests\Test-PushGate.ps1 sets it, to run this script on a stand-in repository while the real check holds the machine-wide lock;
    # any other value is ignored, so a variable left set by mistake cannot replace the machine-wide lock
    $lock = if ($env:SGC_CHECK_LOCK_NAME -like 'Local\SgcLabsFullCheckTest-*') { Enter-CheckLock $common $repo $env:SGC_CHECK_LOCK_NAME } else { Enter-CheckLock $common $repo }
    if (-not $lock) { Write-Host 'FAIL  gave up waiting 45 minutes for the full check running in another worktree (see sgc-check\lock-holder.txt in the git directory)'; exit 1 }
}
$treeAtStart = Get-TreeState $repo
$dotnet = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { throw "No user-level .NET SDK at $dotnet." }
# the steps below read what dotnet prints ('Passed!', ' error CS1234', 'Test Run Aborted'), and dotnet prints in the PC's language: on a German
# Windows it says 'Bestanden!'. Its own setting for the language of its messages keeps them English for this run and the programs it starts
$env:DOTNET_CLI_UI_LANGUAGE = 'en-US'
# this run's logs: each step's whole output, in the git directory beside the pass stamps, never in the working tree; the newest five runs are kept
$logDir = New-CheckLogFolder $(if ($common) { $common } else { Join-Path ([IO.Path]::GetTempPath()) 'sgc-check-outside-git' })
$sideBySide = $Inner -and -not $Serial
$unitPass = @(if ($Quick) { '-Quick' }) + @(if ($EmulateAll) { '-EmulateAll' })
# what is printed, in the order it has always been printed: a line, a step (its lines when it has ended) or a block run once every step has ended
$slots = New-Object System.Collections.ArrayList
function Add-Slot($item) { [void]$script:slots.Add($item) }
$units = New-Object System.Collections.ArrayList   # every step, in the order of the slots: the order they run in with -Serial or -Visible
function New-Step([string]$name) { $u = New-CheckUnit $name $script:logDir; [void]$script:units.Add($u); $u }
$times = New-Object System.Collections.Generic.List[string]
$clock = [Diagnostics.Stopwatch]::StartNew()

# 0. what GitHub's Build checks before it builds, with no network: each failed run there is paid for
$windowsPs = Get-WindowsPowerShell
$syncScript = Join-Path $repo 'tools\Sync-Shared.ps1'
# an app that uses the library in place has no list of its own: the library's says what it still keeps a copy of. And no test in it covers the library, so the
# commit it pins must be one the library's own check let onto its main
$inPlace = Test-InPlace $repo $PSScriptRoot
$noStamp = ''
if ($inPlace) {
    $so = @(Invoke-Program $windowsPs @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repo 'lib\sgc-shared\tools\Sync-AppFiles.ps1'), '-Repo', $repo))
    $synced = ($LASTEXITCODE -eq 0)
    Add-Slot (Say $synced ("the files kept from the library are the library's (Sync-AppFiles.ps1)" + $(if (-not $synced) { ': ' + (($so | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | ') })))
    $pinProblem = Get-PinProblem $repo
    if ($pinProblem -and $script:PinUnasked) { $noStamp = $pinProblem; Add-Slot (Skip "the library's commit this one pins is on the library's main: $pinProblem. The rest is checked, and no pass stamp is written") }
    else { Add-Slot (Say (-not $pinProblem) ("the library's commit this one pins is on the library's main" + $(if ($pinProblem) { ": $pinProblem" }))) }
}
elseif (-not (Test-Path -LiteralPath $syncScript)) { Add-Slot (Skip 'the shared files: no tools\Sync-Shared.ps1 in this repository (the library, whose files are the masters)') }
else {
    $so = @(Invoke-Program $windowsPs @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $syncScript))
    $synced = ($LASTEXITCODE -eq 0)
    Add-Slot (Say $synced ("the shared files are the library's copies (tools\Sync-Shared.ps1)" + $(if (-not $synced) { ': ' + (($so | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | ') })))
}
# the personal-data check's generic rules over every tracked file run beside the tests (the step pd)
$pdUnit = $null
if (-not (Get-PersonalDataScript $repo)) { Add-Slot (Skip 'the personal-data check: no tools\Test-PersonalData.ps1 in this repository') }
else { $pdUnit = New-Step 'pd'; Add-Slot $pdUnit }
# no commit about to be pushed takes tests away without saying so, and its report of what to look at
$weakGuard = Get-WeakenedGuard $repo; $weakUnit = $null
if (-not $weakGuard) { Add-Slot (Skip 'weakened tests: no tools\Test-WeakenedTests.ps1 in this repository or in the library it pins') }
else { $weakUnit = New-Step 'weakened'; Add-Slot $weakUnit }

# 1. build as GitHub's Build does, Release with warnings as errors (a warning only a Release build gives, in code under #if !DEBUG say, failed only there
# before), then test that build, as the Build does (a test that behaved differently under #if DEBUG passed here and failed there)
$sln = @(Get-ChildItem -LiteralPath $repo -Filter '*.sln' -File)
if ($sln.Count -ne 1) { throw "Expected one solution (*.sln) in $repo, found $($sln.Count)." }
# every project the solution builds is committed whole, in this repository or in the library it pins: a project left out by an ignore rule builds here,
# from the working folder, and fails only in GitHub's Build
$notCommitted = @(Get-NotCommitted $repo $sln[0].FullName)
Add-Slot (Say ($notCommitted.Count -eq 0) ('every project the solution builds is committed whole' + $(if ($notCommitted.Count) { ': not committed: ' + (($notCommitted | Select-Object -First 5) -join ', ') })))
$times.Add("checks before the build $(Format-Seconds $clock.Elapsed.TotalSeconds)"); $clock.Restart()
$build = @(Invoke-Program $dotnet @('build', $sln[0].FullName, '-c', 'Release', '-warnaserror', '--nologo', '-v:minimal'))
$built = ($LASTEXITCODE -eq 0)
[IO.File]::WriteAllLines((Join-Path $logDir 'release-build.log'), [string[]]$build)
# a failed build is one FAIL: the tests are not run on an old build, as the Build runs none either
Add-Slot (Say $built ('Release build with warnings as errors, as GitHub''s Build: ' + $(if ($built) { 'made' } else { (@($build | Where-Object { $_ -match " (error|warning) [A-Z]+\d+|$NotStarted" } | Select-Object -First 1) + @('it failed') | Select-Object -First 1).Trim() + '; the tests were not run' })))
if (-not $built) { Add-Slot ('      full output: ' + (Join-Path $logDir 'release-build.log')) }
$times.Add("Release build $(Format-Seconds $clock.Elapsed.TotalSeconds)"); $clock.Restart()
# 1c, first half: the Debug build the DebugBuildStillNamesItsFolder tests run on, made now so that no build runs while tests do (-Quick leaves it out)
$debugBuilt = $false; $debugError = ''; $debugUnit = $null
if ($built -and -not $Quick) {
    $buildDebug = @(Invoke-Program $dotnet @('build', $sln[0].FullName, '-c', 'Debug', '--nologo', '-v:minimal'))
    $debugBuilt = ($LASTEXITCODE -eq 0)
    [IO.File]::WriteAllLines((Join-Path $logDir 'debug-build.log'), [string[]]$buildDebug)
    if (-not $debugBuilt) { $debugError = (@($buildDebug | Where-Object { $_ -match " error [A-Z]+\d+|$NotStarted" } | Select-Object -First 1) + @('the Debug build failed') | Select-Object -First 1).Trim() }
    $times.Add("Debug build $(Format-Seconds $clock.Elapsed.TotalSeconds)"); $clock.Restart()
}

# the lanes: the steps in one lane run one after another, the lanes side by side
$lanes = New-Object System.Collections.ArrayList
$plainLane = New-Object System.Collections.ArrayList
$scriptLane = New-Object System.Collections.ArrayList
$pdLane = New-Object System.Collections.ArrayList
if ($pdUnit) { [void]$pdLane.Add($pdUnit) }
if ($weakUnit) { [void]$pdLane.Add($weakUnit) }
if ($built) {
    # each test project of the solution is a step: one line each, as dotnet test prints it. -Quick: all but Tier=Slow (the filter also keeps tests that have no Tier);
    # -Quick and -Push never both reach here (dropped at the top), so a push is never of the quick set. A project with window tests runs in a lane of its own; the
    # window tests of two projects side by side each have a desktop of their own. tests\check-parts.json splits a long project into parts, each a lane of its own
    $projects = @(Get-TestProjects $repo $sln[0].FullName)
    $partsConfig = Read-CheckParts $repo
    if ($partsConfig.Problem) { Add-Slot (Say $false $partsConfig.Problem) }
    foreach ($name in @($partsConfig.Projects.Keys)) { if (-not @($projects | Where-Object { $_.Name -eq $name }).Count) { Add-Slot (Say $false "tests\check-parts.json splits $name, which is not a test project of the solution") } }
    if (-not $projects.Count) { Add-Slot (Say $false 'no test results found (the solution has no test project)') }
    foreach ($n in @(Get-UnpickedTestProjects $repo $sln[0].FullName)) { Add-Slot (Say $false "$n names a test framework, but the check cannot tell it is a test project: give it Microsoft.NET.Test.Sdk, or say <IsTestProject>false</IsTestProject>") }
    foreach ($p in $projects) {
        $config = $partsConfig.Projects[$p.Name]
        if ($config -and -not $Quick) {
            $m = $config.Parts.Count + 1
            $partUnits = @(for ($k = 1; $k -le $m; $k++) { $u = New-Step "part:$($p.Name):$k"; Add-Slot $u; [void]$lanes.Add([System.Collections.ArrayList]@($u)); $u })
            $listing = New-Step "listing:$($p.Name)"
            [void]$pdLane.Add($listing)
            # the parts guard: every test method of the project ran in exactly one part, so splitting it lost none
            Add-Slot @{ Guard = $true; Listing = $listing; Parts = $partUnits; Project = $p.Name; Config = $config }
        }
        else {
            $u = New-Step "test:$($p.Name)"
            Add-Slot $u
            if ($p.Window) { [void]$lanes.Add([System.Collections.ArrayList]@($u)) } else { [void]$plainLane.Add($u) }
        }
    }
    if ($Quick) { Add-Slot (Say $true 'quick run: the tests marked Tier=Slow were left out; the default run and -Push run them all') }
    # 1b. the window tests whose answer depends on the screen (marked [Trait("Screen", "Size")]) once more on the small screen GitHub's runner has (1024 x 768),
    # emulated, and at its 100% scaling: the runner's screen is smaller than the monitors the tests are written on and drawn at another scaling, and some passed here and failed there. The build is the one just made; the same
    # tests, so the same tier filter; SGC_EMULATE_SMALL_SCREEN and __COMPAT_LAYER are set for this step only (Sgc.TestSupport's ScreenLimits says what it changes and what it does not). It runs the same test assemblies as the steps above,
    # which write the same picture and result files, so it starts only once every one of them has ended (a lane of its own, waiting on them all)
    $small = New-Step 'small'; Add-Slot $small
    $small.After = @($units | Where-Object { $_.Name -match '^(test|part):' })
    [void]$lanes.Add([System.Collections.ArrayList]@($small))
    # 1c, second half: the DebugBuildStillNamesItsFolder tests on the Debug build made above
    if (-not $Quick) {
        if ($debugBuilt) { $debugUnit = New-Step 'debug'; Add-Slot $debugUnit }
        else { $debugUnit = $null; Add-Slot (Say $false "the Debug build still names its folder, so the build-output checks can see one: $debugError"); Add-Slot ('      full output: ' + (Join-Path $logDir 'debug-build.log')) }
    }
}

# 2. PowerShell checks: every PowerShell file git tracks parsed here, with Windows PowerShell 5.1's parser (well under a second), then the PowerShell tests,
# each a step of its own
$psCount = ''
if ($Ps -and -not $needs.NeedPs) { Add-Slot (Skip 'PowerShell files: git tracks none in this repository') }
elseif ($Ps) {
    $psFiles = @(Get-PowerShellFiles $repo)
    $psListed = ($LASTEXITCODE -eq 0)   # a list git did not finish is not the list
    $psErrors = @(Get-PowerShellParseErrors $repo $psFiles)
    Add-Slot (Say ($psListed -and $psErrors.Count -eq 0 -and $psFiles.Count -gt 0) ("PowerShell files parse in Windows PowerShell 5.1: $($psFiles.Count) files, $($psErrors.Count) errors" + $(if (-not $psListed) { ', but git could not list them all' })))
    $psCount = "PowerShell files: $($psFiles.Count) parsed, $($psErrors.Count) errors"
    foreach ($l in @($psErrors | Select-Object -First 20)) { Add-Slot ('      ' + $l) }
}
# the PowerShell app's own tests, while a repository still has them
if ($Ps -and (Test-Path -LiteralPath (Join-Path $repo 'tests\Test-Chappaai.ps1'))) { $u = New-Step 'chappaai'; Add-Slot $u; [void]$lanes.Add([System.Collections.ArrayList]@($u)) }
# a script test nothing has touched since it last passed is left out, and said (Find-LeaveOut); -All runs every one
$leftOut = New-Object System.Collections.Generic.List[string]
function Test-LeftOut([string]$File) {
    $since = if ($All) { '' } else { [string](Find-LeaveOut $repo $common $File) }
    if ($since) { $script:leftOut.Add("left out: $File, nothing it covers changed since $since"); Add-Slot (Skip "$File`: left out, nothing it covers has changed since $($since.Substring(0, 7)), where it passed (-All runs it)") }
    [bool]$since
}
if ($inPlace) { Add-Slot (Skip 'the library''s own script tests (push gate, attestation): this repository uses the library''s files in place, and the library runs them') }
elseif (Test-Path -LiteralPath (Join-Path $repo 'lib\sgc-shared\tests\check.ps1')) {
    foreach ($why in @(Get-CopiesProblem $repo)) { Add-Slot (Say $false $why) }
}
# the push gate's tests (in every repository that carries a copy of the gate's scripts, and in the library) and the audit tests, the two longest;
# the server-side release check and its starter, the installer lifecycle record and the weakened tests' guard. Each in a lane of its own
foreach ($s in @(@('pushgate', 'Test-PushGate.ps1'), @('attest', 'Test-AuditAttestation.ps1'), @('lifecycle', 'Lifecycle.Tests.ps1'), @('signoff', 'AuditSignOff.Tests.ps1'), @('guard', 'WeakenedTests.Tests.ps1'), @('checkertests', 'CodeCheckers.Tests.ps1'))) {
    if ((Test-Path -LiteralPath (Join-Path $repo "tests\$($s[1])")) -and -not (Test-LeftOut $s[1])) {
        # the longest may be split into groups of their own (tests\check-parts.json, Read-ScriptParts), each a lane; then one line and one count for the whole file
        $split = if ($s[0] -in 'pushgate', 'signoff', 'guard') { Read-ScriptParts $repo $s[1] }
        if ($split -and $split.Problem) { Add-Slot (Say $false $split.Problem) }
        elseif ($split) {
            $parts = @(for ($k = 1; $k -le $split.Groups.Count; $k++) { $u = New-Step "$($s[0]):$k"; Add-Slot $u; [void]$lanes.Add([System.Collections.ArrayList]@($u)); $u })
            Add-Slot @{ Script = $s[1]; Parts = $parts }
        }
        else { $u = New-Step $s[0]; Add-Slot $u; [void]$lanes.Add([System.Collections.ArrayList]@($u)) }
    }
}
if ($built -and -not $Quick -and $debugUnit) { [void]$scriptLane.Add($debugUnit) }
# the tests of the review tools, in the library only (sgc-shared#255): it holds them, and an app has no tools\claude
if (Test-Path -LiteralPath (Join-Path $repo 'tools\claude')) { $u = New-Step 'claude'; Add-Slot $u; [void]$lanes.Add([System.Collections.ArrayList]@($u)) }
foreach ($l in @($plainLane, $scriptLane, $pdLane)) { if ($l.Count) { [void]$lanes.Add($l) } }

# the code checkers read the Release build, and wait for every other step: InspectCode takes much of the PC, and the window tests are timed
if (-not (Get-CodeCheckers $repo)) { Add-Slot (Skip 'the code checkers: no tools\checkers in this repository or in the library it pins') }
elseif ($Quick) { Add-Slot (Skip 'the code checkers: a quick run leaves them out') }
elseif ($built) {
    $u = New-Step 'checkers'
    $u.After = @($units | Where-Object { $_.Name -ne 'checkers' })
    Add-Slot $u
    [void]$lanes.Add([System.Collections.ArrayList]@($u))
}

# each script test that may be left out some day leaves a mark now, so a run that is ended part way is not forgotten
$marks = @{}
foreach ($u in $units) {
    $file = Get-MarkedTest $u.Name
    if ($file) { try { $marks[$u.Name] = Start-TestMark $common $file } catch { Add-Slot (Say $false "the mark that $file was started could not be written: $($_.Exception.Message)") } }
}
# run them: side by side, or one at a time in the order they are printed (-Serial, -Visible). The steps are the same either way
$stepsWord = if ($sideBySide) { 'side by side' } else { 'one at a time' }
if ($units.Count) {
    # said now, before the wait: a run that is ended from outside still shows where each step's log is
    if ($sideBySide) { Write-Host "NOTE  $($units.Count) steps running side by side; each step's log: $logDir" }
    if ($sideBySide) { Invoke-CheckLanes @($lanes) $repo $PSCommandPath $true $unitPass }
    else { Invoke-CheckLanes @(, $units) $repo $PSCommandPath $false $unitPass }
}
$times.Add("$($units.Count) steps $stepsWord $(Format-Seconds $clock.Elapsed.TotalSeconds): " + ((@($units | Sort-Object { $_.Seconds } -Descending) | ForEach-Object { "$($_.Name) $(Format-Seconds $_.Seconds)" }) -join ', ')); $clock.Restart()

# what the steps said, in the order of the slots: at most 30 lines of detail a step and 100 in all, then where the whole output is
$testsRun = 0; $testsFailed = 0; $detailBudget = @{ Left = 100 }
$dotnetCounts = New-Object System.Collections.Generic.List[string]
$otherCounts = New-Object System.Collections.Generic.List[string]
$results = @{}
function Get-StepResult($u) {
    if (-not $script:results.ContainsKey($u.Name)) {
        $r = Read-CheckUnit $u
        $script:results[$u.Name] = $r
        $script:fail += $r.Fails
        $script:testsRun += $r.Total; $script:testsFailed += $r.Failed
        foreach ($c in $r.Counts) { if ($c -match '^dotnet (.*)$') { $script:dotnetCounts.Add($Matches[1]) } elseif ($c -match '^other (.*)$') { $script:otherCounts.Add($Matches[1]) } }
    }
    $script:results[$u.Name]
}
function Format-Step($u) { Format-CheckUnitLines (Get-StepResult $u) $u $script:detailBudget }
function Format-PartsGuard($g) {
    $l = Get-StepResult $g.Listing
    foreach ($line in (Format-Step $g.Listing)) { $line }
    if ($l.Fails) { return }
    foreach ($p in $g.Parts) { [void](Get-StepResult $p) }
    $c = Test-PartCoverage $g.Project $g.Config (Join-Path $g.Listing.Dir 'listing.txt') ([string[]]@($g.Parts | ForEach-Object { Join-Path $_.Dir 'results.trx' }))
    Say $c.Ok $c.Text
}
# a script test run in parts: its cases together, which is what a later run looks for in the stamp
function Format-ScriptParts($g) {
    $r = @($g.Parts | ForEach-Object { Get-StepResult $_ })
    $bad = @($r | Where-Object { $_.Fails }).Count
    $total = 0; $failed = 0; foreach ($x in $r) { $total += $x.Total; $failed += $x.Failed }
    if ($bad) { return }   # its parts have said so
    Say ($total -gt 0 -and $failed -eq 0) "$($g.Script): $($total - $failed) passed, $failed failed, in $($g.Parts.Count) parts that hold each of its cases once"
    $script:otherCounts.Add("$($g.Script): $($total - $failed) passed, $failed failed")
}
foreach ($s in $slots) {
    if ($s -is [string]) { $s }
    elseif ($s.Script) { Format-ScriptParts $s }
    elseif ($s.Guard) { Format-PartsGuard $s }
    else { Format-Step $s }
}
$counts = if ($built) { 'dotnet: ' + ($dotnetCounts -join ' ; ') } else { 'dotnet: the build failed, no tests were run' }
if ($psCount) { $counts += "`n$psCount" }
foreach ($c in $otherCounts) { $counts += "`n$c" }
# the mark goes only for a script test that passed on a commit nothing changed during the run
if ($marks.Count) {
    $treeNow = Get-TreeState $repo
    $still = $treeAtStart.Head -and $treeNow.Head -eq $treeAtStart.Head -and -not $treeAtStart.Dirty.Count -and -not $treeNow.Dirty.Count
    foreach ($u in $units) { if ($marks[$u.Name] -and $still -and (Get-StepResult $u).Fails -eq 0) { Remove-Item -LiteralPath $marks[$u.Name] -Force -ErrorAction SilentlyContinue } }
}
$counts += "`ntools: $(Get-ToolVersions)"
foreach ($c in $leftOut) { $counts += "`n$c" }   # the stamp says what did not run, so no later run takes this one for a pass of it
# -FullLog: every step's whole output, each line indented so that none of it reads as a PASS, FAIL or SKIP line of the check
if ($FullLog) {
    foreach ($u in $units) {
        $log = Get-CheckUnitLog $u
        "----- $($u.Name): $log"
        if (Test-Path -LiteralPath $log -PathType Leaf) { Get-Content -LiteralPath $log | ForEach-Object { '    ' + $_ } }
    }
}

# 3. smoke runs
if (-not $NoSmoke) {
    foreach ($app in 'PuddleJumper.App') {
        if (-not (Test-Path -LiteralPath (Join-Path $repo "src\$app"))) { continue }   # another repository's app
        $exe = Join-Path $repo "src\$app\bin\Release\net11.0-windows\$app.exe"   # the build step 1 made and tested
        if (-not (Test-Path -LiteralPath $exe)) { Say $false "smoke $app`: no exe at $exe (build first)"; continue }
        # the runtime of the SDK that built it: a user-level SDK's is not where the program looks on its own, and without it the program only
        # shows Windows' "install .NET" box, which stays up as long as a running app would
        $savedRoot = $env:DOTNET_ROOT
        $env:DOTNET_ROOT = Split-Path -Parent $dotnet
        try {
            Test-AppStaysUp $app $exe
        }
        finally { $env:DOTNET_ROOT = $savedRoot }
    }
}

# 3b. publish for an installer and run what was published
if (($Publish -or $Pack) -and -not $needs.NeedPublish) { Skip 'publish and pack: Puddle Jumper is not in this repository'; $Publish = $false; $Pack = $false }
if ($Publish) {
    # the two prebuilt programs the publish takes in are not tracked: build them when missing (each build script checks its pinned SHA256SUMS), so a fresh worktree passes.
    # Each is looked for in the repository and in its lib\sgc-shared copy (the root Directory.Build.props calls SgcRoot): in an app repository the launcher is in the library.
    # The Snowflake proxy is built first: the launcher's build then reuses its Go download.
    $prebuilt = @(foreach ($p in @(@('snowflake', 'sgc-snowflake.exe'), @('src\Sgc.Launcher', 'sgc-launcher.exe'))) {
        $dir = @($p[0], ('lib\sgc-shared\' + $p[0])) | Where-Object { Test-Path -LiteralPath (Join-Path $repo ($_ + '\build.ps1')) } | Select-Object -First 1
        if ($dir -and -not (Test-Path -LiteralPath (Join-Path $repo ($dir + '\' + $p[1])))) { , @($dir, $p[1]) }
    })
    foreach ($b in $prebuilt) {
        $bo = @(Invoke-Program $windowsPs @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repo ($b[0] + '\build.ps1'))))
        $made = ($LASTEXITCODE -eq 0) -and (Test-Path -LiteralPath (Join-Path $repo ($b[0] + '\' + $b[1])))
        Say $made ("built $($b[0])\$($b[1]) (it was missing)" + $(if (-not $made) { ': ' + (($bo | Select-Object -Last 3) -join ' | ') }))
    }
    $tmp = Join-Path $repo '.publish-check'
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    $pub = @(Invoke-Program $dotnet @('publish', (Join-Path $repo 'src\PuddleJumper.App'), '-c', 'Release', '-p:ReleasePublish=true', '-p:UseArtifactsOutput=true', "-p:ArtifactsPath=$tmp\artifacts", '-o', "$tmp\out", '--nologo', '--disable-build-servers', '-v:minimal'))
    $built = ($LASTEXITCODE -eq 0)
    Say $built ('publish: ' + $(if ($built) { 'made' } else { ($pub | Where-Object { $_ -match " error |$NotStarted" } | Select-Object -First 1) }))
    if ($built) {
        $out = Join-Path $tmp 'out'
        $want = 'PuddleJumper.App.exe', 'PuddleJumper.Elevated.exe', 'PuddleJumper.Elevated.Helper.exe', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'snowflake\sgc-snowflake.exe', 'snowflake\THIRD-PARTY-NOTICES.txt', 'snowflake\LICENSE-snowflake.txt'
        $missing = @($want | Where-Object { -not (Test-Path -LiteralPath (Join-Path $out $_)) })
        Say (-not $missing.Count) "publish layout: $(if ($missing.Count) { 'missing ' + ($missing -join ', ') } else { 'the app, its helper, the proxy program and the licences are there' })"
        $size = [math]::Round(((Get-ChildItem -LiteralPath $out -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB)
        Say $true "publish size: $size MB on disk"
        $exe = Join-Path $out 'PuddleJumper.App.exe'
        if (Test-Path -LiteralPath $exe) { Test-PublishedAppStaysUp $exe $out }
        foreach ($helper in @('PuddleJumper.Elevated.Helper.exe', 'PuddleJumper.Elevated.exe' | ForEach-Object { Join-Path $out $_ } | Where-Object { Test-Path -LiteralPath $_ })) {
            Test-PublishedHelperRefuses $helper (Join-Path $tmp 'no-dotnet-here')
        }
    }
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

# 3c. build the setup program and read it back (never installs it)
if ($Pack) {
    $tmp = Join-Path $repo '.pack-check'
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    $pub = @(Invoke-Program $dotnet @('publish', (Join-Path $repo 'src\PuddleJumper.App'), '-c', 'Release', '-p:ReleasePublish=true', '-p:UseArtifactsOutput=true', "-p:ArtifactsPath=$tmp\artifacts", '-o', "$tmp\publish", '--nologo', '--disable-build-servers', '-v:minimal'))
    $built = ($LASTEXITCODE -eq 0)
    Say $built ('publish for the installer: ' + $(if ($built) { 'made' } else { ($pub | Where-Object { $_ -match " error |$NotStarted" } | Select-Object -First 1) }))
    if ($built) {
        $run = @(Invoke-Program $dotnet @('run', '-c', 'Release', '--project', (Join-Path $repo 'tools\PjPack'), '--', 'pack', '--publish', "$tmp\publish", '--out', "$tmp\releases", '--work', "$tmp\work"))
        $packed = ($LASTEXITCODE -eq 0)
        Say $packed ('pack and read back: ' + $(if ($packed) { ($run | Where-Object { $_ -match 'The release is as the design needs' } | Select-Object -First 1) } else { (($run | Where-Object { $_ -match "^(Problem|Not packed)| error |$NotStarted" } | Select-Object -First 3) -join ' | ') }))
        $out = @(Get-ChildItem -LiteralPath (Join-Path $tmp 'releases') -File -ErrorAction SilentlyContinue)
        if ($packed) {
            $setup = $out | Where-Object { $_.Name -like 'PuddleJumperSetup-*.exe' } | Select-Object -First 1   # the version is in the name
            Say ($out.Count -eq 1 -and $setup) ('installer: ' + $(if ($setup) { "$($setup.Name), $([math]::Round($setup.Length / 1MB, 1)) MB, the only file in the release folder" } else { 'no setup program' }))
        }
    }
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

if ($clock.Elapsed.TotalSeconds -ge 1) { $times.Add("smoke runs, publish and pack $(Format-Seconds $clock.Elapsed.TotalSeconds)") }

# 3d. as many tests ran as the newest earlier commit with a stamp ran, give or take the change in their sources: a test taken out of a data list, a
# class the build or a filter leaves out, a skip that is new. Only for a run that could be stamped: a failed or a quick one has other totals
if ($weakGuard -and $common -and $built -and -not $Quick -and -not $fail) {
    $said = New-UnitResult
    Add-GuardLines $said @(Invoke-Program $windowsPs @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $weakGuard, '-Repo', $repo, '-Counts', ($counts -split "`n")[0], '-Stamps', (Join-Path $common 'sgc-check\passed'))) $LASTEXITCODE
    $said.Lines; $fail += $said.Fails
}

# 3e. the pass stamp: only a run of everything, on a tree nothing changed in, says "this commit passed"
$stamp = Save-PassStamp $common @{ Ps = $Ps.IsPresent; Publish = $Publish.IsPresent; NeedPs = $needs.NeedPs; NeedPublish = $needs.NeedPublish; Pack = $Pack.IsPresent; EmulateAll = $EmulateAll.IsPresent; Quick = $Quick.IsPresent; NoSmoke = $NoSmoke.IsPresent; NoStamp = $noStamp; Repo = $repo } $fail $treeAtStart (Get-TreeState $repo) $startedAt $counts
$total = Format-Seconds ((Get-Date) - $startedAt).TotalSeconds
'TIME  ' + ($times -join ' | ') + " | total $total"
if ($stamp) { Write-Host "STAMP  pass stamp written: $stamp" } else { Write-Host "NOTE  no pass stamp written: $script:StampRefusal" }
Exit-CheckLock $lock $common
# the last line: never PASS or FAIL, so it is not counted as one of them
'DONE  ' + ((@($(if ($fail) { 'fail' } else { 'pass' }), "$testsRun tests", "$testsFailed failed") + @(if ($fail) { "$fail FAIL line(s)" }) + @($total, "logs: $logDir")) -join ' | ')

# 4. push and verify
if ($Push) { if ($fail) { Say $false 'not pushed: something above failed' } else { Push-Main } }
exit $fail
