# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# check.ps1 - the routine before a push, in one go, for Windows PowerShell 5.1:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1 [-Ps] [-NoSmoke] [-Push] [-Publish] [-Pack] [-Visible] [-Serial] [-Quick] [-EmulateAll] [-FullLog]
# The same script is in every repository (the one that holds everything, and after the split Chappa'ai, Puddle Jumper, MALP and the shared library): it
# runs the solution that is in the repository root, and each step that belongs to an app that is not in this repository says so and is skipped.
# The steps after the build run side by side, each one on a desktop of its own (tests\Run-Hidden.ps1), as the units of
# tests\Sgc-CheckSteps.ps1; their lines are printed when the last one ends, in the order below, whatever order they ended in. -Visible, or -Serial, runs the
# same steps one at a time and prints the same lines. A step that ended without a result, said nothing, ran no test or ran past its time limit is a FAIL.
# 0. the checks GitHub's Build makes that need no network, made here first so a push cannot pass here and fail there: the shared files are the
#    library's copies (tools\Sync-Shared.ps1, in an app's repository; the library holds the masters, so it says SKIP there), and the personal-data check's generic
#    rules over every tracked file (tools\Test-PersonalData.ps1 -GenericOnly, as the Build runs it; the commit hook checks only what is staged);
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
#    runner emulated (SGC_EMULATE_SMALL_SCREEN=1, Sgc.TestSupport's ScreenLimits, set for that step only), on the build just made: a few seconds each, and a test
#    that passes on a big monitor and fails on the runner shows here; -EmulateAll runs every test of the solution that way instead (the way to find a
#    size-dependent test nobody marked);
# 1c. builds Debug, which keeps real paths, and runs the DebugBuildStillNamesItsFolder tests there, the only place they run (the Release build is mapped to /_/ and
#    they skip on it): the build-output checks must still see a real path, or they are blind (-Quick leaves it out);
# 2. -Ps also parses every PowerShell file git tracks here with Windows PowerShell 5.1's parser (one FAIL line naming the first errors), and runs
#    tests\Test-Chappaai.ps1 where a repository still has it; a full run needs -Ps wherever git tracks a PowerShell file, which is every repository of the family;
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
#    holds it); the helpers are in tests\Sgc-CheckGate.ps1, their tests in tests\Test-PushGate.ps1 (every run calls it, -Quick too).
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
[switch]$Inner,     # set by this script when it starts itself on a desktop of its own: run the steps side by side
[string]$Step,      # set by this script for one of its steps (tests\Sgc-CheckSteps.ps1): run that step alone and write its result into -StepDir
[string]$StepDir
)
$ErrorActionPreference = 'Continue'   # git and gh write progress to stderr; every step here checks its own result
$repo = Split-Path -Parent $PSScriptRoot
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
    & $powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Run-Hidden.ps1') $powershell -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -Visible -Inner @($PSBoundParameters.Keys | Where-Object { $PSBoundParameters[$_] -and $_ -ne 'Push' } | ForEach-Object { "-$_" })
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
if (-not (Test-Path -LiteralPath $syncScript)) { Add-Slot (Skip 'the shared files: no tools\Sync-Shared.ps1 in this repository (the library, whose files are the masters)') }
else {
    $so = @(& $windowsPs -NoProfile -ExecutionPolicy Bypass -File $syncScript 2>&1 | ForEach-Object { [string]$_ })
    $synced = ($LASTEXITCODE -eq 0)
    Add-Slot (Say $synced ("the shared files are the library's copies (tools\Sync-Shared.ps1)" + $(if (-not $synced) { ': ' + (($so | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | ') })))
}
# the personal-data check's generic rules over every tracked file run beside the tests (the step pd)
$pdUnit = $null
if (-not (Test-Path -LiteralPath (Join-Path $repo 'tools\Test-PersonalData.ps1'))) { Add-Slot (Skip 'the personal-data check: no tools\Test-PersonalData.ps1 in this repository') }
else { $pdUnit = New-Step 'pd'; Add-Slot $pdUnit }

# 1. build as GitHub's Build does, Release with warnings as errors (a warning only a Release build gives, in code under #if !DEBUG say, failed only there
# before), then test that build, as the Build does (a test that behaved differently under #if DEBUG passed here and failed there)
$sln = @(Get-ChildItem -LiteralPath $repo -Filter '*.sln' -File)
if ($sln.Count -ne 1) { throw "Expected one solution (*.sln) in $repo, found $($sln.Count)." }
# every project the solution builds is committed whole, in this repository or in the library it pins: a project left out by an ignore rule builds here,
# from the working folder, and fails only in GitHub's Build
$notCommitted = @(foreach ($m in [regex]::Matches((Get-Content -LiteralPath $sln[0].FullName -Raw), '(?m)^Project\("[^"]+"\) = "[^"]+", "([^"]+\.csproj)"')) {
    $dir = Split-Path -Parent (Join-Path $repo $m.Groups[1].Value)
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) { $m.Groups[1].Value; continue }
    # the project's own files that git does not have, ignored or untracked, apart from what the build makes (bin, obj)
    @(& git -C $dir ls-files --others -- . 2>$null) | ForEach-Object { [string]$_ } | Where-Object { $_ -notmatch '(^|/)(bin|obj)/' } |
        ForEach-Object { Join-Path (Split-Path -Leaf $dir) $_ }
})
Add-Slot (Say ($notCommitted.Count -eq 0) ('every project the solution builds is committed whole' + $(if ($notCommitted.Count) { ': not committed: ' + (($notCommitted | Select-Object -First 5) -join ', ') })))
$times.Add("checks before the build $(Format-Seconds $clock.Elapsed.TotalSeconds)"); $clock.Restart()
$build = @(& $dotnet build $sln[0].FullName -c Release -warnaserror --nologo -v:minimal 2>&1 | ForEach-Object { [string]$_ })
$built = ($LASTEXITCODE -eq 0)
[IO.File]::WriteAllLines((Join-Path $logDir 'release-build.log'), [string[]]$build)
# a failed build is one FAIL: the tests are not run on an old build, as the Build runs none either
Add-Slot (Say $built ('Release build with warnings as errors, as GitHub''s Build: ' + $(if ($built) { 'made' } else { (@($build | Where-Object { $_ -match ' (error|warning) [A-Z]+\d+' } | Select-Object -First 1) + @('it failed') | Select-Object -First 1).Trim() + '; the tests were not run' })))
if (-not $built) { Add-Slot ('      full output: ' + (Join-Path $logDir 'release-build.log')) }
$times.Add("Release build $(Format-Seconds $clock.Elapsed.TotalSeconds)"); $clock.Restart()
# 1c, first half: the Debug build the DebugBuildStillNamesItsFolder tests run on, made now so that no build runs while tests do (-Quick leaves it out)
$debugBuilt = $false; $debugError = ''; $debugUnit = $null
if ($built -and -not $Quick) {
    $buildDebug = @(& $dotnet build $sln[0].FullName -c Debug --nologo -v:minimal 2>&1 | ForEach-Object { [string]$_ })
    $debugBuilt = ($LASTEXITCODE -eq 0)
    [IO.File]::WriteAllLines((Join-Path $logDir 'debug-build.log'), [string[]]$buildDebug)
    if (-not $debugBuilt) { $debugError = (@($buildDebug | Where-Object { $_ -match ' error [A-Z]+\d+' } | Select-Object -First 1) + @('the Debug build failed') | Select-Object -First 1).Trim() }
    $times.Add("Debug build $(Format-Seconds $clock.Elapsed.TotalSeconds)"); $clock.Restart()
}

# the lanes: the steps in one lane run one after another, the lanes side by side
$lanes = New-Object System.Collections.ArrayList
$plainLane = New-Object System.Collections.ArrayList
$scriptLane = New-Object System.Collections.ArrayList
$pdLane = New-Object System.Collections.ArrayList
if ($pdUnit) { [void]$pdLane.Add($pdUnit) }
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
    # emulated: the runner's screen is smaller than the monitors the tests are written on, and some passed here and failed there. The build is the one just made; the same tests, so the same tier filter; SGC_EMULATE_SMALL_SCREEN
    # is set for this step only (Sgc.TestSupport's ScreenLimits says what it changes and what it does not). It runs the same test assemblies as the steps above,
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
    $psErrors = @(Get-PowerShellParseErrors $repo $psFiles)
    Add-Slot (Say ($psErrors.Count -eq 0) ("PowerShell files parse in Windows PowerShell 5.1: $($psFiles.Count) files, $($psErrors.Count) errors"))
    $psCount = "PowerShell files: $($psFiles.Count) parsed, $($psErrors.Count) errors"
    foreach ($l in @($psErrors | Select-Object -First 20)) { Add-Slot ('      ' + $l) }
}
# the PowerShell app's own tests, while a repository still has them
if ($Ps -and (Test-Path -LiteralPath (Join-Path $repo 'tests\Test-Chappaai.ps1'))) { $u = New-Step 'chappaai'; Add-Slot $u; [void]$lanes.Add([System.Collections.ArrayList]@($u)) }
# in every repository: the gate is the library's, and the apps carry a copy. The longest step, so a lane of its own
if (Test-Path -LiteralPath (Join-Path $repo 'tests\Test-PushGate.ps1')) { $u = New-Step 'pushgate'; Add-Slot $u; [void]$lanes.Add([System.Collections.ArrayList]@($u)) }
# the server-side release check and its starter, the installer lifecycle record and the sign-off
foreach ($s in @(@('attest', 'Test-AuditAttestation.ps1'), @('lifecycle', 'Lifecycle.Tests.ps1'), @('signoff', 'AuditSignOff.Tests.ps1'))) {
    if (Test-Path -LiteralPath (Join-Path $repo "tests\$($s[1])")) { $u = New-Step $s[0]; Add-Slot $u; [void]$scriptLane.Add($u) }
}
if ($built -and -not $Quick -and $debugUnit) { [void]$scriptLane.Add($debugUnit) }
foreach ($l in @($plainLane, $scriptLane, $pdLane)) { if ($l.Count) { [void]$lanes.Add($l) } }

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
$testsRun = 0; $testsFailed = 0; $detailShown = 0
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
function Get-StepLog($u) { @((Join-Path $u.Dir 'output.log'), (Join-Path $u.Dir 'console.log')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1 }
function Format-Step($u) {
    $r = Get-StepResult $u
    $shown = 0; $cut = 0
    foreach ($l in $r.Lines) {
        if ($l -notmatch '^\s') { $l; continue }
        if ($shown -lt 30 -and $script:detailShown -lt 100) { $l; $shown++; $script:detailShown++ } else { $cut++ }
    }
    if ($cut) { "      ... and $cut more line(s) in the full output" }
    if ($r.Fails) { '      full output: ' + $(if (Get-StepLog $u) { Get-StepLog $u } else { $u.Dir }) }
}
function Format-PartsGuard($g) {
    $l = Get-StepResult $g.Listing
    foreach ($line in (Format-Step $g.Listing)) { $line }
    if ($l.Fails) { return }
    foreach ($p in $g.Parts) { [void](Get-StepResult $p) }
    $c = Test-PartCoverage $g.Project $g.Config (Join-Path $g.Listing.Dir 'listing.txt') ([string[]]@($g.Parts | ForEach-Object { Join-Path $_.Dir 'results.trx' }))
    Say $c.Ok $c.Text
}
foreach ($s in $slots) {
    if ($s -is [string]) { $s }
    elseif ($s.Guard) { Format-PartsGuard $s }
    else { Format-Step $s }
}
$counts = if ($built) { 'dotnet: ' + ($dotnetCounts -join ' ; ') } else { 'dotnet: the build failed, no tests were run' }
if ($psCount) { $counts += "`n$psCount" }
foreach ($c in $otherCounts) { $counts += "`n$c" }
# -FullLog: every step's whole output, each line indented so that none of it reads as a PASS, FAIL or SKIP line of the check
if ($FullLog) {
    foreach ($u in $units) {
        $log = Get-StepLog $u
        "----- $($u.Name): $log"
        if ($log) { Get-Content -LiteralPath $log | ForEach-Object { '    ' + $_ } }
    }
}

# 3. smoke runs
# A program that crashed can still look running: Windows' error reporting holds it open for a while. Windows' Application log says whether
# this program crashed since it was started (Application Error 1000 names its path; .NET Runtime 1026 names its file).
function Test-CrashedSince([string]$Path, [datetime]$Since) {
    $leaf = 'Application: ' + (Split-Path -Leaf $Path)
    @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = @('Application Error', '.NET Runtime'); StartTime = $Since } -ErrorAction SilentlyContinue |
        Where-Object { ($_.Id -eq 1000 -and $_.Message.Contains($Path)) -or ($_.Id -eq 1026 -and $_.Message.Contains($leaf)) }).Count -gt 0
}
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
            $started = Get-Date
            $already = @(Get-OtherCopiesRunning $app)   # a copy up in this sign-in session makes ours exit by itself (PuddleJumper#197): the failure then says so
            $p = Start-Process -FilePath $exe -PassThru
            Start-Sleep -Seconds 6
            $up = -not $p.HasExited
            $net = $false   # .NET itself started in it, so it is the app that is up and not that box
            if ($up) { try { $p.Refresh(); $net = @($p.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' }).Count -gt 0 } catch { } }
            $crashed = Test-CrashedSince $exe $started
            if ($crashed) { $net = $false }
            Say ($up -and $net) "smoke $app`: still running after 6 s$(if (-not $up) { ' (exit code 0x{0:X})' -f $p.ExitCode } elseif ($crashed) { ', but it crashed (Windows'' Application log)' } elseif (-not $net) { ', but .NET did not start in it' })$(if (-not $up) { Get-OtherCopiesNote $app $already })"
            if ($up -and $net -and $app -eq 'PuddleJumper.App') {
                $second = Start-Process -FilePath $exe -PassThru
                $null = $second.WaitForExit(5000)
                Say $second.HasExited "smoke $app`: a second copy exits by itself"
                if (-not $second.HasExited) { try { $second.Kill() } catch { } }
            }
            if ($up) { try { $p.Kill() } catch { } }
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
        $bo = @(& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo ($b[0] + '\build.ps1')) 2>&1 | ForEach-Object { [string]$_ })
        $made = ($LASTEXITCODE -eq 0) -and (Test-Path -LiteralPath (Join-Path $repo ($b[0] + '\' + $b[1])))
        Say $made ("built $($b[0])\$($b[1]) (it was missing)" + $(if (-not $made) { ': ' + (($bo | Select-Object -Last 3) -join ' | ') }))
    }
    $tmp = Join-Path $repo '.publish-check'
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    $pub = @(& $dotnet publish (Join-Path $repo 'src\PuddleJumper.App') -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$tmp\artifacts" -o "$tmp\out" --nologo --disable-build-servers -v:minimal 2>&1 | ForEach-Object { [string]$_ })
    $built = ($LASTEXITCODE -eq 0)
    Say $built ('publish: ' + $(if ($built) { 'made' } else { ($pub | Where-Object { $_ -match ' error ' } | Select-Object -First 1) }))
    if ($built) {
        $out = Join-Path $tmp 'out'
        $want = 'PuddleJumper.App.exe', 'PuddleJumper.Elevated.exe', 'PuddleJumper.Elevated.Helper.exe', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'snowflake\sgc-snowflake.exe', 'snowflake\THIRD-PARTY-NOTICES.txt', 'snowflake\LICENSE-snowflake.txt'
        $missing = @($want | Where-Object { -not (Test-Path -LiteralPath (Join-Path $out $_)) })
        Say (-not $missing.Count) "publish layout: $(if ($missing.Count) { 'missing ' + ($missing -join ', ') } else { 'the app, its helper, the proxy program and the licences are there' })"
        $size = [math]::Round(((Get-ChildItem -LiteralPath $out -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB)
        Say $true "publish size: $size MB on disk"
        $exe = Join-Path $out 'PuddleJumper.App.exe'
        if (Test-Path -LiteralPath $exe) {
            $started = Get-Date
            $already = @(Get-OtherCopiesRunning 'PuddleJumper.App')
            $p = Start-Process -FilePath $exe -ArgumentList '--tray' -PassThru
            Start-Sleep -Seconds 6
            $up = -not $p.HasExited
            $crashed = Test-CrashedSince $exe $started   # the log tells a crash held open (Windows Error Reporting) from a running app
            # the app runs on the .NET the layout carries beside it, not on one installed on this PC: its runtime is loaded from that folder
            $runtime = ''
            if ($up) { try { $runtime = @($p.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' } | ForEach-Object { $_.FileName })[0] } catch { } }
            $own = [bool]$runtime -and ([System.IO.Path]::GetDirectoryName($runtime) -eq [System.IO.Path]::GetFullPath($out).TrimEnd('\', '/'))
            Say ($up -and -not $crashed -and $own) "smoke published PuddleJumper.App --tray: still running after 6 s$(if (-not $up) { ' (exit code 0x{0:X})' -f $p.ExitCode } elseif ($crashed) { ', but it crashed (Windows'' Application log)' } elseif (-not $own) { ', but not on the .NET beside it (coreclr.dll: ' + $(if ($runtime) { $runtime } else { 'not loaded' }) + ')' } else { ', on the .NET beside it' })$(if (-not $up) { Get-OtherCopiesNote 'PuddleJumper.App' $already })"
            if ($up) { try { $p.Kill() } catch { } }
        }
        foreach ($helper in @('PuddleJumper.Elevated.Helper.exe', 'PuddleJumper.Elevated.exe' | ForEach-Object { Join-Path $out $_ } | Where-Object { Test-Path -LiteralPath $_ })) {
            # no .NET where the environment says: the helper must still run its own code, alone and through the launcher, and refuse outside an install (2; the launcher's own failure is 3)
            $saved = $env:DOTNET_ROOT
            $env:DOTNET_ROOT = Join-Path $tmp 'no-dotnet-here'
            try {
                $h = Start-Process -FilePath $helper -ArgumentList '--pipe', 'check', '--op', 'snowflake-setup' -PassThru -WindowStyle Hidden
                $done = $h.WaitForExit(30000)
                if (-not $done) { try { $h.Kill() } catch { } }
                Say ($done -and $h.ExitCode -eq 2) "published $(Split-Path -Leaf $helper) with a made-up DOTNET_ROOT: $(if ($done) { 'exit code ' + $h.ExitCode + ' (2 is right: the helper refused)' } else { 'did not end' })"
            }
            finally { $env:DOTNET_ROOT = $saved }
        }
    }
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

# 3c. build the setup program and read it back (never installs it)
if ($Pack) {
    $tmp = Join-Path $repo '.pack-check'
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    $pub = @(& $dotnet publish (Join-Path $repo 'src\PuddleJumper.App') -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$tmp\artifacts" -o "$tmp\publish" --nologo --disable-build-servers -v:minimal 2>&1 | ForEach-Object { [string]$_ })
    $built = ($LASTEXITCODE -eq 0)
    Say $built ('publish for the installer: ' + $(if ($built) { 'made' } else { ($pub | Where-Object { $_ -match ' error ' } | Select-Object -First 1) }))
    if ($built) {
        $run = @(& $dotnet run -c Release --project (Join-Path $repo 'tools\PjPack') -- pack --publish "$tmp\publish" --out "$tmp\releases" --work "$tmp\work" 2>&1 | ForEach-Object { [string]$_ })
        $packed = ($LASTEXITCODE -eq 0)
        Say $packed ('pack and read back: ' + $(if ($packed) { ($run | Where-Object { $_ -match 'The release is as the design needs' } | Select-Object -First 1) } else { (($run | Where-Object { $_ -match '^(Problem|Not packed)| error ' } | Select-Object -First 3) -join ' | ') }))
        $out = @(Get-ChildItem -LiteralPath (Join-Path $tmp 'releases') -File -ErrorAction SilentlyContinue)
        if ($packed) {
            $setup = $out | Where-Object { $_.Name -like 'PuddleJumperSetup-*.exe' } | Select-Object -First 1   # the version is in the name
            Say ($out.Count -eq 1 -and $setup) ('installer: ' + $(if ($setup) { "$($setup.Name), $([math]::Round($setup.Length / 1MB, 1)) MB, the only file in the release folder" } else { 'no setup program' }))
        }
    }
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

if ($clock.Elapsed.TotalSeconds -ge 1) { $times.Add("smoke runs, publish and pack $(Format-Seconds $clock.Elapsed.TotalSeconds)") }

# 3d. the pass stamp: only a run of everything, on a tree nothing changed in, says "this commit passed"
$stamp = Save-PassStamp $common @{ Ps = $Ps.IsPresent; Publish = $Publish.IsPresent; NeedPs = $needs.NeedPs; NeedPublish = $needs.NeedPublish; Pack = $Pack.IsPresent; EmulateAll = $EmulateAll.IsPresent; Quick = $Quick.IsPresent; NoSmoke = $NoSmoke.IsPresent; Repo = $repo } $fail $treeAtStart (Get-TreeState $repo) $startedAt $counts
$total = Format-Seconds ((Get-Date) - $startedAt).TotalSeconds
'TIME  ' + ($times -join ' | ') + " | total $total"
if ($stamp) { Write-Host "STAMP  pass stamp written: $stamp" } else { Write-Host "NOTE  no pass stamp written: $script:StampRefusal" }
Exit-CheckLock $lock $common
# the last line: never PASS or FAIL, so it is not counted as one of them
'DONE  ' + ((@($(if ($fail) { 'fail' } else { 'pass' }), "$testsRun tests", "$testsFailed failed") + @(if ($fail) { "$fail FAIL line(s)" }) + @($total, "logs: $logDir")) -join ' | ')

# 4. push and verify
if ($Push) { if ($fail) { Say $false 'not pushed: something above failed' } else { Push-Main } }
exit $fail
