# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Lifecycle.Tests.ps1 - Pester tests of the installer lifecycle record (sgc-labs/sgc-shared#69): tools\SgcLifecycle.psm1 judges a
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

function New-TestInstaller([string]$Dir, [string]$Name, [string]$Text) { $p = Join-Path $Dir $Name; [IO.File]::WriteAllText($p, $Text); return $p }
function Read-Record([string]$Path) { return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json) }
function Get-Step($Record, [string]$Vm, [string]$Id) { return @($Record.steps | Where-Object { $_.vm -eq $Vm -and $_.step -eq $Id })[0] }
function Reset-Reports([string]$Repo) { $d = Join-Path $Repo 'docs\audit\reports'; if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force }; New-Item -ItemType Directory -Force -Path $d | Out-Null; return $d }
function Invoke-Gate([string]$Repo, [string[]]$Installer) {
    $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File $gate -Repo $Repo -Stage Release -Installer ($Installer -join ';') 2>&1 | ForEach-Object { [string]$_ })
    return [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') }
}
# a passing release audit of the commit, so the gate goes on to the installer test
function Save-AuditRecord([string]$Repo, [string]$Commit) {
    $d = Join-Path $Repo 'docs\audit\reports'
    $r = [ordered]@{ kind = 'audit'; commit = $Commit; release = $true; clean = $true; verdict = 'PASS'; time = '2026-01-01T00:00:00Z'; report = (Join-Path $d 'audit.md') }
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
        It 'fails when the previous release was not installed first' {
            $rec = Read-Record (New-LifecycleTestEvidence -ReportsDir (Reset-Reports $repo) -Root $repo -Commit $commit -InstallerPath $setup -Break @{ '15-previous-install' = 'exit' })
            $rec.upgrade | Should Be 'fail'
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
        It 'finds no config at a commit that has none committed' {
            $empty = Join-Path $base 'empty'
            New-Item -ItemType Directory -Force -Path $empty | Out-Null
            & git -C $empty init -q -b main 2>$null
            & git -C $empty -c user.name=Test -c user.email=t -c commit.gpgsign=false commit -q --allow-empty -m 'feat: nothing' 2>$null
            $c = @(& git -C $empty rev-parse HEAD)[0].Trim()
            (Get-LifecycleCommittedConfig $empty $c) | Should Match 'is not committed at'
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
