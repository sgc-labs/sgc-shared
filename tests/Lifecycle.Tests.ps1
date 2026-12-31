# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Lifecycle.Tests.ps1 - Pester tests of the installer lifecycle record: tools\SgcLifecycle.psm1 judges a
# run from its evidence and writes the record, and tools\Test-ReleaseGate.ps1 counts a record only as the tool wrote it, for the
# installer it tested. Stand-in evidence (tests\LifecycleTestSupport.ps1) in throwaway repositories; no VM is touched.
# Pester 3.4 to 4 (Windows PowerShell 5.1); tests\check.ps1 runs it:
#   powershell -NoProfile -Command "Import-Module Pester -MaximumVersion 4.99; Invoke-Pester tests\Lifecycle.Tests.ps1"
$root = Split-Path -Parent $PSScriptRoot
$module = @((Join-Path $root 'tools\SgcLifecycle.psm1'), (Join-Path $root 'lib\sgc-shared\tools\SgcLifecycle.psm1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
$gate = Join-Path (Split-Path -Parent $module) 'Test-ReleaseGate.ps1'
Import-Module $module -Force
. (Join-Path $PSScriptRoot 'LifecycleTestSupport.ps1')
$ps51 = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
$base = Join-Path $env:TEMP "sgc-lifecycle-tests-$PID"

# a real program whose copyright line has a trial build's mark, under a name that says nothing
function New-TrialProgram([string]$Dir, [string]$Name) {
    $p = Join-Path $Dir $Name
    $code = '[assembly: System.Reflection.AssemblyCopyright("Trial build, not for release. Copyright (C) 2026 a test")] public static class P' + [guid]::NewGuid().ToString('N') + ' { public static void Main() { } }'
    $src = "$p.cs"; [IO.File]::WriteAllText($src, $code)
    [void](& (Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe') /nologo /target:exe "/out:$p" $src)
    Remove-Item -LiteralPath $src -Force
    if (-not (Test-Path -LiteralPath $p)) { throw "The trial program for the test could not be built." }
    return $p
}
function New-TestInstaller([string]$Dir, [string]$Name, [string]$Text) { $p = Join-Path $Dir $Name; [IO.File]::WriteAllText($p, $Text); return $p }
function Read-Record([string]$Path) { return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json) }
function Get-Step($Record, [string]$Vm, [string]$Id) { return @($Record.steps | Where-Object { $_.vm -eq $Vm -and $_.step -eq $Id })[0] }
function Reset-Reports([string]$Repo) { $d = Join-Path $Repo 'docs\audit\reports'; if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force }; New-Item -ItemType Directory -Force -Path $d | Out-Null; return $d }
function Invoke-Gate([string]$Repo, [string[]]$Installer) {
    $named = @(if ($Installer) { '-Installer'; $Installer -join ';' })
    $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File $gate -Repo $Repo -Stage Release @named 2>&1 | ForEach-Object { [string]$_ })
    return [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') }
}
# a passing release audit of the commit (a clean PASS report and its record), so the gate goes on to the installer test
function Save-AuditRecord([string]$Repo, [string]$Commit) {
    $d = Join-Path $Repo 'docs\audit\reports'
    $report = Join-Path $d 'audit.md'
    [IO.File]::WriteAllText($report, "# Audit`n`n- Folders:`n- repo at commit $($Commit.Substring(0, 9)) (committed files only), in the folder repo`n`n---`nPASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`nNo findings`n")
    $r = [ordered]@{ kind = 'audit'; mode = 'baseline'; commit = $Commit; release = $true; clean = $true; verdict = 'PASS'; time = '2026-01-01T00:00:00Z'; report = $report; reportSha256 = (Get-FileHash -LiteralPath $report -Algorithm SHA256).Hash.ToLowerInvariant() }
    [IO.File]::WriteAllText((Join-Path $d 'audit.json'), ($r | ConvertTo-Json))
}

try {
    New-Item -ItemType Directory -Force -Path $base | Out-Null

    Describe 'The plan' {
        $plain = (New-LifecycleTestConfigText) | ConvertFrom-Json
        $prev = (New-LifecycleTestConfigText -Previous) | ConvertFrom-Json
        It 'runs install, start, repair and removal by the window, quiet routes and removal from Apps' {
            (@(Get-LifecyclePlan $plain | ForEach-Object { $_.Id }) -join ' ') | Should Be '01-copy 02-clean-start 03-install-window 04-start-app 05-repair-window 06-remove-window 07-install-quiet 08-repair-quiet 09-remove-apps 10-install-quiet 11-remove-quiet'
        }
        It 'adds both upgrade routes from the previous release when there is one' {
            (@(Get-LifecyclePlan $prev | Select-Object -Skip 11 | ForEach-Object { $_.Id }) -join ' ') | Should Be '12-previous-install 13-upgrade-window 14-remove-quiet 15-previous-install 16-upgrade-quiet 17-remove-apps'
        }
        It 'leaves out the start of the app when the config names no program' {
            $noApp = (New-LifecycleTestConfigText) | ConvertFrom-Json
            $noApp.app = [pscustomobject]@{}
            @(Get-LifecyclePlan $noApp | Where-Object { $_.Action -eq 'start-app' }).Count | Should Be 0
        }
        It 'reads 0.9.0, 0.9.0.0 and 0.9.0-beta.2 as one version' {
            (ConvertTo-LifecycleVersion '0.9.0-beta.2') | Should Be (ConvertTo-LifecycleVersion '0.9.0.0')
            (ConvertTo-LifecycleVersion '0.9.0') | Should Be ([version]'0.9.0.0')
        }
        It 'takes an Apps entry''s suffix only when it matches the expected one' {
            $m = Get-Module SgcLifecycle
            (& $m { Test-LifecycleVersionMatch '0.9.0' '0.9.0-beta.2' }) | Should Be $true
            (& $m { Test-LifecycleVersionMatch '0.9.0.0' '0.9.0' }) | Should Be $true
            (& $m { Test-LifecycleVersionMatch '0.9.0-beta.2' '0.9.0-beta.2' }) | Should Be $true
            (& $m { Test-LifecycleVersionMatch '0.9.0-beta.1' '0.9.0-beta.2' }) | Should Be $false
            (& $m { Test-LifecycleVersionMatch '0.9.0-beta.1' '0.9.0' }) | Should Be $false
            (& $m { Test-LifecycleVersionMatch '0.9.1' '0.9.0' }) | Should Be $false
        }
    }

    Describe 'The record from a run where everything passed' {
        $repo = Join-Path $base 'pass'
        $commit = New-LifecycleTestRepo $repo
        $reports = Reset-Reports $repo
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $path = New-LifecycleTestEvidence -ReportsDir $reports -Root $repo -Commit $commit -InstallerPath $setup
        $rec = Read-Record $path
        It 'is written beside its evidence folder' {
            $path | Should Be (Join-Path $reports '20260101-000000-lifecycle.json')
            Test-Path -LiteralPath (Join-Path $reports '20260101-000000-lifecycle\manifest.json') | Should Be $true
        }
        It 'has the format the gate reads' {
            $rec.kind | Should Be 'lifecycle'
            $rec.format | Should Be 1
            $rec.tool | Should Be 'Invoke-InstallerLifecycle'
            $rec.commit | Should Be $commit
            [string]$rec.time | Should Match '^2026-01-01T00:30:00Z$|^01/01/2026 00:30:00$'
            $rec.expectedVersion | Should Be '0.9.0'
            ($rec.vms -join ',') | Should Be 'VM11,VM10'
            ($rec.windows -join ',') | Should Be '10,11'
            $rec.evidence | Should Be '20260101-000000-lifecycle'
            $rec.manifestSha256 | Should Be (Get-LifecycleSha256 (Join-Path $reports '20260101-000000-lifecycle\manifest.json'))
        }
        It 'names the installer it tested by its SHA-256' {
            @($rec.installers).Count | Should Be 1
            $rec.installers[0].name | Should Be 'TestAppSetup.exe'
            $rec.installers[0].sha256 | Should Be (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToUpperInvariant()
        }
        It 'says PASS, with upgrade n/a when there is no previous release' {
            $rec.verdict | Should Be 'PASS'
            "$($rec.install) $($rec.repair) $($rec.upgrade) $($rec.uninstall)" | Should Be 'pass pass n/a pass'
        }
        It 'lists every step in every VM, each passed' {
            @($rec.steps).Count | Should Be 22
            @($rec.steps | Where-Object { $_.result -ne 'pass' }).Count | Should Be 0
        }
        It 'is exactly what the evidence gives' {
            @(Test-LifecycleRecord $path $repo).Count | Should Be 0
        }
    }

    Describe 'A step that fails' {
        $repo = Join-Path $base 'fail'
        $commit = New-LifecycleTestRepo $repo
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        It 'gives FAIL when a step ends with a bad exit code' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '05-repair-window' = 'exit' })
            $rec.verdict | Should Be 'FAIL'
            $rec.repair | Should Be 'fail'
            $rec.install | Should Be 'pass'
            (Get-Step $rec 'VM11' '05-repair-window').why | Should Be 'exit code 1603'
        }
        It 'says which page a window stopped on when it did not end' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '13-upgrade-window' = 'stuck'; '03-install-window' = 'stuck' })
            $rec.verdict | Should Be 'FAIL'
            (Get-Step $rec 'VM11' '03-install-window').why | Should Be 'did not end within 180.3 s, stopped on: Another version is installed. / Close'
        }
        It 'gives FAIL when a step left no evidence' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '10-install-quiet' = 'missing' })
            $rec.verdict | Should Be 'FAIL'
            (Get-Step $rec 'VM10' '10-install-quiet').why | Should Be 'not run'
        }
        It 'fails the uninstall when something is left behind' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '09-remove-apps' = 'leftover' })
            $rec.verdict | Should Be 'FAIL'
            $rec.uninstall | Should Be 'fail'
            (Get-Step $rec 'VM11' '09-remove-apps').why | Should Match '^left behind: path C:\\Program Files\\Test App$'
        }
        It 'fails the install when Windows lists another version' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '03-install-window' = 'version' })
            $rec.install | Should Be 'fail'
            (Get-Step $rec 'VM11' '03-install-window').why | Should Be 'the Apps entry says version 0.0.1, not 0.9.0'
        }
        It 'fails every step of a VM that was not run' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -OnlyVms @('VM11'))
            $rec.verdict | Should Be 'FAIL'
            @($rec.steps | Where-Object { $_.vm -eq 'VM10' -and $_.why -eq 'the VM was not run' }).Count | Should Be 11
        }
        It 'fails a window step whose window ended before every button its rules name was pressed' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '03-install-window' = 'unpressed' })
            $rec.install | Should Be 'fail'
            (Get-Step $rec 'VM11' '03-install-window').why | Should Be 'the window ended before its button ASecondary=^Close$ was pressed'
        }
        It 'fails a repair that was not tried on a damaged app' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '08-repair-quiet' = 'undamaged' })
            $rec.repair | Should Be 'fail'
            (Get-Step $rec 'VM10' '08-repair-quiet').why | Should Be 'the app was not damaged before the repair'
        }
        It 'fails a repair whose damage could not be done' {
            $path = New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup
            $dmg = Join-Path ($path -replace '\.json$', '') 'VM11\05-repair-window.damage.json'
            [IO.File]::WriteAllText($dmg, '{ "computer": "VM11", "removed": false, "error": "the file is in use" }')
            $rec = Read-Record (New-LifecycleRecord ($path -replace '\.json$', ''))
            (Get-Step $rec 'VM11' '05-repair-window').why | Should Be "the app's program could not be removed before the repair: the file is in use"
        }
        It 'fails a step whose state the VM could not read in full, even when what it read was clean' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '11-remove-quiet' = 'stateerror' })
            $rec.uninstall | Should Be 'fail'
            (Get-Step $rec 'VM11' '11-remove-quiet').why | Should Be 'the state could not be read in full: services: Access is denied'
        }
        It 'fails an install that leaves a second entry of the app in the Apps list' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '07-install-quiet' = 'twoentries' })
            $rec.install | Should Be 'fail'
            (Get-Step $rec 'VM11' '07-install-quiet').why | Should Be "2 entries of the app in Windows' Apps list, not 1: Test App 0.9.0; Test App 0.8.0"
        }
        It 'fails when the installer in the VM is not the one tested' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '01-copy' = 'hash' })
            $rec.verdict | Should Be 'FAIL'
            (Get-Step $rec 'VM11' '01-copy').why | Should Match '^the installer in the VM has SHA-256 (CD){32}, not '
        }
        It 'fails a step whose evidence says it ran on another computer' {
            $path = New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup
            $run = Join-Path ($path -replace '\.json$', '') 'VM11\07-install-quiet.run.json'
            [IO.File]::WriteAllText($run, ([IO.File]::ReadAllText($run) -replace '"computer":\s*"VM11"', '"computer": "VM10"'))
            $rec = Read-Record (New-LifecycleRecord ($path -replace '\.json$', ''))
            (Get-Step $rec 'VM11' '07-install-quiet').why | Should Be 'ran on VM10, not VM11'
        }
        It 'still writes a record the gate can trust, which says FAIL' {
            $path = New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '06-remove-window' = 'leftover' }
            @(Test-LifecycleRecord $path $repo).Count | Should Be 0
            (Read-Record $path).verdict | Should Be 'FAIL'
        }
    }

    Describe 'The upgrade from the previous release' {
        $repo = Join-Path $base 'upgrade'
        $commit = New-LifecycleTestRepo $repo -Previous
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        It 'passes when both upgrade routes pass' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup)
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'PASS pass'
            @($rec.steps).Count | Should Be 34
        }
        It 'fails when the upgrade leaves another version' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '13-upgrade-window' = 'version' })
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
        }
        It 'fails when the previous release is still installed beside the new one' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '16-upgrade-quiet' = 'oldproduct' })
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '16-upgrade-quiet').why | Should Be 'the previous release is still installed beside it: {77777777-0000-0000-0000-000000000000} 0.8.0'
        }
        It 'reads what an upgrade code says is left after an upgrade' {
            $m = Get-Module SgcLifecycle
            $code = '{99999999-8888-7777-6666-555555555555}'
            $st = { param($products) [pscustomobject]@{ upgradeCodes = @([pscustomobject]@{ code = $code.ToLowerInvariant(); registered = $true; products = $products }) } }
            (& $m { param($s, $c) Get-UpgradeLeftover $s $c ([version]'0.9.0.0') } (& $st @('{A} 0.9.0')) $code) | Should Be ''
            (& $m { param($s, $c) Get-UpgradeLeftover $s $c ([version]'0.9.0.0') } (& $st @()) $code) | Should Be "the previous release's upgrade code is still registered, with no product"
            (& $m { param($s, $c) Get-UpgradeLeftover $s $c ([version]'0.9.0.0') } (& $st @('{A} 0.9.0', '{B} 0.8.0')) $code) | Should Be 'the previous release is still installed beside it: {B} 0.8.0'
            (& $m { param($s, $c) Get-UpgradeLeftover $s $c ([version]'0.9.0.0') } ([pscustomobject]@{ upgradeCodes = @() }) $code) | Should Be ''
        }
        It 'fails when the previous release was not installed first' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '15-previous-install' = 'exit' })
            $rec.upgrade | Should Be 'fail'
        }
    }

    Describe 'The update from a previous release the person opened' {
        $repo = Join-Path $base 'upgrade-open'
        $commit = New-LifecycleTestRepo $repo -PreviousOpen
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        It 'opens the previous release in the person''s session before the update by the window, which removes what it left' {
            $cfg = (New-LifecycleTestConfigText -Previous -PreviousOpen) | ConvertFrom-Json
            (@(Get-LifecyclePlan $cfg | Select-Object -Skip 11 | ForEach-Object { $_.Id }) -join ' ') | Should Be '12-previous-install 13-previous-open 14-upgrade-window 15-remove-quiet 16-previous-install 17-upgrade-quiet 18-remove-apps'
        }
        It 'passes when the updates remove what the opened release left' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup)
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'PASS pass'
        }
        It 'fails when an update leaves the previous release''s folder in a profile' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-upgrade-window' = 'leftbehind' })
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '14-upgrade-window').why | Should Be 'the previous release left in a person''s profile: C:\Users\<you>\AppData\Local\TestApp'
        }
        It 'fails when the previous release was not running after it was opened' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '13-previous-open' = 'unopened' })
            $rec.upgrade | Should Be 'fail'
            (Get-Step $rec 'VM11' '13-previous-open').why | Should Be 'the previous release was not running 20 s after it was opened'
        }
        It 'fails when opening the previous release left nothing to remove, so the removal is untested' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '13-previous-open' = 'nothingleft' })
            $rec.upgrade | Should Be 'fail'
            (Get-Step $rec 'VM11' '13-previous-open').why | Should Be 'opening the previous release left no AppData\Local\TestApp, so the update''s removal of it is not tested'
        }
        It 'fails when opening the previous release left its files in no person''s own profile' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '13-previous-open' = 'openedindefault' })
            (Get-Step $rec 'VM11' '13-previous-open').why | Should Be 'opening the previous release left no AppData\Local\TestApp, so the update''s removal of it is not tested'
        }
        It 'fails a step whose state does not say it looked in every account''s profile' {
            foreach ($b in @('noprofiles', "the state does not say which accounts' profiles were looked in"), @('usersonly', 'the profiles outside C:\Users were not looked in')) {
                $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-upgrade-window' = $b[0] })
                "$($rec.verdict) $((Get-Step $rec 'VM11' '14-upgrade-window').why)" | Should Be "FAIL $($b[1])"
            }
        }
        It 'fails a quiet update that leaves what the opened release left, when the config does not say it keeps it' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '17-upgrade-quiet' = 'keptbyquiet' })
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '17-upgrade-quiet').why | Should Be 'the previous release left in a person''s profile: C:\Users\<you>\AppData\Local\TestApp; C:\Users\<you>\AppData\Local\velopack\velopack_TestApp.log'
        }
    }

    Describe 'A quiet update that keeps the previous release''s per-user copy (previous.userPathsKeptByQuiet)' {
        # docs/decisions.md: only the setup window run as the person removes the previous release's per-user copy; a quiet run, as
        # SYSTEM or an administrator, removes nothing in a profile
        $repo = Join-Path $base 'upgrade-kept'
        $commit = New-LifecycleTestRepo $repo -PreviousOpen -OpenBefore -KeptByQuiet
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $run = { param($break) Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break $break) }
        It 'has the quiet updates and the updates by the window it judges' {
            $cfg = (New-LifecycleTestConfigText -Previous -PreviousOpen -OpenBefore -KeptByQuiet) | ConvertFrom-Json
            (@(Get-LifecyclePlan $cfg | Where-Object { $_.Expect -eq 'upgraded' } | ForEach-Object { "$($_.Id):$($_.Action)" }) -join ' ') | Should Be '14-upgrade-window:window-installer 17-upgrade-quiet:quiet-install 28-upgrade-window:window-installer 33-upgrade-quiet:quiet-install'
        }
        It 'passes when the quiet updates leave exactly previous.userPaths, and the updates by the window remove them' {
            $rec = & $run @{ '17-upgrade-quiet' = 'keptbyquiet'; '33-upgrade-quiet' = 'keptbyquiet' }
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'PASS pass'
        }
        It 'passes when a quiet update leaves nothing' {
            $rec = & $run @{}
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'PASS pass'
        }
        It 'fails a quiet update that leaves anything besides previous.userPaths' {
            $rec = & $run @{ '33-upgrade-quiet' = 'keptextra' }
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '33-upgrade-quiet').why | Should Be 'the previous release left in a person''s profile more than previous.userPaths: C:\Users\<you>\AppData\Roaming\TestApp'
        }
        It 'fails a quiet update that leaves one of previous.userPaths outside a profile' {
            $rec = & $run @{ '17-upgrade-quiet' = 'keptelsewhere' }
            (Get-Step $rec 'VM11' '17-upgrade-quiet').why | Should Be 'the previous release left in a person''s profile more than previous.userPaths: D:\Backup\AppData\Local\TestApp'
        }
        It 'fails a quiet update that leaves one of previous.userPaths in a profile of no person in C:\Users: <Name>' -TestCases @(
            @{ Name = 'insystem'; At = 'C:\WINDOWS\system32\config\systemprofile' }, @{ Name = 'inservice'; At = 'C:\WINDOWS\ServiceProfiles\LocalService' }
            @{ Name = 'indefault'; At = 'C:\Users' + '\Default' }, @{ Name = 'inpublic'; At = 'C:\Users\Public' }, @{ Name = 'outside'; At = 'D:\Profiles\<you>' }) {
            param($Name, $At)
            $rec = & $run @{ '17-upgrade-quiet' = $Name }
            "$($rec.verdict) $((Get-Step $rec 'VM11' '17-upgrade-quiet').why)" | Should Be "FAIL the previous release left in a person's profile more than previous.userPaths: $At\AppData\Local\TestApp"
        }
        It 'still fails an update by the window that leaves them' {
            foreach ($id in @('14-upgrade-window', '28-upgrade-window')) {
                $rec = & $run @{ $id = 'keptbyquiet' }
                "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
                (Get-Step $rec 'VM11' $id).why | Should Be 'the previous release left in a person''s profile: C:\Users\<you>\AppData\Local\TestApp; C:\Users\<you>\AppData\Local\velopack\velopack_TestApp.log'
            }
        }
        It 'refuses the field when it is not true or false, or without previous.open and previous.userPaths' {
            $bad = Join-Path $base 'kept-bad'
            [void](New-LifecycleTestRepo $bad -PreviousOpen -KeptByQuiet)
            $path = Join-Path $bad 'docs\audit\lifecycle.json'
            $c = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
            $c.previous.userPathsKeptByQuiet = 'yes'
            [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $bad commit -q -a -m 'fix: a word' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'previous\.userPathsKeptByQuiet in docs/audit/lifecycle\.json at [0-9a-f]+ is not true or false'
            $c.previous.userPathsKeptByQuiet = $true
            $c.previous.PSObject.Properties.Remove('open')
            [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $bad commit -q -a -m 'fix: no open' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'previous\.userPathsKeptByQuiet in docs/audit/lifecycle\.json at [0-9a-f]+ needs previous\.open and previous\.userPaths'
            $c.previous | Add-Member -NotePropertyName open -NotePropertyValue 'C:\x.lnk'; $c.previous.userPaths = @()
            [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $bad commit -q -a -m 'fix: no paths' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'needs previous\.open and previous\.userPaths'
            $c.previous.userPaths = @('AppData\Local\TestApp'); $c.previous.userPathsKeptByQuiet = $false
            [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $bad commit -q -a -m 'fix: off' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())).Config.previous.userPathsKeptByQuiet | Should Be $false
        }
    }

    Describe 'The file the app keeps its window places in (app.windowsFile)' {
        # a quiet removal runs as another account and may leave that file in the person's profile, and nothing beside it; the
        # person's own removal (the setup window, or Windows' Apps list) must delete it
        $repo = Join-Path $base 'windows-file'
        $commit = New-LifecycleTestRepo $repo -OpenBefore -WindowsFile
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $run = { param($break) Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break $break) }
        $cfg = (New-LifecycleTestConfigText -OpenBefore -WindowsFile) | ConvertFrom-Json
        $plan = @(Get-LifecyclePlan $cfg)
        $removals = @($plan | Where-Object { $_.Expect -eq 'clean' -and $_.Action -in @('quiet-remove', 'window-installer', 'window-apps') })
        $wf = 'AppData\Local\Test App\windows.json'
        It 'opens the app and closes its window before each removal, before the opening of one done with the app open' {
            $removals.Count | Should BeGreaterThan 3
            @($plan | Where-Object { $_.Action -eq 'save-places' }).Count | Should Be $removals.Count
            foreach ($r in $removals) {
                $i = [array]::IndexOf($plan, $r)
                $before = if ($plan[$i - 1].Action -eq 'open-app') { $plan[$i - 2] } else { $plan[$i - 1] }
                "$($r.Id) $($before.Action) $($before.Expect) $($before.Category) $($before.Phase)" | Should Be "$($r.Id) save-places places-saved uninstall $($r.Phase)"
            }
        }
        It 'leaves the plan as it was without app.windowsFile' {
            $plain = (New-LifecycleTestConfigText -OpenBefore) | ConvertFrom-Json
            @(Get-LifecyclePlan $plain | Where-Object { $_.Action -eq 'save-places' -or $_.Expect -eq 'places-saved' }).Count | Should Be 0
            (@(Get-LifecyclePlan $plain | ForEach-Object { $_.Action }) -join ' ') | Should Be (@($plan | Where-Object { $_.Action -ne 'save-places' } | ForEach-Object { $_.Action }) -join ' ')
        }
        It 'passes when every quiet removal leaves only that file and its folder' {
            $rec = & $run @{}
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'PASS pass'
            $q = @($removals | Where-Object { $_.Action -eq 'quiet-remove' })
            $q.Count | Should BeGreaterThan 0
            foreach ($s in $q) { (Get-Step $rec 'VM11' $s.Id).result | Should Be 'pass' }
        }
        It 'fails a quiet removal that leaves anything beside it, its folder without it, or the folder in another profile' {
            $id = @($removals | Where-Object { $_.Action -eq 'quiet-remove' })[0].Id
            $rec = & $run @{ $id = 'besidefile' }
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' $id).why | Should Be "left behind beside ${wf}: C:\Users\<you>\AppData\Local\Test App\cache.db"
            (Get-Step (& $run @{ $id = 'nowindowsfile' }) 'VM11' $id).why | Should Be 'left behind: userPath C:\Users\<you>\AppData\Local\Test App'
            (Get-Step (& $run @{ $id = 'otherroot' }) 'VM11' $id).why | Should Be 'left behind: userPath C:\Users\<you>2\AppData\Local\Test App'
        }
        It 'keeps for a quiet removal only the one file the app was seen to save just before, in that profile' {
            $q = @($removals | Where-Object { $_.Action -eq 'quiet-remove' })
            foreach ($s in $q) {
                $saveId = @($plan | Where-Object { $_.Phase -eq $s.Phase -and $_.Action -eq 'save-places' })[0].Id
                # the same file in a second profile, and its folder, are not kept for it
                $rec = & $run @{ $s.Id = 'windowsother' }
                "$($s.Id) $($rec.verdict) $((Get-Step $rec 'VM11' $s.Id).why)" | Should Be "$($s.Id) FAIL left behind: $wf in a profile it was not saved in by this test: C:\Users\<you>2\$wf"
                # saved in one profile, left in another
                $rec = & $run @{ $saveId = 'savedother' }
                (Get-Step $rec 'VM11' $saveId).result | Should Be 'pass'
                "$($s.Id) $($rec.verdict) $((Get-Step $rec 'VM11' $s.Id).why)" | Should Be "$($s.Id) FAIL left behind: $wf in a profile it was not saved in by this test: C:\Users\<you>\$wf"
                # with no record of where it was saved, nothing is kept for it
                $rec = & $run @{ $saveId = 'savednofile' }
                "$($s.Id) $((Get-Step $rec 'VM11' $s.Id).why)" | Should Be "$($s.Id) the profile $wf was saved in before the removal was not recorded"
            }
        }
        It 'fails a quiet removal whose state names the file outside a profile, or does not say where it and what is beside it are' {
            $id = @($removals | Where-Object { $_.Action -eq 'quiet-remove' })[0].Id
            (Get-Step (& $run @{ $id = 'windowselsewhere' }) 'VM11' $id).why | Should Be "left behind: $wf outside a person's own profile: D:\Users\<you>\$wf"
            (Get-Step (& $run @{ $id = 'windowsnotlooked' }) 'VM11' $id).why | Should Be "$wf was not looked for in each profile after the removal"
            (Get-Step (& $run @{ $id = 'besidenotlooked' }) 'VM11' $id).why | Should Be "what is beside $wf was not looked at after the removal"
        }
        It 'fails every removal that leaves it in a profile of no person in C:\Users: <Name>' -TestCases @(
            @{ Name = 'insystem'; At = 'C:\WINDOWS\system32\config\systemprofile' }, @{ Name = 'inservice'; At = 'C:\WINDOWS\ServiceProfiles\LocalService' }
            @{ Name = 'indefault'; At = 'C:\Users' + '\Default' }, @{ Name = 'inpublic'; At = 'C:\Users\Public' }, @{ Name = 'outside'; At = 'D:\Profiles\<you>' }) {
            param($Name, $At)
            foreach ($s in @($removals | Where-Object { $_.Action -eq 'quiet-remove' })[0], @($removals | Where-Object { $_.Action -ne 'quiet-remove' })[0]) {
                $rec = & $run @{ $s.Id = $Name }
                "$($s.Action) $($rec.verdict) $((Get-Step $rec 'VM11' $s.Id).why)" | Should Be "$($s.Action) FAIL left behind: $wf outside a person's own profile: $At\$wf"
            }
        }
        It 'fails a step whose state does not say it looked in every account''s profile' {
            foreach ($id in $removals[0].Id, @($plan | Where-Object { $_.Expect -eq 'installed' })[0].Id) {
                (Get-Step (& $run @{ $id = 'noprofiles' }) 'VM11' $id).why | Should Be "the state does not say which accounts' profiles were looked in"
                (Get-Step (& $run @{ $id = 'usersonly' }) 'VM11' $id).why | Should Be 'the profiles outside C:\Users were not looked in'
            }
        }
        It 'fails every removal by the setup window or the Apps list that leaves it, with the app open or not' {
            $own = @($removals | Where-Object { $_.Action -ne 'quiet-remove' })
            @($own | Where-Object { $_.Action -eq 'window-installer' }).Count | Should BeGreaterThan 0
            @($own | Where-Object { $_.Action -eq 'window-apps' }).Count | Should BeGreaterThan 0
            @($own | Where-Object { $_.Open }).Count | Should BeGreaterThan 0
            foreach ($s in $own) {
                $rec = & $run @{ $s.Id = 'windowsleft' }
                "$($s.Id) $($rec.verdict)" | Should Be "$($s.Id) FAIL"
                (Get-Step $rec 'VM11' $s.Id).why | Should Be "the person's own removal left their ${wf}: C:\Users\<you>\$wf"
            }
            (Get-Step (& $run @{ $own[0].Id = 'windowsnotlooked' }) 'VM11' $own[0].Id).why | Should Be "$wf was not looked for in each profile after the removal"
        }
        It 'still fails a quiet removal that leaves it in the profile with something else of the app''s' {
            $id = @($removals | Where-Object { $_.Action -eq 'quiet-remove' })[0].Id
            (Get-Step (& $run @{ $id = 'leftover' }) 'VM11' $id).why | Should Be 'left behind: path C:\Program Files\Test App'
        }
        It 'fails the uninstall when the app''s window was not closed, closing it saved nothing, or the file is old or elsewhere' {
            $id = @($plan | Where-Object { $_.Action -eq 'save-places' })[0].Id
            foreach ($b in @(
                    @('notclosed', "the app's window was not closed as a person closes it, so $wf was not saved"),
                    @('notsaved', "closing the app's window did not save $wf"),
                    @('oldsave', "$wf was not seen to be saved after the app was opened"),
                    @('otherfile', "$wf was not saved in the person's profile"),
                    @('saveelsewhere', "$wf was not saved in the person's profile"))) {
                $rec = & $run @{ $id = $b[0] }
                "$($b[0]) $($rec.verdict) $($rec.uninstall)" | Should Be "$($b[0]) FAIL fail"
                (Get-Step $rec 'VM11' $id).why | Should Be $b[1]
            }
        }
        It 'refuses a windowsFile that is not a plain path in the profile, in owns.userPaths, beside app.program' {
            $bad = Join-Path $base 'windows-file-bad'
            [void](New-LifecycleTestRepo $bad -WindowsFile)
            $path = Join-Path $bad 'docs\audit\lifecycle.json'
            $orig = Get-Content -LiteralPath $path -Raw
            $try = {
                param($value, [switch]$NoProgram)
                $c = $orig | ConvertFrom-Json
                $c.app.windowsFile = $value
                if ($NoProgram) { $c.app.PSObject.Properties.Remove('program') }
                [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $bad commit -q -a -m "fix: try $([guid]::NewGuid())" 2>$null
                Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())
            }
            foreach ($v in @($null, '', 5)) { (& $try $v) | Should Match 'app\.windowsFile in docs/audit/lifecycle\.json at [0-9a-f]+ is not a path in the profile$' }
            foreach ($v in @('C:\Users\<you>\AppData\Local\Test App\windows.json', 'D:\Test App\windows.json', '\AppData\Local\Test App\windows.json', 'AppData\Local\Test App\', 'AppData\Local\Test App\..\..\Roaming\x.json',
                    'AppData\Local\Test App\.\windows.json', 'AppData/Local/Test App/windows.json', ' AppData\Local\Test App\windows.json', 'AppData\Local\Test App\w*.json', 'AppData\Local\Test App\\windows.json')) {
                "$v -> $(& $try $v)" | Should Match ([regex]::Escape($v) + ' -> app\.windowsFile in docs/audit/lifecycle\.json at [0-9a-f]+ is not a plain path in the profile')
            }
            (& $try 'AppData\Roaming\Test App\windows.json') | Should Match 'is not in any of owns\.userPaths$'
            (& $try 'AppData\Local\Test Apps\windows.json') | Should Match 'is not in any of owns\.userPaths$'
            (& $try $wf -NoProgram) | Should Match 'needs app\.program'
            (& $try $wf).Config.app.windowsFile | Should Be $wf
            (& $try 'AppData\Local\Test App').Config.app.windowsFile | Should Be 'AppData\Local\Test App'
        }
        $runner = Join-Path (Split-Path -Parent $module) 'Invoke-InstallerLifecycle.ps1'
        $guest = Join-Path (Split-Path -Parent $module) 'lifecycle\Lifecycle-Guest.ps1'
        It 'runs the step in the person''s session, and closes the window with the close message a person''s closing sends' {
            $r = Get-Content -LiteralPath $runner -Raw -Encoding UTF8
            $r | Should Match "\`$kind = if \(\`$st\.Action -in @\([^)]*'save-places'[^)]*\)\) \{ 'user' \}"
            $g = Get-Content -LiteralPath $guest -Raw -Encoding UTF8
            $m = [regex]::Match($g, "(?s)\n    'save-places' \{.*?\n    \}")
            $m.Success | Should Be $true
            $m.Value | Should Match 'CloseMainWindow\(\)'
            $m.Value | Should Match 'LastWriteTimeUtc\.Ticks -ge \$opened'
            $m.Value.IndexOf('CloseMainWindow') | Should BeLessThan $m.Value.IndexOf('Stop-Process')
        }
    }

    Describe 'The question about the person''s files after a removal (personal)' {
        $repo = Join-Path $base 'personal'
        $commit = New-LifecycleTestRepo $repo -Personal
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $run = { param($break) Read-Record (
            New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break $break) }
        $folder = 'AppData\Local\Test App'
        $mine = "C:\Users\<you>\$folder"
        It 'comes after every other step, which stays as it is' {
            $full = @{ Previous = $true; PreviousOpen = $true; Sharing = $true; OtherSession = $true; CancelUpdate = $true;
                UpdateOpen = $true; UpdateByApp = $true }
            foreach ($with in @{}, $full) {
                $today = @(Get-LifecyclePlan ((New-LifecycleTestConfigText @with) | ConvertFrom-Json))
                $plan = @(Get-LifecyclePlan ((New-LifecycleTestConfigText @with -Personal) | ConvertFrom-Json))
                ($plan | Select-Object -First $today.Count | ConvertTo-Json) | Should Be ($today | ConvertTo-Json)
                @($today | Where-Object { $_.Phase -in 'L', 'M' -or $_.Action -in 'put-personal', 'window-raised' }).Count | Should Be 0
                (@($plan | Select-Object -Skip $today.Count |
                    ForEach-Object { "$($_.Phase) $($_.Name) $($_.Category) $($_.Action) $($_.Rules) $($_.Expect)" }) -join '; ') |
                    Should Be (
                        'L install-quiet install quiet-install  installed; L put-personal uninstall put-personal  personal-put; ' +
                        'L remove-keep uninstall window-raised removeThenKeep kept; ' +
                        'M install-quiet install quiet-install  installed; M put-personal uninstall put-personal  personal-put; ' +
                        'M remove-delete uninstall window-raised removeThenDelete deleted')
            }
        }
        It 'leaves the plan and the record of an app without personal as they were' {
            $config = (New-LifecycleTestConfigText -Previous -PreviousOpen -Sharing -OtherSession -CancelUpdate) | ConvertFrom-Json
            $ids = @(Get-LifecyclePlan $config | ForEach-Object { "$($_.Phase)$($_.Id):$($_.Expect)" }) -join ' '
            $ids | Should Be (
                'A01-copy:hash A02-clean-start:clean A03-install-window:installed A04-start-app:started A05-repair-window:installed ' +
                'A06-remove-window:clean ' +
                'B07-install-quiet:installed B08-repair-quiet:installed B09-remove-apps:clean C10-install-quiet:installed ' +
                'C11-remove-quiet:clean ' +
                'D12-previous-install:previous D13-previous-open:opened D14-upgrade-window:upgraded D15-remove-quiet:clean ' +
                'E16-previous-install:previous E17-upgrade-quiet:upgraded E18-remove-apps:clean ' +
                'F19-install-quiet:installed F20-prove-network:network-proved F21-set-up-sharing:shared ' +
                'F22-prove-sharing:sharing-proved F23-remove-apps:clean ' +
                'G24-install-quiet:installed G25-open-app:running G26-repair-window:installed G27-open-app:running ' +
                'G28-repair-quiet:installed G29-open-app:running G30-remove-apps:clean ' +
                'H31-previous-install:previous H32-open-app:running H33-upgrade-window:upgraded H34-open-app:running ' +
                'H35-remove-quiet:clean ' +
                'I36-previous-install:previous I37-open-app:running I38-upgrade-quiet:upgraded I39-open-app:running ' +
                'I40-remove-window:clean ' +
                'J41-previous-install:previous J42-open-app:running J43-cancel-update:cancelled')
            $plain = Join-Path $base 'personal-none'
            $at = New-LifecycleTestRepo $plain
            $installer = New-TestInstaller $plain 'TestAppSetup.exe' 'the tested installer'
            foreach ($break in @{}, @{ '09-remove-apps' = 'leftover' }, @{ '06-remove-window' = 'unpressed' }) {
                $old = Read-Record (
                    New-LifecycleTestEvidence -ReportsDir (
                    Reset-Reports $plain) -Root $plain -Commit $at -InstallerPath $installer -Break $break)
                $new = & $run $break
                $same = @($new.steps | Where-Object { $_.step -notmatch '^1[2-7]-' })
                ($same | ConvertTo-Json) | Should Be ($old.steps | ConvertTo-Json)
            }
        }
        It 'looks for the words and presses the buttons the setup itself has' {
            $one = {
                param($file, $pattern)
                $text = Get-Content -LiteralPath (Join-Path $root "src\$file") -Raw -Encoding UTF8
                $found = [regex]::Matches($text, $pattern)
                if ($found.Count -ne 1) { throw "$file has $($found.Count) of: $pattern" }
                $found[0].Groups[1].Value
            }
            # the line the first setup writes once it has started the second, put together from the setup's own source
            $prefix = & $one 'Sgc.Setup\SetupApplication.cs' (
                'void Log\(string message\) => engine\.Log\(LogLevel\.Standard, "([^"]+)" \+ message\);')
            $said = & $one 'Sgc.Setup\SetupApplication.AfterRemoval.cs' 'TryLog\(\$"([^"]*\{start\.Outcome\}[^"]*)"\);'
            $started = & $one 'Sgc.Core\UnelevatedShell.cs' 'bool Started => Outcome == ShellStartOutcome\.(\w+);'
            $line = {
                param($outcome, $up)
                "[0F00:0F0C][2026-01-01T00:12:04]i000: $prefix" +
                    $said.Replace('{start.Outcome}', $outcome).Replace('{_secondUp}', $up)
            }
            $judge = & (Get-Module SgcLifecycle) { (Get-Command Get-LifecycleAskedProblem).Definition }
            $looksFor = [regex]::Match($judge, "-cnotmatch '([^']+)'").Groups[1].Value
            & $line $started 'True' | Should MatchExactly $looksFor
            & $line $started 'False' | Should Not Match $looksFor
            & $line 'TimedOut' 'True' | Should Not Match $looksFor
            # Keep is the question's first button and Delete its second, each under the name the test presses
            $asks = 'AskAfterwards\(SetupAfterwards words\) =>\s*new\([^;]*?#, SetupButton\.None, ReadyStatus\)'
            $first = & $one 'Sgc.Setup\SetupScreens.cs' $asks.Replace('#', 'SetupButton\.(\w+), SetupButton\.\w+')
            $second = & $one 'Sgc.Setup\SetupScreens.cs' $asks.Replace('#', 'SetupButton\.\w+, SetupButton\.(\w+)')
            "$first $second" | Should Be 'Keep Delete'
            $window = (New-LifecycleTestConfigText -Personal | ConvertFrom-Json).window
            $pressed = @('Primary', $first, $window.removeThenKeep[1]), @('Secondary', $second, $window.removeThenDelete[1])
            foreach ($b in $pressed) {
                $id = & $one 'Sgc.Setup\SetupWindow.xaml.cs' "Dress\((\w+), screen\.$($b[0]), screen, words\)"
                $word = & $one 'Sgc.Setup\SetupRemoval.cs' "string $($b[1])Button \{ get; init; \} = ""([^""]+)"";"
                & $one 'Sgc.Setup\SetupWindow.xaml' "<Button x:Name=""($id)""" | Should Be $id
                $b[2] | Should Be "$id=^$word`$"
            }
        }
        It 'passes when Keep left the files as they were and Delete took them and their folder' {
            $rec = & $run @{}
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'PASS pass'
            foreach ($vm in 'VM11', 'VM10') {
                foreach ($id in '14-remove-keep', '17-remove-delete') { (Get-Step $rec $vm $id).result | Should Be 'pass' }
            }
        }
        $removal = @(
            @{ How = 'unpressed'; Why = 'the window ended before its button A(Primary=\^Keep|Secondary=\^Delete)\$ was pressed' }
            @{ How = 'stuck'; Why = 'did not end within 180\.3 s, stopped on: ' }
            @{ How = 'exit'; Why = 'exit code 1603' }
            @{ How = 'code3010'; Why = 'exit code 3010, not 0' }
            @{ How = 'unraised'; Why = 'the removal was not seen to have administrator rights \(person\)' }
            @{ How = 'pressedbelow'; Why = "the removal's own window was not seen to have administrator rights \(person\)" }
            @{ How = 'closedthere';
                Why = "the question was not seen to be answered in a window with the person's own rights \(administrator\)" }
            @{ How = 'norights';
                Why = "the question was not seen to be answered in a window with the person's own rights \(not recorded\)" }
            @{ How = 'nowindows'; Why = 'the window each button was pressed in was not recorded' }
            @{ How = 'setupleft'; Why = 'a setup program was still running after it: TestAppSetup\(802\)' }
            @{ How = 'noleft'; Why = 'whether a setup program was still running was not recorded' }
            @{ How = 'notup'; Why = 'does not say that the setup was started again as the person and came up' }
            @{ How = 'notagain'; Why = 'does not say that the setup was started again as the person and came up' }
            @{ How = 'noburnlog'; Why = "it left no setup log \(1\d-remove-\w+\.log\), so the second setup's start was not checked" }
            @{ How = 'leftover'; Why = 'left behind: path C:\\Program Files\\Test App' }
            @{ How = 'placesleft'; Why = 'left behind: windows\.json in ' }
            @{ How = 'nopersonal'; Why = "after the removal: the person's files were not looked at" }
            @{ How = 'unreadable'; Why = "after the removal: the person's files could not be read: Access is denied" }
            @{ How = 'foldernotlooked'; Why = "after the removal: whether the person's folder is there was not recorded" }
            @{ How = 'filenotlooked'; Why = 'after the removal: whether history\.json is there was not recorded' }
            @{ How = 'otherperson'; Why = "the person's files were in .+ and were looked for in .+2\\AppData" }
            @{ How = 'missing'; Why = 'not run' })
        It 'fails both removals: <How>' -TestCases $removal {
            param($How, $Why)
            foreach ($id in '14-remove-keep', '17-remove-delete') {
                $rec = & $run @{ $id = $How }
                "$id $($rec.verdict) $($rec.uninstall) $((Get-Step $rec 'VM11' $id).why)" | Should Match "^$id FAIL fail .*$Why"
                @($rec.steps | Where-Object { $_.result -ne 'pass' }).Count | Should Be 2
            }
        }
        It 'fails Keep when a file was changed or lost, and Delete when a file or the folder stays' {
            foreach ($c in @(
                    @('14-remove-keep', 'changed', 'the person kept their files, and history.json was changed'),
                    @('14-remove-keep', 'filegone', 'the person kept their files, and history.json is gone'),
                    @('17-remove-delete', 'deletedthere',
                        "the question was not seen to be answered in a window with the person's own rights (administrator)"),
                    @('17-remove-delete', 'filekept', "left behind: history.json in $mine"),
                    @('17-remove-delete', 'folderkept', "left behind: the folder $mine"))) {
                $rec = & $run @{ $c[0] = $c[1] }
                "$($rec.verdict) $((Get-Step $rec 'VM11' $c[0]).why)" | Should Be "FAIL $($c[2])"
            }
        }
        $put = @(
            @{ How = 'putfailed'; Why = 'The disk is full'; Then = '' }
            @{ How = 'appopen'; Why = 'the app was open: TestApp(42)'; Then = '' }
            @{ How = 'opennotlooked'; Why = 'whether the app was open was not recorded'; Then = '' }
            @{ How = 'onemissing'; Why = 'there was no history.json, so its removal is not tested';
                Then = 'there was no history.json before the removal, so nothing shows what became of it' }
            @{ How = 'nosha'; Why = 'the SHA-256 of settings.json was not recorded';
                Then = 'before the removal: the SHA-256 of settings.json was not recorded' }
            @{ How = 'putelsewhere'; Why = "the person's files were not looked for in their own profile";
                Then = "before the removal: the person's files were not looked for in their own profile" }
            @{ How = 'nopersonal'; Why = "the person's files were not looked at";
                Then = "before the removal: the person's files were not looked at" }
            @{ How = 'unreadable'; Why = "the person's files could not be read: Access is denied";
                Then = "before the removal: the person's files could not be read: Access is denied" }
            @{ How = 'missing'; Why = 'not run'; Then = "before the removal: the person's files were not looked at" })
        It 'fails when the files were not seen there before the removal: <How>' -TestCases $put {
            param($How, $Why, $Then)
            foreach ($pair in @('13-put-personal', '14-remove-keep'), @('16-put-personal', '17-remove-delete')) {
                $rec = & $run @{ $pair[0] = $How }
                "$($rec.verdict) $((Get-Step $rec 'VM11' $pair[0]).why)" | Should Be "FAIL $Why"
                (Get-Step $rec 'VM11' $pair[1]).why | Should Be $Then
            }
        }
        It 'stops the run for a personal that is misspelt or half given' {
            $bad = Join-Path $base 'personal-bad'
            [void](New-LifecycleTestRepo $bad -Personal)
            $path = Join-Path $bad 'docs\audit\lifecycle.json'
            $orig = Get-Content -LiteralPath $path -Raw
            $try = {
                param([scriptblock]$change)
                $c = $orig | ConvertFrom-Json
                & $change $c
                [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6))
                & git -C $bad commit -q -a --allow-empty -m 'fix: a try' 2>$null
                $got = Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())
                if ($got -is [string]) { $got -replace ' \(docs/audit/lifecycle\.json at [0-9a-f]+\)$', '' } else { 'taken' }
            }
            $drop = { param($from, $name) $from.PSObject.Properties.Remove($name) }
            & $try { } | Should Be 'taken'
            & $try { param($c) & $drop $c.personal 'alwaysGo' } | Should Be 'taken'
            & $try { param($c) & $drop $c 'personal'; & $drop $c.window 'removeThenKeep'; & $drop $c.window 'removeThenDelete' } |
                Should Be 'taken'
            & $try { param($c) & $drop $c 'personal' } | Should Be 'window.removeThenKeep needs personal'
            & $try { param($c) & $drop $c 'personal'; & $drop $c.window 'removeThenKeep' } |
                Should Be 'window.removeThenDelete needs personal'
            & $try { param($c) & $drop $c 'personal'; $c | Add-Member personl $c.window } | Should Be 'no one reads personl'
            & $try { param($c) $c.window | Add-Member removeThenKep @('APrimary=^Keep$') } | Should Be 'no one reads window.removeThenKep'
            foreach ($list in 'removeThenKeep', 'removeThenDelete') {
                & $try { param($c) & $drop $c.window $list } | Should Be "personal needs window.$list"
                & $try { param($c) $c.window.$list = @() } | Should Be "personal needs window.$list"
                & $try { param($c) $c.window.$list = $null } | Should Be "personal needs window.$list"
            }
            foreach ($value in $null, 'AppData', 5) { & $try { param($c) $c.personal = $value } |
                Should Be 'personal does not name a folder and its files' }
            foreach ($part in 'folder', 'files') {
                & $try { param($c) & $drop $c.personal $part } | Should Be "personal has no $part"
                & $try { param($c) $c.personal.$part = $null } | Should Be "personal has no $part"
            }
            & $try { param($c) $c.personal | Add-Member alwaysgoes @('x.json') } | Should Be 'personal has a part no one reads: alwaysgoes'
            & $try { param($c) $c.personal.folder = @('A', 'B') } | Should Be 'personal.folder is not one path in the profile'
            foreach ($part in 'files', 'alwaysGo') {
                & $try { param($c) $c.personal.$part = @() } | Should Be "personal.$part is empty"
                & $try { param($c) $c.personal.$part = @('a.json', 5) } | Should Be "personal.$part has no plain path: '5'"
            }
            foreach ($odd in '', '..\other', 'C:\Users\Public', '\AppData', 'AppData\', 'App*', 'App/Data', ' AppData') {
                & $try { param($c) $c.personal.folder = $odd } | Should Be "personal.folder has no plain path: '$odd'"
                & $try { param($c) $c.personal.files = @('a.json', $odd) } | Should Be "personal.files has no plain path: '$odd'"
            }
        }
    }

    Describe 'Each job done with the app open' {
        $repo = Join-Path $base 'open-before'
        $commit = New-LifecycleTestRepo $repo -Previous -OpenBefore
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $run = { param($break) Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break $break) }
        It 'opens the app before each repair, update and removal, and does not damage it for a repair while it is open' {
            $cfg = (New-LifecycleTestConfigText -Previous -OpenBefore) | ConvertFrom-Json
            $plan = @(Get-LifecyclePlan $cfg)
            (@($plan | Select-Object -Skip 17 | ForEach-Object { $_.Id }) -join ' ') | Should Be '18-install-quiet 19-open-app 20-repair-window 21-open-app 22-repair-quiet 23-open-app 24-remove-apps 25-previous-install 26-open-app 27-upgrade-window 28-open-app 29-remove-quiet 30-previous-install 31-open-app 32-upgrade-quiet 33-open-app 34-remove-window'
            (@($plan | Where-Object { $_.Open } | ForEach-Object { "$($_.Id)<$($_.OpenedBy)" }) -join ' ') | Should Be '20-repair-window<19-open-app 22-repair-quiet<21-open-app 24-remove-apps<23-open-app 27-upgrade-window<26-open-app 29-remove-quiet<28-open-app 32-upgrade-quiet<31-open-app 34-remove-window<33-open-app'
            (@($plan | Where-Object { $_.Damage } | ForEach-Object { $_.Id }) -join ' ') | Should Be '05-repair-window 08-repair-quiet'
            (@($plan | Where-Object { $_.Action -eq 'open-app' } | ForEach-Object { "$($_.Category):$($_.Rules)" }) -join ' ') | Should Be 'repair: repair: uninstall: upgrade:previous uninstall: upgrade:previous uninstall:'
        }
        It 'adds nothing when the config does not ask for it' {
            @(Get-LifecyclePlan ((New-LifecycleTestConfigText -Previous) | ConvertFrom-Json)).Count | Should Be 17
        }
        It 'passes when every copy was closed, with exit code 0, and no file was in use' {
            $rec = & $run @{}
            "$($rec.verdict) $($rec.install) $($rec.repair) $($rec.upgrade) $($rec.uninstall)" | Should Be 'PASS pass pass pass pass'
            @($rec.steps).Count | Should Be 68
        }
        It 'reads the Windows Installer log in UTF-16 and passes over the lines that only look like files in use' {
            $d = Join-Path $base 'open-logs'; New-Item -ItemType Directory -Force -Path $d | Out-Null
            $p = Join-Path $d 'a.log'
            [IO.File]::WriteAllText($p, "MSI (s) (A8:4C): RESTART MANAGER: Session opened.`r`nScheduling file 'C:\x.msi' for deletion during post-install cleanup (not post-reboot).`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Be ''
            [IO.File]::WriteAllText($p, "MSI (s) (A8:4C): RESTART MANAGER: Previously shut down applications have been restarted.`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Match 'have been restarted'
        }
        It 'passes over the line Windows Installer logs when told to go on with files in use, and still fails the ones that show a restart' {
            # the text a real run reported, from a quiet update whose window told Windows Installer to go on (the
            # prefix before it is made up, as are the other lines here)
            $d = Join-Path $base 'open-logs'; New-Item -ItemType Directory -Force -Path $d | Out-Null
            $p = Join-Path $d 'goon.log'
            $goOn = 'MSI (s) (D4:5C) [10:41:07:012]: RESTART MANAGER: The user chose to go on with the installation, although a reboot will be required.'
            [IO.File]::WriteAllText($p, "$goOn`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Be ''
            [IO.File]::WriteAllText($p, "$goOn`r`nMSI (s) (D4:5C) [10:41:09:100]: Info 1903.Scheduling reboot operation: Deleting file C:\Config.Msi\1a2b3c.rbf. Must reboot to complete operation.`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Match 'Info 1903\.'
            [IO.File]::WriteAllText($p, "$goOn`r`nProperty(S): ReplacedInUseFiles = 1`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Match 'ReplacedInUseFiles'
            # only that exact text: any other Restart Manager line about a reboot is still counted
            [IO.File]::WriteAllText($p, "MSI (s) (D4:5C): RESTART MANAGER: Did detect that a critical application holds file[s] in use, so a reboot will be necessary.`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Match 'reboot will be necessary'
        }
        It 'still fails a line that only ends with the go-on text, or has it in another case' {
            # the pass-over is matched against the whole line and its case, so a line that counts keeps counting whatever follows it
            $d = Join-Path $base 'open-logs'; New-Item -ItemType Directory -Force -Path $d | Out-Null
            $p = Join-Path $d 'goon-tail.log'
            $tail = 'RESTART MANAGER: The user chose to go on with the installation, although a reboot will be required.'
            $cases = @(
                @("MSI (s) (D4:5C) [10:41:09:100]: Info 1903.Scheduling reboot operation: Deleting file x. $tail", 'Info 1903\.'),
                @("MSI (s) (D4:5C) [10:41:09:100]: Info 1603.The file x is being held in use. $tail", 'Info 1603\.'),
                @("MSI (s) (00:70) [11:20:54:359]: RESTART MANAGER: Successfully shut down all applications that held files in use. $tail", 'held files in use'),
                @("$tail", 'reboot will be required'),
                @("MSI (s) (D4:5C) [10:41:07:012]: restart manager: the user chose to go on with the installation, although a reboot will be required.", 'reboot will be required')
            )
            foreach ($c in $cases) {
                [IO.File]::WriteAllText($p, "$($c[0])`r`n", [Text.Encoding]::Unicode)
                Find-LifecycleInUseLine $p | Should Match $c[1]
            }
        }
        It 'fails Restart Manager closing the app, as the IDOK answer did in the update with the window of 10 Dec 2026, a second closer beside the MSI''s' {
            # the two lines exactly as that run's Windows Installer log has them (PJTEST, 0.9.0 to 0.9.1):
            # a run like it fails this judge on purpose
            $d = Join-Path $base 'open-logs'; New-Item -ItemType Directory -Force -Path $d | Out-Null
            $p = Join-Path $d 'rm.log'
            [IO.File]::WriteAllText($p, "MSI (s) (00:70) [11:20:54:359]: RESTART MANAGER: Successfully shut down all applications in the service's session that held files in use.`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Match 'held files in use'
            [IO.File]::WriteAllText($p, "MSI (c) (38:F4) [11:20:54:360]: RESTART MANAGER: Successfully shut down all applications that held files in use.`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Match 'held files in use'
        }
        It 'fails a job after which a copy opened before it is still running' {
            $rec = & $run @{ '27-upgrade-window' = 'stillopen' }
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '27-upgrade-window').why | Should Be 'the app was still running after it: TestApp(4226)'
        }
        It 'fails a job with the app open that asks for a restart' {
            $rec = & $run @{ '22-repair-quiet' = 'restart' }
            (Get-Step $rec 'VM10' '22-repair-quiet').why | Should Be 'exit code 3010 with the app open, not 0'
            $rec.repair | Should Be 'fail'
        }
        It 'fails a job whose Windows Installer log says a file was in use' {
            $rec = & $run @{ '24-remove-apps' = 'inuse' }
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '24-remove-apps').why | Should Match '^files in use or a restart, in 24-remove-apps_000_TestApp\.msi\.log: .*Info 1603\. The file C:\\Program Files\\Test App\\TestApp\.exe is being held in use'
        }
        It 'fails a job whose Windows Installer log says a restart was scheduled' {
            $rec = & $run @{ '32-upgrade-quiet' = 'scheduled' }
            (Get-Step $rec 'VM11' '32-upgrade-quiet').why | Should Match 'Info 1903\.Scheduling reboot operation'
        }
        It 'passes Restart Manager''s critical-application prediction only when the job proves no restart was needed' {
            # the line as the kept logs of 11 Dec 2026 have it (PJTEST, step 24): logged at InstallValidate, before the MSI's own
            # closing step; the job then ended with 0, restart: None, and no copy left
            foreach ($id in @('20-repair-window', '22-repair-quiet', '24-remove-apps', '27-upgrade-window', '29-remove-quiet', '32-upgrade-quiet', '34-remove-window')) {
                $rec = & $run @{ $id = 'critical' }
                "$id $($rec.verdict)" | Should Be "$id PASS"
            }
            $rec = & $run @{ '27-upgrade-window' = 'criticalgoon' }
            $rec.verdict | Should Be 'PASS'
        }
        It 'still fails the critical-application line with exit code 3010' {
            $rec = & $run @{ '20-repair-window' = 'critical3010' }
            (Get-Step $rec 'VM11' '20-repair-window').why | Should Be 'exit code 3010 with the app open, not 0'
        }
        It 'still fails the critical-application line with Info 1903' {
            $rec = & $run @{ '24-remove-apps' = 'critical1903' }
            (Get-Step $rec 'VM11' '24-remove-apps').why | Should Match 'Info 1903\.Scheduling reboot operation'
        }
        It 'still fails the critical-application line with the copy opened before it still running' {
            $rec = & $run @{ '27-upgrade-window' = 'criticalstill' }
            (Get-Step $rec 'VM11' '27-upgrade-window').why | Should Be 'the app was still running after it: TestApp(4226)'
        }
        It 'fails a job after which a copy of the app was running, even one opened again, with or without the critical line' {
            # a copy with a new process id (Restart Manager starting the app again) is a copy left running too
            $rec = & $run @{ '34-remove-window' = 'criticalrestarted' }
            (Get-Step $rec 'VM11' '34-remove-window').why | Should Be 'a copy of the app was running after it: TestApp(9999)'
        }
        It 'still fails the critical-application line when the setup''s log does not show restart: None' {
            $rec = & $run @{ '24-remove-apps' = 'criticalnoburn' }
            (Get-Step $rec 'VM11' '24-remove-apps').why | Should Match 'critical application holds file\[s\] in use, so a reboot will be necessary'
        }
        It 'fails a job with the app open whose setup log says a restart is required, with or without the critical line' {
            $rec = & $run @{ '22-repair-quiet' = 'restartrequired' }
            (Get-Step $rec 'VM11' '22-repair-quiet').why | Should Match '^a restart, in 22-repair-quiet\.log: .*i319: Applied execute package: TestApp\.msi, result: 0x0, restart: Required'
            $rec.repair | Should Be 'fail'
            $rec = & $run @{ '32-upgrade-quiet' = 'criticalrequired' }
            (Get-Step $rec 'VM11' '32-upgrade-quiet').why | Should Match '^a restart, in 32-upgrade-quiet\.log: '
        }
        It 'fails a job with the app open that left no setup log, so a restart was not checked' {
            $rec = & $run @{ '29-remove-quiet' = 'noburnlog' }
            (Get-Step $rec 'VM11' '29-remove-quiet').why | Should Be 'it left no setup log (29-remove-quiet.log), so a restart was not checked'
        }
        It 'passes over the critical-application line only when asked to, whole and in its case, and never another line' {
            $d = Join-Path $base 'open-logs'; New-Item -ItemType Directory -Force -Path $d | Out-Null
            $p = Join-Path $d 'critical.log'
            $line = 'MSI (s) (68:98) [16:13:55:745]: RESTART MANAGER: Did detect that a critical application holds file[s] in use, so a reboot will be necessary.'
            [IO.File]::WriteAllText($p, "$line`r`n", [Text.Encoding]::Unicode)
            Find-LifecycleInUseLine $p | Should Match 'reboot will be necessary'
            Find-LifecycleInUseLine $p -NoRestartProven | Should Be ''
            $cases = @(
                @("$line`r`nMSI (s) (68:98) [16:13:56:000]: Info 1903.Scheduling reboot operation: Deleting file x.", 'Info 1903\.'),
                @("$line`r`nProperty(S): ReplacedInUseFiles = 1", 'ReplacedInUseFiles'),
                @("$line`r`nMSI (s) (68:98) [16:13:56:000]: RESTART MANAGER: Successfully shut down all applications that held files in use.", 'held files in use'),
                @("MSI (s) (68:98) [16:13:56:000]: Info 1603.The file x is being held in use. RESTART MANAGER: Did detect that a critical application holds file[s] in use, so a reboot will be necessary.", 'Info 1603\.'),
                @('RESTART MANAGER: Did detect that a critical application holds file[s] in use, so a reboot will be necessary.', 'reboot will be necessary'),
                @('MSI (s) (68:98) [16:13:55:745]: restart manager: did detect that a critical application holds file[s] in use, so a reboot will be necessary.', 'reboot will be necessary'),
                @('MSI (s) (68:98) [16:13:55:745]: RESTART MANAGER: Did detect that an application holds file[s] in use, so a reboot will be necessary.', 'reboot will be necessary')
            )
            foreach ($c in $cases) {
                [IO.File]::WriteAllText($p, "$($c[0])`r`n", [Text.Encoding]::Unicode)
                Find-LifecycleInUseLine $p -NoRestartProven | Should Match $c[1]
            }
        }
        It 'fails a job that left no Windows Installer log, so files in use were not checked' {
            $rec = & $run @{ '34-remove-window' = 'nolog' }
            (Get-Step $rec 'VM11' '34-remove-window').why | Should Be 'it left no Windows Installer log (34-remove-window_*.log), so files in use were not checked'
        }
        It 'fails the opening, and the job after it, when the app was not running' {
            $rec = & $run @{ '19-open-app' = 'notopen' }
            (Get-Step $rec 'VM11' '19-open-app').why | Should Be 'the app was not running 5 s after it was opened'
            (Get-Step $rec 'VM11' '20-repair-window').why | Should Be 'the app was not running before it, so it was not tried with the app open'
            $rec.repair | Should Be 'fail'
        }
        It 'refuses app.openBefore without the pattern its copies are found by' {
            $bad = Join-Path $base 'open-bad'
            [void](New-LifecycleTestRepo $bad -OpenBefore)
            $c = Get-Content -LiteralPath (Join-Path $bad 'docs\audit\lifecycle.json') -Raw | ConvertFrom-Json
            $c.owns.PSObject.Properties.Remove('processPathPattern')
            [IO.File]::WriteAllText((Join-Path $bad 'docs\audit\lifecycle.json'), ($c | ConvertTo-Json -Depth 6))
            & git -C $bad commit -q -a -m 'fix: no pattern' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'app\.openBefore in docs/audit/lifecycle\.json at [0-9a-f]+ needs owns\.processPathPattern'
        }
        It 'fails a job whose open copy ended after Windows Installer removed or replaced the program' {
            $rec = & $run @{ '27-upgrade-window' = 'lateexit' }
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '27-upgrade-window').why | Should Be "TestApp(4226) ended at 00:12:01.900, not before Windows Installer's FileRemove of TestApp.exe at 00:12:01.300 (in 27-upgrade-window_000_TestApp.msi.log)"
            $rec = & $run @{ '22-repair-quiet' = 'lateexit' }
            (Get-Step $rec 'VM11' '22-repair-quiet').why | Should Match "not before Windows Installer's FileCopy of TestApp\.exe at 00:12:01\.300"
        }
        It 'fails a job when it was not recorded when the open copies ended, or no Windows Installer line touches the program' {
            (Get-Step (& $run @{ '29-remove-quiet' = 'noexits' }) 'VM11' '29-remove-quiet').why | Should Be 'when the open copies ended was not recorded'
            (Get-Step (& $run @{ '24-remove-apps' = 'noop' }) 'VM11' '24-remove-apps').why | Should Be 'no line of its Windows Installer logs removes or replaces TestApp.exe, so when the app was closed was not checked'
        }
        It 'fails a job that left a file of the app for Windows to replace or delete at the next restart, and passes a setup engine''s own' {
            $rec = & $run @{ '20-repair-window' = 'pendingapp' }
            (Get-Step $rec 'VM11' '20-repair-window').why | Should Be 'it left Windows a file of the app to replace or delete at the next restart: \??\C:\Program Files\Test App\TestApp.exe'
            (& $run @{ '32-upgrade-quiet' = 'pendingtemp' }).verdict | Should Be 'PASS'
            (Get-Step (& $run @{ '34-remove-window' = 'norenames' }) 'VM11' '34-remove-window').why | Should Be "Windows' pending file renames were not read around it"
        }
        It 'finds the first line that removes or replaces the program, by its long name, and reads times across midnight' {
            $d = Join-Path $base 'open-op'; New-Item -ItemType Directory -Force -Path $d | Out-Null
            $cfg = (New-LifecycleTestConfigText -OpenBefore) | ConvertFrom-Json
            $lines = @(
                'MSI (s) (D0:40) [23:59:59:950]: Executing op: FileRemove(,FileName=TestApp.exe.config,,ComponentId={1})'
                'MSI (s) (D0:40) [00:00:00:100]: Executing op: FileCopy(SourceName=xzg9qmui.exe|TestApp.exe,SourceCabKey=a,DestName=TestApp.exe,Attributes=512)'
                'MSI (s) (D0:40) [00:00:00:200]: Executing op: FileRemove(,FileName=TestApp.exe,,ComponentId={2})'
            )
            [IO.File]::WriteAllText((Join-Path $d '05-x_000_TestApp.msi.log'), (($lines -join "`r`n") + "`r`n"), [Text.Encoding]::Unicode)
            $op = Find-LifecycleProgramOp $cfg $d '05-x'
            "$($op.Op) $($op.Clock)" | Should Be 'FileCopy 00:00:00.100'
            $step = [pscustomobject]@{ Id = '05-x'; Action = 'repair-quiet' }
            Get-OpenTimingProblem $step ([pscustomobject]@{ exits = @([pscustomobject]@{ process = 'TestApp(1)'; from = 'run'; exitClock = '23:59:59.900'; error = '' }) }) $cfg $d | Should Be ''
            Get-OpenTimingProblem $step ([pscustomobject]@{ exits = @([pscustomobject]@{ process = 'TestApp(1)'; from = 'run'; exitClock = '00:00:00.150'; error = '' }) }) $cfg $d | Should Match '^TestApp\(1\) ended at 00:00:00\.150, not before'
            Get-OpenTimingProblem $step ([pscustomobject]@{ exits = @([pscustomobject]@{ process = 'TestApp(1)'; from = 'run'; exitClock = ''; error = 'still running' }) }) $cfg $d | Should Be 'the end of TestApp(1) was not seen: still running'
            # the copy in session 0 after a window job: still running fails, unless the update was cancelled; the person's copy always counts
            $other = [pscustomobject]@{ exits = @([pscustomobject]@{ process = 'TestApp(2)'; from = 'other'; exitClock = ''; error = 'still running' }) }
            $window = [pscustomobject]@{ Id = '05-x'; Action = 'window-installer'; Expect = 'upgraded' }
            Get-OpenTimingProblem $window $other $cfg $d | Should Be 'the end of TestApp(2) was not seen: still running'
            $cancel = [pscustomobject]@{ Id = '05-x'; Action = 'window-installer'; Expect = 'cancelled' }
            Get-OpenTimingProblem $cancel $other $cfg $d | Should Be ''
            Get-OpenTimingProblem $cancel ([pscustomobject]@{ exits = @([pscustomobject]@{ process = 'TestApp(1)'; from = 'run'; exitClock = ''; error = 'still running' }) }) $cfg $d | Should Be 'the end of TestApp(1) was not seen: still running'
        }
    }

    Describe 'The finished page''s Open button after an update with the app open (window.updateOpen)' {
        $repo = Join-Path $base 'update-open'
        $commit = New-LifecycleTestRepo $repo -Previous -OpenBefore -UpdateOpen
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $run = { param($break) Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break $break) }
        It 'ends the update by the window with the app open on the Open button, and no other job' {
            $cfg = (New-LifecycleTestConfigText -Previous -OpenBefore -UpdateOpen) | ConvertFrom-Json
            (@(Get-LifecyclePlan $cfg | Where-Object { $_.Rules -eq 'updateOpen' } | ForEach-Object { "$($_.Id)<$($_.OpenedBy)" }) -join ' ') | Should Be '27-upgrade-window<26-open-app'
        }
        It 'passes when the button started the new release''s program' {
            (& $run @{}).verdict | Should Be 'PASS'
        }
        It 'fails when the button started no copy, another version, or the previous release''s program' {
            (Get-Step (& $run @{ '27-upgrade-window' = 'notopened' }) 'VM11' '27-upgrade-window').why | Should Be "the finished page's Open button started no copy of C:\Program Files\Test App\TestApp.exe"
            (Get-Step (& $run @{ '27-upgrade-window' = 'oldversion' }) 'VM11' '27-upgrade-window').why | Should Be 'the Open button started C:\Program Files\Test App\TestApp.exe version 0.8.0.0, not 0.9.0'
            (Get-Step (& $run @{ '27-upgrade-window' = 'oldprogram' }) 'VM11' '27-upgrade-window').why | Should Be "the Open button started the previous release's program, not the new one"
        }
        It 'refuses window.updateOpen that does not end with the Open button, or without app.openBefore and previous' {
            $bad = Join-Path $base 'update-open-bad'
            [void](New-LifecycleTestRepo $bad -Previous -OpenBefore -UpdateOpen)
            $path = Join-Path $bad 'docs\audit\lifecycle.json'
            $c = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
            $c.window.updateOpen = @('APrimary=^Update$', 'APrimary=^Close$')
            [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $bad commit -q -a -m 'fix: close' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'window\.updateOpen in docs/audit/lifecycle\.json at [0-9a-f]+ does not end with the Open button'
            $c.window.updateOpen = @('APrimary=^Update$', 'APrimary=^Open$'); $c.app.PSObject.Properties.Remove('openBefore')
            [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $bad commit -q -a -m 'fix: no openBefore' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'window\.updateOpen in docs/audit/lifecycle\.json at [0-9a-f]+ needs app\.openBefore and previous'
        }
    }

    Describe 'An update as the previous release''s own app starts it (previous.updateCommand)' {
        $repo = Join-Path $base 'update-by-app'
        $commit = New-LifecycleTestRepo $repo -Previous -OpenBefore -UpdateByApp
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $run = { param($break) Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break $break) }
        # the settings of a stand-in app changed by $change and committed: what is wrong with them, or the settings
        $bad = Join-Path $base 'update-by-app-bad'
        [void](New-LifecycleTestRepo $bad -Previous -OpenBefore -UpdateByApp)
        $with = { param([scriptblock]$change)
            $c = (New-LifecycleTestConfigText -Previous -OpenBefore -UpdateByApp) | ConvertFrom-Json
            . $change
            [IO.File]::WriteAllText((Join-Path $bad 'docs\audit\lifecycle.json'), ($c | ConvertTo-Json -Depth 6))
            & git -C $bad commit -q -a --allow-empty -m 'fix: settings' 2>$null
            Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())
        }
        It 'comes last, with the previous release installed and open, and names no button' {
            $cfg = (New-LifecycleTestConfigText -Previous -OpenBefore -UpdateByApp) | ConvertFrom-Json
            $old = (New-LifecycleTestConfigText -Previous -OpenBefore) | ConvertFrom-Json
            $before = @(Get-LifecyclePlan $old | ForEach-Object { $_.Id })
            $plan = @(Get-LifecyclePlan $cfg)
            (@($plan | Select-Object -First $before.Count | ForEach-Object { $_.Id }) -join ' ') | Should Be ($before -join ' ')
            (@($plan | Select-Object -Skip $before.Count | ForEach-Object { "$($_.Phase) $($_.Id) $($_.Category) $($_.Expect)" }) -join ', ') | Should Be 'K 35-previous-install upgrade previous, K 36-open-app upgrade running, K 37-update-by-app upgrade upgraded'
            @(Get-LifecycleStepRules $cfg $plan[-1]).Count | Should Be 0
        }
        It 'passes when the setup installed by itself and opened the new release, and the record says so' {
            $rec = & $run @{}
            "$($rec.verdict) $($rec.upgrade) $($rec.updateCommand)" | Should Be 'PASS pass pass'
            $file = @(Get-ChildItem (Join-Path $repo 'docs\audit\reports') -Filter '*-lifecycle.json')[0].FullName
            (@(Test-LifecycleRecord $file $repo) -join '; ') | Should Be ''
        }
        $cases = @(
            @{ how = 'nocommand'; why = '^the setup was not started with the previous release''s own command /startedbyapp: ' }
            @{ how = 'buttonpressed'; why = '^a button was pressed in an update the app started: APrimary ''Update''$' }
            @{ how = 'nopressed'; why = '^the evidence does not say which buttons were pressed$' }
            @{ how = 'notopened'; why = '^the setup started no copy of C:\\Program Files\\Test App\\TestApp\.exe$' }
            @{ how = 'oldversion'; why = '^the setup started C:\\Program Files\\Test App\\TestApp\.exe version 0\.8\.0\.0, not 0\.9\.0$' }
            @{ how = 'oldprogram'; why = '^the setup started the previous release''s program, not the new one$' }
            @{ how = 'exit'; why = '^exit code 1603$' }
            @{ how = 'lateexit'; why = '^TestApp\(4236\) ended at ' }
            @{ how = 'missing'; why = '^not run$' }
        )
        It 'fails the update, the verdict and the named result when: <how>' -TestCases $cases {
            param($how, $why)
            $rec = & $run @{ '37-update-by-app' = $how }
            (Get-Step $rec 'VM11' '37-update-by-app').why | Should Match $why
            "$($rec.verdict) $($rec.upgrade) $($rec.updateCommand)" | Should Be 'FAIL fail fail'
        }
        It 'says that there is nothing to run yet, never that it passed, while the previous release is from before' {
            $first = Join-Path $base 'update-by-app-first'
            [void](New-LifecycleTestRepo $first -Previous -OpenBefore)
            $path = Join-Path $first 'docs\audit\lifecycle.json'
            $c = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
            $c.app | Add-Member updatesItselfSince '0.9.0'
            [IO.File]::WriteAllText($path, ($c | ConvertTo-Json -Depth 6)); & git -C $first commit -q -a -m 'feat: updates itself' 2>$null
            $at = @(& git -C $first rev-parse HEAD)[0].Trim()
            $file = New-LifecycleTestEvidence -ReportsDir (Reset-Reports $first) -Root $first -Commit $at -InstallerPath (New-TestInstaller $first 'TestAppSetup.exe' 'the tested installer')
            $rec = Read-Record $file
            $rec.updateCommand | Should Be 'nothing to run yet'
            @($rec.steps | Where-Object { $_.step -match 'update-by-app' }).Count | Should Be 0
            # a record made to say pass is refused
            [IO.File]::WriteAllText($file, [IO.File]::ReadAllText($file).Replace('nothing to run yet', 'pass'))
            (@(Test-LifecycleRecord $file $first) -join '; ') | Should Be 'its updateCommand is not what the evidence gives'
        }
        It 'leaves the plan and the record of an app without the setting as they were' {
            $plain = Join-Path $base 'update-by-app-none'
            $at = New-LifecycleTestRepo $plain -Previous -OpenBefore
            $file = New-LifecycleTestEvidence -ReportsDir (Reset-Reports $plain) -Root $plain -Commit $at -InstallerPath (New-TestInstaller $plain 'TestAppSetup.exe' 'the tested installer')
            $rec = Read-Record $file
            ($rec.PSObject.Properties.Name -join ' ') | Should Be 'kind format tool commit time verdict install repair upgrade uninstall expectedVersion windows vms installers evidence manifestSha256 steps'
            (@(Get-LifecyclePlan ((New-LifecycleTestConfigText -Previous -OpenBefore) | ConvertFrom-Json) | ForEach-Object { $_.Phase } | Select-Object -Unique) -join '') | Should Not Match 'K'
            (@(Test-LifecycleRecord $file $plain) -join '; ') | Should Be ''
            # a record made to claim the result is refused
            $rec | Add-Member updateCommand 'pass'
            [IO.File]::WriteAllText($file, ($rec | ConvertTo-Json -Depth 6))
            (@(Test-LifecycleRecord $file $plain) -join '; ') | Should Be 'its updateCommand is not what the evidence gives'
        }
        $refused = @(
            @{ name = 'the previous release updates itself and its command is missing'; change = { $c.previous.PSObject.Properties.Remove('updateCommand') }; why = '^there is no previous\.updateCommand, and the previous release 0\.8\.0 updates itself' }
            @{ name = 'the command is empty'; change = { $c.previous.updateCommand = '' }; why = '^previous\.updateCommand is not one switch' }
            @{ name = 'the command is null'; change = { $c.previous.updateCommand = $null }; why = '^previous\.updateCommand is not one switch' }
            @{ name = 'the command is a list'; change = { $c.previous.updateCommand = @('/startedbyapp') }; why = '^previous\.updateCommand is not one switch' }
            @{ name = 'the command has a second switch'; change = { $c.previous.updateCommand = '/startedbyapp /quiet' }; why = '^previous\.updateCommand is not one switch' }
            @{ name = 'the command ends with a line break'; change = { $c.previous.updateCommand = "/startedbyapp`n" }; why = '^previous\.updateCommand is not one switch' }
            @{ name = 'the command is there without the setting it belongs to'; change = { $c.app.PSObject.Properties.Remove('updatesItselfSince') }; why = '^previous\.updateCommand needs app\.updatesItselfSince' }
            @{ name = 'the setting is null'; change = { $c.app.updatesItselfSince = $null }; why = '^app\.updatesItselfSince is not a version' }
            @{ name = 'the setting is no version'; change = { $c.app.updatesItselfSince = 'later' }; why = '^app\.updatesItselfSince is not a version' }
            @{ name = 'the setting is later than the release it is for'; change = { $c.app.updatesItselfSince = '0.9.1' }; why = '^app\.updatesItselfSince is 0\.9\.1, later than the version 0\.9\.0' }
            @{ name = 'the app is not opened before a job'; change = { $c.app.PSObject.Properties.Remove('openBefore') }; why = '^app\.updatesItselfSince needs app\.openBefore' }
            @{ name = 'a command is named for a previous release from before'; change = { $c.app.updatesItselfSince = '0.9.0' }; why = '^previous\.updateCommand is there, and the previous release 0\.8\.0 is from before' }
            @{ name = 'an older previous release stands in for one that updates itself'; change = { $c.app.updatesItselfSince = '0.8.1'; $c.previous.PSObject.Properties.Remove('updateCommand') }; why = '^the previous release is 0\.8\.0, and the app has updated itself since 0\.8\.1' }
            @{ name = 'there is no previous release, though one updates itself'; change = { $c.PSObject.Properties.Remove('previous') }; why = '^there is no previous, and the app has updated itself since 0\.8\.0' }
            @{ name = 'the previous release has no version'; change = { $c.previous.version = 'old' }; why = '^app\.updatesItselfSince needs previous\.version' }
            @{ name = 'buttons are named for it'; change = { $c.window | Add-Member updateByApp @('APrimary=^Update$') }; why = '^window\.updateByApp is not a setting' }
        )
        It 'refuses the settings when <name>' -TestCases $refused {
            param($name, $change, $why)
            $said = & $with $change
            ($said -is [string]) | Should Be $true
            $said | Should Match $why
        }
        It 'takes the settings as they should be' {
            ((& $with { }) -is [string]) | Should Be $false
        }
    }

    Describe 'An update cancelled while it runs, with the previous release open' {
        $repo = Join-Path $base 'cancel-update'
        $commit = New-LifecycleTestRepo $repo -Previous -OpenBefore -CancelUpdate
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        It 'installs the previous release, opens it, and cancels the update by the window' {
            $cfg = (New-LifecycleTestConfigText -Previous -OpenBefore -CancelUpdate) | ConvertFrom-Json
            (@(Get-LifecyclePlan $cfg | Select-Object -Skip 34 | ForEach-Object { "$($_.Id):$($_.Expect)" }) -join ' ') | Should Be '35-previous-install:previous 36-open-app:running 37-cancel-update:cancelled'
            # a cancel that lands before the update began ends on a page with Close only (ASecondary); after it began, the page also
            # offers Open, and Close is APrimary's neighbour
            (@(Get-LifecycleStepRules $cfg (@(Get-LifecyclePlan $cfg)[36])) -join ' ') | Should Be 'APrimary=^Update$ working:ASecondary=^Cancel$ APrimary|ASecondary=^Close$'
        }
        It 'passes when the app was closed before the update changed its program, or the update was cancelled before it did' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '37-cancel-update' = 'noop' })
            $rec.verdict | Should Be 'PASS'
        }
        It 'fails when the app ended after the cancelled update removed its program, or the cancel left a file of the app for a restart' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '37-cancel-update' = 'lateexit' })
            (Get-Step $rec 'VM11' '37-cancel-update').why | Should Match '^TestApp\(4236\) ended at 00:12:01\.900, not before Windows Installer''s FileRemove of TestApp\.exe at 00:12:01\.300'
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '37-cancel-update' = 'pendingapp' })
            (Get-Step $rec 'VM11' '37-cancel-update').why | Should Match '^it left Windows a file of the app to replace or delete at the next restart: '
        }
        It 'passes when it ended cancelled and the previous release is still installed' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup)
            "$($rec.verdict) $($rec.upgrade)" | Should Be 'PASS pass'
        }
        It 'fails when the update finished before the cancel' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '37-cancel-update' = 'finished' })
            (Get-Step $rec 'VM11' '37-cancel-update').why | Should Be 'exit code 0, not 1602 (cancelled)'
            $rec.upgrade | Should Be 'fail'
        }
        It 'fails when the previous release is gone after the cancel' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '37-cancel-update' = 'gone' })
            (Get-Step $rec 'VM11' '37-cancel-update').why | Should Be 'the previous release is not installed after the update was cancelled'
        }
        It 'fails when the update ended cancelled but the Apps list has the new release' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '37-cancel-update' = 'newentry' })
            (Get-Step $rec 'VM11' '37-cancel-update').why | Should Be 'the update was cancelled, but the Apps list has Test App 0.9.0'
            $rec.upgrade | Should Be 'fail'
        }
        It 'refuses window.cancelUpdate without app.openBefore' {
            $bad = Join-Path $base 'cancel-bad'
            [void](New-LifecycleTestRepo $bad -Previous -OpenBefore -CancelUpdate)
            $c = Get-Content -LiteralPath (Join-Path $bad 'docs\audit\lifecycle.json') -Raw | ConvertFrom-Json
            $c.app.PSObject.Properties.Remove('openBefore')
            [IO.File]::WriteAllText((Join-Path $bad 'docs\audit\lifecycle.json'), ($c | ConvertTo-Json -Depth 6))
            & git -C $bad commit -q -a -m 'fix: no openBefore' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'window\.cancelUpdate in docs/audit/lifecycle\.json at [0-9a-f]+ needs app\.openBefore and previous'
        }
    }

    Describe 'Each job done with a second copy open in another session' {
        $repo = Join-Path $base 'open-other'
        $commit = New-LifecycleTestRepo $repo -OtherSession
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        It 'passes when both copies were closed' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup)
            $rec.verdict | Should Be 'PASS'
        }
        It 'fails the opening when the second copy did not run' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '15-open-app' = 'noother' })
            (Get-Step $rec 'VM10' '15-open-app').why | Should Be 'no second copy was started in another session'
        }
        It 'fails a job after which the second copy is still running' {
            $cfg = (New-LifecycleTestConfigText -OtherSession) | ConvertFrom-Json
            "$((@(Get-LifecyclePlan $cfg)[15]).Id)<$((@(Get-LifecyclePlan $cfg)[15]).OpenedBy)" | Should Be '16-repair-quiet<15-open-app'
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '16-repair-quiet' = 'otherstillopen' })
            (Get-Step $rec 'VM11' '16-repair-quiet').why | Should Be 'the app was still running after it: TestApp(5115)'
        }
        It 'fails a job whose second copy ended after Windows Installer touched the program' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '16-repair-quiet' = 'otherlate' })
            (Get-Step $rec 'VM11' '16-repair-quiet').why | Should Match '^TestApp\(5115\) ended at 00:12:02\.000, not before Windows Installer''s FileCopy'
        }
        It 'judges the second copy only on being gone after a job by the window, which runs as the person and cannot hold it' {
            $cfg = (New-LifecycleTestConfigText -OtherSession) | ConvertFrom-Json
            $plan = @(Get-LifecyclePlan $cfg | Where-Object { $_.Open })
            $win = @($plan | Where-Object { $_.Action -in @('window-installer', 'window-apps') })[0].Id
            $quiet = @($plan | Where-Object { $_.Action -notin @('window-installer', 'window-apps') })[0].Id
            (Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ $win = 'otherunseen' })).verdict | Should Be 'PASS'
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ $quiet = 'otherunseen' })
            (Get-Step $rec 'VM11' $quiet).why | Should Match '^the end of TestApp\(51\d\d\) was not seen: Access is denied$'
        }
        It 'refuses app.otherSession without app.openBefore' {
            $bad = Join-Path $base 'other-bad'
            [void](New-LifecycleTestRepo $bad -OtherSession)
            $c = Get-Content -LiteralPath (Join-Path $bad 'docs\audit\lifecycle.json') -Raw | ConvertFrom-Json
            $c.app.PSObject.Properties.Remove('openBefore')
            [IO.File]::WriteAllText((Join-Path $bad 'docs\audit\lifecycle.json'), ($c | ConvertTo-Json -Depth 6))
            & git -C $bad commit -q -a -m 'fix: no openBefore' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'app\.otherSession in docs/audit/lifecycle\.json at [0-9a-f]+ needs app\.openBefore'
        }
    }

    Describe 'Sharing set up, then the app removed from the Apps list' {
        $repo = Join-Path $base 'sharing'
        $commit = New-LifecycleTestRepo $repo -Sharing
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        It 'installs quietly, proves the network, sets up sharing by the app''s buttons, proves it shares and removes the app' {
            $cfg = (New-LifecycleTestConfigText -Sharing) | ConvertFrom-Json
            (@(Get-LifecyclePlan $cfg | Select-Object -Skip 11 | ForEach-Object { "$($_.Id):$($_.Expect)" }) -join ' ') | Should Be '12-install-quiet:installed 13-prove-network:network-proved 14-set-up-sharing:shared 15-prove-sharing:sharing-proved 16-remove-apps:clean'
            (@(Get-LifecycleStepRules $cfg (@(Get-LifecyclePlan $cfg)[13])) -join ' ') | Should Be 'AAction=^Set up ASetUp=^Set up$'
        }
        It 'passes when sharing was set up behind the block and nothing of it stays after the removal' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup)
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'PASS pass'
        }
        It 'fails every step of a VM that was not checked before the run, or was found then without its own rule that blocks the sharing program' {
            $back = 'roll the VM back to its checkpoint'
            $cases = [ordered]@{
                none = 'the VM was not checked before the run for its own firewall rule that blocks the sharing program'
                guardonly = "before the run no firewall rule of the VM's own blocked the sharing program C:\ProgramData\Test App\share.exe from the internet: $back"
                noown = "before the run no firewall rule of the VM's own blocked the sharing program C:\ProgramData\Test App\share.exe from the internet: $back"
                leftover = "firewall rules of an earlier installer test are still in the VM (LifecycleGuard-In): $back"
                error = "the VM's firewall rules could not be read before the run: Access is denied"
                nolookleft = 'the check before the run did not look for firewall rules left by an earlier run'
                firewalloff = "the VM's firewall would not hold its block rule (firewall profile Public is off): $back"
                nolookfirewall = 'the check before the run did not look at whether the firewall is on'
                otherpc = 'the check before the run was made on ELSEWHERE, not VM11'
                notok = 'the check before the run did not pass'
            }
            foreach ($k in $cases.Keys) {
                $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Precheck $k)
                "$k $($rec.verdict) $($rec.install) $($rec.uninstall)" | Should Be "$k FAIL fail fail"
                $mine = @($rec.steps | Where-Object { $_.vm -eq 'VM11' })
                $mine.Count | Should BeGreaterThan 0
                @($mine | Where-Object { $_.result -ne 'fail' -or $_.why -ne $cases[$k] }).Count | Should Be 0
            }
        }
        It 'needs no check before the run when lifecycle.json has no sharing' {
            $plain = Join-Path $base 'sharing-none'
            $plainCommit = New-LifecycleTestRepo $plain
            $plainSetup = New-TestInstaller $plain 'TestAppSetup.exe' 'the tested installer'
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $plain) -Root $plain -Commit $plainCommit -InstallerPath $plainSetup -Precheck 'none')
            $rec.verdict | Should Be 'PASS'
        }
        It 'reads the check before the run from the evidence alone' {
            $own = [pscustomobject]@{ name = '{5d1c7f4e-0b9a-4c3e-9f1a-2b6e8d7c4a10}'; displayName = 'Own block' }
            $ok = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = @($own); leftovers = @(); firewall = @(); error = '' }
            (Get-LifecycleSharingPrecheckProblem $ok 'VM11') | Should Be ''
            # as read back from the JSON the guest writes
            (Get-LifecycleSharingPrecheckProblem ($ok | ConvertTo-Json -Depth 4 | ConvertFrom-Json) 'VM11') | Should Be ''
            # the guest's own word is not enough: a guard rule by either of its names, a rule with no name, a bare name (the old shape,
            # which cannot be told from a guard rule's shown name), something else, or a missing list is not the VM's own rule
            $notOwn = @(
                [pscustomobject]@{ name = 'LifecycleGuard-Out'; displayName = 'Installer test: kept off every adapter but WARP (out)' },
                [pscustomobject]@{ name = '{0f6a}'; displayName = 'LifecycleGuard-Out' },
                [pscustomobject]@{ name = ''; displayName = 'Own block' },
                [pscustomobject]@{ displayName = 'Own block' },
                [pscustomobject]@{ name = 'Own block' },
                'Own block', 'Installer test: kept off every adapter but WARP (out)', '', 7, $true)
            for ($i = 0; $i -lt $notOwn.Count; $i++) {
                $one = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = @($notOwn[$i]); leftovers = @(); firewall = @(); error = '' }
                "$i $(Get-LifecycleSharingPrecheckProblem $one 'VM11')" | Should Be "$i before the run no firewall rule of the VM's own blocked the sharing program C:\x.exe from the internet: roll the VM back to its checkpoint"
            }
            $guardOnly = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = $notOwn; leftovers = @(); firewall = @(); error = '' }
            (Get-LifecycleSharingPrecheckProblem $guardOnly 'VM11') | Should Match "^before the run no firewall rule of the VM's own"
            $noRules = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; leftovers = @(); firewall = @(); error = '' }
            (Get-LifecycleSharingPrecheckProblem $noRules 'VM11') | Should Match "^before the run no firewall rule of the VM's own"
            $left = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = @($own); leftovers = @('LifecycleGuard-Out', 'LifecycleGuard-In'); firewall = @(); error = '' }
            (Get-LifecycleSharingPrecheckProblem $left 'VM11') | Should Be 'firewall rules of an earlier installer test are still in the VM (LifecycleGuard-Out, LifecycleGuard-In): roll the VM back to its checkpoint'
            # a firewall that would not hold the rule, whatever the guest's own word, and a check that did not look
            $off = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = @($own); leftovers = @(); firewall = @('the Windows Defender Firewall service is not running', 'rules override block rules: Open'); error = '' }
            (Get-LifecycleSharingPrecheckProblem $off 'VM11') | Should Be "the VM's firewall would not hold its block rule (the Windows Defender Firewall service is not running; rules override block rules: Open): roll the VM back to its checkpoint"
            $unlooked = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = @($own); leftovers = @(); error = '' }
            (Get-LifecycleSharingPrecheckProblem $unlooked 'VM11') | Should Be 'the check before the run did not look at whether the firewall is on'
            # blank entries are no problem, as in the list of rules left behind
            $blank = [pscustomobject]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = @($own); leftovers = @(); firewall = @('', $null); error = '' }
            (Get-LifecycleSharingPrecheckProblem $blank 'VM11') | Should Be ''
            # only what the guest writes: each list an array, ok a true boolean; read back from JSON as the judge reads it
            $json = { param($o) $o | ConvertTo-Json -Depth 4 | ConvertFrom-Json }
            $shape = { param([hashtable]$Set) $o = [ordered]@{ computer = 'VM11'; program = 'C:\x.exe'; ok = $true; rules = @($own); leftovers = @(); firewall = @(); error = '' }; foreach ($k in $Set.Keys) { $o[$k] = $Set[$k] }; & $json ([pscustomobject]$o) }
            foreach ($bad in @($null, @{}, 'x', 1)) {
                $t = if ($null -eq $bad) { 'null' } else { $bad.GetType().Name }
                "leftovers $t $(Get-LifecycleSharingPrecheckProblem (& $shape @{ leftovers = $bad }) 'VM11')" | Should Be "leftovers $t the check before the run did not look for firewall rules left by an earlier run"
                "firewall $t $(Get-LifecycleSharingPrecheckProblem (& $shape @{ firewall = $bad }) 'VM11')" | Should Be "firewall $t the check before the run did not look at whether the firewall is on"
            }
            foreach ($bad in @('true', 'True', 1, @(1), $null, @{})) {
                $t = if ($null -eq $bad) { 'null' } else { "$($bad.GetType().Name) $bad" }
                "ok $t $(Get-LifecycleSharingPrecheckProblem (& $shape @{ ok = $bad }) 'VM11')" | Should Be "ok $t the check before the run did not pass"
            }
            # an empty list or one entry, as JSON gives them back from the guest, still pass
            (Get-LifecycleSharingPrecheckProblem (& $shape @{ leftovers = @(); firewall = @('') }) 'VM11') | Should Be ''
            (Get-LifecycleSharingPrecheckProblem ('{"computer":"VM11","program":"C:\\x.exe","ok":true,"rules":[{"name":"{5d}","displayName":"Own"}],"leftovers":[],"firewall":[],"error":""}' | ConvertFrom-Json) 'VM11') | Should Be ''
            (Get-LifecycleSharingPrecheckProblem $ok 'VM10') | Should Be 'the check before the run was made on VM11, not VM10'
        }
        It 'fails when no firewall rule was seen to block the sharing program' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = 'unguarded' })
            $rec.verdict | Should Be 'FAIL'
            (Get-Step $rec 'VM11' '14-set-up-sharing').why | Should Be 'no firewall rule blocked the sharing program C:\ProgramData\Test App\share.exe from the internet, so sharing was not set up'
        }
        It 'fails when the firewall would not hold the rule that blocks the sharing program' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = 'firewalloff' })
            $rec.verdict | Should Be 'FAIL'
            (Get-Step $rec 'VM11' '14-set-up-sharing').why | Should Be 'the firewall would not hold the rule that blocks the sharing program (firewall profile Public is off), so sharing was not set up'
        }
        It 'fails when the check of the block could not read the firewall, or is not as the VM writes it' {
            foreach ($c in @(
                    @('guarderror', 'whether the firewall blocks the sharing program could not be read (Access is denied), so sharing was not set up'),
                    @('guardnofirewall', 'whether the firewall is on was not checked first'),
                    @('guardnorule', 'no firewall rule blocked the sharing program C:\ProgramData\Test App\share.exe from the internet, so sharing was not set up'),
                    @('guardtext', 'no firewall rule blocked the sharing program C:\ProgramData\Test App\share.exe from the internet, so sharing was not set up'))) {
                $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = $c[0] })
                "$($rec.verdict) $((Get-Step $rec 'VM11' '14-set-up-sharing').why)" | Should Be "FAIL $($c[1])"
            }
        }
        It 'fails when a button that sets up sharing was never pressed' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = 'unpressed' })
            "$($rec.verdict) $((Get-Step $rec 'VM11' '14-set-up-sharing').why)" | Should Be 'FAIL the app''s button ASetUp=^Set up$ was not pressed'
        }
        It 'fails when the app''s window said setting up sharing did not finish' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = 'failedsetup' })
            (Get-Step $rec 'VM11' '14-set-up-sharing').why | Should Be 'setting up sharing did not finish: the app''s window said ''Test App: It did not finish'''
        }
        It 'fails when what sharing puts on the PC is not there, so its removal is not tested' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = 'noservice' })
            (Get-Step $rec 'VM11' '14-set-up-sharing').why | Should Be 'after setting up sharing there was no service ^TestShare$'
        }
        It 'fails when the removal leaves the sharing program''s service' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '16-remove-apps' = 'leftover' })
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'FAIL fail'
        }
        It 'fails when the helper wrote no support log while sharing was set up, so its removal is not tested' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = 'nolog' })
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '14-set-up-sharing').why | Should Be 'after setting up sharing there was no support log at C:\Program Files\Test App\current\support\support.log, so its removal is not tested'
        }
        It 'fails when the state after setting up sharing does not say whether the support log is there' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '14-set-up-sharing' = 'lognotlooked' })
            (Get-Step $rec 'VM11' '14-set-up-sharing').why | Should Be 'after setting up sharing there was no support log at C:\Program Files\Test App\current\support\support.log, so its removal is not tested'
        }
        It 'fails when the removal leaves the support log' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '16-remove-apps' = 'logleft' })
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '16-remove-apps').why | Should Be 'left behind: the support log at C:\Program Files\Test App\current\support\support.log'
        }
        It 'fails when the support log was not looked for after the removal' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '16-remove-apps' = 'lognotlooked' })
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '16-remove-apps').why | Should Be 'the support log at C:\Program Files\Test App\current\support\support.log was not looked for after the removal'
        }
        It 'judges the support log only on the sharing phase''s removal' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '06-remove-window' = 'lognotlooked' })
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'PASS pass'
        }
        It 'fails when the sharing program could reach the internet past WARP' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '13-prove-network' = 'pastwarp' })
            "$($rec.verdict) $($rec.uninstall)" | Should Be 'FAIL fail'
            (Get-Step $rec 'VM11' '13-prove-network').why | Should Be 'the program at the sharing path reached the internet past WARP (warpOff-ruled-tcp)'
        }
        It 'fails when the network proof was not made, not finished or not of the sharing program' {
            foreach ($case in @(
                    @('noproof', '^WARP did not connect$'), @('missing', '^not run$'), @('otherprogram', '^the network was not proved for C:\\ProgramData\\Test App\\share\.exe$'),
                    @('blocknotback', '^the proof did not end with the block on again$'), @('probeleft', '^the proof program was left at the sharing program.s path$'))) {
                $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '13-prove-network' = $case[0] })
                $rec.verdict | Should Be 'FAIL'
                (Get-Step $rec 'VM11' '13-prove-network').why | Should Match $case[1]
            }
        }
        It 'fails when sharing was not shown to work, however it fell short' {
            foreach ($case in @(
                    @('missing', '^not run$'),
                    @('notletout', '^the block could not be taken off$'),
                    @('guardfailed', '^the block and WARP were not in place at a check: WARP is not connected$'),
                    @('noguards', '^the block and WARP were never checked while sharing was let out$'),
                    @('neverready', '^the app never showed that it was sharing, with the block checked before and after, within 720 s: it last said ''Starting up''$'),
                    @('nostatus', '^the app never showed that it was sharing, with the block checked before and after, within 720 s$'),
                    @('noservicerunning', '^the app never showed that it was sharing'),
                    @('noprocess', '^the app never showed that it was sharing'),
                    @('nocheckafter', '^the app never showed that it was sharing'),
                    @('nooff', '^sharing was not turned off again afterwards$'),
                    @('leftopen', '^the block was not put back: the block rule could not be turned on$'),
                    @('appleft', '^sharing was not turned off cleanly: the app is still running$'))) {
                $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '15-prove-sharing' = $case[0] })
                "$($case[0]) $($rec.verdict) $($rec.uninstall)" | Should Be "$($case[0]) FAIL fail"
                (Get-Step $rec 'VM11' '15-prove-sharing').why | Should Match $case[1]
            }
        }
        It 'passes a network proof only when every try says the program goes through WARP or nowhere' {
            $judge = { param($change) $t = New-LifecycleTestTries; & $change $t; @(Get-LifecycleKillSwitchProblem ([pscustomobject]$t)).Count }
            (& $judge { param($t) }) | Should Be 0
            (& $judge { param($t) $t.Remove('warpOff-ruled-udp') }) | Should Be 1
            foreach ($label in @('warpOff-ruled-tcp', 'warpOff-ruled-udp', 'warpOn-ruled-tcp-bound', 'warpOn-ruled-udp-bound')) {
                (& $judge { param($t) $t[$label].result = 'ok' }) | Should Be 1
                (& $judge { param($t) $t[$label].result = 'error' }) | Should Be 1
            }
            (& $judge { param($t) $t['warpOff-free-tcp'].result = 'timeout' }) | Should Be 1
            (& $judge { param($t) $t['warpOff-free-tcp'].warp = 'on' }) | Should Be 1
            (& $judge { param($t) $t['warpOff-free-udp'].result = 'timeout' }) | Should Be 1
            (& $judge { param($t) $t['warpOn-ruled-tcp'].warp = 'off' }) | Should Be 1
            (& $judge { param($t) $t['warpOnAgain-ruled-tcp'].result = 'blocked' }) | Should Be 1
            (& $judge { param($t) $t['warpOn-ruled-tcp'].seen = 'no-warp' }) | Should Be 1
            (& $judge { param($t) $t['warpOn-ruled-tcp'].seen = '' }) | Should Be 1
            (& $judge { param($t) $t['warpOn-ruled-udp'].seen = 'no-warp' }) | Should Be 1
        }
        Context 'the setup puts sharing on the PC, and the main window says when it has started' {
            $own = Join-Path $base 'sharing-install'
            [void](New-LifecycleTestRepo $own -Sharing -Previous -OtherSession)
            $ownFile = Join-Path $own 'docs\audit\lifecycle.json'
            [IO.File]::WriteAllText($ownFile, (ConvertTo-InstallSharing (Get-Content -LiteralPath $ownFile -Raw)))
            & git -C $own commit -q -a -m 'feat: the setup puts sharing on the PC' 2>$null
            $ownCommit = @(& git -C $own rev-parse HEAD)[0].Trim()
            $ownSetup = New-TestInstaller $own 'TestAppSetup.exe' 'the tested installer'
            $ids = @(Get-LifecyclePlan (Get-Content -LiteralPath $ownFile -Raw | ConvertFrom-Json))
            $runOwn = { param($break) Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $own) -Root $own -Commit $ownCommit -InstallerPath $ownSetup -Break $break) }
            $startId = @($ids | Where-Object { $_.Action -eq 'set-up-sharing' })[0].Id
            It 'passes when every install, repair and update left it there and pressing Start started it' {
                $rec = & $runOwn @{}
                "$($rec.verdict) $($rec.install) $($rec.uninstall)" | Should Be 'PASS pass pass'
            }
            It 'takes the sharing program the setup leaves running for no open copy of the app, and for something left behind after a removal' {
                @($ids | Where-Object { $_.Open -and $_.Expect -in @('installed', 'upgraded') }).Count | Should BeGreaterThan 2   # judged with it running, in the test above
                $gone = @($ids | Where-Object { $_.Expect -eq 'clean' })[0].Id
                (Get-Step (& $runOwn @{ $gone = 'shareleft' }) 'VM11' $gone).why | Should Be 'left behind: sharingProcess share(77)'
            }
            It 'proves the network before the install, while the sharing program''s path is free' {
                (@($ids | Where-Object { $_.Phase -eq 'F' } | ForEach-Object { $_.Action }) -join ' ') | Should Be 'prove-network quiet-install set-up-sharing prove-sharing window-apps'
            }
            It 'fails any install, repair or update that left out the service or the rule' {
                foreach ($st in @($ids | Where-Object { $_.Expect -in @('installed', 'upgraded') })) {
                    (Get-Step (& $runOwn @{ $st.Id = 'noservice' }) 'VM11' $st.Id).why | Should Be 'after it there was no service ^TestShare$'
                    (Get-Step (& $runOwn @{ $st.Id = 'norule' }) 'VM11' $st.Id).why | Should Be 'after it there was no firewall ^Test App sharing$'
                }
            }
            It 'fails when sharing ran before Start was pressed, or did not start, by the window or by Windows' {
                foreach ($case in @(
                        @('unpressed', 'the app''s button AAction=^Start$ was not pressed'),
                        @('alreadysharing', 'before sharing was started the app''s window said ''Helping 2 people'''),
                        @('notstarted', 'sharing did not start within 9.5 s: the app''s window said ''Ready to start. Press Start.'''),
                        @('ranbefore', 'the service TestShare was already running before sharing was started'),
                        @('notrunning', 'the app said that sharing started, but the service TestShare was not running: ''Paused'''),
                        @('nosuchservice', 'the app said that sharing started, but the service TestShare was not running: '''''),
                        @('timedout', 'sharing did not start within 9.5 s: the app''s window said ''Starting up. Wait.'''),
                        @('noservices', 'whether the service TestShare ran before and after the press was not recorded'),
                        @('otherwords', 'sharing did not start within 9.5 s: the app''s window said ''Sharing did not start.'''),
                        @('nowords', 'before sharing was started the app''s window said '''''))) {
                    $rec = & $runOwn @{ $startId = $case[0] }
                    "$($rec.verdict) $((Get-Step $rec 'VM11' $startId).why)" | Should Be "FAIL $($case[1])"
                }
            }
            It 'fails when the words that say it started matched before the press' {
                $wide = Join-Path $base 'sharing-wide'
                [void](New-LifecycleTestRepo $wide -Sharing)
                $f = Join-Path $wide 'docs\audit\lifecycle.json'
                [IO.File]::WriteAllText($f, (ConvertTo-InstallSharing (Get-Content -LiteralPath $f -Raw)).Replace('^(Starting up|Helping )', 'start'))
                & git -C $wide commit -q -a -m 'feat: words too wide' 2>$null
                $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $wide) -Root $wide -Commit (@(& git -C $wide rev-parse HEAD)[0].Trim()) -InstallerPath (New-TestInstaller $wide 'TestAppSetup.exe' 'the tested installer'))
                (@($rec.steps | Where-Object { $_.vm -eq 'VM11' -and $_.step -match 'set-up-sharing' })[0].why) | Should Be 'sharing.started.said already matched before the press: ''Ready to start. Press Start.'''
            }
            It 'refuses a config that mixes the two ways, leaves out what it is judged on or lists nothing' {
                $good = Get-Content -LiteralPath $ownFile -Raw
                foreach ($case in @(
                        @({ param($s) $s | Add-Member endTitle ': Done$' }, 'has both started and endTitle$'),
                        @({ param($s) $s.started.PSObject.Properties.Remove('before') }, 'sharing\.started in .* has no before$'),
                        @({ param($s) $s.started.said = '' }, 'sharing\.started in .* has no said$'),
                        @({ param($s) $s | Add-Member withInstal @('service=^TestShare$') }, 'has a part no one reads: withInstal$'),
                        @({ param($s) $s.withInstall = @() }, 'sharing\.withInstall in .* is not a list of <kind>=<regex>$'),
                        @({ param($s) $s.withInstall = @('service=^TestShare$', 'TestShare') }, 'sharing\.withInstall in .* is not a list of <kind>=<regex>$'))) {
                    $c = $good | ConvertFrom-Json
                    & $case[0] $c.sharing
                    [IO.File]::WriteAllText($ownFile, ($c | ConvertTo-Json -Depth 6))
                    & git -C $own commit -q -a -m "fix: $([guid]::NewGuid())" 2>$null
                    (Get-LifecycleCommittedConfig $own (@(& git -C $own rev-parse HEAD)[0].Trim())) | Should Match $case[1]
                }
            }
        }
        It 'refuses a sharing config that does not say how sharing is proved' {
            $bad = Join-Path $base 'sharing-prove'
            [void](New-LifecycleTestRepo $bad -Sharing)
            $file = Join-Path $bad 'docs\audit\lifecycle.json'
            $good = Get-Content -LiteralPath $file -Raw
            $try = {
                param([scriptblock]$change)
                $c = $good | ConvertFrom-Json
                & $change $c.sharing
                [IO.File]::WriteAllText($file, ($c | ConvertTo-Json -Depth 6))
                & git -C $bad commit -q -a -m "fix: $([guid]::NewGuid())" 2>$null
                Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())
            }
            (& $try { param($s) $s.PSObject.Properties.Remove('prove') }) | Should Match 'sharing in docs/audit/lifecycle\.json at [0-9a-f]+ has no prove'
            (& $try { param($s) $s.PSObject.Properties.Remove('services') }) | Should Match 'sharing in docs/audit/lifecycle\.json at [0-9a-f]+ has no services'
            foreach ($k in @('status', 'ready', 'seconds')) {
                (& $try { param($s) $s.prove.PSObject.Properties.Remove($k) }) | Should Match "sharing\.prove in docs/audit/lifecycle\.json at [0-9a-f]+ has no $k"
            }
            (& $try { param($s) $s.prove.seconds = 'soon' }) | Should Match 'sharing\.prove\.seconds .* is not a number of seconds'
        }
        It 'refuses a sharing config that leaves out what it is judged on' {
            $bad = Join-Path $base 'sharing-bad'
            [void](New-LifecycleTestRepo $bad -Sharing)
            $c = Get-Content -LiteralPath (Join-Path $bad 'docs\audit\lifecycle.json') -Raw | ConvertFrom-Json
            $c.sharing.PSObject.Properties.Remove('block')
            [IO.File]::WriteAllText((Join-Path $bad 'docs\audit\lifecycle.json'), ($c | ConvertTo-Json -Depth 6))
            & git -C $bad commit -q -a -m 'fix: no block' 2>$null
            (Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())) | Should Match 'sharing in docs/audit/lifecycle\.json at [0-9a-f]+ has no block'
        }
        It 'refuses a sharing config without a support log inside what the app owns, as a full path' {
            $bad = Join-Path $base 'sharing-log'
            [void](New-LifecycleTestRepo $bad -Sharing)
            $file = Join-Path $bad 'docs\audit\lifecycle.json'
            $try = {
                param($value)
                $c = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
                if ($null -eq $value) { $c.sharing.PSObject.Properties.Remove('supportLog') } else { $c.sharing | Add-Member -NotePropertyName supportLog -NotePropertyValue $value -Force }
                [IO.File]::WriteAllText($file, ($c | ConvertTo-Json -Depth 6))
                & git -C $bad commit -q -a -m 'fix: support log' 2>$null
                Get-LifecycleCommittedConfig $bad (@(& git -C $bad rev-parse HEAD)[0].Trim())
            }
            (& $try $null) | Should Match 'sharing in docs/audit/lifecycle\.json at [0-9a-f]+ has no supportLog'
            (& $try 'current\support\support.log') | Should Match 'sharing\.supportLog in docs/audit/lifecycle\.json at [0-9a-f]+ is not a full path'
            (& $try 'C:\Program Files\Test App Data\support.log') | Should Match 'sharing\.supportLog in docs/audit/lifecycle\.json at [0-9a-f]+ is not inside one of owns\.paths'
            (& $try 'C:\ProgramData\support.log') | Should Match 'is not inside one of owns\.paths'
            (& $try 'c:\program files\test app\current\support\support.log').Config.sharing.supportLog | Should Be 'c:\program files\test app\current\support\support.log'
        }
    }

    Describe 'The release gate' {
        $repo = Join-Path $base 'gate'
        $commit = New-LifecycleTestRepo $repo
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $other = New-TestInstaller $repo 'OtherSetup.exe' 'an installer nobody tested'
        $new = {
            param([hashtable]$Break = @{})
            $d = Reset-Reports $repo
            Save-AuditRecord $repo $commit
            return (New-LifecycleTestEvidence -ReportsDir $d -Root $repo -Commit $commit -InstallerPath $setup -Break $Break)
        }
        It 'accepts the tool''s record, for the installer it tested' {
            [void](& $new)
            $r = Invoke-Gate $repo @($setup)
            $r.Out | Should Match 'Release gate: PASS'
            $r.Code | Should Be 0
        }
        It 'refuses an installer with another SHA-256' {
            [void](& $new)
            $r = Invoke-Gate $repo @($other)
            $r.Code | Should Be 1
            $r.Out | Should Match 'OtherSetup\.exe is not the installer that was tested'
        }
        # a trial build is refused before its SHA-256 is looked at: even one a record says was tested
        It 'refuses a trial build, by its name and by the mark in it, whatever the record says' {
            $named = New-TestInstaller $repo 'TestAppSetup-1.2.3-trial.exe' 'the tested installer'   # the tested file's very bytes, under a trial's name
            [void](& $new)
            $r = Invoke-Gate $repo @($named)
            $r.Code | Should Be 1
            $r.Out | Should Match 'TestAppSetup-1\.2\.3-trial\.exe is a trial build, by its name: it is never released'

            $marked = New-TrialProgram $repo 'RenamedSetup.exe'
            $d = Reset-Reports $repo
            Save-AuditRecord $repo $commit
            [void](New-LifecycleTestEvidence -ReportsDir $d -Root $repo -Commit $commit -InstallerPath $marked)
            $r = Invoke-Gate $repo @($marked)
            $r.Code | Should Be 1
            $r.Out | Should Match 'RenamedSetup\.exe is a trial build, by the copyright line in its properties: it is never released'
        }
        It 'refuses the tool''s record of a failed run' {
            [void](& $new @{ '06-remove-window' = 'leftover' })
            $r = Invoke-Gate $repo @($setup)
            $r.Code | Should Be 1
            $r.Out | Should Match 'says FAIL: install pass, repair pass, upgrade n/a, uninstall fail'
        }
        It 'refuses a record edited after it was written' {
            $path = & $new @{ '06-remove-window' = 'leftover' }
            $text = [IO.File]::ReadAllText($path) -replace '"verdict":\s*"FAIL"', '"verdict": "PASS"' -replace '"uninstall":\s*"fail"', '"uninstall": "pass"'
            [IO.File]::WriteAllText($path, $text)
            $r = Invoke-Gate $repo @($setup)
            $r.Code | Should Be 1
            $r.Out | Should Match 'is not what tools/Invoke-InstallerLifecycle\.ps1 wrote from its evidence: its verdict is not what the evidence gives'
        }
        It 'refuses a record whose evidence was edited after the run' {
            $path = & $new @{ '06-remove-window' = 'leftover' }
            $state = Join-Path ($path -replace '\.json$', '') 'VM11\06-remove-window.state.json'
            [IO.File]::WriteAllText($state, '{ "computer": "VM11", "items": [], "appsEntries": [], "upgradeCodes": [], "program": false }')
            $r = Invoke-Gate $repo @($setup)
            $r.Code | Should Be 1
            $r.Out | Should Match 'VM11/06-remove-window\.state\.json was changed after the run'
        }
        It 'refuses a record of a run that used a config that is not the committed one' {
            $path = & $new
            $dir = $path -replace '\.json$', ''
            $run = Get-Content -LiteralPath (Join-Path $dir 'run.json') -Raw | ConvertFrom-Json
            $cfg = $run.config | ConvertFrom-Json
            $cfg.vms = @('VM11')
            $run.config = ($cfg | ConvertTo-Json -Depth 6)
            [IO.File]::WriteAllText((Join-Path $dir 'run.json'), ($run | ConvertTo-Json -Depth 8))
            [void](New-LifecycleRecord $dir)
            $r = Invoke-Gate $repo @($setup)
            $r.Code | Should Be 1
            $r.Out | Should Match 'the run did not use the docs/audit/lifecycle\.json committed at'
        }
        It 'refuses a record of a run that expected another version' {
            $path = & $new
            $dir = $path -replace '\.json$', ''
            $run = Get-Content -LiteralPath (Join-Path $dir 'run.json') -Raw | ConvertFrom-Json
            $run.expectedVersion = '0.9.9'
            [IO.File]::WriteAllText((Join-Path $dir 'run.json'), ($run | ConvertTo-Json -Depth 8))
            [void](New-LifecycleRecord $dir)
            $r = Invoke-Gate $repo @($setup)
            $r.Code | Should Be 1
            $r.Out | Should Match 'the run expected version 0\.9\.9'
        }
        It 'refuses a record whose evidence folder is gone' {
            $path = & $new
            Remove-Item -LiteralPath ($path -replace '\.json$', '') -Recurse -Force
            $r = Invoke-Gate $repo @($setup)
            $r.Code | Should Be 1
            $r.Out | Should Match 'is missing'
        }
        It 'refuses a record of an earlier commit, even when only the version changed since' {
            [void](& $new)
            [IO.File]::WriteAllText((Join-Path $repo 'Directory.Build.props'), "<Project>`n  <PropertyGroup>`n    <VersionPrefix>0.9.1</VersionPrefix>`n  </PropertyGroup>`n</Project>`n")
            & git -C $repo commit -q -a -m 'chore: 0.9.1' 2>$null
            try {
                Save-AuditRecord $repo (@(& git -C $repo rev-parse HEAD)[0].Trim())
                $r = Invoke-Gate $repo @($setup)
                $r.Code | Should Be 1
                $r.Out | Should Match 'No installer test record is of'
            } finally { & git -C $repo reset -q --hard $commit 2>$null }
        }
        It 'refuses a record that did not test every Windows the app ships for' {
            $cfg = Join-Path $repo 'docs\audit\release-gate.json'
            try {
                [IO.File]::WriteAllText($cfg, '{ "versionFiles": ["Directory.Build.props"], "versionLine": "<Version(Prefix|Suffix)?>", "installer": true, "installerWindows": ["10", "11", "12"] }')
                & git -C $repo commit -q -m 'docs: three Windows' -- docs/audit/release-gate.json 2>$null
                $head = @(& git -C $repo rev-parse HEAD)[0].Trim()
                $head | Should Not Be $commit
                $d = Reset-Reports $repo
                Save-AuditRecord $repo $head
                [void](New-LifecycleTestEvidence -ReportsDir $d -Root $repo -Commit $head -InstallerPath $setup)
                $r = Invoke-Gate $repo @($setup)
                $r.Code | Should Be 1
                $r.Out | Should Match 'ran on Windows 10 and 11 only, not on Windows 12'
            } finally { & git -C $repo reset -q --hard $commit 2>$null }
        }
        It 'refuses when no installer is named, and takes the ones named in the git setting sgc.releaseInstaller' {
            [void](& $new)
            $other = New-TestInstaller $repo 'OtherSetup.exe' 'an installer that was not tested'
            try {
                $r = Invoke-Gate $repo @()
                $r.Code | Should Be 1
                $r.Out | Should Match 'No installer was named'
                & git -C $repo config --add sgc.releaseInstaller $setup
                $r = Invoke-Gate $repo @()
                $r.Code | Should Be 0
                $r.Out | Should Match 'on these exact files'
                & git -C $repo config --add sgc.releaseInstaller $other
                $r = Invoke-Gate $repo @()
                $r.Code | Should Be 1
                $r.Out | Should Match 'OtherSetup\.exe is not the installer that was tested'
            } finally { & git -C $repo config --unset-all sgc.releaseInstaller; Remove-Item -LiteralPath $other -Force }
        }
        It 'refuses a record that tested no upgrade when an earlier release is tagged, unless it is signed off' {
            $path = & $new
            & git -C $repo -c tag.gpgsign=false tag v0.8.0 "$commit~0" 2>$null
            & git -C $repo commit -q --allow-empty -m 'feat: after the tag' 2>$null
            try {
                $head = @(& git -C $repo rev-parse HEAD)[0].Trim()
                $d = Reset-Reports $repo
                Save-AuditRecord $repo $head
                $path = New-LifecycleTestEvidence -ReportsDir $d -Root $repo -Commit $head -InstallerPath $setup
                $r = Invoke-Gate $repo @($setup)
                $r.Code | Should Be 1
                $r.Out | Should Match 'tested no upgrade, and an earlier release is tagged \(v0\.8\.0\)'
                [IO.File]::WriteAllText(($path -replace '\.json$', '.approved.md'), "Signed off: no upgrade from v0.8.0.`n")
                $r = Invoke-Gate $repo @($setup)
                $r.Code | Should Be 0
                $r.Out | Should Match 'no upgrade, signed off by the Product Owner'
            } finally { & git -C $repo tag -d v0.8.0 2>$null | Out-Null; & git -C $repo reset -q --hard $commit 2>$null }
        }
        It 'finds no config at a commit that has none committed' {
            $empty = Join-Path $base 'empty'
            New-Item -ItemType Directory -Force -Path $empty | Out-Null
            & git -C $empty init -q -b main 2>$null
            & git -C $empty -c user.name=Test -c user.email=t -c commit.gpgsign=false commit -q --allow-empty -m 'feat: nothing' 2>$null
            $c = @(& git -C $empty rev-parse HEAD)[0].Trim()
            (Get-LifecycleCommittedConfig $empty $c) | Should Match 'is not committed at'
        }
    }

    Describe 'The runner and the guest script' {
        $runner = Join-Path (Split-Path -Parent $module) 'Invoke-InstallerLifecycle.ps1'
        $guest = Join-Path (Split-Path -Parent $module) 'lifecycle\Lifecycle-Guest.ps1'
        $repo = Join-Path $base 'runner'
        [void](New-LifecycleTestRepo $repo)
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $run = { param([string[]]$a) $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File $runner -Repo $repo @a 2>&1 | ForEach-Object { [string]$_ }); [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') } }
        It 'writes no record and exits 2 when the installer is missing' {
            $r = & $run @('-Installer', (Join-Path $repo 'nothing.exe'), '-ReportsDir', (Join-Path $base 'runner-reports'))
            $r.Code | Should Be 2
            $r.Out | Should Match 'could not be run\. The installer .*nothing\.exe does not exist'
            Test-Path -LiteralPath (Join-Path $base 'runner-reports') | Should Be $false
        }
        It 'writes no record and exits 2 for a trial build, by its name or by the mark in it' {
            foreach ($f in @((New-TestInstaller $repo 'TestAppSetup-trial.exe' 'a trial'), (New-TrialProgram $repo 'MarkedSetup.exe'))) {
                $r = & $run @('-Installer', $f, '-ReportsDir', (Join-Path $base 'runner-reports'))
                $r.Code | Should Be 2
                $r.Out | Should Match 'could not be run\. .* is a trial build, by .*: only the setup program that will be published is tested here'
                Test-Path -LiteralPath (Join-Path $base 'runner-reports') | Should Be $false
            }
            Get-LifecycleTrialProblem $setup | Should Be ''
            Get-LifecycleTrialProblem (New-TestInstaller $repo 'Industrial.exe' 'x') | Should Be ''
        }
        It 'writes no record and exits 2 for a VM that is not a test VM' {
            $list = Join-Path $base 'other-vms.json'   # a list of its own, not this PC's
            [IO.File]::WriteAllText($list, '{ "vms": [ { "name": "OTHER", "vmName": "No such machine", "address": "192.0.2.1" } ] }')
            $r = & $run @('-Installer', $setup, '-ReportsDir', (Join-Path $base 'runner-reports'), '-VmList', $list)
            $r.Code | Should Be 2
            $r.Out | Should Match 'could not be run\. VM11 is not a test VM'
        }
        It 'refuses a rule in a form no one reads, before any machine starts' {
            $config = { param([string]$rule) ConvertTo-Json -Depth 4 @{ window = @{ install = @('APrimary=^Install$', $rule) }; sharing = @{ rules = @('AAction=^Start$', $rule) } } | ConvertFrom-Json }
            foreach ($rule in 'AClose=^Close$', 'APrimary|ASecondary=^Close$', 'working:ASecondary=^Cancel$', 'on:ALimit=^Limit data$', 'in[^Test App: Saved$]:AClose=^Close$', 'on:in[Settings$]:ALimit=^Limit: data$') {
                Get-LifecycleRuleProblem (& $config $rule) | Should Be ''
            }
            foreach ($rule in 'off:ALimit=^Limit data$', 'On:ALimit=^Limit data$', 'on: ALimit=^Limit data$', 'in[]:AClose=^Close$', 'in[Saved]AClose=^Close$', 'in[Saved]:on:ALimit=^Limit$', 'in[^App [0-9]: Saved$]:AClose=^Close$', 'in[(Saved]:AClose=^Close$', 'AClose=^Close(', 'AClose', 'AClose=', '=^Close$', 'APrimary|=^Close$', '') {
                $c = & $config $rule
                Get-LifecycleRuleProblem $c | Should Be "window.install has a rule no one reads: '$rule'"
                $c.window.install = @('APrimary=^Install$')
                Get-LifecycleRuleProblem $c | Should Be "sharing.rules has a rule no one reads: '$rule'"
            }
            $odd = Join-Path $base 'runner-rule'
            [void](New-LifecycleTestRepo $odd)
            $file = Join-Path $odd 'docs\audit\lifecycle.json'
            $c = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
            $c.window.install = @('off:APrimary=^Install$')
            [IO.File]::WriteAllText($file, ($c | ConvertTo-Json -Depth 6))
            & git -C $odd commit -q -a -m 'fix: a rule' 2>$null
            $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File $runner -Repo $odd -Installer $setup -ReportsDir (Join-Path $base 'runner-reports') 2>&1 | ForEach-Object { [string]$_ }) -join ' '
            $LASTEXITCODE | Should Be 2
            $o | Should Match 'could not be run\. docs/audit/lifecycle\.json at [0-9a-f]{40}: window\.install has a rule no one reads: ''off:APrimary=\^Install\$'''
            Test-Path -LiteralPath (Join-Path $base 'runner-reports') | Should Be $false
        }
        $tokens = $null; $errs = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile($guest, [ref]$tokens, [ref]$errs)
        It 'parses' {
            @($errs).Count | Should Be 0
        }
        It 'says nothing when a VM has no reboot task, and lets a task that is there but cannot be paused fail the job' {
            $r = Get-Content -LiteralPath $runner -Raw -Encoding UTF8
            $r | Should Not Match 'has no task'
            $r | Should Not Match 'rebootTaskFound'
            $g = Get-Content -LiteralPath $guest -Raw -Encoding UTF8
            # the guest pauses a task only after finding it, and that call is not silenced: a failure to pause it stops the job
            $g | Should Match 'if \(\$RebootTask -and \(Get-ScheduledTask -TaskName \$RebootTask -ErrorAction SilentlyContinue\)\) \{ Disable-ScheduledTask -TaskName \$RebootTask \| Out-Null \}'
            $g | Should Not Match 'Disable-ScheduledTask[^\r\n]*SilentlyContinue'
            $g | Should Match "(?m)^\`$ErrorActionPreference = 'Stop'"
            # a VM listed without a task is passed to the guest as an empty name, which it takes as none to pause
            $r | Should Match 'ConvertTo-Quoted \$Machine\.rebootTask'
            (& { param([string]$x) "'" + $x.Replace("'", "''") + "'" } $null) | Should Be "''"
        }
        It 'packs an upgrade code the way Windows Installer keeps it' {
            $fn = $ast.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'ConvertTo-Packed' }, $true)
            $fn | Should Not BeNullOrEmpty
            $sb = [scriptblock]::Create($fn.Extent.Text + "`nConvertTo-Packed '{12345678-9ABC-DEF0-1234-56789ABCDEF0}'")
            (& $sb) | Should Be '87654321CBA90FED21436587A9CBED0F'
        }
        $guestFn = { param($name) $ast.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name }, $true).Extent.Text }
        It 'tells the sharing program the setup leaves running from a copy of the app, by its own path' {
            $every = @(
                [pscustomobject]@{ Name = 'TestApp'; Id = 1; Path = 'C:\Program Files\Test App\TestApp.exe' }
                [pscustomobject]@{ Name = 'share'; Id = 2; Path = 'C:\ProgramData\Test App\share.exe' }
                [pscustomobject]@{ Name = 'share'; Id = 3; Path = '' }
                [pscustomobject]@{ Name = 'share'; Id = 4; Path = 'C:\Elsewhere\Test App\share.exe' }
                [pscustomobject]@{ Name = 'other'; Id = 5; Path = 'C:\Windows\other.exe' })
            $look = {
                param($Text, $config, $every)
                function Get-Process { $every }
                $processPattern = 'Test App|share'; $Run = 'C:\LifecycleRun'
                . ([scriptblock]::Create($Text))
                $ids = { ((@($args) | ForEach-Object { $_.Id }) -join ',') }
                "$(& $ids @(Get-AppProcesses)) $(& $ids @(Get-AppProcesses -Sharing)) $(& $ids @(Get-AppProcesses -All))"
            }
            $text = & $guestFn 'Get-AppProcesses'
            $with = (ConvertTo-InstallSharing (New-LifecycleTestConfigText -Sharing)) | ConvertFrom-Json
            & $look $text $with $every | Should Be '1,4 2,3 1,2,3,4'
            $without = (New-LifecycleTestConfigText -Sharing) | ConvertFrom-Json
            & $look $text $without $every | Should Be '1,2,3,4  1,2,3,4'
        }
        # the profile list as Windows keeps it, by stand-ins: $values the key's own values, $keys its sub-keys (name -> folder, or $null for none)
        $profileLook = [scriptblock]::Create(@'
param($values, $keys, $users, $windows, $refuse)
function Get-ItemProperty { param($LiteralPath, $ErrorAction) if ($LiteralPath -eq 'LIST') { if ($refuse -eq 'list') { throw 'Access is denied' }; return [pscustomobject]$values }
    if ($refuse -eq $LiteralPath) { throw 'Access is denied' }; if ($null -eq $keys[$LiteralPath]) { return [pscustomobject]@{} }; [pscustomobject]@{ ProfileImagePath = $keys[$LiteralPath] } }
function Get-ChildItem { param($LiteralPath, $ErrorAction) foreach ($k in $keys.Keys) { [pscustomobject]@{ PSPath = $k; PSChildName = $k } } }
'@ + "`n" + (& $guestFn 'Get-PathKind') + "`n" + (& $guestFn 'Get-ProfileFolders') + "`nGet-ProfileFolders 'LIST' `$users `$windows")
        $pc = Join-Path $base 'profiles pc'
        foreach ($d in 'Users\Me', 'Users\Public', 'Users\Default', 'Users\Default User', 'Users\All Users', 'Users\Unlisted', 'Elsewhere\Other', 'Moved\Beside', 'Win\System32\config\systemprofile', 'Win\SysWOW64\config\systemprofile', 'Win\ServiceProfiles\LocalService') { New-Item -ItemType Directory -Force -Path (Join-Path $pc $d) | Out-Null }
        $values = @{ Default = "$pc\Users\Default"; Public = "$pc\Users\Public"; ProfilesDirectory = "$pc\Moved" }
        $keys = [ordered]@{ 'S-1-5-18' = '%SGC_TEST_WINDOWS%\System32\config\systemprofile'; 'S-1-5-19' = "$pc\Win\ServiceProfiles\LocalService"; 'S-1-5-21-1' = "$pc\Users\Me"; 'S-1-5-21-2' = "$pc\Elsewhere\Other"; 'S-1-5-21-3' = "$pc\USERS\me\"; 'S-1-5-21-4' = "$pc\Users\Gone" }
        $every = 'Elsewhere\Other|Moved\Beside|Users\Default|Users\Me|Users\Public|Users\Unlisted|Win\ServiceProfiles\LocalService|Win\System32\config\systemprofile|Win\SysWOW64\config\systemprofile'
        $lookAt = { param($values, $keys, $refuse)
            $env:SGC_TEST_WINDOWS = "$pc\Win"
            try { $r = & $profileLook $values $keys "$pc\Users" "$pc\Win" $refuse } finally { Remove-Item Env:SGC_TEST_WINDOWS }
            [pscustomobject]@{ folders = ((@($r.folders | ForEach-Object { $_.Substring($pc.Length + 1) }) | Sort-Object) -join '|'); errors = @($r.errors) } }
        It 'looks in every account''s profile, wherever Windows says it is, and in every folder beside them' {
            $r = & $lookAt $values $keys ''
            $r.errors.Count | Should Be 0
            $r.folders | Should Be $every
        }
        It 'reports a profile it cannot place or read, and never takes it for clean' {
            foreach ($bad in $null, '', 'Users\Me', 'C:', '\\server') {
                $k = [ordered]@{}; foreach ($n in $keys.Keys) { $k[$n] = $keys[$n] }; $k['S-1-5-21-9'] = $bad
                $r = & $lookAt $values $k ''
                "$bad $($r.errors.Count) $($r.errors[0])" | Should Be "$bad 1 the profile list's S-1-5-21-9 names no folder ('$bad'), so that profile was not checked"
                $r.folders | Should Be $every
            }
            # a drive that is not there says nothing about what is on it; a folder that is gone is just gone
            $used = @([IO.DriveInfo]::GetDrives() | ForEach-Object { $_.Name.Substring(0, 1) })   # an empty card reader is a drive too
            $gone = @([char[]](90..68) | Where-Object { $used -notcontains [string]$_ })[0]
            $r = & $lookAt $values @{ 'S-1-5-21-8' = "${gone}:\Users\Me"; 'S-1-5-21-7' = "$pc\Elsewhere\Gone" } ''
            ($r.errors -join ';') | Should Be "the profile ${gone}:\Users\Me was not checked: ${gone}:\ is not there"
            $r = & $lookAt $values $keys 'S-1-5-21-2'
            ($r.errors -join ';') | Should Be "the profile list's S-1-5-21-2 could not be read, so that profile was not checked: Access is denied"
            $r = & $lookAt $values $keys 'list'
            ($r.errors -join ';') | Should Be 'the list of profiles could not be read: Access is denied'
            foreach ($n in 'Default', 'Public', 'ProfilesDirectory') {
                $v = $values.Clone(); $v.Remove($n)
                ((& $lookAt $v $keys '').errors -join ';') | Should Be "the profile list's $n names no folder (''), so that profile was not checked"
            }
        }
        It 'reports a profile folder Windows refuses to list' {
            $shut = "$pc\Elsewhere\Shut"; New-Item -ItemType Directory -Force -Path $shut | Out-Null
            $me = [Security.Principal.WindowsIdentity]::GetCurrent().User
            $rule = New-Object Security.AccessControl.FileSystemAccessRule($me, 'ListDirectory', 'Deny')
            $acl = [IO.Directory]::GetAccessControl($shut); $acl.AddAccessRule($rule); [IO.Directory]::SetAccessControl($shut, $acl)
            try {
                $r = & $lookAt $values @{ 'S-1-5-21-5' = $shut } ''
                $r.errors.Count | Should Be 1
                $r.errors[0].StartsWith("the profile $shut was not checked: ") | Should Be $true
                $r.folders.Contains('Shut') | Should Be $false
            } finally { $acl = [IO.Directory]::GetAccessControl($shut); [void]$acl.RemoveAccessRule($rule); [IO.Directory]::SetAccessControl($shut, $acl) }
        }
        It 'says in the state which profiles it looked in, and looks in the same ones when it clears a test machine' {
            $guestText = $ast.Extent.Text
            [regex]::Matches($guestText, '(?m)^\s+\$found = Get-ProfileFolders\r?$').Count | Should Be 2
            $guestText | Should Match 'besideWindowsFile = \$besideWindowsFile; profiles = \$profiles'
            $guestText | Should Not Match 'Get-ChildItem C:\\Users'
        }
        It 'takes sharing as started only once every service runs' {
            . ([scriptblock]::Create((& $guestFn 'Test-AllRunning')))
            foreach ($c in @(@(@('A=Running'), $true), @(@('A=Paused'), $false), @(@('A='), $false), @(@('A=Running', 'B=Running'), $true),
                    @(@('A=Running', 'B=Paused'), $false), @(@(), $false))) { Test-AllRunning $c[0] | Should Be $c[1] }
        }
        # the window driver's own lines that press by rule, run against stand-ins for a window's buttons and switches
        $pressBy = @($ast.FindAll({ param($n) $n -is [Management.Automation.Language.IfStatementAst] -and $n.Clauses[0].Item1.Extent.Text -eq '$next -lt $RuleList.Count' }, $true))
        if (-not ('SgcLifecycleTest.Item' -as [type])) {
            Add-Type -TypeDefinition @'
namespace SgcLifecycleTest {
    // a button, a switch or a window as UI Automation shows it, everything on one object; it refuses the pattern the other kind has, as
    // Windows does. Inside: all that a window holds, the windows it owns and what they hold included. Dead: a switch that does not turn; Slow: one that takes that many milliseconds
    public class Item {
        public string AutomationId = ""; public string Name = ""; public string Kind = "Button"; public string ToggleState = "Off";
        public bool IsEnabled = true; public bool IsOffscreen = false; public volatile int Toggled = 0; public volatile int Invoked = 0;
        public bool Dead = false; public int Slow = 0; public object[] Inside = new object[0];
        public object[] FindAll(object scope, object condition) { return Inside; }
        public Item Current { get { return this; } }
        public Item ControlType { get { return this; } }
        public string ProgrammaticName { get { return "ControlType." + Kind; } }
        public Item GetCurrentPattern(object pattern) {
            string asked = (string)pattern.GetType().GetProperty("ProgrammaticName").GetValue(pattern, null);
            if (asked != (Kind == "CheckBox" ? "TogglePatternIdentifiers.Pattern" : "InvokePatternIdentifiers.Pattern")) { throw new System.InvalidOperationException("Unsupported Pattern."); }
            return this;
        }
        public void Toggle() { if (Kind != "CheckBox") { throw new System.InvalidOperationException(); } if (Slow > 0) { System.Threading.Thread.Sleep(Slow); } if (!Dead) { ToggleState = ToggleState == "On" ? "Off" : "On"; } Toggled++; }
        public void Invoke() { if (Kind == "CheckBox") { throw new System.InvalidOperationException(); } Invoked++; }
    }
}
'@
        }
        $item = { param([hashtable]$with) $i = New-Object SgcLifecycleTest.Item; foreach ($k in $with.Keys) { $i.$k = $with[$k] }; $i }
        # one look at the window: how many rules are done then, what the step says it pressed, and what each item was asked to do
        $pressOnce = {
            param([string]$Text, [string]$Rule, [object[]]$all, $w = (& $item @{ Kind = 'Window'; Name = 'Test App'; Inside = $all }),
                [int]$Done = 0, [string]$StatusId = '', [int]$In = 0)
            Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
            # only the wait for a switch to turn is waited for, in full: the press runs beside the driver
            function Start-Sleep([int]$Milliseconds) { if ($Milliseconds -eq 100) { [Threading.Thread]::Sleep(100) } }
            $T = $null; $s = & $item @{ Kind = 'Text'; Name = 'Ready to start' }; $serviceStates = { 'A=Stopped' }; $before = 'not read'; $servicesBefore = @()
            $RuleList = @($Rule, $Rule); $next = $Done; $pressed = New-Object System.Collections.Generic.List[string]; $say = { }
            $btns = @($all | Where-Object { $_.Kind -eq 'Button' -and -not $_.IsOffscreen }); $wc = @{ ProcessId = $In }; $pressedIn = @()
            $null = $btns, $wc   # read by the text below
            . ([scriptblock]::Create($Text))
            $until = (Get-Date).AddSeconds(10)   # the press runs beside the driver
            while ($next -and -not @($all | Where-Object { $_.Toggled + $_.Invoked }).Count -and (Get-Date) -lt $until) { [Threading.Thread]::Sleep(20) }
            "$next [$($pressed -join ',')] $(@($all | ForEach-Object { "$($_.Kind):$($_.ToggleState):$($_.Toggled)/$($_.Invoked)" }) -join ' ')$(if ($StatusId) { " before '$before' $($servicesBefore -join ',')" })$(if ($In) { " in $($pressedIn -join ',')" })"
        }
        It 'has one place that presses by rule' {
            $pressBy.Count | Should Be 1
        }
        It 'turns a switch on for an on: rule, and only one that is off, on show, in use and named so' {
            $rule = 'on:ALimit=^Limit data$'
            $try = { param([hashtable]$with, [string]$by = $rule) $w = @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox' }; foreach ($k in $with.Keys) { $w[$k] = $with[$k] }; & $pressOnce $pressBy[0].Extent.Text $by @(& $item $w) }
            & $try @{ } | Should Be "1 [ALimit 'Limit data'] CheckBox:On:1/0"
            # on already: left as it is and never counted as done, so the step ends as not done
            & $try @{ ToggleState = 'On' } | Should Be '0 [] CheckBox:On:0/0'
            & $try @{ ToggleState = 'Indeterminate' } | Should Be '0 [] CheckBox:Indeterminate:0/0'
            & $try @{ IsEnabled = $false } | Should Be '0 [] CheckBox:Off:0/0'
            & $try @{ IsOffscreen = $true } | Should Be '0 [] CheckBox:Off:0/0'
            & $try @{ Name = 'Limit data today' } | Should Be '0 [] CheckBox:Off:0/0'
            & $try @{ AutomationId = 'AOther' } | Should Be '0 [] CheckBox:Off:0/0'
        }
        It 'counts a switch only once it reads as on' {
            $slow = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox'; Slow = 200 }
            & $pressOnce $pressBy[0].Extent.Text 'on:ALimit=^Limit data$' @($slow) | Should Be "1 [ALimit 'Limit data'] CheckBox:On:1/0"
            $dead = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox'; Dead = $true }
            & $pressOnce $pressBy[0].Extent.Text 'on:ALimit=^Limit data$' @($dead) | Should Be '0 [] CheckBox:Off:1/0'
        }
        It 'notes the window each button was pressed in' {
            $button = & $item @{ AutomationId = 'AAction'; Name = 'Start' }
            & $pressOnce $pressBy[0].Extent.Text 'AAction=^Start$' @($button) -In 802 |
                Should Be "1 [AAction 'Start'] Button:Off:0/1 in 802"
            # only once it was pressed: a window that goes away before that must not count
            $pressBy[0].Extent.Text | Should Match '(?s)"pressed \$what".*\(-not \$switch\) \{ \$pressedIn \+='
            & $pressOnce $pressBy[0].Extent.Text 'AAction=^Keep$' @($button) -In 802 | Should Be '0 [] Button:Off:0/1 in '
            $switch = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox' }
            & $pressOnce $pressBy[0].Extent.Text 'on:ALimit=^Limit data$' @($switch) -In 802 |
                Should Be "1 [ALimit 'Limit data'] CheckBox:On:1/0 in 802"
        }
        It 'does the removal that asks and puts the person''s files there in the person''s session, and takes no state between' {
            $r = Get-Content -LiteralPath $runner -Raw -Encoding UTF8
            foreach ($a in 'put-personal', 'window-raised') { $r |
                Should Match "\`$kind = if \(\`$st\.Action -in @\([^)]*'$a'[^)]*\)\) \{ 'user' \}" }
            $r | Should Match "\`$st\.Expect -notin @\([^)]*'personal-put'[^)]*\)"
        }
        It 'tells whether a program has administrator rights' {
            . ([scriptblock]::Create((& $guestFn 'Test-Raised')))
            $me = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
            Test-Raised (Get-Process -Id $PID) | Should Be $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
        }
        It 'notes each setup program''s rights once, and asks again about one Windows did not answer for' {
            . ([scriptblock]::Create((& $guestFn 'Add-SetupRights')))
            $script:answers = $false
            function Get-Setups { 800, 802 | ForEach-Object { [pscustomobject]@{ Id = $_; Name = 'TestAppSetup' } } }
            function Test-Raised($Process) { if ($Process.Id -eq 802 -and -not $script:answers) { throw 'Access is denied' };
                $Process.Id -eq 800 }
            $seen = New-Object System.Collections.Generic.List[object]
            Add-SetupRights $seen
            (@($seen | ForEach-Object { "$($_.id) $($_.raised)" }) -join ', ') | Should Be '800 True'
            $script:answers = $true
            Add-SetupRights $seen; Add-SetupRights $seen
            (@($seen | ForEach-Object { "$($_.id) $($_.raised)" }) -join ', ') | Should Be '800 True, 802 False'
        }
        $window = $ast.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Invoke-Window' },
            $true)
        It 'follows the second setup only for the removal that asks, until every setup has ended' {
            $loop = @($window.Body.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.WhileStatementAst] })
            $loop.Count | Should Be 1
            $goesOn = [scriptblock]::Create(
                "param(`$UntilAllEnd, `$running, `$p)`nfunction Get-Setups { `$running }`n`$ended = ''; `$until = " +
                "(Get-Date).AddMinutes(1); `$keepsRunning = `$false`n[bool]($($loop[0].Condition.Extent.Text))")
            $first = { param($ended) [pscustomobject]@{ HasExited = $ended } }
            & $goesOn $true @('second') (& $first $true) | Should Be $true
            & $goesOn $true @() (& $first $true) | Should Be $false
            & $goesOn $false @('second') (& $first $true) | Should Be $false
            & $goesOn $false @() (& $first $false) | Should Be $true
            $g = Get-Content -LiteralPath $guest -Raw -Encoding UTF8
            [regex]::Matches($g, ' -UntilAllEnd\b(?! \()').Count | Should Be 1
            [regex]::Match($g, "(?s)\n    'window-raised' \{.*?\n    \}").Value | Should Match 'Invoke-Window [^\r\n]* -UntilAllEnd\r?\n'
        }
        It 'takes a second setup that still runs for a removal that did not end' {
            $all = @($window.Body.EndBlock.Statements)
            $from = [array]::IndexOf($all, @($all | Where-Object { $_.Extent.Text.StartsWith('$left = ') })[0])
            $text = @($all | Select-Object -Skip $from | ForEach-Object { $_.Extent.Text }) -join "`n"
            $end = [scriptblock]::Create(
                "param(`$UntilAllEnd, `$running)`nfunction Get-Setups { `$running }`nfunction Stop-Setups { 'stopped' }`n`$say = { }; " +
                "`$picture = { }; `$t0 = Get-Date`n" +
                "`$log = New-Object System.Collections.Generic.List[string]; `$pressed = New-Object " +
                "System.Collections.Generic.List[string]; `$setups = New-Object System.Collections.Generic.List[object]; `$pressedIn = " +
                "@(801, 802)`n" +
                "`$p = New-Object psobject -Property @{ HasExited = `$true; ExitCode = 0; Id = 800 }; `$p | Add-Member ScriptMethod " +
                "WaitForExit { }; `$p | Add-Member ScriptMethod Kill { }`n$text")
            $second = [pscustomobject]@{ Name = 'TestAppSetup'; Id = 802 }
            $r = & $end $true @($second)
            "$($r.timedOut) [$($r.exitCode)] $($r.setupsLeft -join ',') $($r.first) $($r.pressedIn -join ',')" |
                Should Be 'True [] TestAppSetup(802) 800 801,802'
            $r = & $end $true @()
            "$($r.timedOut) [$($r.exitCode)] $(@($r.setupsLeft).Count)" | Should Be 'False [0] 0'
            # every other job is as it was: judged on the setup it started, with nothing more noted
            $r = & $end $false @($second)
            "$($r.timedOut) [$($r.exitCode)] $(@($r.Keys) -join ',')" |
                Should Be 'False [0] command,exitCode,timedOut,seconds,ended,window,pressed'
        }
        It 'puts there only the person''s files that are missing, and notes every one' {
            $clause = @($ast.FindAll(
                { param($n) $n -is [Management.Automation.Language.SwitchStatementAst] -and $n.Condition.Extent.Text -eq '$Action' },
                $true))[0].Clauses | Where-Object { $_.Item1.Extent.Text -eq "'put-personal'" }
            $names = 'Get-PathKind', 'Get-PersonalNames', 'Get-Personal'
            $put = [scriptblock]::Create("param(`$at, `$config, `$open)`n" + (@($names | ForEach-Object { & $guestFn $_ }) -join "`n") +
                "`nfunction Get-PersonalFolder { `$at }`nfunction Get-AppProcesses { `$open }`nfunction Save-Run(`$Extra) { " +
                "`$script:saved = `$Extra }`n" +
                "`$Step = '13-put-personal'; `$utf8 = New-Object Text.UTF8Encoding `$false`n" +
                ($clause.Item2.Statements.Extent.Text -join "`n"))
            $config = (New-LifecycleTestConfigText -Personal) | ConvertFrom-Json
            $at = Join-Path $base 'personal files\Test App'
            New-Item -ItemType Directory -Force -Path $at | Out-Null
            [IO.File]::WriteAllText("$at\settings.json", 'the app''s own')
            [void](& $put $at $config @())
            $saved = $script:saved
            "$($saved.made -join ',') [$($saved.error)$($saved.personal.error)] $($saved.personal.kind) $(@($saved.open).Count)" |
                Should Be 'history.json,windows.json [] folder 0'
            [IO.File]::ReadAllText("$at\settings.json") | Should Be 'the app''s own'
            (@($saved.personal.files | ForEach-Object { "$($_.name) $($_.kind) $($_.sha256)" }) -join '; ') |
                Should Be (
                    @('settings.json', 'history.json', 'windows.json' |
                    ForEach-Object { "$_ file $((Get-FileHash -LiteralPath "$at\$_" -Algorithm SHA256).Hash)" }) -join '; ')
            [void](& $put $at $config @([pscustomobject]@{ Name = 'TestApp'; Id = 42 }))
            "$(@($script:saved.made).Count) $($script:saved.open -join ',')" | Should Be '0 TestApp(42)'
            # a file that cannot be read, or not be written, is said and never taken for one that is not there
            $held = [IO.File]::Open("$at\history.json", 'Open', 'Read', 'None')
            try { [void](& $put $at $config @()) } finally { $held.Dispose() }
            $script:saved.personal.error | Should Match 'history\.json'
            [void](& $put "$at\settings.json\Test App" $config @())
            "$(@($script:saved.made).Count) $([bool]$script:saved.error)" | Should Be '0 True'
            Remove-Item -LiteralPath $at -Recurse -Force
            . ([scriptblock]::Create((@($names | ForEach-Object { & $guestFn $_ }) -join "`n") + "`nfunction Get-PersonalFolder { `$at }"))
            $gone = Get-Personal
            "[$($gone.kind)] [$($gone.error)] $(@($gone.files | ForEach-Object { "$($_.name):$($_.kind)" }) -join ',')" |
                Should Be '[] [] settings.json:,history.json:,windows.json:'
        }
        It 'reads the words and the services again right before the first press, and only then' {
            $button = { & $item @{ AutomationId = 'AAction'; Name = 'Start' } }
            & $pressOnce $pressBy[0].Extent.Text 'AAction=^Start$' @(& $button) -StatusId 'AStatus' | Should Be "1 [AAction 'Start'] Button:Off:0/1 before 'Ready to start' A=Stopped"
            & $pressOnce $pressBy[0].Extent.Text 'AAction=^Start$' @(& $button) -Done 1 -StatusId 'AStatus' | Should Be "2 [AAction 'Start'] Button:Off:0/1 before 'not read' "
            $switch = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox' }
            & $pressOnce $pressBy[0].Extent.Text 'on:ALimit=^Limit data$' @($switch) -StatusId 'AStatus' | Should Be "1 [ALimit 'Limit data'] CheckBox:On:1/0 before 'Ready to start' A=Stopped"
        }
        It 'looks only in the window an in[]: rule names, among windows whose buttons are the same' {
            # the app's window owns its settings window, which owns the window that says how the save ended: each has a Close
            $tree = {
                param([string]$Ended)
                $script:done = & $item @{ AutomationId = 'AClose'; Name = 'Close' }
                $end = & $item @{ Kind = 'Window'; Name = $Ended; Inside = @($script:done) }
                $script:own = & $item @{ AutomationId = 'AClose'; Name = 'Close' }
                $script:limit = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox' }
                $settings = & $item @{ Kind = 'Window'; Name = 'Test App: Settings'; Inside = @($script:own, $script:limit, $end, $script:done) }
                @($settings, $script:own, $script:limit, $end, $script:done)
            }
            $try = { param([string]$ended, [string]$by) $all = & $tree $ended; $o = & $pressOnce $pressBy[0].Extent.Text $by $all; "$($o.Substring(0, $o.IndexOf(']') + 1)) own $($script:own.Invoked) end $($script:done.Invoked) switch $($script:limit.Toggled)" }
            $saved = 'in[^Test App: Saved$]:AClose=^Close$'
            & $try 'Test App: Saved' $saved | Should Be "1 [AClose 'Close'] own 0 end 1 switch 0"
            # not there yet, or it says that the save failed: nothing is pressed, not even the Close beside it
            & $try 'Working' $saved | Should Be '0 [] own 0 end 0 switch 0'
            & $try 'Test App: Not saved' $saved | Should Be '0 [] own 0 end 0 switch 0'
            # without the window's name the first Close there is would be pressed
            & $try 'Test App: Saved' 'AClose=^Close$' | Should Be "1 [AClose 'Close'] own 1 end 0 switch 0"
            # a switch in a named window, and the window at the top itself
            & $try 'Working' 'on:in[Settings$]:ALimit=^Limit data$' | Should Be "1 [ALimit 'Limit data'] own 0 end 0 switch 1"
            & $try 'Working' 'on:in[Saved$]:ALimit=^Limit data$' | Should Be '0 [] own 0 end 0 switch 0'
            & $try 'Working' 'on:in[^Test App$]:ALimit=^Limit data$' | Should Be "1 [ALimit 'Limit data'] own 0 end 0 switch 1"
            # the button in it must still be on show, in use and named so
            foreach ($with in @(@{ IsOffscreen = $true }, @{ IsEnabled = $false }, @{ Name = 'Close all' })) {
                $all = & $tree 'Test App: Saved'; foreach ($k in $with.Keys) { $script:done.$k = $with[$k] }
                (& $pressOnce $pressBy[0].Extent.Text $saved $all).StartsWith('0 [] ') | Should Be $true
            }
        }
        It 'takes no button for an on: rule, and no switch for a rule without it' {
            $button = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data' }
            & $pressOnce $pressBy[0].Extent.Text 'on:ALimit=^Limit data$' @($button) | Should Be '0 [] Button:Off:0/0'
            $switch = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox' }
            & $pressOnce $pressBy[0].Extent.Text 'ALimit=^Limit data$' @($switch) | Should Be '0 [] CheckBox:Off:0/0'
            # both there: each rule takes its own kind
            & $pressOnce $pressBy[0].Extent.Text 'on:ALimit=^Limit data$' @($button, $switch) | Should Be "1 [ALimit 'Limit data'] Button:Off:0/0 CheckBox:On:1/0"
            $switch = & $item @{ AutomationId = 'ALimit'; Name = 'Limit data'; Kind = 'CheckBox' }
            & $pressOnce $pressBy[0].Extent.Text 'ALimit=^Limit data$' @($switch, $button) | Should Be "1 [ALimit 'Limit data'] CheckBox:Off:0/0 Button:Off:0/1"
        }
        # stand-ins for the firewall cmdlets: each rule carries its filters, an application filter per rule. $script:policy is what Group
        # Policy does, seen only in the active store: turns a profile off (profileOff), keeps local rules from applying (noLocal), adds a
        # rule that overrides block rules (override). $script:skipIf names, by profile, the interfaces a profile leaves out.
        $firewall = @'
