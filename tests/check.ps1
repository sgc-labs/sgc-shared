# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# check.ps1 - the routine before a push, in one go, for Windows PowerShell 5.1:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1 [-Ps] [-NoSmoke] [-Push] [-Publish] [-Visible] [-Quick] [-EmulateAll]
# The same script is in every repository (the one that holds everything, and after the split Chappa'ai, Puddle Jumper, MALP and the shared library): it
# runs the solution that is in the repository root, and each step that belongs to an app that is not in this repository says so and is skipped.
# 0. the checks GitHub's Build makes that need no network, made here first so a push cannot pass here and fail there: the shared files are the
#    library's copies (tools\Sync-Shared.ps1, in an app's repository; the library holds the masters, so it says SKIP there), and the personal-data check's generic
#    rules over every tracked file (tools\Test-PersonalData.ps1 -GenericOnly, as the Build runs it; the commit hook checks only what is staged);
# 1. builds the solution (Chappaai.sln, PuddleJumper.sln, MALP.sln or Sgc.sln) with the user-level .NET SDK (the dotnet on PATH has none) as GitHub's Build does,
#    Release with warnings as errors, so a warning only a Release build gives fails here too, and tests that build, as the Build does; a failed
#    build is one FAIL line and no test is run. The tests include the apps' AssetOwnershipTests: a project names only its own app's assets folder, and
#    every assets\logo-<app> path of that app written anywhere in the repository exists. The solution holds one test
#    project per app (Chappaai.App.Tests, PuddleJumper.App.Tests, MALP.App.Tests), the shared library's (Sgc.Core.Tests,
#    Sgc.Shell.Tests) and the proxy's and Tor's cores' (PuddleJumper.Core.Tests, Chappaai.Tor.Tests); one line is printed for each;
#    -Quick leaves out the tests marked Tier=Slow (matrix-heavy window checks and the real publishes)
#    for a fast look while working; the default run runs the full set, and -Quick together with -Push is turned off, with a line
#    that says so, so a push always follows the full set; the names of failing tests are printed under the summary line;
# 1b. then the classes marked [Trait("Screen", "Size")] (the window tests whose answer depends on the screen) a second time with the small screen of GitHub's
#    runner emulated (SGC_EMULATE_SMALL_SCREEN=1, Sgc.TestSupport's ScreenLimits), on the build just made: a few seconds each, and a test that passes on a big monitor
#    and fails on the runner shows here; -EmulateAll runs every test of the solution that way instead (5 minutes more for the whole set: the way to find a size-dependent
#    test nobody marked);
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
# Prints one line per step (PASS, FAIL, or SKIP for a step whose app is not in this repository) and exits with the number of failures (a SKIP is not one). Changes nothing but build output (and the stamp).
param(
[switch]$Visible,
[switch]$Ps,
[switch]$NoSmoke,
[switch]$Push,
[switch]$Publish,
[switch]$Pack,
[switch]$Quick,
[switch]$EmulateAll
)
$ErrorActionPreference = 'Continue'   # git and gh write progress to stderr; every step here checks its own result
$repo = Split-Path -Parent $PSScriptRoot
$fail = 0
function Say([bool]$ok, [string]$text) { if (-not $ok) { $script:fail++ }; ('{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $text) }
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
# take the keyboard. -Visible runs it in view.
if (-not $Visible) {
    $powershell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
    & $powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Run-Hidden.ps1') $powershell -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -Visible @($PSBoundParameters.Keys | Where-Object { $PSBoundParameters[$_] -and $_ -ne 'Push' } | ForEach-Object { "-$_" })
    $fail = $LASTEXITCODE
    if ($Push) { Set-Location -LiteralPath $repo; if ($fail) { Say $false 'not pushed: something above failed' } else { Push-Main } }   # in view: git may ask to sign in
    exit $fail
}
$env:SGC_VISIBLE_TESTS = '1'   # the tests stay on the desktop this script is on, in view or not
Set-Location -LiteralPath $repo
[Environment]::CurrentDirectory = $repo   # Windows PowerShell's Set-Location leaves the process's own folder, which .NET reads relative paths from, where the run was started
. (Join-Path $PSScriptRoot 'Sgc-CheckGate.ps1')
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
$counts = ''
$dotnet = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { throw "No user-level .NET SDK at $dotnet." }
# the steps below read what dotnet prints ('Passed!', ' error CS1234', 'Test Run Aborted'), and dotnet prints in the PC's language: on a German
# Windows it says 'Bestanden!'. Its own setting for the language of its messages keeps them English for this run and the programs it starts
$env:DOTNET_CLI_UI_LANGUAGE = 'en-US'

# 0. what GitHub's Build checks before it builds, with no network: each failed run there is paid for
$windowsPs = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
$syncScript = Join-Path $repo 'tools\Sync-Shared.ps1'
if (-not (Test-Path -LiteralPath $syncScript)) { Skip 'the shared files: no tools\Sync-Shared.ps1 in this repository (the library, whose files are the masters)' }
else {
    $so = @(& $windowsPs -NoProfile -ExecutionPolicy Bypass -File $syncScript 2>&1 | ForEach-Object { [string]$_ })
    $synced = ($LASTEXITCODE -eq 0)
    Say $synced ("the shared files are the library's copies (tools\Sync-Shared.ps1)" + $(if (-not $synced) { ': ' + (($so | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | ') }))
}
$pdScript = Join-Path $repo 'tools\Test-PersonalData.ps1'
if (-not (Test-Path -LiteralPath $pdScript)) { Skip 'the personal-data check: no tools\Test-PersonalData.ps1 in this repository' }
else {
    $tracked = @(& git -C $repo ls-files | ForEach-Object { [string]$_ } | Where-Object { Test-Path -LiteralPath (Join-Path $repo $_) -PathType Leaf })
    # in this process, as the Build runs it (every tracked file's name would not fit on a new command line); *>&1 keeps what it says with Write-Host, and an error
    # it throws (it runs with $ErrorActionPreference Stop) is a FAIL here, not the end of the check
    try {
        $po = @(& $pdScript -GenericOnly -Path $tracked *>&1 | ForEach-Object { [string]$_ })
        $clean = ($LASTEXITCODE -eq 0)
    }
    catch { $po = @("it stopped: $($_.Exception.Message)"); $clean = $false }
    Say $clean ("the personal-data check's generic rules on every tracked file, as the Build runs them" + $(if (-not $clean) { ': ' + (($po | Where-Object { $_.Trim() } | Select-Object -First 3) -join ' | ') }))
}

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
Say ($notCommitted.Count -eq 0) ('every project the solution builds is committed whole' + $(if ($notCommitted.Count) { ': not committed: ' + (($notCommitted | Select-Object -First 5) -join ', ') }))
$build = @(& $dotnet build $sln[0].FullName -c Release -warnaserror --nologo -v:minimal 2>&1 | ForEach-Object { [string]$_ })
$built = ($LASTEXITCODE -eq 0)
# a failed build is one FAIL: the tests are not run on an old build, as the Build runs none either
Say $built ('Release build with warnings as errors, as GitHub''s Build: ' + $(if ($built) { 'made' } else { (@($build | Where-Object { $_ -match ' (error|warning) [A-Z]+\d+' } | Select-Object -First 1) + @('it failed') | Select-Object -First 1).Trim() + '; the tests were not run' }))
$counts = 'dotnet: the build failed, no tests were run'
if ($built) {
    # -m:1: one test project at a time, as on GitHub: the window tests of the three apps and the library's, side by side, would starve each other's waits
    # -Quick: all but Tier=Slow (the filter also keeps tests that have no Tier); -Quick and -Push never both reach here (dropped at the top), so a push is never of the quick set
    $tier = @(if ($Quick) { '--filter', 'Tier!=Slow' })
    $out = & $dotnet test $sln[0].FullName -c Release --no-build --nologo -m:1 @tier 2>&1
    $lines = @($out | ForEach-Object { [string]$_ })
    $summary = @($lines | Where-Object { $_ -match '^\s*(Passed|Failed)!\s' })
    $counts = 'dotnet: ' + (($summary | ForEach-Object { $_.Trim() -replace '\s+', ' ' }) -join ' ; ')
    foreach ($l in $summary) { Say ($l -match 'Passed!' -and $l -match 'Failed:\s+0,') ($l.Trim() -replace '\s+', ' ') }
    # the failing tests' names, which the summary line does not give ("  Failed Namespace.Class.Method [12 ms]"; the summary lines are "Failed!")
    foreach ($l in @($lines | Where-Object { $_ -match '^\s*Failed\s+[^!\s].*\[[^\]]*\]\s*$' } | Select-Object -First 30)) { '      ' + $l.Trim() }
    if (-not $summary.Count) { Say $false 'no test results found (the run was aborted?)' }
    if ($lines -match 'Test Run Aborted|test host process crashed') { Say $false 'a test run was aborted' }
    if ($Quick) { Say $true 'quick run: the tests marked Tier=Slow were left out; the default run and -Push run them all' }
}

# 1b. the window tests whose answer depends on the screen (marked [Trait("Screen", "Size")]) once more on the small screen GitHub's runner has (1024 x 768), emulated:
# the runner's screen is smaller than the monitors the tests are written on, and some passed here and failed there. The build is the one just made;
# the same tests, so the same tier filter; SGC_EMULATE_SMALL_SCREEN is set for this run only (Sgc.TestSupport's ScreenLimits says what it changes and what it does not)
# -EmulateAll leaves the Screen=Size mark out of the filter: every test of the solution runs on the emulated screen, marked or not
if ($built) {
    $emulated = if ($EmulateAll) { if ($Quick) { @('--filter', 'Tier!=Slow') } else { @() } } else { @('--filter', $(if ($Quick) { 'Tier!=Slow&Screen=Size' } else { 'Screen=Size' })) }
    $env:SGC_EMULATE_SMALL_SCREEN = '1'
    try { $outSmall = & $dotnet test $sln[0].FullName -c Release --no-build --nologo -m:1 @emulated 2>&1 } finally { Remove-Item Env:\SGC_EMULATE_SMALL_SCREEN -ErrorAction SilentlyContinue }
    $linesSmall = @($outSmall | ForEach-Object { [string]$_ })
    $summarySmall = @($linesSmall | Where-Object { $_ -match '^\s*(Passed|Failed)!\s' })
    foreach ($l in $summarySmall) { Say ($l -match 'Passed!' -and $l -match 'Failed:\s+0,') ('on the runner''s small screen, emulated: ' + ($l.Trim() -replace '\s+', ' ')) }
    foreach ($l in @($linesSmall | Where-Object { $_ -match '^\s*Failed\s+[^!\s].*\[[^\]]*\]\s*$' } | Select-Object -First 30)) { '      ' + $l.Trim() }
    # a repository whose tests make up no screen (MALP's, so far) has no test marked Screen=Size: dotnet then says so for each test project, which is a pass
    $noneMarked = @($linesSmall | Where-Object { $_ -match '^\s*No test matches the given testcase filter' })
    if (-not $summarySmall.Count -and $noneMarked.Count -and -not $EmulateAll) { Say $true 'on the runner''s small screen, emulated: no test in this repository is marked [Trait("Screen", "Size")], so there is nothing to run again' }
    elseif (-not $summarySmall.Count) { Say $false 'on the runner''s small screen, emulated: no test results found (no test is marked [Trait("Screen", "Size")], or the run was aborted?)' }
    if ($linesSmall -match 'Test Run Aborted|test host process crashed') { Say $false 'a test run on the small screen was aborted' }
}

# 1c. the build-output checks are not blind: on a Debug build, which keeps real paths, the /_/ and user-folder checks must find them. The Release build is mapped to /_/,
# so these tests skip there and on GitHub; this is the one place they run (each repository's *.BuildOutputTests DebugBuildStillNamesItsFolder; -Quick leaves it out)
if ($built -and -not $Quick) {
    $outDebug = @(& $dotnet test $sln[0].FullName -c Debug --nologo -m:1 --filter 'FullyQualifiedName~DebugBuildStillNamesItsFolder' 2>&1 | ForEach-Object { [string]$_ })
    $summaryDebug = @($outDebug | Where-Object { $_ -match '^\s*(Passed|Failed)!\s' })
    $ranDebug = @($summaryDebug | Where-Object { $_ -match 'Passed:\s+[1-9]' })
    $okDebug = ($summaryDebug.Count -gt 0) -and -not @($summaryDebug | Where-Object { $_ -notmatch 'Passed!' -or $_ -notmatch 'Failed:\s+0,' }).Count
    if (-not $summaryDebug.Count -and @($outDebug | Where-Object { $_ -match '^\s*No test matches the given testcase filter' }).Count -and -not @($outDebug | Where-Object { $_ -match ' error [A-Z]+\d+' }).Count) { Say $true 'the Debug build still names its folder: no such test in this repository' }
    else { Say ($okDebug -and $ranDebug.Count -gt 0) ('the Debug build still names its folder, so the build-output checks can see one: ' + $(if ($summaryDebug.Count) { ($summaryDebug | ForEach-Object { $_.Trim() -replace '\s+', ' ' -replace ', Duration: .*$', '' }) -join ' ; ' } else { (@($outDebug | Where-Object { $_ -match ' error [A-Z]+\d+' } | Select-Object -First 1) + @('no test results') | Select-Object -First 1).Trim() })) }
    foreach ($l in @($outDebug | Where-Object { $_ -match '^\s*Failed\s+[^!\s].*\[[^\]]*\]\s*$' } | Select-Object -First 10)) { '      ' + $l.Trim() }
}

# 2. PowerShell checks
if ($Ps -and -not $needs.NeedPs) { Skip 'PowerShell files: git tracks none in this repository' }
elseif ($Ps) {
    $psFiles = @(Get-PowerShellFiles $repo)
    $psErrors = @(Get-PowerShellParseErrors $repo $psFiles)
    Say ($psErrors.Count -eq 0) ("PowerShell files parse in Windows PowerShell 5.1: $($psFiles.Count) files, $($psErrors.Count) errors")
    $counts += "`nPowerShell files: $($psFiles.Count) parsed, $($psErrors.Count) errors"
    foreach ($l in @($psErrors | Select-Object -First 20)) { '      ' + $l }
}
if ($Ps -and (Test-Path -LiteralPath (Join-Path $repo 'tests\Test-Chappaai.ps1'))) {   # the PowerShell app's own tests, while a repository still has them
    $o = & (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'tests\Test-Chappaai.ps1') 2>&1
    $last = ($o | ForEach-Object { [string]$_ } | Where-Object { $_ -match '\d+ passed, \d+ failed' } | Select-Object -Last 1)
    Say ($LASTEXITCODE -eq 0) "Test-Chappaai.ps1: $last"
    $counts += "`nTest-Chappaai.ps1: $last"
    foreach ($l in @($o | ForEach-Object { [string]$_ } | Where-Object { $_ -match '^\s*FAIL\s' } | Select-Object -First 20)) { '      ' + $l.Trim() }
}
if (Test-Path -LiteralPath (Join-Path $repo 'tests\Test-PushGate.ps1')) {   # in every repository: the gate is the library's, and the apps carry a copy
    $o = & (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'tests\Test-PushGate.ps1') 2>&1
    $last = ($o | ForEach-Object { [string]$_ } | Where-Object { $_ -match '\d+ passed, \d+ failed' } | Select-Object -Last 1)
    Say ($LASTEXITCODE -eq 0) "Test-PushGate.ps1: $last"
    $counts += "`nTest-PushGate.ps1: $last"
    foreach ($l in @($o | ForEach-Object { [string]$_ } | Where-Object { $_ -match '^\s*FAIL\s' } | Select-Object -First 20)) { '      ' + $l.Trim() }
}
if (Test-Path -LiteralPath (Join-Path $repo 'tests\Test-AuditAttestation.ps1')) {   # the server-side release check and its starter; in every repository, like the push gate
    $o = & (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'tests\Test-AuditAttestation.ps1') 2>&1
    $last = ($o | ForEach-Object { [string]$_ } | Where-Object { $_ -match '\d+ passed, \d+ failed' } | Select-Object -Last 1)
    Say ($LASTEXITCODE -eq 0) "Test-AuditAttestation.ps1: $last"
    $counts += "`nTest-AuditAttestation.ps1: $last"
    foreach ($l in @($o | ForEach-Object { [string]$_ } | Where-Object { $_ -match '^\s*FAIL\s' } | Select-Object -First 20)) { '      ' + $l.Trim() }
}
# One Pester file in its own Windows PowerShell; the exit code is the number of failures. The file's path reaches the script block as an argument, through the
# child's environment, and is never pasted into the command's text: an apostrophe in the path of the checkout is then only a letter.
function Invoke-PesterFile([string]$File, [string]$Label) {
    $savedArgs = $env:SGC_PESTER_FILE, $env:SGC_PESTER_LABEL
    $env:SGC_PESTER_FILE = $File; $env:SGC_PESTER_LABEL = $Label
    $command = '& { param($File, $Label) Import-Module Pester -MaximumVersion 4.99 -ErrorAction Stop; $r = Invoke-Pester -Script $File -PassThru; ''{0}: {1} passed, {2} failed'' -f $Label, $r.PassedCount, $r.FailedCount; exit $r.FailedCount } $env:SGC_PESTER_FILE $env:SGC_PESTER_LABEL'
    try { & (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -Command $command 2>&1 | ForEach-Object { [string]$_ } }
    finally { $env:SGC_PESTER_FILE, $env:SGC_PESTER_LABEL = $savedArgs }
}
if (Test-Path -LiteralPath (Join-Path $repo 'tests\Lifecycle.Tests.ps1')) {   # the installer lifecycle record and the gate's check of it
    $lifeTests = Join-Path $repo 'tests\Lifecycle.Tests.ps1'
    $o = @(Invoke-PesterFile $lifeTests 'Lifecycle')
    $last = ($o | Where-Object { $_ -match '^Lifecycle: \d+ passed, \d+ failed' } | Select-Object -Last 1)
    if (-not $last) { $last = 'did not run: ' + (($o | Select-Object -Last 3) -join ' ') }
    Say ($LASTEXITCODE -eq 0 -and $last -match ', 0 failed') "Lifecycle.Tests.ps1: $($last -replace '^Lifecycle: ', '')"
    $counts += "`nLifecycle.Tests.ps1: $($last -replace '^Lifecycle: ', '')"
    foreach ($l in @($o | Where-Object { $_ -match '^\s*\[-\]' } | Select-Object -First 20)) { '      ' + $l.Trim() }
}
if (Test-Path -LiteralPath (Join-Path $repo 'tests\AuditSignOff.Tests.ps1')) {   # a sign-off covers only the findings it names
    $signTests = Join-Path $repo 'tests\AuditSignOff.Tests.ps1'
    $o = @(Invoke-PesterFile $signTests 'SignOff')
    $last = ($o | Where-Object { $_ -match '^SignOff: \d+ passed, \d+ failed' } | Select-Object -Last 1)
    if (-not $last) { $last = 'did not run: ' + (($o | Select-Object -Last 3) -join ' ') }
    Say ($LASTEXITCODE -eq 0 -and $last -match ', 0 failed') "AuditSignOff.Tests.ps1: $($last -replace '^SignOff: ', '')"
    $counts += "`nAuditSignOff.Tests.ps1: $($last -replace '^SignOff: ', '')"
    foreach ($l in @($o | Where-Object { $_ -match '^\s*\[-\]' } | Select-Object -First 20)) { '      ' + $l.Trim() }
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

# 3d. the pass stamp: only a run of everything, on a tree nothing changed in, says "this commit passed"
$stamp = Save-PassStamp $common @{ Ps = $Ps.IsPresent; Publish = $Publish.IsPresent; NeedPs = $needs.NeedPs; NeedPublish = $needs.NeedPublish; Pack = $Pack.IsPresent; EmulateAll = $EmulateAll.IsPresent; Quick = $Quick.IsPresent; NoSmoke = $NoSmoke.IsPresent; Repo = $repo } $fail $treeAtStart (Get-TreeState $repo) $startedAt $counts
if ($stamp) { Write-Host "STAMP  pass stamp written: $stamp" } else { Write-Host "NOTE  no pass stamp written: $script:StampRefusal" }
Exit-CheckLock $lock $common

# 4. push and verify
if ($Push) { if ($fail) { Say $false 'not pushed: something above failed' } else { Push-Main } }
exit $fail