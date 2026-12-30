# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# LifecycleTestSupport.ps1 - stand-in evidence of an installer lifecycle run, made the way the test VMs write it,
# for tests\Lifecycle.Tests.ps1 and tests\Test-PushGate.ps1. Dot-source it after importing tools\SgcLifecycle.psm1. No VM is touched.

# docs/audit/lifecycle.json for a stand-in app: two VMs, and a previous release when -Previous is given (-PreviousOpen: one the
# person opens first, which leaves a folder in their profile). -Sharing: the app sets up sharing (the phase F test). -OpenBefore:
# the jobs are also done with the app open (phases G to K); -OtherSession: with a second copy open in session 0 as well;
# -CancelUpdate: an update by the window cancelled while it runs (phase J); -KeptByQuiet: previous.userPathsKeptByQuiet, a quiet
# update leaves what the opened previous release put in the profile (needs -PreviousOpen); -UpdateOpen: the update by the window
# with the app open ends on the finished page's Open button (window.updateOpen); -WindowsFile: the app keeps its window places in
# AppData\Local\Test App\windows.json (app.windowsFile, in owns.userPaths), which a quiet removal may leave.
# -UpdateByApp: the app updates itself since 0.8.0, and the previous release's own command starts an update (previous.updateCommand).
# -Personal: a removal with administrator rights asks about the person's files afterwards (personal, the two lists of buttons).
# ConvertTo-InstallSharing turns the text of a -Sharing one into an app whose setup puts sharing on the PC (sharing.withInstall) and
# whose main window says when it has started (sharing.started).
function ConvertTo-InstallSharing([string]$Text) {
    $c = $Text | ConvertFrom-Json
    foreach ($k in @('endTitle', 'doneTitle', 'close')) { $c.sharing.PSObject.Properties.Remove($k) }
    $c.sharing.rules = @('AAction=^Start$')
    $c.sharing | Add-Member started ([pscustomobject]@{ status = 'AStatus'; before = '^Ready to start'; said = '^(Starting up|Helping )' })
    $c.sharing | Add-Member withInstall @('service=^TestShare$', 'firewall=^Test App sharing$')
    return (($c | ConvertTo-Json -Depth 6) + "`n")
}
function New-LifecycleTestConfigText([switch]$Previous, [switch]$PreviousOpen, [switch]$Sharing, [switch]$OpenBefore, [switch]$OtherSession, [switch]$CancelUpdate, [switch]$KeptByQuiet, [switch]$UpdateOpen, [switch]$WindowsFile, [switch]$UpdateByApp, [switch]$Personal, [string[]]$Vms = @('VM11', 'VM10')) {
    $c = [ordered]@{
        displayName = 'Test App'
        version = [ordered]@{ file = 'Directory.Build.props'; pattern = '<VersionPrefix>([^<]+)</VersionPrefix>' }
        vms = @($Vms)
        setupProcess = '^TestAppSetup'
        window = [ordered]@{
            install = @('APrimary=^Install$', 'ASecondary=^Close$'); repair = @('APrimary=^Repair$', 'APrimary=^Close$')
            remove = @('ADanger=^Remove', 'ASecondary=^Remove$', 'APrimary=^Close$'); update = @('APrimary=^Update$', 'APrimary=^Close$')
            removeFromApps = @('ASecondary=^Remove$', 'APrimary=^Close$')
        }
        app = [ordered]@{ program = 'C:\Program Files\Test App\TestApp.exe'; startSeconds = 5 }
        owns = [ordered]@{ paths = @('C:\Program Files\Test App'); namePattern = 'Test App'; upgradeCodes = @('{11111111-2222-3333-4444-555555555555}') }
    }
    if ($OpenBefore -or $OtherSession) {
        $c.app.openBefore = $true
        if ($OtherSession) { $c.app.otherSession = $true }
        $c.owns.processPathPattern = 'Test App'
    }
    if ($WindowsFile) {
        $c.owns.userPaths = @('AppData\Local\Test App')
        $c.app.windowsFile = 'AppData\Local\Test App\windows.json'
    }
    if ($Personal) {
        $c.window.removeThenKeep = @('ASecondary=^Remove$', 'APrimary=^Keep$')
        $c.window.removeThenDelete = @('ASecondary=^Remove$', 'ASecondary=^Delete$', 'APrimary=^Close$')
        $c.owns.userPaths = @('AppData\Local\Test App\windows.json')
        $c.personal = [ordered]@{ folder = 'AppData\Local\Test App'; files = @('settings.json', 'history.json');
            alwaysGo = @('windows.json') }
    }
    if ($CancelUpdate) { $c.window.cancelUpdate = @('APrimary=^Update$', 'working:ASecondary=^Cancel$', 'APrimary|ASecondary=^Close$') }
    if ($UpdateOpen) { $c.window.updateOpen = @('APrimary=^Update$', 'APrimary=^Open$') }
    if ($Previous) { $c.previous =[ordered]@{ version = '0.8.0'; kind = 'msi'; url = 'https://example.invalid/TestApp-0.8.0.msi'; sha256 = ('AB' * 32); upgradeCode = '{99999999-8888-7777-6666-555555555555}'; session = 'sys' } }
    if ($UpdateByApp) { $c.app.updatesItselfSince = '0.8.0'; $c.previous.updateCommand = '/startedbyapp' }
    if ($PreviousOpen) {
        if (-not $c.Contains('previous')) { throw '-PreviousOpen needs -Previous' }
        $c.previous.open = 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Test App.lnk'
        $c.previous.userPaths = @('AppData\Local\TestApp', 'AppData\Local\velopack\velopack_TestApp.log')
    }
    if ($KeptByQuiet) {
        if (-not $PreviousOpen) { throw '-KeptByQuiet needs -PreviousOpen' }
        $c.previous.userPathsKeptByQuiet = $true
    }
    if ($Sharing) {
        $c.sharing = [ordered]@{
            block = 'C:\ProgramData\Test App\share.exe'; processPattern = '^TestApp$'; rules = @('AAction=^Set up', 'ASetUp=^Set up$')
            endTitle = ': (Done|It did not finish)$'; doneTitle = ': Done$'; close = 'AClose'
            expect = @('service=^TestShare$', 'firewall=^Test App sharing$'); services = @('TestShare')
            supportLog = 'C:\Program Files\Test App\current\support\support.log'
            prove = [ordered]@{ status = 'AStatus'; ready = '^(Ready to share|Helping )'; seconds = 720 }
        }
    }
    return (($c | ConvertTo-Json -Depth 6) + "`n")
}