function Get-StoreRules([string]$Store) {
    if ($Store -ne 'ActiveStore' -or -not $script:policy) { return $rules }
    if (-not $script:policy.noLocal) { $rules }
    if ($script:policy.override) { [pscustomobject]@{ Name = 'Policy override'; DisplayName = 'Policy override'; Program = 'C:\Other\other.exe'; Enabled = 'True'; Direction = 'Inbound'; Action = 'Allow'
            Profile = 'Any'; RemoteAddress = 'Any'; LocalAddress = 'Any'; InterfaceAlias = 'Any'; Protocol = 'Any'; InterfaceType = 'Any'
            Service = 'Any'; Package = ''; Owner = $null; LocalUser = 'Any'; RemoteUser = 'Any'; RemoteMachine = 'Any'; OverrideBlockRules = 'True' } }
}
function Get-NetFirewallApplicationFilter([string]$PolicyStore) {
    $in = @($input)
    $from = if ($in.Count) { $in } else { if ($script:failRead) { throw 'Access is denied' }; @(Get-StoreRules $PolicyStore) }
    foreach ($r in $from) { [pscustomobject]@{ Program = $r.Program; Package = $r.Package; Rule = $r } }
}
function Get-NetFirewallRule([string]$PolicyStore) { $in = @($input); if ($in.Count) { foreach ($f in $in) { $f.Rule } } else { if ($script:failList) { throw 'Access is denied' }; Get-StoreRules $PolicyStore } }
function Get-NetFirewallServiceFilter { foreach ($r in @($input)) { [pscustomobject]@{ Service = $r.Service } } }
function Get-NetFirewallSecurityFilter([switch]$All, [string]$PolicyStore) {
    $from = if ($All) { @(Get-StoreRules $PolicyStore) } else { @($input) }
    foreach ($r in $from) { [pscustomobject]@{ LocalUser = $r.LocalUser; RemoteUser = $r.RemoteUser; RemoteMachine = $r.RemoteMachine; Authentication = $r.Authentication; Encryption = $r.Encryption; OverrideBlockRules = $r.OverrideBlockRules; Rule = $r } }
}
function Get-NetFirewallProfile([string]$PolicyStore) {
    $off = @($script:profileOff) + $(if ($PolicyStore -eq 'ActiveStore' -and $script:policy) { @($script:policy.profileOff) } else { @() })
    if ($script:failStore -and $PolicyStore -eq $script:failStore) { throw 'Access is denied' }
    foreach ($n in 'Domain', 'Private', 'Public') {
        # with no Group Policy that store has no profiles
        if ($PolicyStore -eq 'RSOP' -and -not ($script:skipIf -and $script:skipIf.ContainsKey("RSOP/$n"))) { continue }
        # unset, as Windows shows it: NotConfigured, or nothing. A key with a store's name before it is set in that store alone.
        $skip = if ($script:skipIf -and $script:skipIf.ContainsKey("$PolicyStore/$n")) { @($script:skipIf["$PolicyStore/$n"]) } elseif ($script:skipIf -and $script:skipIf.ContainsKey($n)) { @($script:skipIf[$n]) } elseif ($n -eq 'Domain') { @('NotConfigured') } else { @() }
        [pscustomobject]@{ Name = $n; Enabled = $(if ($off -contains $n) { 'False' } else { 'True' }); DisabledInterfaceAliases = $skip
            AllowLocalFirewallRules = $(if ($PolicyStore -eq 'ActiveStore' -and $script:policy.noLocalProfile -eq $n) { 'False' } else { 'NotConfigured' }) }
    }
}
function Get-Service([string]$Name) { if ($script:failService) { throw "Cannot find any service with service name '$Name'." }; [pscustomobject]@{ Name = $Name; Status = $(if ($script:serviceStopped) { 'Stopped' } else { 'Running' }) } }
function Get-NetFirewallAddressFilter { foreach ($r in @($input)) { [pscustomobject]@{ RemoteAddress = $r.RemoteAddress; LocalAddress = $r.LocalAddress } } }
function Get-NetFirewallInterfaceFilter { foreach ($r in @($input)) { [pscustomobject]@{ InterfaceAlias = $r.InterfaceAlias } } }
function Get-NetFirewallPortFilter {
    foreach ($r in @($input)) {
        $p = [ordered]@{ Protocol = $r.Protocol; LocalPort = $r.LocalPort; RemotePort = $r.RemotePort; IcmpType = $r.IcmpType; DynamicTarget = $r.DynamicTarget; DynamicTransport = $r.DynamicTransport }
        # an older Windows has only the older name
        foreach ($k in @($r.NoPort)) { if ($k) { $p.Remove($k) } }
        [pscustomobject]$p
    }
}
function Get-NetFirewallInterfaceTypeFilter { foreach ($r in @($input)) { [pscustomobject]@{ InterfaceType = $r.InterfaceType } } }
'@
        $rule = { param([string]$Name, [hashtable]$Set = @{})
            $r = [ordered]@{ Name = $Name; DisplayName = $Name; Program = 'C:\ProgramData\Test App\share.exe'; Enabled = 'True'; Direction = 'Outbound'; Action = 'Block'
                Profile = 'Any'; RemoteAddress = 'Any'; LocalAddress = 'Any'; InterfaceAlias = 'Any'; Protocol = 'Any'; InterfaceType = 'Any'
                Service = 'Any'; Package = ''; Owner = $null; LocalUser = 'Any'; RemoteUser = 'Any'; RemoteMachine = 'Any'; OverrideBlockRules = 'False'
                Platform = @(); PolicyAppId = ''; PackageFamilyName = ''; RemoteDynamicKeywordAddresses = @(); LocalPort = 'Any'; RemotePort = 'Any'; IcmpType = 'Any'
                DynamicTarget = 'Any'; DynamicTransport = 'Any'; NoPort = @(); Authentication = 'NotRequired'; Encryption = 'NotRequired' }
            foreach ($k in $Set.Keys) { $r[$k] = $Set[$k] }
            [pscustomobject]$r
        }
        $precheck = [scriptblock]::Create("param(`$rules, `$failRead, `$failList, `$profileOff, `$serviceStopped, `$failService, `$policy, `$skipIf)`n`$script:failRead = `$failRead; `$script:failList = `$failList; `$script:profileOff = `$profileOff; `$script:serviceStopped = `$serviceStopped; `$script:failService = `$failService; `$script:policy = `$policy; `$script:skipIf = `$skipIf`n" + $firewall + "`n" + (& $guestFn 'Test-BlocksEverything') + "`n" + (& $guestFn 'Get-AllBlockRules') + "`n" + (& $guestFn 'Get-FirewallProblem') + "`n" + (& $guestFn 'Get-SharingPrecheck') + "`nGet-SharingPrecheck 'C:\ProgramData\Test App\share.exe'")
        It 'reads the firewall as Group Policy leaves it in force, not the local store alone' {
            $own = & $rule 'Own block'
            $c = & $precheck @($own) -policy @{ profileOff = 'Public' }
            "$($c.ok) $(@($c.firewall) -join '|')" | Should Be 'False firewall profile Public is off'
            $c = & $precheck @($own) -policy @{ noLocal = $true }
            "$($c.ok) $(@($c.rules).Count)" | Should Be 'False 0'
            $c = & $precheck @($own) -policy @{ override = $true }
            "$($c.ok) $(@($c.firewall) -join '|')" | Should Be 'False rules override block rules: Policy override'
            # with no policy the active store is the local one
            (& $precheck @($own) -policy @{}).ok | Should Be $true
        }
        It 'reads every firewall setting the precheck and the sharing proof judge from the active store' {
            $read = 'Get-NetFirewallRule', 'Get-NetFirewallProfile', 'Get-NetFirewallSecurityFilter', 'Get-NetFirewallApplicationFilter'
            $sharingAst = [Management.Automation.Language.Parser]::ParseFile((Join-Path (Split-Path -Parent $guest) 'Lifecycle-Sharing.ps1'), [ref]$null, [ref]$null)
            $fns = @('Test-BlocksEverything', 'Get-AllBlockRules', 'Get-FirewallProblem', 'Get-SharingPrecheck' | ForEach-Object { $n = $_; $ast.Find({ param($x) $x -is [Management.Automation.Language.FunctionDefinitionAst] -and $x.Name -eq $n }, $true) }) +
                @($sharingAst.Find({ param($x) $x -is [Management.Automation.Language.FunctionDefinitionAst] -and $x.Name -eq 'Get-RuleProblem' }, $true))
            $seen = 0; $others = 0
            foreach ($fn in $fns) {
                $fn | Should Not BeNullOrEmpty
                foreach ($c in @($fn.FindAll({ param($x) $x -is [Management.Automation.Language.CommandAst] -and $read -contains $x.GetCommandName() }, $true))) {
                    # one fed through the pipeline reads the store of what it is given
                    if ($c.Parent -is [Management.Automation.Language.PipelineAst] -and $c.Parent.PipelineElements.IndexOf($c) -gt 0) { continue }
                    # the interfaces a profile leaves out are read from the other two stores as well, never instead
                    if ($c.Extent.Text -eq 'Get-NetFirewallProfile -PolicyStore $store -ErrorAction Stop') { $others++; continue }
                    $seen++
                    "$($fn.Name): $($c.Extent.Text)" | Should Match '-PolicyStore ActiveStore\b'
                }
            }
            "$seen $others" | Should Be '5 1'
        }
        It 'finds before the run the VM''s own rule that blocks the sharing program from everything' {
            $c = & $precheck @((& $rule 'Own block'), (& $rule 'Something else' @{ Program = 'C:\Other\other.exe' }))
            "$($c.ok) $((@($c.rules) | ForEach-Object { "$($_.name)/$($_.displayName)" }) -join ',') $(@($c.leftovers).Count) $(@($c.firewall).Count) $($c.error)".Trim() | Should Be 'True Own block/Own block 0 0'
            $c = & $precheck @((& $rule 'Own block' @{ Program = '%ProgramData%\Test App\share.exe' }))
            $c.ok | Should Be $true
            # on a Windows with only one of the two names for the dynamic-target condition
            foreach ($gone in 'DynamicTarget', 'DynamicTransport') { "$gone $((& $precheck @((& $rule 'Own block' @{ NoPort = @($gone) }))).ok)" | Should Be "$gone True" }
        }
        It 'does not take an installer test''s own rule, or a narrowed, turned off or other rule, for the VM''s own' {
            $guard = & $rule 'LifecycleGuard-Out' @{ RemoteAddress = @('0.0.0.0-198.51.100.9', '198.51.100.11-255.255.255.255') }
            $narrow = @(
                (& $rule 'LifecycleGuard-Out'),
                (& $rule 'Off' @{ Enabled = 'False' }), (& $rule 'In' @{ Direction = 'Inbound' }), (& $rule 'Allow' @{ Action = 'Allow' }),
                (& $rule 'One address' @{ RemoteAddress = @('203.0.113.7') }), (& $rule 'Local' @{ LocalAddress = @('10.0.0.2') }),
                (& $rule 'One adapter' @{ InterfaceAlias = @('Ethernet') }), (& $rule 'TCP only' @{ Protocol = 'TCP' }),
                (& $rule 'Wired only' @{ InterfaceType = 'Wired' }), (& $rule 'Private only' @{ Profile = 'Private' }),
                (& $rule 'Other program' @{ Program = 'C:\ProgramData\Test App\share2.exe' }),
                (& $rule 'One service' @{ Service = 'TestAppSvc' }), (& $rule 'One package' @{ Package = 'S-1-15-2-1-2-3-4-5-6-7' }),
                (& $rule 'One owner' @{ Owner = 'S-1-5-21-1-2-3-1001' }), (& $rule 'One user' @{ LocalUser = 'O:LSD:(A;;CC;;;S-1-5-21-1-2-3-1001)' }),
                (& $rule 'One remote user' @{ RemoteUser = 'O:LSD:(A;;CC;;;S-1-5-21-1-2-3-1002)' }),
                (& $rule 'One remote machine' @{ RemoteMachine = 'O:LSD:(A;;CC;;;S-1-5-21-1-2-3-1003)' }),
                (& $rule 'One platform' @{ Platform = @('10.0+') }), (& $rule 'One app container' @{ PolicyAppId = 'TestApp.Policy' }),
                (& $rule 'One package family' @{ PackageFamilyName = 'TestApp_8wekyb3d8bbwe' }),
                (& $rule 'One keyword' @{ RemoteDynamicKeywordAddresses = @('{0c6b1a52-3c61-4f2e-9d6d-1a2b3c4d5e6f}') }),
                (& $rule 'One local port' @{ Protocol = 'TCP'; LocalPort = '49152' }), (& $rule 'One remote port' @{ RemotePort = '443' }),
                (& $rule 'One ICMP type' @{ IcmpType = '8' }), (& $rule 'Nearby apps' @{ DynamicTarget = 'ProximityApps' }),
                (& $rule 'Nearby apps, old name' @{ DynamicTransport = 'ProximityApps' }),
                (& $rule 'Authenticated only' @{ Authentication = 'Required' }), (& $rule 'Encrypted only' @{ Encryption = 'Required' }))
            foreach ($r in @($guard) + $narrow) {
                $c = & $precheck @($r)
                "$($r.Name) $($c.ok) $(@($c.rules).Count)" | Should Be "$($r.Name) False 0"
            }
        }
        It 'refuses a VM with an earlier installer test''s rules left in it, even beside its own' {
            $c = & $precheck @((& $rule 'Own block'), (& $rule 'LifecycleGuard-In' @{ Direction = 'Inbound'; Program = 'C:\Other\other.exe' }))
            "$($c.ok) $($c.leftovers -join ',')" | Should Be 'False LifecycleGuard-In'
        }
        It 'refuses a VM whose firewall would not hold its own rule' {
            $c = & $precheck @((& $rule 'Own block')) $false $false 'Public'
            "$($c.ok) $($c.firewall -join '; ')" | Should Be 'False firewall profile Public is off'
            $c = & $precheck @((& $rule 'Own block')) $false $false '' $true
            "$($c.ok) $($c.firewall -join '; ')" | Should Be 'False the Windows Defender Firewall service is not running'
            $c = & $precheck @((& $rule 'Own block'), (& $rule 'Lets through' @{ Action = 'Allow'; Program = 'C:\Other\other.exe'; DisplayName = 'Lets through'; OverrideBlockRules = 'True' }))
            "$($c.ok) $($c.firewall -join '; ')" | Should Be 'False rules override block rules: Lets through'
            # one turned off does not
            $c = & $precheck @((& $rule 'Own block'), (& $rule 'Lets through' @{ Action = 'Allow'; Enabled = 'False'; Program = 'C:\Other\other.exe'; OverrideBlockRules = 'True' }))
            "$($c.ok) $(@($c.firewall).Count)" | Should Be 'True 0'
            $c = & $precheck @((& $rule 'Own block')) $false $false '' $false $true
            "$($c.ok) $($c.error)" | Should Be "False Cannot find any service with service name 'MpsSvc'."
            # a profile that leaves interfaces out applies none of its rules to them
            $c = & $precheck @((& $rule 'Own block')) $false $false '' $false $false $null @{ Public = @('Ethernet', 'Wi-Fi') }
            "$($c.ok) $($c.firewall -join '; ')" | Should Be 'False firewall profile Public is off for Ethernet, Wi-Fi'
            foreach ($store in 'PersistentStore', 'RSOP') {
                $c = & $precheck @((& $rule 'Own block')) $false $false '' $false $false $null @{ "$store/Public" = @('Ethernet') }
                "$store $($c.ok) $($c.firewall -join '; ')" | Should Be "$store False firewall profile Public is off for Ethernet"
            }
            $c = & $precheck @((& $rule 'Own block')) $false $false '' $false $false $null @{ Private = @('NotConfigured'); Public = @('', $null) }
            "$($c.ok) $(@($c.firewall).Count)" | Should Be 'True 0'
        }
        It 'refuses a VM whose firewall rules could not be read' {
            $c = & $precheck @((& $rule 'Own block')) $true $false
            "$($c.ok) $($c.error)" | Should Be 'False Access is denied'
            $c = & $precheck @((& $rule 'Own block')) $false $true
            "$($c.ok) $($c.error)" | Should Be 'False Access is denied'
        }
        It 'still sets sharing up only behind the same rule as before, and writes what it found before the run for the judge' {
            $g = Get-Content -LiteralPath $guest -Raw -Encoding UTF8
            $g | Should Match "try \{ \`$found = @\(@\(Get-AllBlockRules \`$block\) \| ForEach-Object \{ \[string\]\`$_\.DisplayName \}\) \} catch \{ \`$err = \`$_\.Exception\.Message \}"
            $g | Should Match "Save-Json 'sharing-precheck\.json' \(\[pscustomobject\]@\{ computer = \`$env:COMPUTERNAME; time = \(Get-Date\)\.ToString\('o'\); program = \`$c\.program; ok = \`$c\.ok; rules = \`$c\.rules; leftovers = \`$c\.leftovers; firewall = \`$c\.firewall; error = \`$c\.error \}\)"
            # and the firewall is read again just before sharing is set up: the same steps, with the firewall holding the rule and not
            $clause = $ast.Find({ param($n) $n -is [Management.Automation.Language.SwitchStatementAst] -and @($n.Clauses | Where-Object { $_.Item1.Extent.Text -eq "'sharing-guard'" }).Count }, $true).Clauses | Where-Object { $_.Item1.Extent.Text -eq "'sharing-guard'" }
            $now = [scriptblock]::Create("param(`$rules, `$profileOff, `$skipIf, `$failStore)`n`$script:profileOff = `$profileOff; `$script:skipIf = `$skipIf; `$script:failStore = `$failStore; `$Step = 'S'; `$config = [pscustomobject]@{ sharing = [pscustomobject]@{ block = 'C:\ProgramData\Test App\share.exe' } }`n" + $firewall + "`nfunction Save-Json(`$n, `$o) { `$script:saved = `$o }`n" + (& $guestFn 'Test-BlocksEverything') + "`n" + (& $guestFn 'Get-AllBlockRules') + "`n" + (& $guestFn 'Get-FirewallProblem') + "`n[void](& " + $clause.Item2.Extent.Text + ")`n`$script:saved")
            $own = & $rule 'Own block'
            $c = & $now @($own); "$($c.ok) $(@($c.firewall).Count) $($c.error)" | Should Be 'True 0 '
            $c = & $now @($own) 'Public'; "$($c.ok) $($c.firewall -join '; ')" | Should Be 'False firewall profile Public is off'
            $c = & $now @($own) '' @{ 'PersistentStore/Private' = @('Wi-Fi') }; "$($c.ok) $($c.firewall -join '; ')" | Should Be 'False firewall profile Private is off for Wi-Fi'
            $c = & $now @($own) '' $null 'ActiveStore'; "$($c.ok) $($c.error)" | Should Be 'False Access is denied'
            (& $now @()).ok | Should Be $false
            # a guard rule that is not narrowed still counts for setting up (it blocks everything), as it did
            $sb = [scriptblock]::Create("param(`$rules)`n" + $firewall + "`n" + (& $guestFn 'Test-BlocksEverything') + "`n" + (& $guestFn 'Get-AllBlockRules') + "`n@(Get-AllBlockRules 'C:\ProgramData\Test App\share.exe' | ForEach-Object { `$_.Name }) -join ','")
            (& $sb @((& $rule 'LifecycleGuard-Out'), (& $rule 'Own block'), (& $rule 'Off' @{ Enabled = 'False' }))) | Should Be 'LifecycleGuard-Out,Own block'
        }
        $runnerAst = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errs)
        It 'checks every VM before any step and stops the run, with every VM let go, when one is refused' {
            $r = Get-Content -LiteralPath $runner -Raw -Encoding UTF8
            $r | Should Match "Invoke-Guest \`$machine \`$drive 'sys' 'sharing-precheck' 'sharing-precheck' '' 120\)"
            $r | Should Match "\`$why = try \{\s+\[void\]\(Invoke-Guest \`$machine \`$drive 'sys' 'sharing-precheck' 'sharing-precheck' '' 120\)\s+Get-LifecycleSharingPrecheckProblem \(Read-GuestJson \`$drive 'sharing-precheck\.json'\) \(\[string\]\`$name\)\s+\} catch \{ `"the check before the run could not be made: \`$\(\`$_\.Exception\.Message\)`" \}\s+if \(\`$why\) \{ \`$refused \+= `"\`$\{name\}: \`$why`""
            $r | Should Match "(?s)if \(\`$refused\.Count\) \{\s+foreach \(\`$box in \`$ready\) \{ Close-Vm \`$box \}.*?Stop-Run \("
            # the steps come only after the check of every VM
            $r.IndexOf('if ($refused.Count)') | Should BeLessThan $r.IndexOf('foreach ($st in $plan)')
            $r.IndexOf("'sharing-precheck' 'sharing-precheck'") | Should BeLessThan $r.IndexOf('if ($refused.Count)')
        }
        It 'keeps the drop drive Connect-Drop makes for the rest of the run' {
            $fn = $runnerAst.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Connect-Drop' }, $true).Extent.Text
            $base = Join-Path ([IO.Path]::GetTempPath()) ('sgc-drop-' + [guid]::NewGuid().ToString('N'))
            New-Item -ItemType Directory -Force -Path (Join-Path $base 'drop') | Out-Null
            try {
                & ([scriptblock]::Create($fn + "`nConnect-Drop ([pscustomobject]@{ address = '?\$base'; vmName = 'none' }) 'SGCDROPTEST' `$null `$false"))
                (Get-PSDrive -Name SGCDROPTEST -ErrorAction SilentlyContinue).Root | Should Be "\\?\$base\drop"
            }
            finally { Remove-PSDrive -Name SGCDROPTEST -Scope Script -ErrorAction SilentlyContinue; Remove-Item -LiteralPath $base -Recurse -Force }
            # every drive the runner makes outlives the function that makes it
            foreach ($c in @($runnerAst.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'New-PSDrive' }, $true))) { $c.Extent.Text | Should Match ' -Scope (Script|Global) ' }
        }
        It 'puts a VM back to a checkpoint only when the list names one' {
            $calls = @($runnerAst.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -in @('Restore-VMCheckpoint', 'Restore-VMSnapshot', 'Stop-VM', 'Start-VM') }, $true))
            $calls.Count | Should Be 3
            foreach ($c in $calls) {
                $p = $c.Parent; while ($p -and -not ($p -is [Management.Automation.Language.FunctionDefinitionAst])) { $p = $p.Parent }
                "$($c.GetCommandName()) in $($p.Name)" | Should Match ' in (Restore-TestCheckpoint|Connect-Drop)$'
            }
            # Start-VM only after a restore
            ($runnerAst.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Connect-Drop' }, $true).Extent.Text) | Should Match "if \(\`$Restored -and \[string\]\(Get-VM"
            $uses = @($runnerAst.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Restore-TestCheckpoint' }, $true))
            $uses.Count | Should Be 3
            foreach ($u in $uses) {
                $p = $u.Parent; $guarded = $false
                while ($p) { if ($p -is [Management.Automation.Language.IfStatementAst] -and ($p.Clauses | Where-Object { $_.Item1.Extent.Text -match '^(Test-HasCheckpoint \$machine|\$restored)$' })) { $guarded = $true; break }; $p = $p.Parent }
                "$($u.Extent.StartLineNumber) $guarded" | Should Be "$($u.Extent.StartLineNumber) True"
            }
            $sb = [scriptblock]::Create("param(`$m)`n" + ($runnerAst.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-HasCheckpoint' }, $true).Extent.Text) + "`nTest-HasCheckpoint `$m")
            (& $sb ([pscustomobject]@{ name = 'VM11' })) | Should Be $false
            (& $sb ([pscustomobject]@{ name = 'VM11'; checkpoint = $null })) | Should Be $false
            (& $sb ([pscustomobject]@{ name = 'VM11'; checkpoint = 'clean' })) | Should Be $true
        }
        It 'puts a VM back to its checkpoint only when no run can be using it, and refuses whenever that cannot be seen' {
            $f = @('Get-RestoreRefusal' | ForEach-Object { $n = $_; $runnerAst.Find({ param($x) $x -is [Management.Automation.Language.FunctionDefinitionAst] -and $x.Name -eq $n }, $true).Extent.Text }) -join "`n"
            $sb = [scriptblock]::Create("param(`$s, `$r)`n$f`nGet-RestoreRefusal `$s `$r")
            $free = { $false }; $held = { $true }; $broken = { throw 'The network path was not found' }
            (& $sb 'Off' $broken) | Should Be ''
            (& $sb 'Running' $free) | Should Be ''
            (& $sb 'Running' $held) | Should Be 'it is in use by another run (its drop share has lifecycle.lock)'
            (& $sb 'Running' $broken) | Should Be 'its drop share could not be read to see whether another run is using it (The network path was not found): if no run is using it, turn it off and run again'
            (& $sb 'Running' { }) | Should Match '^its drop share could not be read'
            (& $sb 'Running' { 'yes' }) | Should Match '^its drop share could not be read'
            foreach ($s in @('Saved', 'Paused', 'Starting', 'Stopping', '')) {
                (& $sb $s $free) | Should Be "it is $s, so whether another run is using it cannot be seen: if no run is using it, turn it off and run again"
            }
            # the PC's own lock comes first, then the refusal, then the restore, in the loop over the VMs
            $r = Get-Content -LiteralPath $runner -Raw
            $at = $r.IndexOf("Restore-TestCheckpoint `$machine 'Before the run'")
            $at | Should BeGreaterThan 0
            $r.IndexOf('if (-not (Enter-VmLock $machine)) {') | Should BeLessThan $r.IndexOf('$no = Get-RestoreRefusal')
            $r.IndexOf('$no = Get-RestoreRefusal') | Should BeLessThan $r.IndexOf('if ($no) { throw')
            $r.IndexOf('if ($no) { throw') | Should BeLessThan $at
            $r.IndexOf('if (-not (Enter-VmLock $machine)) {') | Should BeGreaterThan 0
            # a VM with nothing to lock by is told so, not that another run has it
            $r | Should Match "if \(-not @\(Get-VmLockKey \`$machine\)\.Count\) \{ throw [^\r\n]*neither a Hyper-V name \(vmName\) nor an address'\) \}\s+if \(-not \(Enter-VmLock \`$machine\)\)"
            # every way out lets go of the PC's locks
            foreach ($way in @('function Stop-Run', 'trap {')) { ($r.Substring($r.IndexOf($way), 120)) | Should Match 'Exit-VmLocks;' }
            # and however the loops over the VMs end, Ctrl+C included, a finally lets go of them
            $loops = @($runnerAst.FindAll({ param($x) $x -is [Management.Automation.Language.ForEachStatementAst] -and $x.Variable.VariablePath.UserPath -in 'name', 'box' -and $x.Condition.Extent.Text -in '$toRun', '$ready' -and $x.Body.Statements.Count -gt 3 }, $true))
            @($loops | ForEach-Object { $_.Condition.Extent.Text }) -join ' ' | Should Be '$toRun $ready'
            foreach ($l in $loops) {
                $try = $l.Parent.Parent
                $try -is [Management.Automation.Language.TryStatementAst] | Should Be $true
                $try.Finally.Extent.Text | Should Match '^\{\s*Exit-VmLocks\s*\}$'
            }
            $r | Should Match '\}\r?\n\$runInfo\.finished'
        }
        It 'keeps each VM it runs as an object, never under the name of one of its typed parameters' {
            # PowerShell names ignore case and a typed parameter keeps its type: a $vm here would be made a [string[]] like -Vm
            $typed = @($runnerAst.ParamBlock.Parameters | Where-Object { $_.StaticType -ne [object] } | ForEach-Object { $_.Name.VariablePath.UserPath.ToLowerInvariant() })
            $typed -contains 'vm' | Should Be $true
            $outside = { param($n) $p = $n.Parent; while ($p) { if ($p -is [Management.Automation.Language.FunctionDefinitionAst] -or $p -is [Management.Automation.Language.ScriptBlockExpressionAst]) { return $false }; $p = $p.Parent }; $true }
            $loops = @($runnerAst.FindAll({ param($n) $n -is [Management.Automation.Language.ForEachStatementAst] -and $typed -contains $n.Variable.VariablePath.UserPath.ToLowerInvariant() }, $true) | Where-Object { & $outside $_ })
            @($loops | ForEach-Object { $_.Extent.StartLineNumber }) -join ' ' | Should Be ''
            $sets = @($runnerAst.FindAll({ param($n) $n -is [Management.Automation.Language.AssignmentStatementAst] -and $n.Left -is [Management.Automation.Language.VariableExpressionAst] -and $typed -contains $n.Left.VariablePath.UserPath.ToLowerInvariant() }, $true) | Where-Object { & $outside $_ })
            # only -Vm made a clean list of names, and -ReportsDir given its default
            @($sets | ForEach-Object { $_.Left.VariablePath.UserPath }) -join ' ' | Should Be 'Vm ReportsDir'
            @($sets | Where-Object { $_.Right.Extent.Text -match '^\s*(\[(pscustomobject|ordered|hashtable)\]\s*)?@\{' }).Count | Should Be 0
            # and the loops over the VMs use one name throughout
            $r = Get-Content -LiteralPath $runner -Raw
            $r | Should Match '(?m)^        \$box = \[pscustomobject\]@\{ name = \$name;'
            $r | Should Match '(?m)^    foreach \(\$box in \$ready\) \{'
        }
        It 'lets only one run on this PC hold a VM, and lets go when that run ends' {
            $f = @('Get-VmLockKey', 'Enter-VmLock', 'Exit-VmLocks' | ForEach-Object { $n = $_; $runnerAst.Find({ param($x) $x -is [Management.Automation.Language.FunctionDefinitionAst] -and $x.Name -eq $n }, $true).Extent.Text }) -join "`n"
            $vmName = 'SgcLifecycleTest-' + [guid]::NewGuid().ToString('N')
            $probe = Join-Path $TestDrive 'vmlock.ps1'
            $go = Join-Path $TestDrive 'vmlock.go'
            $held = Join-Path $TestDrive 'vmlock.held'
            $lines = @('param([string]$Name, [string]$Held, [string]$Go)', '$script:vmLocks = New-Object System.Collections.Generic.List[object]', $f,
                'if (-not (Enter-VmLock ([pscustomobject]@{ vmName = $Name; address = ''192.0.2.10'' }))) { exit 3 }',
                'Set-Content -LiteralPath $Held -Value x',
                'while (-not (Test-Path -LiteralPath $Go)) { Start-Sleep -Milliseconds 100 }',
                'exit 0')
            Set-Content -LiteralPath $probe -Value $lines -Encoding UTF8
            $child = Start-Process powershell -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $probe, '-Name', $vmName, '-Held', $held, '-Go', $go) -PassThru -WindowStyle Hidden
            try {
                $until = (Get-Date).AddSeconds(60)
                while (-not (Test-Path -LiteralPath $held) -and (Get-Date) -lt $until -and -not $child.HasExited) { Start-Sleep -Milliseconds 100 }
                Test-Path -LiteralPath $held | Should Be $true
                . ([scriptblock]::Create($f))
                $script:vmLocks = New-Object System.Collections.Generic.List[object]
                # the same VM, by another spelling of its name, is held
                (Enter-VmLock ([pscustomobject]@{ vmName = $vmName.ToUpperInvariant(); address = '192.0.2.11' })) | Should Be $false
                $script:vmLocks.Count | Should Be 0
                # nor is it free by its address, under another name or none: every key a VM has is taken, all or none
                (Enter-VmLock ([pscustomobject]@{ vmName = "$vmName-alias"; address = '192.0.2.10' })) | Should Be $false
                (Enter-VmLock ([pscustomobject]@{ address = '192.0.2.10' })) | Should Be $false
                $script:vmLocks.Count | Should Be 0
                # and a VM with neither is never taken
                (Enter-VmLock ([pscustomobject]@{ vmName = ''; address = '' })) | Should Be $false
                # another VM is not held
                (Enter-VmLock ([pscustomobject]@{ vmName = "$vmName-other"; address = '192.0.2.13' })) | Should Be $true
                $script:vmLocks.Count | Should Be 2
                # nor taken twice by the run that holds it, though a mutex lets its own thread take it again
                (Enter-VmLock ([pscustomobject]@{ vmName = "$vmName-OTHER"; address = '192.0.2.12' })) | Should Be $false
                (Enter-VmLock ([pscustomobject]@{ vmName = "$vmName-third"; address = '192.0.2.13' })) | Should Be $false
                $script:vmLocks.Count | Should Be 2
                Exit-VmLocks
                $script:vmLocks.Count | Should Be 0
                Set-Content -LiteralPath $go -Value x
                $child.WaitForExit(60000) | Should Be $true
                $child.ExitCode | Should Be 0
                # once that run has ended, the VM is free again
                (Enter-VmLock ([pscustomobject]@{ vmName = $vmName; address = '192.0.2.10' })) | Should Be $true
                Exit-VmLocks
            } finally {
                if (-not $child.HasExited) { $child.Kill() }
            }
        }
        $sharing = Join-Path (Split-Path -Parent $module) 'lifecycle\Lifecycle-Sharing.ps1'
        $shareAst = [Management.Automation.Language.Parser]::ParseFile($sharing, [ref]$tokens, [ref]$errs)
        It 'parses the sharing proof script' {
            @($errs).Count | Should Be 0
        }
        It 'hides every address the sharing proof would otherwise write, and leaves times alone' {
            $fn = $shareAst.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Hide-Address' }, $true)
            $fn | Should Not BeNullOrEmpty
            $sb = [scriptblock]::Create("param(`$t)`n" + $fn.Extent.Text + "`nHide-Address `$t")
            foreach ($a in @('203.0.113.7', '192.168.1.20', '2001:db8:0:0:0:0:0:1', '2001:db8::1', 'fe80::1c2d:3e4f')) {
                (& $sb "from $a port 443") | Should Be 'from [address] port 443'
            }
            (& $sb 'at 12:34:56 it connected') | Should Be 'at 12:34:56 it connected'
        }
        $fnText = { param($name) $shareAst.Find({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name }, $true).Extent.Text }
        It 'counts as the sharing program only what runs from the path the rules are on' {
            $sb = [scriptblock]::Create("param(`$p, `$path)`n" + (& $fnText 'Get-AtProgram') + "`n@(Get-AtProgram `$p `$path).Count")
            $at = 'C:\ProgramData\Test App\share.exe'
            $processes = @(
                [pscustomobject]@{ Path = $at }, [pscustomobject]@{ Path = $at.ToUpperInvariant() },
                [pscustomobject]@{ Path = 'C:\Program Files\Test App\share.exe' }, [pscustomobject]@{ Path = $null })
            (& $sb $processes $at) | Should Be 2
            (& $sb @() $at) | Should Be 0
        }
        It 'judges the VM''s own block rules in the sharing proof as the check before the run does' {
            (& $fnText 'Test-BlocksEverything') | Should Be (& $guestFn 'Test-BlocksEverything')
            $sb = [scriptblock]::Create("param(`$rules, `$skipIf)`n`$script:skipIf = `$skipIf`n`$program = 'C:\ProgramData\Test App\share.exe'; `$ruleOut = 'LifecycleGuard-Out'; `$ruleIn = 'LifecycleGuard-In'`n" + $firewall + "`n" + (& $fnText 'Test-BlocksEverything') + "`n" + (& $fnText 'Get-ProgramRules') + "`n" + (& $fnText 'Get-AllBlocks') + "`n@(Get-AllBlocks | ForEach-Object { `$_.Name }) -join ','")
            $own = @((& $rule 'Own block'), (& $rule 'Own, off' @{ Enabled = 'False' }), (& $rule 'LifecycleGuard-Out'))
            (& $sb $own) | Should Be 'Own block,Own, off'
            foreach ($n in @(
                    (& $rule 'One service' @{ Service = 'TestAppSvc' }), (& $rule 'One package' @{ Package = 'S-1-15-2-1-2-3-4-5-6-7' }),
                    (& $rule 'One owner' @{ Owner = 'S-1-5-21-1-2-3-1001' }), (& $rule 'One user' @{ LocalUser = 'O:LSD:(A;;CC;;;S-1-5-21-1-2-3-1001)' }),
                    (& $rule 'One remote port' @{ RemotePort = '443' }), (& $rule 'One platform' @{ Platform = @('10.0+') }),
                    (& $rule 'Encrypted only' @{ Encryption = 'Required' }))) {
                "$($n.Name) $(& $sb @($n))" | Should Be "$($n.Name) "
            }
        }
        It 'says the block is on again, and starts sharing''s services, only when the firewall holds it' {
            $sharing = [Management.Automation.Language.Parser]::ParseFile((Join-Path (Split-Path -Parent $guest) 'Lifecycle-Sharing.ps1'), [ref]$null, [ref]$null)
            $off = @($sharing.FindAll({ param($n) $n -is [Management.Automation.Language.SwitchStatementAst] }, $true) | ForEach-Object { $_.Clauses } | Where-Object { $_.Item1.Extent.Text -eq "'sharing-off'" })[0].Item2.Extent.Text
            $fns = @('Test-BlocksEverything', 'Get-ProgramRules', 'Get-AllBlocks', 'Get-FirewallProblem', 'Get-BlockProblem' | ForEach-Object { & $fnText $_ }) -join "`n"
            $sb = [scriptblock]::Create(@'
param($rules, $profileOff, $failStore, $policy)
$script:profileOff = $profileOff; $script:failStore = $failStore; $script:policy = $policy
$program = 'C:\ProgramData\Test App\share.exe'; $ruleOut = 'LifecycleGuard-Out'; $ruleIn = 'LifecycleGuard-In'; $services = @('TestShare'); $Step = 'S'; $warpCli = 'none'
$script:did = New-Object System.Collections.Generic.List[string]
'@ + "`n" + $firewall + "`n" + $fns + "`n" + @'
function Get-Now { 'now' }; function Stop-App { $true }; function Stop-Sharing { $true }; function Hide-Address($t) { $t }
function Get-RunState { [pscustomobject]@{ disabledBlocks = @('Own block'); warpInstalledByRun = $false; warpConnectedByRun = $false; msi = '' } }
function Enable-NetFirewallRule { }; function Remove-NetFirewallRule([string]$Name) { $script:did.Add("removed $Name") }
function Start-Service([string]$Name) { $script:did.Add("started $Name") }
function Save-Json($n, $o) { $script:saved = $o }
'@ + "`n[void](& " + $off + ")`n`"`$(`$script:saved.ok) `$(`$script:saved.blockOn) [`$(`$script:did -join ', ')] `$(`$script:saved.errors -join '; ')`"")
            $own = & $rule 'Own block'
            (& $sb @($own)) | Should Be 'True True [removed LifecycleGuard-Out, removed LifecycleGuard-In, started TestShare] '
            (& $sb @($own) 'Public') | Should Be 'False False [] firewall profile Public is off'
            (& $sb @($own) '' 'ActiveStore') | Should Be 'False False [] whether the sharing program is blocked again could not be read: Access is denied'
            (& $sb @((& $rule 'Own block' @{ Enabled = 'False' }))) | Should Be 'False False [] no rule blocks the sharing program from everything again'
            # a rule Group Policy keeps from applying is not in force
            (& $sb @($own) '' '' @{ noLocal = $true }) | Should Be 'False False [] no rule blocks the sharing program from everything again'
            # nor where the rule is listed still but its profile takes only Group Policy's rules
            (& $sb @($own) '' '' @{ noLocalProfile = 'Public' }) | Should Be "False False [] firewall profile Public leaves out the PC's own rules"
            # the network proof ends on the same check
            (& $fnText 'Get-BlockProblem') | Should Not BeNullOrEmpty
            $sharing.Extent.Text | Should Match '\$O\.blockPutBack = -not @\(Get-BlockProblem\)\.Count'
        }
        It 'refuses in the sharing proof a profile that leaves interfaces out' {
            (& $fnText 'Get-FirewallProblem') | Should Be (& $guestFn 'Get-FirewallProblem')
            $p = (& $fnText 'Get-FirewallProblem') + "`n" + (& $fnText 'Get-RuleProblem')
            $sb = [scriptblock]::Create("param(`$skipIf)`n`$script:skipIf = `$skipIf; `$script:policy = `$null`n`$rules = @()`n" + $firewall + "`nfunction Get-MustBlock { @() }`nfunction Get-NetFirewallRule { }`n" + $p + "`n@(Get-RuleProblem | Where-Object { `$_ -like 'firewall profile*' }) -join '; '")
            (& $sb @{ Private = @('Ethernet') }) | Should Be 'firewall profile Private is off for Ethernet'
            (& $sb @{ 'PersistentStore/Private' = @('Ethernet') }) | Should Be 'firewall profile Private is off for Ethernet'
            (& $sb @{}) | Should Be ''
        }
        It 'takes away every folder it made for the proof program, and none that was there or holds a file' {
            $sb = [scriptblock]::Create("param(`$path, `$keep)`n" + (& $fnText 'Get-FirstMissingFolder') + "`n" + (& $fnText 'Remove-MadeFolder') + @'

$made = Get-FirstMissingFolder $path
New-Item -ItemType Directory -Force -Path (Split-Path $path) | Out-Null
if ($keep) { Set-Content -LiteralPath (Join-Path (Split-Path $path) 'kept.txt') -Value 'x' }
Remove-MadeFolder $made
$made
'@)
            $there = Join-Path $base 'made'
            New-Item -ItemType Directory -Force -Path $there | Out-Null
            (& $sb (Join-Path $there 'a\b\share.exe') $false) | Should Be (Join-Path $there 'a')
            Test-Path -LiteralPath (Join-Path $there 'a') | Should Be $false
            Test-Path -LiteralPath $there | Should Be $true
            (& $sb (Join-Path $there 'share.exe') $false) | Should Be ''
            Test-Path -LiteralPath $there | Should Be $true
            (& $sb (Join-Path $there 'c\share.exe') $true) | Should Be (Join-Path $there 'c')
            Test-Path -LiteralPath (Join-Path $there 'c\kept.txt') | Should Be $true
        }
        It 'compiles the proof program the sharing proof runs' {
            $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
            $o = @(& $csc /nologo /target:exe "/out:$(Join-Path $base 'probe.exe')" (Join-Path (Split-Path -Parent $module) 'lifecycle\Probe.cs') 2>&1)
            "$LASTEXITCODE $($o -join ' ')".Trim() | Should Be '0'
        }
    }

    Describe 'The download of the previous release' {
        . (Join-Path (Split-Path -Parent $module) 'lifecycle\Get-PreviousRelease.ps1')
        $cache = Join-Path $base 'cache'
        $source = New-TestInstaller (New-Item -ItemType Directory -Force -Path (Join-Path $base 'download')).FullName 'release.exe' 'the previous release'
        $sha = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        $good = { param($Url, $OutFile) $script:fetched++; Copy-Item -LiteralPath $source -Destination $OutFile }
        $bad = { param($Url, $OutFile) [IO.File]::WriteAllText($OutFile, 'something else') }
        $of = { param($Sha, $Url = 'https://example.com/files/release.exe', $Kind = 'exe') [pscustomobject]@{ sha256 = $Sha; url = $Url; kind = $Kind } }
        $files = { @(Get-ChildItem -LiteralPath $cache -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) -join ' ' }
        BeforeEach { $script:fetched = 0; if (Test-Path -LiteralPath $cache) { Remove-Item -LiteralPath $cache -Recurse -Force } }
        It 'keeps it under the name the tool gives, whatever the address ends with, and downloads it once' {
            foreach ($url in @('https://example.com/a/release.exe', 'https://example.com/a/..%5C..%5C..%5Cevil.exe', 'https://example.com/', 'https://example.com/a/CON')) {
                (Get-PreviousRelease (& $of $sha.ToLowerInvariant() $url) $cache $good) | Should Be (Join-Path $cache "$sha\previous.exe")
            }
            $script:fetched | Should Be 1
            (& $files) | Should Be 'previous.exe'
        }
        It 'deletes a download whose SHA-256 is not the one named' {
            { Get-PreviousRelease (& $of $sha) $cache $bad } | Should Throw 'and was deleted'
            (& $files) | Should Be ''
        }
        It 'leaves nothing behind when the download fails' {
            { Get-PreviousRelease (& $of $sha) $cache { param($Url, $OutFile) [IO.File]::WriteAllText($OutFile, 'half'); throw 'the connection was lost' } } | Should Throw 'the connection was lost'
            (& $files) | Should Be ''
        }
        It 'downloads it again when the kept copy was changed' {
            $path = Get-PreviousRelease (& $of $sha) $cache $good
            [IO.File]::WriteAllText($path, 'changed')
            (Get-FileHash -LiteralPath (Get-PreviousRelease (& $of $sha) $cache $good) -Algorithm SHA256).Hash | Should Be $sha
            $script:fetched | Should Be 2
        }
        It 'refuses a SHA-256, kind or address that is not one, before any folder is made' {
            foreach ($b in @((& $of ''), (& $of $sha.Substring(1)), (& $of "..\..\$sha"), (& $of ($sha + "`n")), (& $of ('Z' * 64)))) { { Get-PreviousRelease $b $cache $good } | Should Throw 'previous.sha256' }
            foreach ($k in @('', 'zip', '..\x', 'EXE')) { { Get-PreviousRelease (& $of $sha 'https://example.com/r.exe' $k) $cache $good } | Should Throw 'previous.kind' }
            foreach ($u in @('', 'http://example.com/r.exe', 'file:///C:/r.exe', 'release.exe', 'ftp://example.com/r.exe')) { { Get-PreviousRelease (& $of $sha $u) $cache $good } | Should Throw 'previous.url' }
            Test-Path -LiteralPath $cache | Should Be $false
            $script:fetched | Should Be 0
        }
        It 'is how the runner gets it, and the runner refuses a bad SHA-256 before anything else' {
            $repo = Join-Path $base 'bad-previous'
            [void](New-LifecycleTestRepo $repo)
            $setup = New-TestInstaller $base 'BadPrevious.exe' 'x'
            $file = Join-Path $repo 'docs\audit\lifecycle.json'
            $c = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
            $c | Add-Member -Force -NotePropertyName previous -NotePropertyValue ([pscustomobject]@{ version = '0.1.0'; kind = 'exe'; url = 'https://example.invalid/r.exe'; sha256 = '..\..\x'; upgradeCode = '{77777777-0000-0000-0000-000000000000}'; session = 'sys' })
            [IO.File]::WriteAllText($file, ($c | ConvertTo-Json -Depth 8))
            & git -C $repo commit -qam 'bad previous'
            $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File (Join-Path (Split-Path -Parent $module) 'Invoke-InstallerLifecycle.ps1') -Repo $repo -Installer $setup 2>&1 | ForEach-Object { [string]$_ })
            $LASTEXITCODE | Should Be 2
            ($o -join ' ') | Should Match 'previous\.sha256 in docs/audit/lifecycle\.json must be a SHA-256'
        }
    }

    # how the test VMs are reached is this PC's own: the library commits an example only
    Describe 'The list of test VMs' {
        $tools = Split-Path -Parent $module
        $example = Join-Path $tools 'lifecycle\test-vms.example.json'
        $repo = Join-Path $base 'vm-list'
        [void](New-LifecycleTestRepo $repo)
        $setup = New-TestInstaller $base 'VmList.exe' 'x'
        $run = { param($List)
            $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File (Join-Path $tools 'Invoke-InstallerLifecycle.ps1') -Repo $repo -Installer $setup -VmList $List 2>&1 | ForEach-Object { [string]$_ })
            [pscustomobject]@{ Code = $LASTEXITCODE; Out = (($o -join ' ') -replace '\s+', ' ') }
        }
        It 'is looked for in the folder of the person who runs it, when no other is named' {
            $ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $tools 'Invoke-InstallerLifecycle.ps1'), [ref]$null, [ref]$null)
            $default = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'VmList' })[0].DefaultValue
            & ([scriptblock]::Create($default.Extent.Text)) | Should Be (Join-Path $HOME '.sgc-labs\test-vms.json')
        }
        It 'is never committed, only an example with made-up machines' {
            @(& git -C $tools ls-files -- 'lifecycle/test-vms.json').Count | Should Be 0
            & git -C $tools check-ignore -q --no-index 'lifecycle/test-vms.json'
            $LASTEXITCODE | Should Be 0
            $vms = @((Get-Content -LiteralPath $example -Raw -Encoding UTF8 | ConvertFrom-Json).vms)
            $vms.Count | Should BeGreaterThan 0
            foreach ($v in $vms) {
                $v.address | Should Match '^192\.0\.2\.\d+$'   # the range kept for examples (RFC 5737)
                $v.name | Should Match '^TESTVM'
                foreach ($p in 'vmName', 'windows', 'user', 'credentialFile') { [string]$v.$p | Should Not BeNullOrEmpty }
            }
        }
        It 'must be there before a run starts' {
            $r = & $run (Join-Path $base 'no-such-list.json')
            $r.Code | Should Be 2
            $r.Out | Should Match 'There is no list of test VMs at .*no-such-list\.json: copy tools/lifecycle/test-vms\.example\.json there'
        }
        It 'is the only place a VM is looked up' {
            $r = & $run $example
            $r.Code | Should Be 2
            $r.Out | Should Match 'VM1[01] is not a test VM in .*test-vms\.example\.json'
        }
        $listOf = { param([string]$File, [hashtable]$Extra)
            $vms = foreach ($n in 'VM11', 'VM10') {
                $v = [ordered]@{ name = $n; windows = $n.Substring(2); address = "192.0.2.$($n.Substring(2))"; user = "$n\Tester"; credentialFile = (Join-Path $base 'no-such-credential.clixml') }
                if ($n -eq 'VM11') { foreach ($k in $Extra.Keys) { $v[$k] = $Extra[$k] } }
                $v
            }
            $path = Join-Path $base $File
            [IO.File]::WriteAllText($path, ([ordered]@{ vms = @($vms) } | ConvertTo-Json -Depth 4))
            $path
        }
        $evidenceMade = { @(Get-ChildItem -LiteralPath (Join-Path $repo 'docs\audit\reports') -Directory -ErrorAction SilentlyContinue).Count }
        It 'may name a checkpoint for a VM, only with its name in Hyper-V, before anything is done' {
            $r = & $run (& $listOf 'cp-novm.json' @{ checkpoint = 'clean' })
            $r.Code | Should Be 2
            $r.Out | Should Match "VM11 has no vmName in .*cp-novm\.json, needed to put it back to its checkpoint 'clean'"
            $r = & $run (& $listOf 'cp-empty.json' @{ checkpoint = ' '; vmName = 'sgc-no-such-test-vm' })
            $r.Code | Should Be 2
            $r.Out | Should Match 'VM11 names an empty checkpoint in .*cp-empty\.json'
            (& $evidenceMade) | Should Be 0
        }
        It 'does not start when Hyper-V gives no such checkpoint' {
            $r = & $run (& $listOf 'cp-missing.json' @{ checkpoint = 'clean'; vmName = 'sgc-no-such-test-vm' })
            $r.Code | Should Be 2
            $r.Out | Should Match 'Hyper-V cannot list the checkpoints of sgc-no-such-test-vm for VM11|sgc-no-such-test-vm has no checkpoint named ''clean'''
            (& $evidenceMade) | Should Be 0
        }
        It 'refuses one VM named twice, before anything is done' {
            $two = { param([string]$File, [object[]]$Vms) $p = Join-Path $base $File; [IO.File]::WriteAllText($p, ([ordered]@{ vms = $Vms } | ConvertTo-Json -Depth 4)); $p }
            $vm = { param($n, $a, $h) $v = [ordered]@{ name = $n; windows = '11'; address = $a; user = "$n\Tester"; credentialFile = (Join-Path $base 'no-such-credential.clixml') }; if ($h) { $v.vmName = $h }; $v }
            $r = & $run (& $two 'twice-hv.json' @((& $vm 'VM11' '192.0.2.11' 'sgc-same-test-vm'), (& $vm 'VM10' '192.0.2.10' 'SGC-Same-Test-VM')))
            $r.Code | Should Be 2
            $r.Out | Should Match 'VM11 and VM10 are one VM in .*twice-hv\.json \(both Hyper-V name SGC-Same-Test-VM\): name it once'
            $r = & $run (& $two 'twice-ip.json' @((& $vm 'VM11' '192.0.2.10' ''), (& $vm 'VM10' '192.0.2.10' '')))
            $r.Code | Should Be 2
            $r.Out | Should Match 'VM11 and VM10 are one VM in .*twice-ip\.json \(both address 192\.0\.2\.10\)'
            # one address, by a Hyper-V name in one entry and none (or another) in the other, is still one VM
            foreach ($h in '', 'sgc-other-test-vm') {
                $r = & $run (& $two 'twice-mixed.json' @((& $vm 'VM11' '192.0.2.10' 'sgc-same-test-vm'), (& $vm 'VM10' '192.0.2.10' $h)))
                $r.Code | Should Be 2
                $r.Out | Should Match 'VM11 and VM10 are one VM in .*twice-mixed\.json \(both address 192\.0\.2\.10\)'
            }
            $file = Join-Path $repo 'docs\audit\lifecycle.json'
            $keep = [IO.File]::ReadAllText($file)
            try {
                $c = $keep | ConvertFrom-Json
                $c.vms = @('VM11', 'VM10', 'VM11')
                [IO.File]::WriteAllText($file, ($c | ConvertTo-Json -Depth 8))
                & git -C $repo commit -qam 'one VM twice'
                $r = & $run (& $listOf 'twice-name.json' @{})
                $r.Code | Should Be 2
                $r.Out | Should Match 'VM11 is named twice in docs/audit/lifecycle\.json'
            } finally {
                [IO.File]::WriteAllText($file, $keep)
                & git -C $repo commit -qam 'each VM once'
            }
            (& $evidenceMade) | Should Be 0
        }
        It 'goes on as before for a list that names no checkpoint' {
            $r = & $run (& $listOf 'cp-none.json' @{})
            $r.Out | Should Not Match 'checkpoint'
            $r.Out | Should Match 'VM11 could not be reached'
            $r.Code | Should Be 1
        }
    }

    Describe 'Windows PowerShell 5.1 and PowerShell 7 read a record alike' {
        $pwsh = Get-Command pwsh -ErrorAction SilentlyContinue
        $repo = Join-Path $base 'pwsh'
        $commit = New-LifecycleTestRepo $repo
        $setup = New-TestInstaller $repo 'TestAppSetup.exe' 'the tested installer'
        $path = New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Finished '2026-01-01T10:30:00.0000000+10:00'
        It 'keeps the time in UTC' {
            [IO.File]::ReadAllText($path) | Should Match '"time":\s*"2026-01-01T00:30:00Z"'
        }
        It 'finds nothing wrong with it in PowerShell 7, whose ConvertFrom-Json reads times as dates' {
            if (-not $pwsh) { Set-TestInconclusive -Message 'PowerShell 7 is not installed' ; return }
            $o = @(& $pwsh.Source -NoProfile -Command "Import-Module '$module' -Force; @(Test-LifecycleRecord '$path' '$repo').Count" 2>&1 | ForEach-Object { [string]$_ })
            ($o -join ' ').Trim() | Should Be '0'
        }
    }
}
finally {
    if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue }
}
