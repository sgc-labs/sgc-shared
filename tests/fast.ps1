# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# fast.ps1 - a quick answer while working, for Windows PowerShell 5.1. It never stands in for tests\check.ps1 and writes no pass stamp.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\fast.ps1 [-Test <Class>] [-Project <test project>] [-Visible]
# With -Test: builds only the test project that holds the class (Release, warnings as errors), then runs that class's tests. -Project says which project when
#   two have a class of that name.
# With no -Test: the checks before the build that tests\check.ps1 makes (the shared files are the library's copies; the personal-data check's generic rules),
#   the Release build with warnings as errors, then every plain test: each test project's tests not marked [Trait("Tier", "Window")] or [Trait("Tier", "Slow")],
#   the projects side by side. The last line says how many test methods it left to the full check.
# Each step runs on a desktop of its own (tests\Run-Hidden.ps1), as the steps of tests\check.ps1 do (tests\Sgc-CheckSteps.ps1); -Visible runs them in view, one at a
# time. Prints a PASS or FAIL line for each, the path of a failing step's whole output, and a last DONE line with the folder of this run's logs
# (<git common dir>\sgc-check\logs\fast-*, the newest five kept). It does not start while the full check that holds this PC's check lock is running in this
# worktree (it would build under it); a full check in another worktree, or one started by hand without the lock, it cannot see.
# Exits with the number of FAIL lines.
param(
[string]$Test,
[string]$Project,
[switch]$Visible
)
$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
$fail = 0
function Say([bool]$ok, [string]$text) { if (-not $ok) { $script:fail++ }; ('{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $text) }
Set-Location -LiteralPath $repo
[Environment]::CurrentDirectory = $repo
. (Join-Path $PSScriptRoot 'Sgc-CheckGate.ps1')
. (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
foreach ($f in 'Get-CheckCommon', 'Invoke-CheckLanes') { if (-not (Get-Command $f -ErrorAction SilentlyContinue)) { Write-Host "FAIL  the check's helpers did not load (tests\Sgc-CheckGate.ps1, tests\Sgc-CheckSteps.ps1): $f is missing"; exit 1 } }
$startedAt = Get-Date
$common = Get-CheckCommon $repo
# a full check of this worktree holds the machine-wide lock and names this worktree in lock-holder.txt: building now would change what it is testing
$holder = if ($common) { Join-Path $common 'sgc-check\lock-holder.txt' } else { $null }
if ($holder -and (Test-Path -LiteralPath $holder)) {
    $h = @(Get-Content -LiteralPath $holder -ErrorAction SilentlyContinue)
    $holderPid = if (($h -join "`n") -match '(?m)^pid (\d+)') { [int]$Matches[1] } else { 0 }
    if ($h.Count -and ([string]$h[0]).Trim().TrimEnd('\') -eq $repo.TrimEnd('\') -and $holderPid -and (Get-Process -Id $holderPid -ErrorAction SilentlyContinue)) {
        Write-Host 'FAIL  a full check is running in this worktree (tests\check.ps1): run this when it has ended'
        exit 1
    }
}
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
function Get-StepLog($u) { @((Join-Path $u.Dir 'output.log'), (Join-Path $u.Dir 'console.log')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1 }
$testsRun = 0; $testsFailed = 0
function Format-Step($u) {
    $r = Read-CheckUnit $u
    $script:fail += $r.Fails; $script:testsRun += $r.Total; $script:testsFailed += $r.Failed
    $r.Lines | Select-Object -First 40
    if ($r.Fails) { '      full output: ' + $(if (Get-StepLog $u) { Get-StepLog $u } else { $u.Dir }) }
}
function Format-Build([bool]$ok, [string[]]$lines, [string]$what, [string]$log) {
    [IO.File]::WriteAllLines($log, $lines)
    Say $ok ("$what with warnings as errors: " + $(if ($ok) { 'made' } else { (@($lines | Where-Object { $_ -match ' (error|warning) [A-Z]+\d+' } | Select-Object -First 1) + @('it failed') | Select-Object -First 1).Trim() + '; the tests were not run' }))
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
        $build = @(& $dotnet build $p.Path -c Release -warnaserror --nologo -v:minimal 2>&1 | ForEach-Object { [string]$_ })
        $built = ($LASTEXITCODE -eq 0)
        Format-Build $built $build "Release build of $($p.Name)" (Join-Path $logDir 'release-build.log')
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
    if (-not (Test-Path -LiteralPath $syncScript)) { 'SKIP  the shared files: no tools\Sync-Shared.ps1 in this repository (the library, whose files are the masters)' }
    else {
        $so = @(& (Get-WindowsPowerShell) -NoProfile -ExecutionPolicy Bypass -File $syncScript 2>&1 | ForEach-Object { [string]$_ })
        $synced = ($LASTEXITCODE -eq 0)
        Say $synced ("the shared files are the library's copies (tools\Sync-Shared.ps1)" + $(if (-not $synced) { ': ' + (($so | Where-Object { $_.Trim() } | Select-Object -Last 3) -join ' | ') }))
    }
    $lanes = New-Object System.Collections.ArrayList
    if (Test-Path -LiteralPath (Join-Path $repo 'tools\Test-PersonalData.ps1')) { [void]$lanes.Add([System.Collections.ArrayList]@(New-Step 'pd')) }
    else { 'SKIP  the personal-data check: no tools\Test-PersonalData.ps1 in this repository' }
    $build = @(& $dotnet build $sln[0].FullName -c Release -warnaserror --nologo -v:minimal 2>&1 | ForEach-Object { [string]$_ })
    $built = ($LASTEXITCODE -eq 0)
    Format-Build $built $build 'Release build' (Join-Path $logDir 'release-build.log')
    $pairs = @()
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
    $methodsLeft = 0
    foreach ($pair in $pairs) {
        Format-Step $pair.Fast
        foreach ($l in (Format-Step $pair.Listing)) { $l }
        $all = @(Get-ListedMethods (Join-Path $pair.Listing.Dir 'listing.txt'))
        $trx = Join-Path $pair.Fast.Dir 'results.trx'
        $ran = @(if (Test-Path -LiteralPath $trx) { Get-TrxMethods $trx })
        $methodsLeft += @($all | Where-Object { $ran -notcontains $_ }).Count
    }
}
$total = Format-Seconds ((Get-Date) - $startedAt).TotalSeconds
# the last line: never PASS or FAIL, so it is not counted as one of them
'DONE  ' + ((@($(if ($fail) { 'fail' } else { 'pass' }), "$testsRun tests", "$testsFailed failed") + @(if ($fail) { "$fail FAIL line(s)" }) +
    @(if ($null -ne $methodsLeft) { "$methodsLeft test methods left to the full check" }) + @($total, "logs: $logDir")) -join ' | ')
exit $fail