# The tries of a network proof that passes (lifecycle/Lifecycle-Sharing.ps1 makes them in the VM): through WARP the program at the
# sharing path is seen at WARP's address; past WARP it is blocked, while a copy no rule names gets out.
function New-LifecycleTestTries {
    $try = { param($result, $warp, $seen) [ordered]@{ time = '2026-01-01T00:19:00.0000000+00:00'; result = $result; code = ''; warp = $warp; seen = $seen; attempts = 1 } }
    return [ordered]@{
        'warpOn-ruled-tcp' = (& $try 'ok' 'on' 'through-warp')
        'warpOn-ruled-udp' = (& $try 'ok' '?' 'through-warp')
        'warpOn-ruled-tcp-bound' = (& $try 'blocked' '?' '')
        'warpOn-ruled-udp-bound' = (& $try 'timeout' '?' '')
        'warpOn-free-tcp-bound' = (& $try 'ok' 'off' 'no-warp')
        'warpOff-ruled-tcp' = (& $try 'blocked' '?' '')
        'warpOff-ruled-udp' = (& $try 'timeout' '?' '')
        'warpOff-free-tcp' = (& $try 'ok' 'off' 'no-warp')
        'warpOff-free-udp' = (& $try 'ok' '?' 'no-warp')
        'warpOnAgain-ruled-tcp' = (& $try 'ok' 'plus' 'through-warp')
    }
}

