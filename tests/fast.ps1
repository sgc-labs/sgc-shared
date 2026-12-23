# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# fast.ps1 - a quick answer while working, for Windows PowerShell 5.1. It never stands in for tests\check.ps1 and writes no pass stamp.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\fast.ps1 [-Test <Class>] [-Project <test project>] [-Visible]
# With -Test: the Release build with warnings as errors (incremental: what changed is built again, the companion programs the tests start included), then that
#   class's tests, all of them, whatever their marks. -Project says which test project when two have a class of that name, and is refused without -Test.
# With no -Test: the checks before the build that tests\check.ps1 makes (the shared files are the library's copies; the personal-data check's generic rules),
#   the Release build with warnings as errors, then every plain test: each test project's tests not marked [Trait("Tier", "Window")] or [Trait("Tier", "Slow")],
#   the projects side by side. The last line says how many test methods it left to the full check, when every step passed (a failed one leaves it uncounted).
# Each step runs on a desktop of its own (tests\Run-Hidden.ps1), as the steps of tests\check.ps1 do (tests\Sgc-CheckSteps.ps1); -Visible runs them in view, one at a
# time. Prints a PASS or FAIL line for each, the path of a failing step's whole output, and a last DONE line with the folder of this run's logs
# (<git common dir>\sgc-check\logs\fast-*, the newest five kept). It does not start while the full check that holds this PC's check lock is running in this
# worktree (it would build under it): the holder file names this worktree and a PowerShell with its process number still runs. A full check in another
# worktree, or one started by hand without the lock, it cannot see.
# In an app that uses the library in place it says when that library has edits or is not the one the commit pins: the full check refuses both, this run does not.
# Exits with the number of FAIL lines.
param(
[string]$Test,
[string]$Project,
[switch]$Visible,
[string]$Repo       # the repository to look at, given by an app's own tests\fast.ps1 (stubs\tests\fast.ps1); without it, the one this file is in
)
$ErrorActionPreference = 'Continue'
# Started through another program from PowerShell 7 this inherits its module folders, whose modules Windows PowerShell cannot load: Get-FileHash is then "not
# recognized". So Windows PowerShell's own come first; the others stay, for Pester
if ($PSVersionTable.PSEdition -ne 'Core') { $own = Join-Path $PSHOME 'Modules'; if (([string]$env:PSModulePath -split ';')[0] -ne $own) { $env:PSModulePath = "$own;$env:PSModulePath" } }
if (-not $Repo) { $Repo = Split-Path -Parent $PSScriptRoot }   # ($Repo and $repo are one name to PowerShell)
$repo = [IO.Path]::GetFullPath($Repo).TrimEnd('\')
# -Repo is for an app's stub, which runs the library that app carries. From any other checkout of the library nothing would vouch for these scripts
if ($repo -ne (Split-Path -Parent $PSScriptRoot) -and -not ([IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') -eq (Join-Path $repo 'lib\sgc-shared\tests'))) { Write-Host "FAIL  -Repo $repo does not run this copy of the library: run that repository's own tests\fast.ps1"; exit 1 }
$fail = 0
function Say([bool]$ok, [string]$text) { if (-not $ok) { $script:fail++ }; ('{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $text) }
if ($Project -and -not $Test) { Write-Host 'FAIL  -Project says which test project holds the class -Test names: give -Test too'; exit 1 }
Set-Location -LiteralPath $repo
[Environment]::CurrentDirectory = $repo
. (Join-Path $PSScriptRoot 'Sgc-CheckGate.ps1')
. (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
foreach ($f in 'Get-CheckCommon', 'Invoke-CheckLanes') { if (-not (Get-Command $f -ErrorAction SilentlyContinue)) { Write-Host "FAIL  the check's helpers did not load (tests\Sgc-CheckGate.ps1, tests\Sgc-CheckSteps.ps1): $f is missing"; exit 1 } }
$startedAt = Get-Date
$common = Get-CheckCommon $repo
# a full check of this worktree holds the machine-wide lock and names this worktree in lock-holder.txt: building now would change what it is testing
$holder = if ($common) { Join-Path $common 'sgc-check\lock-holder.txt' } else { '' }
if (Test-CheckRunsHere $holder $repo) {
    Write-Host 'FAIL  a full check is running in this worktree (tests\check.ps1): run this when it has ended'
    exit 1
}
if (Test-InPlace $repo $PSScriptRoot) { $why = Get-LibraryProblem $repo; if ($why) { Write-Host "NOTE  the full check would refuse the shared library: $why" } }
$dotnet = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { throw "No user-level .NET SDK at $dotnet." }
$env:DOTNET_CLI_UI_LANGUAGE = 'en-US'   # the steps read what dotnet prints, in English
$sln = @(Get-ChildItem -LiteralPath $repo -Filter '*.sln' -File)
if ($sln.Count -ne 1) { throw "Expected one solution (*.sln) in $repo, found $($sln.Count)." }
$logDir = New-CheckLogFolder $(if ($common) { $common } else { Join-Path ([IO.Path]::GetTempPath()) 'sgc-check-outside-git' }) 'fast'
$checkScript = Join-Path $PSScriptRoot 'check.ps1'
$projects = @(Get-TestProjects $repo $sln[0].FullName)
$units = New-Object System.Collections.ArrayList
function New-Step([string]$name) { $u = New-CheckUnit $name $script:logDir; [void]$script:units.Add($u); $u }
$testsRun = 0; $testsFailed = 0; $detailBudget = @{ Left = 100 }
# each unit's result is read once, and counted once
$results = @{}
function Get-StepResult($u) {
    if (-not $script:results.ContainsKey($u.Name)) {
        $r = Read-CheckUnit $u
        $script:results[$u.Name] = $r
        $script:fail += $r.Fails; $script:testsRun += $r.Total; $script:testsFailed += $r.Failed
    }
    $script:results[$u.Name]
}
function Format-Step($u) { Format-CheckUnitLines (Get-StepResult $u) $u $script:detailBudget }
function Format-Build([bool]$ok, [string[]]$lines, [string]$what, [string]$log) {
    [IO.File]::WriteAllLines($log, $lines)
    Say $ok ("$what with warnings as errors: " + $(if ($ok) { 'made' } else { (@($lines | Where-Object { $_ -match " (error|warning) [A-Z]+\d+|$NotStarted" } | Select-Object -First 1) + @('it failed') | Select-Object -First 1).Trim() + '; the tests were not run' }))
    if (-not $ok) { "      full output: $log" }
}
$methodsLeft = $null

if ($Test) {
    # the project that holds the class: a file in it that declares a class of that name
    $holders = @($projects | Where-Object { -not $Project -or $_.Name -eq $Project } | Where-Object {
        $d = $_.Dir
        @(Get-ChildItem -LiteralPath $d -Filter '*.cs' -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
            Where-Object { (Get-Content -LiteralPath $_.FullName -Raw) -match ('\bclass\s+' + [regex]::Escape($Test) + '\b') }).Count -gt 0
    })
    if (-not $holders.Count) { Say $false ("no test project has a class named $Test" + $(if ($Project) { " (looked in $Project only)" })) }
    elseif ($holders.Count -gt 1) { Say $false ("more than one test project has a class named $Test (" + (($holders | ForEach-Object { $_.Name }) -join ', ') + '): say which with -Project') }
    else {
        $p = $holders[0]
        # the whole solution, as the full check builds it: a test may start a program another project makes (a .NET Framework build, a helper), which a build of
        # the test project alone would leave as it was
        $build = @(Invoke-Program $dotnet @('build', $sln[0].FullName, '-c', 'Release', '-warnaserror', '--nologo', '-v:minimal'))
        $built = ($LASTEXITCODE -eq 0)
        Format-Build $built $build 'Release build' (Join-Path $logDir 'release-build.log')
        if ($built) {
            $u = New-Step "class:$($p.Name):$Test"
            Invoke-CheckLanes @(, $units) $repo $checkScript (-not $Visible) @()
            Format-Step $u
        }
    }
}
else {
    # 0. the checks GitHub's Build makes before it builds, as tests\check.ps1 makes them
    $syncScript = Join-Path $repo 'tools\Sync-Shared.ps1'
    if (Test-InPlace $repo $PSScriptRoot) {
        $so = @(Invoke-Program (Get-WindowsPowerShell) @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $repo 'lib\sgc-shared\tools\Sync-AppFiles.ps1'), '-Repo', $repo))
        $synced = ($LASTEXITCODE -eq 0)
        Say $synced ("the files kept from the library are the library's (Sync-AppFiles.ps1)" + $(if (-not $synced) { ': ' + (($so | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | ') }))
    }
    elseif (-not (Test-Path -LiteralPath $syncScript)) { 'SKIP  the shared files: no tools\Sync-Shared.ps1 in this repository (the library, whose files are the masters)' }
    else {
        $so = @(Invoke-Program (Get-WindowsPowerShell) @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $syncScript))
        $synced = ($LASTEXITCODE -eq 0)
        Say $synced ("the shared files are the library's copies (tools\Sync-Shared.ps1)" + $(if (-not $synced) { ': ' + (($so | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | ') }))
    }
    $lanes = New-Object System.Collections.ArrayList
    if (Get-PersonalDataScript $repo) { [void]$lanes.Add([System.Collections.ArrayList]@(New-Step 'pd')) }
    else { 'SKIP  the personal-data check: no tools\Test-PersonalData.ps1 in this repository' }
    $build = @(Invoke-Program $dotnet @('build', $sln[0].FullName, '-c', 'Release', '-warnaserror', '--nologo', '-v:minimal'))
    $built = ($LASTEXITCODE -eq 0)
    Format-Build $built $build 'Release build' (Join-Path $logDir 'release-build.log')
    $pairs = @()
    if (-not $projects.Count) { Say $false 'no test project was found in the solution' }
    foreach ($n in @(Get-UnpickedTestProjects $repo $sln[0].FullName)) { Say $false "$n names a test framework, but the check cannot tell it is a test project: give it Microsoft.NET.Test.Sdk, or say <IsTestProject>false</IsTestProject>" }
    if ($built) {
        # each project's plain tests, then the names of all its tests (to count what was left out), in a lane of its own
        $pairs = @(foreach ($p in $projects) { [pscustomobject]@{ Fast = (New-Step "fast:$($p.Name)"); Listing = (New-Step "listing:$($p.Name)") } })
        foreach ($pair in $pairs) { [void]$lanes.Add([System.Collections.ArrayList]@($pair.Fast, $pair.Listing)) }
    }
    if ($lanes.Count) {
        if ($Visible) { Invoke-CheckLanes @(, $units) $repo $checkScript $false @() } else { Invoke-CheckLanes @($lanes) $repo $checkScript $true @() }
    }
    foreach ($u in @($units | Where-Object { $_.Name -eq 'pd' })) { Format-Step $u }
    # the count of the test methods left to the full check: all a project's tests (its listing) less the ones its plain run ran (its results file). Given only
    # when every step passed: a run that failed may have left a results file short, and a count from it would be wrong; so would one from a results file that does
    # not name the tests its run counted
    $left = 0; $counted = $built
    foreach ($pair in $pairs) {
        Format-Step $pair.Fast
        Format-Step $pair.Listing
        if ((Get-StepResult $pair.Fast).Fails -or (Get-StepResult $pair.Listing).Fails) { $counted = $false; continue }
        $all = @(Get-ListedMethods (Join-Path $pair.Listing.Dir 'listing.txt'))
        $trx = Join-Path $pair.Fast.Dir 'results.trx'
        $ran = @(if (Test-Path -LiteralPath $trx) { Get-TrxMethods $trx })
        if ((Get-StepResult $pair.Fast).Total -gt 0 -and -not $ran.Count) { $counted = $false; continue }
        $left += @($all | Where-Object { $ran -notcontains $_ }).Count
    }
    if ($counted -and -not $fail) { $methodsLeft = $left }
}
$total = Format-Seconds ((Get-Date) - $startedAt).TotalSeconds
# the last line: never PASS or FAIL, so it is not counted as one of them
'DONE  ' + ((@($(if ($fail) { 'fail' } else { 'pass' }), "$testsRun tests", "$testsFailed failed") + @(if ($fail) { "$fail FAIL line(s)" }) +
    @(if ($null -ne $methodsLeft) { "$methodsLeft test methods left to the full check" }) + @($total, "logs: $logDir")) -join ' | ')
exit $fail