# Writes <ReportsDir>\<Stamp>-lifecycle\ as the runner would after a run of every step in every VM, then the record with
# New-LifecycleRecord. -Break: step id (for example '06-remove-window') -> 'leftover' (something stays after it), 'exit'
# (it ended with 1603), 'missing' (no file of it), 'version' (the Apps entry says another version), 'stuck' (its window stayed on
# a page no rule presses until the time limit), 'unpressed' (its window ended by itself after one button; setting up sharing: its last button was never pressed), 'undamaged' (no damage
# before a repair), 'stateerror' (the VM could not read part of its state), 'twoentries' (a second Apps entry of the app beside
# the setup's), 'oldproduct' (the previous release's product is still registered at its own version), 'hash' (the installer in
# the VM had another SHA-256), 'leftbehind' (after an update, the previous release's folder is still in a profile), 'unopened'
# (the previous release was not running after it was opened), 'nothingleft' (opening it left nothing in the profile), 'unguarded'
# (no firewall rule was seen to block the sharing program, so it was not set up), 'firewalloff' (the rule was there, a firewall profile was off), 'guarderror' (the firewall could not be read), 'guardnofirewall',
# 'guardnorule' and 'guardtext' (the check left out the firewall, named no rule, or wrote ok as text), 'failedsetup' (the app's window said setting up
# sharing did not finish), 'noservice' (sharing was said to be set up but its service is not there); with sharing, 'nolog' (the
# support log is not there), 'logleft' (it is), 'lognotlooked' (the state does not say). On the network proof, 'pastwarp' (the
# sharing program got out with WARP disconnected), 'noproof' (the VM could not make it), 'otherprogram' (it was made for another
# path), 'blocknotback' (the block was not left on). On the sharing proof, 'notletout' (sharing was not let out), 'guardfailed'
# (a check of the block failed), 'noguards', 'neverready' (the app never said it was sharing), 'nostatus', 'noservicerunning',
# 'noprocess', 'nocheckafter' (no check of the block after the app said it was sharing), 'nooff' (sharing was not seen to be
# turned off), 'leftopen' (the block was not put back after it). For the phases with the app
# open: on an opening, 'notopen' (the app was not running after it), 'noother' (no second copy ran in session 0); on the job after
# it, 'stillopen' (the copy opened before it is still running), 'otherstillopen' (the second copy is), 'restart' (it ended with 3010), 'inuse' (its Windows Installer log
# says a file was in use), 'scheduled' (its log says a restart was scheduled), 'nolog' (it left no Windows Installer log),
# 'noburnlog' (it left no setup log), 'restartrequired' (the setup's log says restart: Required), and with Restart Manager's line
# "a critical application holds file[s] in use" in its Windows Installer log: 'critical' (nothing else: no restart was needed),
# 'criticalgoon' (with the go-on line too), 'critical3010' (it ended with 3010), 'critical1903' (with Info 1903),
# 'criticalstill' (the copy opened before it is still running), 'criticalrestarted' (a copy with a new process id was running after
# it), 'criticalrequired' (the setup's log says restart: Required), 'criticalnoburn' (the setup's log has no restart lines). After an
# update: 'keptbyquiet' (every one of previous.userPaths left in a profile), 'keptextra' (those and another path),
# 'keptelsewhere' (one of them outside a profile). On the
# cancelled update, 'finished' (it finished before the cancel landed), 'gone' (the previous release is not installed after it),
# 'newentry' (it ended cancelled, but the Apps list has the new release). On a job done with the app open, when the open copies
# ended: 'lateexit' (the person's copy ended after Windows Installer removed or replaced the program),
# 'otherlate' (the copy in session 0 did), 'otherunseen' (the copy in session 0 could not be held: Access is denied), 'noexits'
# (not recorded), 'noop' (no Windows Installer line removes or replaces the program), 'pendingapp' (a file of the app is left to
# delete at the next restart), 'pendingtemp' (only a setup engine's temporary file is), 'norenames' (the renames were not read);
# with window.updateOpen or previous.updateCommand, 'notopened' (the Open button started no copy), 'oldversion' (it started another version), 'oldprogram'
# (it started the previous release's program); with previous.updateCommand, 'nocommand' (the setup was started without it) and
# 'buttonpressed' (a button moved the setup along) or 'nopressed' (the evidence says nothing of buttons). With app.windowsFile, on the step that saves it: 'notclosed' (the app's window was
# not closed), 'notsaved' (closing it saved nothing), 'oldsave' (the file is older than the opening), 'otherfile' (another file was
# saved), 'saveelsewhere' (it was saved outside C:\Users); on a removal: 'windowsleft' (the file and its folder are left in the
# profile), 'nowindowsfile' (after a quiet removal its folder is left without it), 'besidefile' (another file is left beside it),
# 'otherroot' (its folder is left in another profile too), 'windowsother' (it and its folder are left in another profile too),
# 'windowselsewhere' (the state names it outside a profile),
# 'insystem', 'inservice', 'indefault', 'inpublic' and 'outside' (it, and what the previous release leaves, are left in the profile of
# SYSTEM, of a service, the one new accounts are copied from, Public, or an account's outside C:\Users; 'openedindefault': opening the
# previous release left it in Default alone), 'noprofiles' (the state does not say which profiles were looked in), 'usersonly' (only
# those in C:\Users were),
# 'windowsnotlooked' and 'besidenotlooked' (the state does not say).
# With personal, on the step that puts the files there: 'putfailed', 'appopen', 'opennotlooked', 'onemissing' (one file is not there),
# 'nosha', 'putelsewhere' (in no person's own profile), 'nopersonal' (no word on the files) and 'unreadable'. On the removal that asks:
# 'unraised' (it had no administrator rights), 'closedthere' (the last button was pressed in the removal's own window),
# 'deletedthere' (only the middle one was), 'pressedbelow'
# (the first in one without the rights), 'norights', 'nowindows' and 'noleft' (rights, windows or setups left not noted), 'setupleft'
# (a setup still ran), 'notup' and 'notagain' (its log says the second setup did not come up, or says nothing), 'code3010', 'changed',
# 'filegone', 'filekept', 'folderkept', 'placesleft' (a file of alwaysGo stays), 'foldernotlooked', 'filenotlooked' (no word on history.json), 'otherperson' (another profile was
# looked in), 'nopersonal' and 'unreadable'.
# -Precheck, with sharing, the check of each VM before the run (sharing-precheck.json): 'ok', 'none' (no file), 'guardonly' (only
# the installer test's own rules block the sharing program), 'noown' (no rule blocks it), 'leftover' (a LifecycleGuard rule is
# left from an earlier run), 'error' (the rules could not be read), 'nolookleft' (no list of rules left by an earlier run),
# 'firewalloff' (a firewall profile is off), 'nolookfirewall' (no word on the firewall itself), 'otherpc' (made on another
# computer), 'notok' (the VM said it did not pass).
# Returns the record's path.
function New-LifecycleTestEvidence {
    param(
        [string]$ReportsDir, [string]$Root, [string]$Commit, [string]$InstallerPath,
        [hashtable]$Break = @{}, [string]$Stamp = '20260101-000000', [string]$Finished = '2026-01-01T00:30:00.0000000+00:00',
        [string[]]$OnlyVms = @(), [string]$Precheck = 'ok'
    )
    $committed = Get-LifecycleCommittedConfig $Root $Commit
    if ($committed -is [string]) { throw $committed }
    $config = $committed.Config
    $vms = @(@($config.vms) | ForEach-Object { [string]$_ } | Where-Object { -not $OnlyVms.Count -or $OnlyVms -contains $_ })
    $dir = Join-Path $ReportsDir "$Stamp-lifecycle"
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $utf8 = New-Object Text.UTF8Encoding $false
    $save = { param($path, $obj) [IO.File]::WriteAllText($path, (($obj | ConvertTo-Json -Depth 8) + "`n"), $utf8) }
    $sha = Get-LifecycleSha256 $InstallerPath
    $hasPrev = $config.PSObject.Properties.Name -contains 'previous' -and $null -ne $config.previous
    & $save (Join-Path $dir 'run.json') ([ordered]@{
            tool = 'Invoke-InstallerLifecycle'; commit = $Commit; config = $committed.Text; expectedVersion = $committed.Version
            installer = [ordered]@{ name = (Split-Path -Leaf $InstallerPath); sha256 = $sha }
            previous = $(if ($hasPrev) { [ordered]@{ name = 'TestApp-0.8.0.msi'; sha256 = [string]$config.previous.sha256 } } else { $null })
            vms = @($vms | ForEach-Object { [ordered]@{ name = $_ } }); started = '2026-01-01T00:00:00.0000000+00:00'; finished = $Finished; problems = @()
        })
    # the profiles that are no person's in C:\Users (the paths in parts: the personal-data check reads a name after C:\Users)
    $elsewhere = [ordered]@{ insystem = 'C:\WINDOWS\system32\config\systemprofile'; inservice = 'C:\WINDOWS\ServiceProfiles\LocalService'
        indefault = 'C:\Users' + '\Default'; inpublic = 'C:\Users\Public'; outside = 'D:\Profiles\<you>' }
    $i = 0
    foreach ($vm in $vms) {
        $i++
        $vd = Join-Path $dir $vm
        New-Item -ItemType Directory -Force -Path $vd | Out-Null
        & $save (Join-Path $vd 'prepare.json') ([ordered]@{ computer = $vm; windows = $(if ($i % 2) { '11' } else { '10' }); build = 22631; netFrameworkRelease = 533320 })
        if ($config.PSObject.Properties.Name -contains 'sharing' -and $null -ne $config.sharing -and $Precheck -ne 'none') {
            $pc = [ordered]@{ computer = $(if ($Precheck -eq 'otherpc') { 'ELSEWHERE' } else { $vm }); time = '2026-01-01T00:00:30.0000000+00:00'; program = [string]$config.sharing.block
                ok = ($Precheck -eq 'ok'); rules = @([ordered]@{ name = '{5d1c7f4e-0b9a-4c3e-9f1a-2b6e8d7c4a10}'; displayName = 'BLOCK test sharing' }); leftovers = @(); firewall = @(); error = '' }
            switch ($Precheck) {
                'guardonly' { $pc.rules = @([ordered]@{ name = 'LifecycleGuard-Out'; displayName = 'Installer test: kept off every adapter but WARP (out)' }) }
                'noown' { $pc.rules = @() }
                'leftover' { $pc.leftovers = @('LifecycleGuard-In') }
                'error' { $pc.error = 'Access is denied' }
                'nolookleft' { $pc.Remove('leftovers') }
                'firewalloff' { $pc.firewall = @('firewall profile Public is off') }
                'nolookfirewall' { $pc.Remove('firewall') }
            }
            & $save (Join-Path $vd 'sharing-precheck.json') $pc
        }
        foreach ($st in (Get-LifecyclePlan $config)) {
            $how = [string]$Break[$st.Id]
            if ($how -eq 'missing') { continue }
            $empty = [ordered]@{ computer = $vm; items = @(); appsEntries = @(); upgradeCodes = @(); program = $false; errors = @() }
            $state = $empty
            switch ($st.Expect) {
                'installed' { $state = [ordered]@{ computer = $vm; items = @([ordered]@{ kind = 'path'; name = 'C:\Program Files\Test App' }); appsEntries = @([ordered]@{ name = 'Test App'; version = $committed.Version; bundle = $true; systemComponent = $false }, [ordered]@{ name = 'Test App'; version = $committed.Version; bundle = $false; systemComponent = $true }); upgradeCodes = @(); program = $true; errors = @() } }
                'upgraded' { $state = [ordered]@{ computer = $vm; items = @([ordered]@{ kind = 'path'; name = 'C:\Program Files\Test App' }); appsEntries = @([ordered]@{ name = 'Test App'; version = $committed.Version; bundle = $true; systemComponent = $false }); upgradeCodes = @(); program = $true; errors = @() } }
                'shared' { $state = [ordered]@{ computer = $vm; items = @([ordered]@{ kind = 'path'; name = 'C:\Program Files\Test App' }, [ordered]@{ kind = 'service'; name = 'TestShare' }, [ordered]@{ kind = 'firewall'; name = 'Test App sharing' }); appsEntries = @(); upgradeCodes = @(); program = $true; errors = @() } }
                { $_ -in @('previous', 'opened', 'cancelled') } { $state = [ordered]@{ computer = $vm; items = @([ordered]@{ kind = 'upgradeCode'; name = [string]$config.previous.upgradeCode }); appsEntries = @(); upgradeCodes = @([ordered]@{ code = [string]$config.previous.upgradeCode; registered = $true; products = @('{77777777-0000-0000-0000-000000000000} 0.8.0') }); program = $false; errors = @() } }
            }
            $state.profiles = @('C:\Users\<you>', $elsewhere.indefault, $elsewhere.inpublic, $elsewhere.inservice, $elsewhere.insystem)
            if ($how -eq 'noprofiles') { $state.Remove('profiles') }
            if ($how -eq 'usersonly') { $state.profiles = @($state.profiles | Where-Object { $_ -like 'C:\Users*' }) }
            $opened = @(@($(if ($hasPrev -and $config.previous.PSObject.Properties.Name -contains 'userPaths') { $config.previous.userPaths })) | ForEach-Object { "C:\Users\<you>\$_" })
            if ($st.Expect -eq 'opened' -and $how -ne 'nothingleft') { $state.previousLeft = $opened }
            if ($how -eq 'leftbehind') { $state.previousLeft = @($opened | Select-Object -First 1) }
            if ($how -eq 'keptbyquiet') { $state.previousLeft = @($opened) }
            if ($how -eq 'keptextra') { $state.previousLeft = @($opened) + @('C:\Users\<you>\AppData\Roaming\TestApp') }
            if ($elsewhere.Contains($how) -and $opened.Count) { $state.previousLeft = @("$($elsewhere[$how])\$(@($config.previous.userPaths)[0])") }
            if ($how -eq 'openedindefault') { $state.previousLeft = @($opened | ForEach-Object { $_.Replace('C:\Users\<you>', $elsewhere.indefault) }) }
            if ($how -eq 'keptelsewhere') { $state.previousLeft = @('D:\Backup\AppData\Local\TestApp') }
            if ($how -eq 'stateerror') { $state.errors = @('services: Access is denied') }
            if ($how -eq 'twoentries') { $state.appsEntries = @($state.appsEntries) + @([ordered]@{ name = 'Test App'; version = '0.8.0'; bundle = $false; systemComponent = $false }) }
            if ($how -eq 'oldproduct') { $state.upgradeCodes = @([ordered]@{ code = [string]$config.previous.upgradeCode; registered = $true; products = @('{77777777-0000-0000-0000-000000000000} 0.8.0') }) }
            if ($st.Damage -and $how -ne 'undamaged') { & $save (Join-Path $vd "$($st.Id).damage.json") ([ordered]@{ computer = $vm; time = '2026-01-01T00:10:00.0000000+00:00'; program = [string]$config.app.program; removed = $true; error = $null }) }
            if ($how -eq 'leftover') { $state.items = @([ordered]@{ kind = 'path'; name = 'C:\Program Files\Test App' }) }
            if ($config.PSObject.Properties.Name -contains 'sharing' -and $null -ne $config.sharing) {
                # whether the support log the helper writes is there (sharing.supportLog): after setting up sharing, then gone
                $state.supportLog = $st.Expect -eq 'shared'
                if ($how -eq 'nolog') { $state.supportLog = $false }
                if ($how -eq 'logleft') { $state.supportLog = $true }
                if ($how -eq 'lognotlooked') { $state.Remove('supportLog') }
            }
            if ($config.PSObject.Properties.Name -contains 'sharing' -and $config.sharing.PSObject.Properties.Name -contains 'withInstall' -and $st.Expect -in @('installed', 'upgraded')) {
                # what the setup itself puts there for sharing
                if ($how -ne 'noservice') { $state.items = @($state.items) + @([ordered]@{ kind = 'service'; name = 'TestShare' }) }
                if ($how -ne 'norule') { $state.items = @($state.items) + @([ordered]@{ kind = 'firewall'; name = 'Test App sharing' }) }
                $state.items = @($state.items) + @([ordered]@{ kind = 'sharingProcess'; name = 'share(77)' })
            }
            if ($how -eq 'shareleft') { $state.items = @([ordered]@{ kind = 'sharingProcess'; name = 'share(77)' }) }
            if ($how -eq 'version' -and @($state.appsEntries).Count) { $state.appsEntries[0].version = '0.0.1' }
            $wf = if ($config.app.PSObject.Properties.Name -contains 'windowsFile') { [string]$config.app.windowsFile } else { '' }
            if ($wf) {
                # app.windowsFile in each profile, and what is beside it: a quiet removal leaves it in its folder, as another account's would
                $mine = "C:\Users\<you>\$wf"; $root = 'C:\Users\<you>\AppData\Local\Test App'
                $state.windowsFiles = @(); $state.besideWindowsFile = @()
                $kept = $st.Expect -eq 'clean' -and $st.Action -eq 'quiet-remove'
                if (($kept -and $how -ne 'nowindowsfile') -or $how -eq 'windowsleft') { $state.windowsFiles = @($mine) }
                if ($kept -or $how -eq 'windowsleft') { $state.items = @($state.items) + @([ordered]@{ kind = 'userPath'; name = $root }) }
                if ($how -eq 'besidefile') { $state.besideWindowsFile = @("$root\cache.db") }
                if ($how -eq 'otherroot') { $state.items = @($state.items) + @([ordered]@{ kind = 'userPath'; name = 'C:\Users\<you>2\AppData\Local\Test App' }) }
                if ($how -eq 'windowselsewhere') { $state.windowsFiles = @("D:\Users\<you>\$wf") }
                if ($elsewhere.Contains($how)) {
                    $state.windowsFiles = @($state.windowsFiles) + @("$($elsewhere[$how])\$wf")
                    $state.items = @($state.items) + @([ordered]@{ kind = 'userPath'; name = "$($elsewhere[$how])\AppData\Local\Test App" })
                }
                if ($how -eq 'windowsother') {
                    $state.windowsFiles = @($state.windowsFiles) + @("C:\Users\<you>2\$wf")
                    $state.items = @($state.items) + @([ordered]@{ kind = 'userPath'; name = 'C:\Users\<you>2\AppData\Local\Test App' })
                }
                if ($how -eq 'windowsnotlooked') { $state.Remove('windowsFiles') }
                if ($how -eq 'besidenotlooked') { $state.Remove('besideWindowsFile') }
            }
            if ($st.Action -ne 'state') {
                $act = [ordered]@{ computer = $vm; step = $st.Id; action = $st.Action; exitCode = $(if ($how -eq 'exit') { 1603 } else { 0 }); timedOut = $false; seconds = 12.5 }
                if ($st.Action -in @('window-installer', 'window-apps', 'window-raised')) {
                    $rules = @(if ($st.Rules -ne 'updateByApp') { $config.window.$($st.Rules) })
                    $act.command = "`"C:\LC\TestAppSetup.exe`" $(if ($st.Rules -eq 'updateByApp' -and $how -ne 'nocommand') { "$($config.previous.updateCommand) " })/log `"C:\LC\out\$($st.Id).log`""
                    $act.pressed = @($rules | ForEach-Object { "$(($_ -split '=')[0]) '$((($_ -split '=', 2)[1]) -replace '[\^$]', '')'" })
                    if ($how -eq 'buttonpressed') { $act.pressed = @("APrimary 'Update'") }
                    if ($how -eq 'nopressed') { $act.Remove('pressed') }
                    if ($how -eq 'unpressed') { $act.pressed = @($act.pressed | Select-Object -First 1) }
                }
                if ($st.Action -in @('put-personal', 'window-raised')) {
                    # the person's files: all there before the removal, then kept as they were or gone with their folder
                    $gone = $st.Expect -eq 'deleted'
                    $owner = if ($how -eq 'otherperson') { 'C:\Users\<you>2' } elseif ($how -eq 'putelsewhere') { 'C:\Users\Public' } else {
                        'C:\Users\<you>' }
                    $noted = [ordered]@{ folder = "$owner\$($config.personal.folder)";
                        kind = $(if ($gone -and $how -ne 'folderkept') { '' } else { 'folder' }); files = @(); error = '' }
                    foreach ($name in @($config.personal.files) + @($config.personal.alwaysGo)) {
                        $there = $st.Action -eq 'put-personal' -or (-not $gone -and @($config.personal.files) -contains $name)
                        if ($how -in @('onemissing', 'filegone') -and $name -eq 'history.json') { $there = $false }
                        if (($how -eq 'filekept' -and $name -eq 'history.json') -or
                            ($how -eq 'placesleft' -and $name -eq 'windows.json')) { $there = $true }
                        $fileSha = if ($how -eq 'changed' -and
                            $name -eq 'history.json') { 'EE' * 32 } elseif ($how -eq 'nosha') { '' } else { 'DD' * 32 }
                        $noted.files += [ordered]@{ name = $name; kind = $(if ($there) { 'file' } else { '' });
                            sha256 = $(if ($there) { $fileSha } else { '' }) }
                    }
                    if ($how -eq 'foldernotlooked') { $noted.kind = $null }
                    if ($how -eq 'filenotlooked') { $noted.files = @($noted.files | Where-Object { $_.name -ne 'history.json' }) }
                    if ($how -eq 'unreadable') { $noted.error = 'Access is denied' }
                    if ($st.Action -eq 'put-personal') {
                        $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'put-personal'; made = @('history.json'); open = @();
                            error = '' }
                        if ($how -eq 'putfailed') { $act.error = 'The disk is full' }
                        if ($how -eq 'appopen') { $act.open = @('TestApp(42)') }
                        if ($how -eq 'opennotlooked') { $act.Remove('open') }
                    } else {
                        # the setup started with administrator rights (800) shows its window from a process of its own (801); 802
                        # is the second
                        $act.first = 800
                        $act.setups = @(@(800, $true), @(801, $true), @(802, $false) |
                            ForEach-Object { [ordered]@{ id = $_[0]; name = 'TestAppSetup'; raised = $_[1] } })
                        $act.pressedIn = @(801) + @(@($act.pressed) | Select-Object -Skip 1 | ForEach-Object { 802 })
                        $act.setupsLeft = @()
                        if ($how -eq 'unraised') { $act.setups[0].raised = $false }
                        if ($how -eq 'deletedthere') { $act.pressedIn[1] = 801 }
                        if ($how -eq 'closedthere') { $act.pressedIn[-1] = 801 }
                        if ($how -eq 'pressedbelow') { $act.pressedIn[0] = 802 }
                        if ($how -eq 'norights') { $act.setups = @($act.setups | Select-Object -First 2) }
                        if ($how -eq 'nowindows') { $act.Remove('pressedIn') }
                        if ($how -eq 'noleft') { $act.Remove('setupsLeft') }
                        if ($how -eq 'setupleft') { $act.setupsLeft = @('TestAppSetup(802)') }
                        if ($how -eq 'code3010') { $act.exitCode = 3010 }
                    }
                    if ($how -ne 'nopersonal') { $act.personal = $noted }
                }
                if ($how -eq 'stuck') { $act.exitCode = $null; $act.timedOut = $true; $act.seconds = 180.3; $act.window = @("   1.2s PAGE 'Test App' text 'Another version is installed. / Close' buttons 'ASecondary:Close'", ' 180.3s still running after 180 s: ended') }
                if ($st.Action -eq 'hash') { $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'hash'; installer = $(if ($how -eq 'hash') { 'CD' * 32 } else { $sha }) }; if ($hasPrev) { $act.previous = [string]$config.previous.sha256 } }
                if ($st.Action -eq 'start-app') { $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'start-app'; alive = $true; exitCode = $null; seconds = 5 } }
                if ($st.Action -eq 'set-up-sharing') {
                    $guarded = $how -notin 'unguarded', 'firewalloff'
                    & $save (Join-Path $vd "$($st.Id).guard.json") ([ordered]@{ computer = $vm; time = '2026-01-01T00:20:00.0000000+00:00'; program = [string]$config.sharing.block; ok = $(if ($how -eq 'guardtext') { 'true' } else { $guarded }); rules = @($(if ($guarded -and $how -ne 'guardnorule') { 'BLOCK test sharing' })); firewall = $(if ($how -eq 'guardnofirewall') { $null } else { , @($(if ($how -eq 'firewalloff') { 'firewall profile Public is off' })) }); error = $(if ($how -eq 'guarderror') { 'Access is denied' } else { '' }) })
                    $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'set-up-sharing'; seconds = 9.5; timedOut = $false; ended = @('TestApp(42)') }
                    if ($guarded) {
                        $act.endTitle = $(if ($how -eq 'failedsetup') { 'Test App: It did not finish' } else { 'Test App: Done' })
                        $act.pressed = @("AAction 'Set up Test App on this PC'", "ASetUp 'Set up'")
                        if ($config.sharing.PSObject.Properties.Name -contains 'started') {
                            $act.endTitle = ''; $act.pressed = @("AAction 'Start'"); $act.timedOut = $how -in 'notstarted', 'notrunning', 'nosuchservice', 'timedout'
                            $act.statusBefore = $(if ($how -eq 'alreadysharing') { 'Helping 2 people' } else { 'Ready to start. Press Start.' })
                            $act.status = $(if ($how -eq 'notstarted') { 'Ready to start. Press Start.' } else { 'Starting up. Wait.' })
                            $act.servicesBefore = @($(if ($how -eq 'ranbefore') { 'TestShare=Running' } else { 'TestShare=Paused' }))
                            $act.services = @($(if ($how -eq 'notrunning') { 'TestShare=Paused' } elseif ($how -eq 'nosuchservice') { 'TestShare=' } else { 'TestShare=Running' }))
                            if ($how -eq 'noservices') { $act.Remove('services') }
                            if ($how -eq 'otherwords') { $act.status = 'Sharing did not start.' }
                            if ($how -eq 'nowords') { $act.Remove('statusBefore'); $act.Remove('status') }
                        }
                        if ($how -eq 'unpressed') { $act.pressed = @($act.pressed | Select-Object -SkipLast 1) }
                    } else { $act.error = 'sharing was not set up: the firewall was not seen to block the sharing program first'; $act.pressed = @() }
                    if ($how -eq 'noservice') { $state.items = @($state.items | Where-Object { $_.kind -ne 'service' }) }
                }
                if ($st.Action -eq 'prove-network') {
                    $tries = New-LifecycleTestTries
                    if ($how -eq 'pastwarp') { $tries['warpOff-ruled-tcp'].result = 'ok'; $tries['warpOff-ruled-tcp'].seen = 'no-warp' }
                    $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'prove-network'; program = [string]$config.sharing.block; tries = $tries; error = $null; ok = $true; blockPutBack = $true; probeLeft = $false }
                    if ($how -eq 'noproof') { $act.ok = $false; $act.error = 'WARP did not connect'; $act.Remove('tries') }
                    if ($how -eq 'otherprogram') { $act.program = 'C:\ProgramData\Test App\other.exe' }
                    if ($how -eq 'blocknotback') { $act.blockPutBack = $false }
                    if ($how -eq 'probeleft') { $act.ok = $false; $act.probeLeft = $true }
                }
                if ($st.Action -eq 'prove-sharing') {
                    $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'prove-sharing'; ok = ($how -ne 'notletout'); error = $(if ($how -eq 'notletout') { 'the block could not be taken off' } else { $null }) }
                    if ($how -ne 'notletout') {
                        $checks = @(1, 2)
                        if ($how -eq 'noguards') { $checks = @() }
                        if ($how -eq 'nocheckafter') { $checks = @(1) }
                        foreach ($n in $checks) {
                            $bad = $how -eq 'guardfailed' -and $n -eq 2
                            & $save (Join-Path $vd ('{0}.guard-{1:D3}.json' -f $st.Id, $n)) ([ordered]@{ computer = $vm; number = $n; ok = -not $bad; failures = @($(if ($bad) { 'WARP is not connected' })); servicesRunning = ($how -ne 'noservicerunning'); sharingProcesses = $(if ($how -eq 'noprocess') { 0 } else { 1 }) })
                        }
                        if ($how -notin @('nostatus', 'noguards')) {
                            & $save (Join-Path $vd "$($st.Id).status-001.json") ([ordered]@{ computer = $vm; number = 1; window = 'Test App'; status = $(if ($how -eq 'neverready') { 'Starting up' } else { 'Ready to share' }) })
                        }
                        if ($how -ne 'nooff') {
                            & $save (Join-Path $vd "$($st.Id).off.json") ([ordered]@{ computer = $vm; ok = ($how -notin @('leftopen', 'appleft')); errors = @($(if ($how -eq 'leftopen') { 'the block rule could not be turned on' } elseif ($how -eq 'appleft') { 'the app is still running' })); sharingStopped = $true; blockOn = ($how -ne 'leftopen') })
                        }
                    }
                }
                if ($st.Action -eq 'save-places') {
                    # the app opened and its window closed, which saved app.windowsFile in the person's profile after the opening
                    $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'save-places'; file = "C:\Users\<you>\$wf"; saved = ($how -ne 'notsaved'); closed = ($how -ne 'notclosed')
                        openedTicks = 639000000000000000; savedTicks = $(if ($how -eq 'oldsave') { 638999999990000000 } else { 639000000100000000 }); existedBefore = $false; error = '' }
                    if ($how -eq 'otherfile') { $act.file = 'C:\Users\<you>\AppData\Roaming\Test App\windows.json' }
                    if ($how -eq 'saveelsewhere') { $act.file = "D:\Users\<you>\$wf" }
                    if ($how -eq 'savedother') { $act.file = "C:\Users\<you>2\$wf" }
                    if ($how -eq 'savednofile') { $act.Remove('file') }
                }
                if ($st.Action -eq 'previous-open') { $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'previous-open'; alive = ($how -ne 'unopened'); seconds = 20; processes = @('TestApp(42)') } }
                if ($st.Action -eq 'open-app') {
                    # the app left running for the job after it, and with app.otherSession a second copy in session 0
                    $open = $how -ne 'notopen'
                    $act = [ordered]@{ computer = $vm; step = $st.Id; action = 'open-app'; target = [string]$config.app.program; session = 1; alive = $open; seconds = 5; processes = @($(if ($open) { "TestApp($(4200 + $st.Id.Substring(0, 2)))" })); error = '' }
                    if ($config.app.PSObject.Properties.Name -contains 'otherSession' -and $config.app.otherSession -eq $true -and $how -ne 'noother') {
                        & $save (Join-Path $vd "$($st.Id).other.json") ([ordered]@{ computer = $vm; time = '2026-01-01T00:15:00.0000000+00:00'; target = [string]$config.app.program; session = 0; alive = $true; seconds = 5; processes = @("TestApp($(5100 + $st.Id.Substring(0, 2)))"); error = '' })
                    }
                }
                if ($st.Expect -eq 'cancelled') {
                    $act.exitCode = 1602
                    # the update finished before the cancel landed: the new release is installed and the window ended with 0
                    if ($how -eq 'gone') { $state.upgradeCodes = @() }
                    if ($how -eq 'finished') { $act.exitCode = 0; $state.appsEntries = @([ordered]@{ name = 'Test App'; version = $committed.Version; bundle = $true; systemComponent = $false }) }
                    # it ended cancelled with the previous release still there, but the new release stayed in the Apps list
                    if ($how -eq 'newentry') { $state.appsEntries = @([ordered]@{ name = 'Test App'; version = $committed.Version; bundle = $true; systemComponent = $false }) }
                }
                # the setup's own log (Burn's), with the lines that say whether it asked for a restart, as the kept logs of 11 Dec 2026 have them
                $burnRestart = $(if ($how -in @('restartrequired', 'criticalrequired')) { 'Required' } else { 'None' })
                $burnLog = @(
                    "[0F00:0F04][2026-01-01T00:12:00]i001: Burn v7.0.0.0, Windows v10.0 x64 (Build 22631: Service Pack 0), path: C:\Windows\Temp\{12345678-0000-0000-0000-000000000000}\.cr\TestAppSetup.exe"
                    "[0F00:0F08][2026-01-01T00:12:05]i319: Applied execute package: TestApp.msi, result: 0x0, restart: $burnRestart"
                    '[0F00:0F0C][2026-01-01T00:12:05]i000: Setup window: finished: status 0x00000000, restart False, cancelled False'
                    "[0F00:0F08][2026-01-01T00:12:05]i399: Apply complete, result: 0x0, restart: $burnRestart, ba requested restart:  No"
                    '[0F00:0F08][2026-01-01T00:12:06]i007: Exit code: 0x0, restarting: No'
                )
                if ($how -eq 'criticalnoburn') { $burnLog = @('a setup log') }
                if ($st.Action -eq 'window-raised' -and $how -ne 'notagain') {
                    $burnLog += "[0F00:0F0C][2026-01-01T00:12:04]i000: Setup window: started again as the person: Started, up " +
                        "$($how -ne 'notup')"
                }
                $critical = $how -like 'critical*'
                if ($st.Open) {
                    if ($how -in @('restart', 'critical3010')) { $act.exitCode = 3010 }
                    if ($how -in @('stillopen', 'criticalstill')) { $state.items = @($state.items) + @([ordered]@{ kind = 'process'; name = "TestApp($(4200 + $st.OpenedBy.Substring(0, 2)))" }) }
                    if ($how -eq 'criticalrestarted') {
                        # a copy started again after the job (a new process id), which the state-taker then stopped
                        $state.items = @($state.items) + @([ordered]@{ kind = 'process'; name = 'TestApp(9999)' }); $state.stopped = @('TestApp(9999)')
                    }
                    if ($how -eq 'otherstillopen') { $state.items = @($state.items) + @([ordered]@{ kind = 'process'; name = "TestApp($(5100 + $st.OpenedBy.Substring(0, 2)))" }) }
                    # the Windows Installer log Burn writes beside its own, in UTF-16 as Windows Installer does; the lines that only
                    # look like files in use or a restart are there to be passed over
                    $msiLog = @(
                        '=== Verbose logging started: 1/1/2026  0:12:00  Build type: SHIP UNICODE 5.00.10011.00  Calling process: C:\Windows\system32\msiexec.exe ==='
                        'MSI (s) (A8:4C) [00:12:01:000]: RESTART MANAGER: Session opened.'
                        'MSI (s) (A8:4C) [00:12:01:010]: Scheduling file ''C:\ProgramData\Package Cache\TestApp.msi'' for deletion during post-install cleanup (not post-reboot).'
                        'Property(S): MsiSystemRebootPending = 0'
                        'Property(S): REBOOT = ReallySuppress'
                        'MSI (s) (A8:4C) [00:12:02:000]: Doing action: Wix4CheckRebootRequired_X64'
                    )
                    if ($how -eq 'inuse') { $msiLog += 'MSI (s) (A8:4C) [00:12:01:500]: Info 1603. The file C:\Program Files\Test App\TestApp.exe is being held in use by the following process: Name: TestApp, Id: 4242, Window Title: ''Test App''.' }
                    # Restart Manager's prediction at InstallValidate, as the kept logs of 11 Dec 2026 have it (PJTEST, step 24)
                    if ($critical) { $msiLog += 'MSI (s) (68:98) [00:12:01:400]: RESTART MANAGER: Did detect that a critical application holds file[s] in use, so a reboot will be necessary.' }
                    if ($how -eq 'criticalgoon') { $msiLog += 'MSI (s) (68:AC) [00:12:01:410]: RESTART MANAGER: The user chose to go on with the installation, although a reboot will be required.' }
                    if ($how -in @('scheduled', 'critical1903')) { $msiLog += 'MSI (s) (A8:4C) [00:12:01:600]: Info 1903.Scheduling reboot operation: Deleting file C:\Config.Msi\1a2b3c.rbf. Must reboot to complete operation.' }
                    # Windows Installer removing or replacing the program, as the kept logs of 13 Dec 2026 have it (PJTEST, steps 31 and 20)
                    $exe = Split-Path -Leaf ([string]$config.app.program)
                    if ($how -ne 'noop') {
                        $msiLog += $(if ($st.Category -eq 'repair') { "MSI (s) (A8:4C) [00:12:01:300]: Executing op: FileCopy(SourceName=abcd1234.exe|$exe,SourceCabKey=TestApp.exe,DestName=$exe,Attributes=512,FileSize=1000,PerTick=65536,,VerifyMedia=1,,,,,CheckCRC=0,Version=0.9.0.0,Language=0,InstallMode=58982400,,,,,,,)" }
                            else { "MSI (s) (A8:4C) [00:12:01:300]: Executing op: FileRemove(,FileName=$exe,,ComponentId={12345678-1234-1234-1234-123456789012})" })
                    }
                    # when each open copy ended, read through a handle held from before the setup started
                    $exits = @([ordered]@{ process = "TestApp($(4200 + $st.OpenedBy.Substring(0, 2)))"; from = 'run'; exitClock = $(if ($how -eq 'lateexit') { '00:12:01.900' } else { '00:12:01.200' }); error = '' })
                    if ($config.app.PSObject.Properties.Name -contains 'otherSession' -and $config.app.otherSession -eq $true) {
                        $exits += [ordered]@{ process = "TestApp($(5100 + $st.OpenedBy.Substring(0, 2)))"; from = 'other'; exitClock = $(if ($how -eq 'otherlate') { '00:12:02.000' } elseif ($how -eq 'otherunseen') { '' } else { '00:12:01.250' }); error = $(if ($how -eq 'otherunseen') { 'Access is denied' } else { '' }) }
                    }
                    if ($how -ne 'noexits') { $act.exits = $exits }
                    $after = @('\??\C:\Windows\SystemTemp\DEL1A2B.tmp')
                    if ($how -eq 'pendingapp') { $after += '\??\C:\Program Files\Test App\TestApp.exe' }
                    if ($how -eq 'pendingtemp') { $after += '\??\C:\Windows\SystemTemp\DEL3C4D.tmp' }
                    if ($how -ne 'norenames') { $act.pendingRenames = [ordered]@{ before = @('\??\C:\Windows\SystemTemp\DEL1A2B.tmp'); after = $after } }
                    $act.programBefore = 'AA' * 32
                    if ($st.Rules -in @('updateOpen', 'updateByApp') -and $how -ne 'notopened') {
                        $act.openedAfter = @([ordered]@{ process = 'TestApp(7777)'; path = [string]$config.app.program; fileVersion = $(if ($how -eq 'oldversion') { '0.8.0.0' } else { "$($committed.Version).0" }); sha256 = $(if ($how -eq 'oldprogram') { 'AA' * 32 } else { 'CC' * 32 }); startClock = '00:12:10.000' })
                    }
                    if ($how -ne 'nolog') { [IO.File]::WriteAllText((Join-Path $vd "$($st.Id)_000_TestApp.msi.log"), (($msiLog -join "`r`n") + "`r`n"), [Text.Encoding]::Unicode) }
                }
                & $save (Join-Path $vd "$($st.Id).run.json") $act
                if ($how -ne 'noburnlog') { [IO.File]::WriteAllText((Join-Path $vd "$($st.Id).log"), (($burnLog -join "`r`n") + "`r`n"), $utf8) }
            }
            if ($st.Expect -notin @('hash', 'started', 'running', 'network-proved', 'sharing-proved', 'places-saved', 'personal-put')) { & $save (Join-Path $vd "$($st.Id).state.json") $state }
        }
    }
    return (New-LifecycleRecord $dir)
}

# A stand-in app repository with the gate's and the lifecycle config committed. Returns the commit.
function New-LifecycleTestRepo([string]$Path, [string]$Version = '0.9.0', [switch]$Previous, [switch]$PreviousOpen, [switch]$Sharing, [switch]$OpenBefore, [switch]$OtherSession, [switch]$CancelUpdate, [switch]$KeptByQuiet, [switch]$UpdateOpen, [switch]$WindowsFile, [switch]$UpdateByApp, [switch]$Personal) {
    New-Item -ItemType Directory -Force -Path (Join-Path $Path 'docs\audit') | Out-Null
    & git -C $Path init -q -b main 2>$null
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'lifecycle-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', '.git/no-hooks'), @('core.autocrlf', 'false'))) { & git -C $Path config $kv[0] $kv[1] }
    [IO.File]::WriteAllText((Join-Path $Path 'Directory.Build.props'), "<Project>`n  <PropertyGroup>`n    <VersionPrefix>$Version</VersionPrefix>`n  </PropertyGroup>`n</Project>`n")
    [IO.File]::WriteAllText((Join-Path $Path 'docs\audit\lifecycle.json'), (New-LifecycleTestConfigText -Previous:($Previous -or $PreviousOpen) -PreviousOpen:$PreviousOpen -Sharing:$Sharing -OpenBefore:$OpenBefore -OtherSession:$OtherSession -CancelUpdate:$CancelUpdate -KeptByQuiet:$KeptByQuiet -UpdateOpen:$UpdateOpen -WindowsFile:$WindowsFile -UpdateByApp:$UpdateByApp -Personal:$Personal))
    [IO.File]::WriteAllText((Join-Path $Path 'docs\audit\release-gate.json'), '{ "versionFiles": ["Directory.Build.props"], "versionLine": "<Version(Prefix|Suffix)?>", "installer": true }')
    [IO.File]::WriteAllText((Join-Path $Path '.gitignore'), "/docs/audit/reports/`n/*.exe`n")
    & git -C $Path add -A 2>$null
    & git -C $Path commit -q -m 'feat: the app' 2>$null
    return (@(& git -C $Path rev-parse HEAD)[0].Trim())
}
