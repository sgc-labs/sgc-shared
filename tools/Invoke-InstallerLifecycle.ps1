# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
The installer test of a release (AGENTS.md section 7): runs one exact setup program through install,
repair, update and removal in the family's test VMs, and writes the lifecycle record the release gate reads.

.DESCRIPTION
What it runs comes from the app's committed docs/audit/lifecycle.json at -Commit (which VMs, the setup's window and its
buttons, the app's program, everything the app puts on a PC, and the last public release to update from); the version the
installer must install comes from the version file committed at that commit. In each VM, by phase, each phase starting clean:

  A  copy the installer in and check its SHA-256 inside the VM; check the VM is clean; install with the window; start the app;
     repair with the window; remove with the window
  B  install quietly; repair quietly; remove from Windows' Apps list (the window it opens)
  C  install quietly; remove quietly (the Apps entry's own command, /quiet)
  D  install the last public release; update it with the window; remove quietly                  (when lifecycle.json has previous)
  E  install the last public release; update it quietly; remove from Windows' Apps list           (when lifecycle.json has previous)
  F  install quietly; give the VM the internet and prove that the sharing program can only reach it through Cloudflare WARP;
     set up sharing with the app's own buttons, only once a firewall rule is seen to block the sharing program from the
     internet; let it out through WARP and see the app say it is sharing (sharing.prove), checking WARP and the block all the
     while, then turn it off and take the internet away again; remove from Windows' Apps list: nothing sharing put on the PC may
     stay, and the support log the app's helper wrote (sharing.supportLog), there after setting up, must be gone. When the setup
     itself puts sharing there (sharing.withInstall), the network comes first and the install runs with the internet there
                                                                                                  (when lifecycle.json has sharing)
  G  install quietly; open the app, repair with the window; open it, repair quietly; open it, remove from Windows' Apps list
                                                                                               (when lifecycle.json has app.openBefore)
  H  install the last public release; open it, update with the window; open the app, remove quietly
  I  install the last public release; open it, update quietly; open the app, remove with the window
                                                                    (when lifecycle.json has app.openBefore and previous)
  J  install the last public release; open it, start an update with the window and cancel it while it runs: it must end
     with 1602 (cancelled), the last public release still installed and no Apps entry at the new version
                                                                        (when lifecycle.json has window.cancelUpdate)
  K  install the last public release; open it, start the new setup with that release's own update command and press nothing: it
     must install by itself, close the app and open the new one               (when lifecycle.json has previous.updateCommand)
  L  install quietly; put the person's files there; remove with administrator rights and answer Keep to the question about them
  M  the same, and answer Delete                                                          (when lifecycle.json has personal)

With app.openBefore the app is opened in the signed-in session (and with app.otherSession a second copy in session 0 as well)
just before each job of phases G, H, I and K and left running. Such a job passes only when it ended with exactly 0 (3010 asks for
a restart), every copy opened before it is gone afterwards, and the Windows Installer logs it wrote (<step>_*.log) say nothing
of a file still in use, a restart, or Restart Manager closing programs (docs/installer-lifecycle.md names the lines, and the one
"go on" line passed over); and then as any other job.

After every step the VM's state is taken: the Apps entries, the install and data folders, registry keys, Run values, the
Package Cache, services, scheduled tasks, firewall rules, event sources, QoS policies, processes and the Windows Installer
upgrade codes the app owns. Before each repair the app is damaged: its program (lifecycle.json app.program) is deleted, so
the repair must put it back. A step passes only when its program ended by itself with 0 or 3010, a window step pressed every
button its rules name, and the state was read in full and is what it should be: after an install, a repair or an update, one
entry of the app in Windows' Apps list, the setup's, at the expected version (and suffix, when the entry carries one) and the
app's program there (and after an update no product of the previous release's upgrade code at another version); after a
removal, nothing at all (after L, only the files the person kept). The app's processes are ended after each state is taken, so nothing shares from a VM.

Everything the VMs wrote (the states, exit codes, the setup's own logs, every page of its window as a picture) is copied to
<repo>/docs/audit/reports/<time>-lifecycle/ (the main checkout's, git-ignored), with run.json and manifest.json (the SHA-256 of
every file), and the record beside it, <time>-lifecycle.json, is written from that evidence alone by tools/SgcLifecycle.psm1.
The gate re-derives the record from the evidence with the same module and refuses one that does not match it, so a record is
never written or changed by hand. A failed step makes the record FAIL; the record is written either way.

One run at a time in a VM: a run makes <drop>\lifecycle.lock and refuses a VM that has one (a run that was killed leaves it,
to be removed by hand once no run is going).

With sharing, every VM is checked as SYSTEM before any step: its own firewall rule must block lifecycle.json sharing.block
from the internet, and no LifecycleGuard-* rule may be left from an earlier run. One VM that fails it stops the run before any
step in any VM (exit code 2, no record).

A VM whose entry in the list names a Hyper-V checkpoint (checkpoint, with vmName) is turned off and put back to it before the
run (not while another run holds its lock) and again after it, which throws away everything done in it since. Hyper-V
Administrators may do this without elevation; the run does not start when the checkpoint is not there exactly once.

In each VM it keeps UAC's two settings and the VM's reboot task as found, lets UAC elevate without a prompt for the run (the
window steps are driven by UI Automation, which cannot reach a prompt on the secure desktop), and puts both back at the end. It
leaves the app removed. The VMs are listed in $HOME\.sgc-labs\test-vms.json, a file of this PC that is not committed
(tools/lifecycle/test-vms.example.json shows its form); each runs the family's guest agent (scripts put in
C:\drop\sys run as SYSTEM, in C:\drop\user in the test account's session).

Runs on the test PC, not elevated. Windows PowerShell 5.1 and PowerShell 7.
Exit code: 0 the record says PASS, 1 it says FAIL, 2 the run could not be made (no record). A record re-derives only with the
tools/SgcLifecycle.psm1 it was written with: after the library's judge changes, run the test again.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File lib/sgc-shared/tools/Invoke-InstallerLifecycle.ps1 -Repo . -Installer artifacts/PuddleJumperSetup-0.9.0.exe
#>
param(
    [Parameter(Mandatory)][string]$Repo,
    [Parameter(Mandatory)][string]$Installer,
    [string]$Commit = 'HEAD',
    # the last public release, when it is already on this PC (its SHA-256 must be the one lifecycle.json names); otherwise it is downloaded
    [string]$Previous = '',
    # only these of the configured VMs (the record then says FAIL for the others: for trying the tool out, never for a release)
    [string[]]$Vm = @(),
    # the list of this PC's test VMs, in the form of tools/lifecycle/test-vms.example.json
    [string]$VmList = (Join-Path $HOME '.sgc-labs\test-vms.json'),
    # where the evidence and the record go; by default the main checkout's docs/audit/reports
    [string]$ReportsDir = ''
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'SgcLifecycle.psm1') -Force
. (Join-Path $PSScriptRoot 'lifecycle/Get-PreviousRelease.ps1')
$Vm = @($Vm | ForEach-Object { ([string]$_) -split '[;,]' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
# One run at a time in each VM on this PC: a machine-wide mutex for each name the list gives a VM (its Hyper-V name and its address,
# so two entries that share either are one VM), all taken before anything is
# done to the VM and held until the run ends. Windows lets go of it when the run's process ends, however it ends; the next run to
# take it is then told the holder died (AbandonedMutexException) and owns it.
# A mutex belongs to the thread that holds it, and that thread may take it again (Mutex.WaitOne): so the run also keeps the keys it
# holds, and one VM named twice in a run is refused before anything is done, never locked twice.
$script:vmLocks = New-Object System.Collections.Generic.List[object]
function Get-VmLockKey($Machine) {
    if ($Machine.PSObject.Properties.Name -contains 'vmName' -and [string]$Machine.vmName) { "vm:$($Machine.vmName)" }
    if ([string]$Machine.address) { "address:$($Machine.address)" }
}
function Enter-VmLock($Machine) {
    $keys = @(Get-VmLockKey $Machine)
    if (-not $keys.Count) { return $false }
    foreach ($l in $script:vmLocks.ToArray()) { if ($keys -contains $l.key) { return $false } }
    $taken = New-Object System.Collections.Generic.List[object]
    foreach ($key in $keys) {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = -join @($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($key.ToLowerInvariant())) | ForEach-Object { $_.ToString('x2') }) } finally { $sha.Dispose() }
        $m = New-Object System.Threading.Mutex($false, "Global\SgcLabsLifecycleVm-$hash")
        $got = $false
        try { $got = $m.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $got = $true }
        if (-not $got) {
            # all or none: let go of what this VM already took
            $m.Dispose()
            foreach ($t in $taken.ToArray()) { try { $t.mutex.ReleaseMutex() } catch { }; $t.mutex.Dispose() }
            return $false
        }
        $taken.Add([pscustomobject]@{ key = $key; mutex = $m })
    }
    foreach ($t in $taken.ToArray()) { $script:vmLocks.Add($t) }
    return $true
}
function Exit-VmLocks {
    foreach ($l in $script:vmLocks.ToArray()) { try { $l.mutex.ReleaseMutex() } catch { }; $l.mutex.Dispose() }
    $script:vmLocks.Clear()
}
# Whether a VM may be put back to its checkpoint now, never under another run: '' when it may, or why not. Off: it may. Running: only
# when $ReadLock reads its drop share and finds no lifecycle.lock there. Any other state (saved, paused, starting), or a share that
# cannot be read, cannot show that no run is using it, so it may not.
function Get-RestoreRefusal([string]$State, [scriptblock]$ReadLock) {
    if ($State -eq 'Off') { return '' }
    $off = 'if no run is using it, turn it off and run again'
    if ($State -ne 'Running') { return "it is $State, so whether another run is using it cannot be seen: $off" }
    $held = $null
    try { $held = & $ReadLock } catch { return "its drop share could not be read to see whether another run is using it ($($_.Exception.Message)): $off" }
    if ($held -isnot [bool]) { return "its drop share could not be read to see whether another run is using it: $off" }
    if ($held) { return 'it is in use by another run (its drop share has lifecycle.lock)' }
    return ''
}
function Stop-Run([string]$Why) { Exit-VmLocks; Write-Host "Installer lifecycle: could not be run. $Why"; exit 2 }
function Say([string]$Text) { Write-Host ('{0:HH:mm:ss} {1}' -f (Get-Date), $Text) }
# anything unforeseen outside a VM's own steps: no record, exit 2 (never 1, which says a record was written and says FAIL)
trap { Exit-VmLocks; Write-Host "Installer lifecycle: could not be run. $($_.Exception.Message)"; exit 2 }

# --- what is tested -------------------------------------------------------------------------------------------------------
$top = @(& git -C $Repo rev-parse --show-toplevel 2>$null)
if ($LASTEXITCODE -ne 0 -or -not $top.Count) { Stop-Run "$Repo is not a git repository." }
$root = (Resolve-Path -LiteralPath $top[0].Trim()).ProviderPath
$full = @(& git -C $root rev-parse --verify "$Commit^{commit}" 2>$null)
if ($LASTEXITCODE -ne 0 -or -not $full.Count) { Stop-Run "$Commit is not a commit in $root." }
$commitId = $full[0].Trim()
$committed = Get-LifecycleCommittedConfig $root $commitId
if ($committed -is [string]) { Stop-Run $committed }
$config = $committed.Config
$odd = Get-LifecycleRuleProblem $config
if ($odd) { Stop-Run "docs/audit/lifecycle.json at ${commitId}: $odd" }
if (-not (Test-Path -LiteralPath $Installer -PathType Leaf)) { Stop-Run "The installer $Installer does not exist." }
$installerPath = (Resolve-Path -LiteralPath $Installer).ProviderPath
$trial = Get-LifecycleTrialProblem $installerPath
if ($trial) { Stop-Run "${trial}: only the setup program that will be published is tested here." }
$installerSha = Get-LifecycleSha256 $installerPath

$prev = $null
if ($config.PSObject.Properties.Name -contains 'previous' -and $null -ne $config.previous) {
    $fault = Get-PreviousReleaseFault $config.previous (-not $Previous)
    if ($fault) { Stop-Run $fault }
    $want = ([string]$config.previous.sha256).ToUpperInvariant()
    if ($Previous) {
        if (-not (Test-Path -LiteralPath $Previous -PathType Leaf)) { Stop-Run "The previous release $Previous does not exist." }
        $prevPath = (Resolve-Path -LiteralPath $Previous).ProviderPath
    } else {
        $prevPath = Get-PreviousRelease $config.previous (Join-Path $env:LOCALAPPDATA 'SGC Labs\lifecycle-cache') {
            param($Url, $OutFile)
            Say "Downloading the previous release $Url"
            [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -Uri $Url -OutFile $OutFile -UseBasicParsing
        }
    }
    $prevSha = Get-LifecycleSha256 $prevPath
    if ($prevSha -ne $want) { Stop-Run "The previous release $prevPath has SHA-256 $prevSha, not $want (docs/audit/lifecycle.json)." }
    $prev = [pscustomobject]@{ path = $prevPath; name = [IO.Path]::GetFileName($prevPath); sha256 = $prevSha }
} else {
    # with no previous release the record's upgrade is n/a, which the release gate takes only for a first release
    $tags = @(& git -C $root tag --merged $commitId 2>$null | Where-Object { $_ -match '(^|[-_/])v?\d+\.\d+' })
    $here = @(& git -C $root tag --points-at $commitId 2>$null)
    $tags = @($tags | Where-Object { $here -notcontains $_ })
    if ($tags.Count) { Say "Warning: docs/audit/lifecycle.json names no previous release, and $($tags[-1]) is tagged before this commit: the release gate refuses a record that tested no upgrade then, unless the Product Owner signs it off." }
}

if (-not (Test-Path -LiteralPath $VmList -PathType Leaf)) { Stop-Run "There is no list of test VMs at ${VmList}: copy tools/lifecycle/test-vms.example.json there and name this PC's test VMs in it." }
$table = (Get-Content -LiteralPath $VmList -Raw -Encoding UTF8 | ConvertFrom-Json).vms
$configured = @($config.vms | ForEach-Object { [string]$_ })
foreach ($n in $configured + $Vm) { if (-not @($table | Where-Object { $_.name -eq $n }).Count) { Stop-Run "$n is not a test VM in $VmList." } }
$toRun = @($configured | Where-Object { -not $Vm.Count -or $Vm -contains $_ })
if (-not $toRun.Count) { Stop-Run 'No VM to run: -Vm names none of the VMs docs/audit/lifecycle.json lists.' }
# each VM once, by the keys its lock goes by (its Hyper-V name and its address)
$lockedBy = @{}
foreach ($n in $toRun) {
    foreach ($k in @(Get-VmLockKey @($table | Where-Object { $_.name -eq $n })[0])) {
        if ($lockedBy.ContainsKey($k)) {
            if ($lockedBy[$k] -eq $n) { Stop-Run "$n is named twice in docs/audit/lifecycle.json: name it once." }
            Stop-Run "$($lockedBy[$k]) and $n are one VM in $VmList (both $($k -replace '^vm:', 'Hyper-V name ' -replace '^address:', 'address ')): name it once."
        }
        $lockedBy[$k] = $n
    }
}
$allowed = (@($table | ForEach-Object { [string]$_.name }) -join ',')
if ($config.PSObject.Properties.Name -contains 'sharing' -and $null -ne $config.sharing) {
    # the sharing proof gives each VM the internet through Hyper-V: it needs the VM's name there, and the right to change it
    foreach ($n in $toRun) {
        $m = @($table | Where-Object { $_.name -eq $n })[0]
        if ($m.PSObject.Properties.Name -notcontains 'vmName' -or -not [string]$m.vmName) { Stop-Run "$n has no vmName in $VmList, needed for the sharing proof." }
        try { Import-Module Hyper-V; [void](Get-VM -Name ([string]$m.vmName)) } catch { Stop-Run "Hyper-V gives no VM $($m.vmName) for $n, needed for the sharing proof (Hyper-V Administrators): $($_.Exception.Message)" }
    }
}
# A VM whose entry names a checkpoint is put back to it before the run and again after it, which throws away everything done in
# the VM since: so only when the list says so, and only to a checkpoint that is there.
foreach ($n in $toRun) {
    $m = @($table | Where-Object { $_.name -eq $n })[0]
    if ($m.PSObject.Properties.Name -notcontains 'checkpoint' -or $null -eq $m.checkpoint) { continue }
    $cp = [string]$m.checkpoint
    if (-not $cp.Trim()) { Stop-Run "$n names an empty checkpoint in ${VmList}: name one, or leave checkpoint out." }
    if ($m.PSObject.Properties.Name -notcontains 'vmName' -or -not [string]$m.vmName) { Stop-Run "$n has no vmName in $VmList, needed to put it back to its checkpoint '$cp'." }
    $found = @()
    try { Import-Module Hyper-V; $found = @(Get-VMCheckpoint -VMName ([string]$m.vmName) -ErrorAction Stop | Where-Object { [string]$_.Name -eq $cp }) } catch { Stop-Run "Hyper-V cannot list the checkpoints of $($m.vmName) for $n (Hyper-V Administrators): $($_.Exception.Message)" }
    if ($found.Count -ne 1) { Stop-Run "$($m.vmName) has $(if ($found.Count) { "$($found.Count) checkpoints" } else { 'no checkpoint' }) named '$cp' (the checkpoint $VmList names for $n): it must have exactly one." }
}

if (-not $ReportsDir) {
    $common = @(& git -C $root rev-parse --path-format=absolute --git-common-dir 2>$null)
    $main = if ($common.Count -and (Split-Path -Leaf $common[0].Trim()) -eq '.git') { Split-Path -Parent $common[0].Trim() } else { $root }
    $ReportsDir = Join-Path $main 'docs/audit/reports'
}
New-Item -ItemType Directory -Force -Path $ReportsDir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$evidence = Join-Path (Resolve-Path -LiteralPath $ReportsDir).ProviderPath "$stamp-lifecycle"
New-Item -ItemType Directory -Path $evidence | Out-Null
$runId = "$stamp-$($commitId.Substring(0, 9))"
$utf8 = New-Object Text.UTF8Encoding $false
$runInfo = [ordered]@{
    tool = 'Invoke-InstallerLifecycle'; commit = $commitId; config = $committed.Text; expectedVersion = $committed.Version
    installer = [ordered]@{ name = [IO.Path]::GetFileName($installerPath); sha256 = $installerSha }
    previous = $(if ($prev) { [ordered]@{ name = $prev.name; sha256 = $prev.sha256 } } else { $null })
    vms = @($toRun | ForEach-Object {
            $n = $_; $m = @($table | Where-Object { $_.name -eq $n })[0]
            if ($m.PSObject.Properties.Name -contains 'checkpoint' -and $null -ne $m.checkpoint) { [ordered]@{ name = $n; checkpoint = [string]$m.checkpoint } } else { [ordered]@{ name = $n } }
        })
    started = (Get-Date).ToString('o'); finished = ''
}
Say "Testing $([IO.Path]::GetFileName($installerPath)) (SHA-256 $installerSha) for $($config.displayName) $($committed.Version) at $($commitId.Substring(0, 9)) in $($toRun -join ', ')."

$plan = Get-LifecyclePlan $config
$windowSeconds = if ($config.PSObject.Properties.Name -contains 'windowSeconds') { [int]$config.windowSeconds } else { 180 }
$quietSeconds = if ($config.PSObject.Properties.Name -contains 'quietSeconds') { [int]$config.quietSeconds } else { 300 }

# --- talking to a VM through its drop share and guest agent ------------------------------------------------------------------
function ConvertTo-Quoted([string]$Text) { "'" + $Text.Replace("'", "''") + "'" }

function Invoke-Guest($Machine, [string]$Drive, [ValidateSet('sys', 'user')][string]$Kind, [string]$Action, [string]$Step, [string]$Rules = '', [int]$Seconds = 120, [string]$Opened = '') {
    $run = "C:\drop\lifecycle\$runId"
    $code = "& $(ConvertTo-Quoted "$run\Lifecycle-Guest.ps1") -Action $(ConvertTo-Quoted $Action) -Run $(ConvertTo-Quoted $run) -Step $(ConvertTo-Quoted $Step) -Rules $(ConvertTo-Quoted $Rules) -Allowed $(ConvertTo-Quoted $allowed) -RebootTask $(ConvertTo-Quoted $Machine.rebootTask) -Opened $(ConvertTo-Quoted $Opened)"
    return (Send-GuestJob $Machine $Drive $Kind $Action $Step $code $Seconds)
}

# the sharing proof's own guest script (lifecycle/Lifecycle-Sharing.ps1)
function Invoke-Sharing($Machine, [string]$Drive, [ValidateSet('sys', 'user')][string]$Kind, [string]$Action, [string]$Step, [int]$Seconds = 120, [string]$InternetMac = '', [int]$Number = 0) {
    $run = "C:\drop\lifecycle\$runId"
    $code = "& $(ConvertTo-Quoted "$run\Lifecycle-Sharing.ps1") -Action $(ConvertTo-Quoted $Action) -Run $(ConvertTo-Quoted $run) -Step $(ConvertTo-Quoted $Step) -Allowed $(ConvertTo-Quoted $allowed) -InternetMac $(ConvertTo-Quoted $InternetMac) -Number $Number"
    return (Send-GuestJob $Machine $Drive $Kind $Action $Step $code $Seconds)
}

function Send-GuestJob($Machine, [string]$Drive, [string]$Kind, [string]$Action, [string]$Step, [string]$Command, [int]$Seconds) {
    $code = "`$ErrorActionPreference = 'Stop'`r`n$Command`r`n"
    $id =(Get-Date -Format 'yyyyMMdd-HHmmss-fff') + "-lifecycle-$Action"
    # .NET does not know PowerShell drives: the share's own path
    [IO.File]::WriteAllText((Get-PSDrive $Drive).Root + "\out\$id.part", $code, $utf8)
    Move-Item -LiteralPath "${Drive}:\out\$id.part" -Destination "${Drive}:\$Kind\$id.ps1"
    $done = "${Drive}:\out\$id.done.txt"; $until = (Get-Date).AddSeconds($Seconds + 120)
    while (-not (Test-Path -LiteralPath $done)) {
        if ((Get-Date) -ge $until) { throw "the VM's agent did not finish $Action ($Step) within $($Seconds + 120) s" }
        Start-Sleep -Milliseconds 500
    }
    Start-Sleep -Milliseconds 200
    $text = Get-Content -LiteralPath $done -Raw
    Remove-Item -LiteralPath $done -Force -ErrorAction SilentlyContinue
    $agent = Join-Path $script:VmEvidence 'agent'
    New-Item -ItemType Directory -Force -Path $agent | Out-Null
    [IO.File]::WriteAllText((Join-Path $agent "$id.txt"), [string]$text, $utf8)
    $exit = if ([string]$text -match 'exit (-?\d+)\s*$') { [int]$Matches[1] } else { -1 }
    if ($exit -ne 0) { Say "  $Action ($Step) in $($Machine.name): the guest script ended with $exit" }
    return $exit
}

function Read-GuestState([string]$Drive, [string]$Step) {
    $p = "${Drive}:\lifecycle\$runId\out\$Step.state.json"
    if (-not (Test-Path -LiteralPath $p)) { return $null }
    return (Get-Content -LiteralPath $p -Raw -Encoding UTF8 | ConvertFrom-Json)
}

# Makes the VM clean before a phase: a state is taken; if anything of the app is there, it is removed. Recorded, not judged.
function Reset-Vm($Machine, [string]$Drive, [string]$Name) {
    [void](Invoke-Guest $Machine $Drive 'sys' 'state' "$Name-check" '' 120)
    $s = Read-GuestState $Drive "$Name-check"
    if ($null -ne $s -and @(@($s.items) | Where-Object { $null -ne $_ }).Count -eq 0) { return }
    Say "  $Name in $($Machine.name): removing what is left"
    [void](Invoke-Guest $Machine $Drive 'sys' 'reset' $Name '' ($quietSeconds * 2))
    [void](Invoke-Guest $Machine $Drive 'user' 'reset-user' "$Name-user" '' ($quietSeconds * 2))
    [void](Invoke-Guest $Machine $Drive 'sys' 'state' "$Name-after" '' 120)
}

# --- the sharing proof -------------------------------------------------------------------------------
# A second network adapter on Hyper-V's "Default Switch" gives the VM the internet for the proof only; it is added just before and
# taken away just after. Nothing is let out until the VM has proved that the sharing program goes through Cloudflare WARP or nowhere.
$adapterName = 'SgcLifecycle Internet'
function Remove-InternetAdapter($Machine) {
    Get-VMNetworkAdapter -VMName ([string]$Machine.vmName) | Where-Object { $_.Name -eq $adapterName } | Remove-VMNetworkAdapter
}
function Add-InternetAdapter($Machine) {
    Remove-InternetAdapter $Machine
    Add-VMNetworkAdapter -VMName ([string]$Machine.vmName) -SwitchName 'Default Switch' -Name $adapterName
    Start-Sleep -Seconds 3
    return [string](@(Get-VMNetworkAdapter -VMName ([string]$Machine.vmName) | Where-Object { $_.Name -eq $adapterName })[0].MacAddress)
}

function Read-GuestJson([string]$Drive, [string]$Name) {
    $p = "${Drive}:\lifecycle\$runId\out\$Name"
    if (-not (Test-Path -LiteralPath $p)) { return $null }
    try { return (Get-Content -LiteralPath $p -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { return $null }
}

# Sharing let out, then: a check of the block and of WARP, the app's status, again and again until the app says it is sharing and one
# more check passed after that, or sharing.prove.seconds are over. Sharing is turned off again whatever happened. What passes is
# judged afterwards from the files (SgcLifecycle.psm1), not here.
function Invoke-SharingProof($Machine, [string]$Drive, $Step) {
    try {
        [void](Invoke-Sharing $Machine $Drive 'sys' 'sharing-on' $Step.Id 180)
        $on = Read-GuestJson $Drive "$($Step.Id).run.json"
        if ($null -eq $on -or $on.ok -ne $true) { Say "    sharing was not let out: $(if ($on) { $on.error })"; return }
        $until = (Get-Date).AddSeconds([int]$config.sharing.prove.seconds)
        $ready = $false
        for ($n = 1; $n -le 999; $n++) {
            [void](Invoke-Sharing $Machine $Drive 'sys' 'guard' $Step.Id 90 '' $n)
            $guard = Read-GuestJson $Drive ('{0}.guard-{1:D3}.json' -f $Step.Id, $n)
            if ($null -eq $guard -or $guard.ok -ne $true) { Say "    the block check failed: $(if ($guard) { @($guard.failures) -join '; ' })"; return }
            if ($ready) { return }   # that was the check after the app said it was sharing
            [void](Invoke-Sharing $Machine $Drive 'user' 'status' $Step.Id 90 '' $n)
            $status = Read-GuestJson $Drive ('{0}.status-{1:D3}.json' -f $Step.Id, $n)
            if ($null -ne $status) {
                Say "    the app says '$($status.status)'"
                if ([string]$status.status -match [string]$config.sharing.prove.ready -and $guard.servicesRunning -eq $true -and [int]$guard.sharingProcesses -ge 1) { $ready = $true; continue }
            }
            if ((Get-Date) -ge $until) { return }
            Start-Sleep -Seconds 20
        }
    } finally {
        [void](Invoke-Sharing $Machine $Drive 'sys' 'sharing-off' $Step.Id 600)
    }
}

# --- putting a VM back to its checkpoint ------------------------------------------------------------------------------------
# Restore-VMCheckpoint throws away everything since the checkpoint, and it cannot be undone. The VM is turned off first (what it held
# is thrown away anyway). Once a production checkpoint (Hyper-V's default) is applied the VM is off, and after a standard one it may
# be saved: either way it is started, and the run waits for its drop share. Hyper-V Administrators may do all of it.
function Restore-TestCheckpoint($Machine, [string]$When) {
    $vmName = [string]$Machine.vmName; $cp = [string]$Machine.checkpoint
    Say "  $When, putting $($Machine.name) back to its checkpoint '$cp' (everything in it since that checkpoint is thrown away)"
    if ([string](Get-VM -Name $vmName -ErrorAction Stop).State -ne 'Off') { Stop-VM -Name $vmName -TurnOff -Force -ErrorAction Stop }
    Restore-VMCheckpoint -VMName $vmName -Name $cp -Confirm:$false -ErrorAction Stop
}
function Test-HasCheckpoint($Machine) { return ($Machine.PSObject.Properties.Name -contains 'checkpoint' -and $null -ne $Machine.checkpoint) }

# The VM's drop share as a drive; after a restore the VM is started and given up to ten minutes to offer it.
function Connect-Drop($Machine, [string]$Drive, $Credential, [bool]$Restored) {
    if ($Restored -and [string](Get-VM -Name ([string]$Machine.vmName)).State -ne 'Running') { Start-VM -Name ([string]$Machine.vmName) -ErrorAction Stop }
    $until = (Get-Date).AddSeconds($(if ($Restored) { 600 } else { 0 }))
    while ($true) {
        try { New-PSDrive -Name $Drive -PSProvider FileSystem -Root "\\$($Machine.address)\drop" -Credential $Credential -Scope Script -ErrorAction Stop | Out-Null; return }
        catch { if ((Get-Date) -ge $until) { throw } }
        Start-Sleep -Seconds 10
    }
}

# A VM set up for the run, then let go however the run went: sharing off and no way to the internet left, put back as found, its
# evidence copied, its lock removed (only the one this run made), and back to its checkpoint when it names one.
function Close-Vm($Box) {
    $name = $Box.name; $machine = $Box.machine; $drive = $Box.drive
    $script:VmEvidence = $Box.evidence
    if ($Box.online) {
        try { [void](Invoke-Sharing $machine $drive 'sys' 'sharing-off' 'sharing-off-end' 600) } catch { $script:runError += "$name may not have turned sharing off: $($_.Exception.Message)"; Say "  $($script:runError[-1])" }
        try { Remove-InternetAdapter $machine } catch { $script:runError += "$name still has the network adapter '$adapterName' on the internet: remove it in Hyper-V ($($_.Exception.Message))"; Say "  $($script:runError[-1])" }
    }
    try { [void](Invoke-Guest $machine $drive 'sys' 'restore' 'restore' '' 120) } catch { $script:runError += "$name was not put back as found: $($_.Exception.Message)"; Say "  $($script:runError[-1])" }
    if (Test-Path -LiteralPath "$($Box.vmRun)\out") { Copy-Item -Path "$($Box.vmRun)\out\*" -Destination $Box.evidence -Recurse -Force }
    Remove-Item -LiteralPath $Box.vmRun -Recurse -Force -ErrorAction SilentlyContinue
    $mine = try { ([IO.File]::ReadAllText($Box.lock)).StartsWith("$runId ") } catch { $false }
    if ($mine) { Remove-Item -LiteralPath $Box.lock -Force -ErrorAction SilentlyContinue }
    Remove-PSDrive -Name $drive -Force -ErrorAction SilentlyContinue
    if (Test-HasCheckpoint $machine) {
        try { Restore-TestCheckpoint $machine 'After the run' } catch { $script:runError += "$name was not put back to its checkpoint '$($machine.checkpoint)': $($_.Exception.Message)"; Say "  $($script:runError[-1])" }
    }
}

# --- each VM -------------------------------------------------------------------------------------------------------------------
# First every VM is reached, locked, prepared and (with sharing) checked; a VM found without its own rule that blocks the sharing
# program, or with an earlier test's rules left in it, stops the whole run before any step, rather than half an hour in. Then the
# steps run, one VM after the other.
$sharing = [bool]($config.PSObject.Properties.Name -contains 'sharing' -and $null -ne $config.sharing)
$script:runError = @()
$ready = New-Object System.Collections.Generic.List[object]
$refused = @()
$i = 0
# however the loops end (an error, exit, or Ctrl+C: about_Try_Catch_Finally), the PC's locks on the VMs are let go
try {
    foreach ($name in $toRun) {
        $i++
        $machine = @($table | Where-Object { $_.name -eq $name })[0]
        $script:VmEvidence = Join-Path $evidence $name
        New-Item -ItemType Directory -Force -Path $script:VmEvidence | Out-Null
        $drive = "SGCL$i"
        $restored = $false
        Say "$name ($($machine.address)), Windows $($machine.windows)"
        try {
            $saved = Import-Clixml -LiteralPath ([Environment]::ExpandEnvironmentVariables([string]$machine.credentialFile))
            $cred = New-Object Management.Automation.PSCredential ([string]$machine.user), $saved.Password
            if (-not @(Get-VmLockKey $machine).Count) { throw [InvalidOperationException]::new('the list gives it neither a Hyper-V name (vmName) nor an address') }
            if (-not (Enter-VmLock $machine)) { throw [InvalidOperationException]::new('it is in use by another run on this PC') }
            if (Test-HasCheckpoint $machine) {
                # never under another run: one that an older copy of this tool started takes no mutex, so its drop share is read too
                $no = Get-RestoreRefusal ([string](Get-VM -Name ([string]$machine.vmName) -ErrorAction Stop).State) {
                    try {
                        Connect-Drop $machine $drive $cred $false
                        [bool]@(Get-ChildItem -LiteralPath "${drive}:\" -Force -ErrorAction Stop | Where-Object { $_.Name -eq 'lifecycle.lock' }).Count
                    } finally { Remove-PSDrive -Name $drive -Force -ErrorAction SilentlyContinue }
                }
                if ($no) { throw [InvalidOperationException]::new("${no}: it was not put back to its checkpoint") }
                Restore-TestCheckpoint $machine 'Before the run'
                $restored = $true
            }
            Connect-Drop $machine $drive $cred $restored
        } catch {
            $script:runError += "$name could not be reached: $($_.Exception.Message)"; Say "  $($script:runError[-1])"
            if ($restored) { try { Restore-TestCheckpoint $machine 'After the run' } catch { $script:runError += "$name was not put back to its checkpoint '$($machine.checkpoint)': $($_.Exception.Message)"; Say "  $($script:runError[-1])" } }
            continue
        }
        # one run at a time in a VM: the lock is made only if there is none, and removed only by the run that made it
        $lock = (Get-PSDrive $drive).Root + '\lifecycle.lock'
        try {
            $fs = [IO.File]::Open($lock, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            try { $b = $utf8.GetBytes("$runId $((Get-Date).ToString('o'))`n"); $fs.Write($b, 0, $b.Length) } finally { $fs.Dispose() }
        } catch {
            $age = try { '{0:0} min old' -f ((Get-Date) - (Get-Item -LiteralPath $lock).LastWriteTime).TotalMinutes } catch { 'of unknown age' }
            $script:runError += "$name is in use by another run (its lock $lock is $age; remove it only when no run is going)"
            Say "  $($script:runError[-1])"
            Remove-PSDrive -Name $drive -Force -ErrorAction SilentlyContinue
            continue
        }
        $box = [pscustomobject]@{ name = $name; machine = $machine; drive = $drive; lock = $lock; vmRun = "${drive}:\lifecycle\$runId"; evidence = $script:VmEvidence; online = $false }
        $vmRun = $box.vmRun
        try {
            foreach ($d in @('sys', 'user', 'out')) { if (-not (Test-Path -LiteralPath "${drive}:\$d")) { throw "its drop share has no $d folder (is the guest agent set up?)" } }
            New-Item -ItemType Directory -Force -Path "$vmRun\out\shots" | Out-Null
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'lifecycle/Lifecycle-Guest.ps1') -Destination "$vmRun\Lifecycle-Guest.ps1"
            if ($sharing) {
                foreach ($f in @('lifecycle/Lifecycle-Sharing.ps1', 'lifecycle/Probe.cs', 'SgcLifecycle.psm1')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination "$vmRun\$(Split-Path -Leaf $f)" }
            }
            [IO.File]::WriteAllText(((Get-PSDrive $drive).Root + "\lifecycle\$runId\config.json"), $committed.Text, $utf8)
            $files = [ordered]@{ installer = $runInfo.installer.name; previous = $(if ($prev) { $prev.name } else { '' }) }
            [IO.File]::WriteAllText(((Get-PSDrive $drive).Root + "\lifecycle\$runId\files.json"), ($files | ConvertTo-Json), $utf8)
            Say '  copying the installer in'
            Copy-Item -LiteralPath $installerPath -Destination "$vmRun\$($runInfo.installer.name)"
            if ($prev) { Copy-Item -LiteralPath $prev.path -Destination "$vmRun\$($prev.name)" }

            # (a VM just started from its checkpoint may take a while to run its agent)
            [void](Invoke-Guest $machine $drive 'sys' 'prepare' 'prepare' '' $(if ($restored) { 480 } else { 120 }))
            if (-not (Test-Path -LiteralPath "$vmRun\out\prepare.json")) { throw 'it could not be prepared' }
            # A VM with no reboot task (none listed, or none in the VM) has nothing to pause: that is fine and says nothing. A task that is
            # there and cannot be paused fails the job in the guest.
            [void](Get-Content -LiteralPath "$vmRun\out\prepare.json" -Raw -Encoding UTF8 | ConvertFrom-Json)
            if ($sharing) {
                # the same reading the record is judged by (SgcLifecycle.psm1); a check that could not be made refuses the VM like one that failed
                $why = try {
                    [void](Invoke-Guest $machine $drive 'sys' 'sharing-precheck' 'sharing-precheck' '' 120)
                    Get-LifecycleSharingPrecheckProblem (Read-GuestJson $drive 'sharing-precheck.json') ([string]$name)
                } catch { "the check before the run could not be made: $($_.Exception.Message)" }
                if ($why) { $refused += "${name}: $why"; Say "  $($refused[-1])" }
            }
            $ready.Add($box)
        } catch {
            $script:runError += "$name stopped: $($_.Exception.Message)"
            Say "  $($script:runError[-1])"
            Close-Vm $box
        }
    }

    if ($refused.Count) {
        foreach ($box in $ready) { Close-Vm $box }
        foreach ($e in $script:runError) { Say "  $e" }
        Stop-Run ("No step was run. " + ($refused -join ' ') + " (Evidence: $evidence.)")
    }

    foreach ($box in $ready) {
        $name = $box.name; $machine = $box.machine; $drive = $box.drive; $vmRun = $box.vmRun
        $script:VmEvidence = $box.evidence
        Say "$name, the steps"
        try {
            $otherSession = Test-LifecycleOtherSession $config
            $phase = ''
            foreach ($st in $plan) {
                if ($st.Phase -ne $phase) {
                    $phase = $st.Phase
                    Reset-Vm $machine $drive "reset-$phase"
                }
                Say "  $($st.Id)"
                $kind = if ($st.Action -in @('window-installer', 'window-apps', 'start-app', 'previous-open', 'set-up-sharing', 'open-app', 'save-places', 'put-personal', 'window-raised')) { 'user' } elseif ($st.Action -eq 'previous-install' -and [string]$config.previous.session -eq 'user') { 'user' } else { 'sys' }
                $limit = if ($kind -eq 'user' -and $st.Action -notin @('previous-install', 'open-app', 'save-places')) { $windowSeconds } else { $quietSeconds }
                # a repair is tried on a damaged app: its program is taken away first, and the repair must put it back (not with the app open)
                if ($st.Damage -eq $true) { [void](Invoke-Guest $machine $drive 'sys' 'damage' $st.Id '' 120) }
                # sharing is set up only once a firewall rule is seen to block its program from the internet (the guest refuses otherwise)
                if ($st.Action -eq 'set-up-sharing') { [void](Invoke-Guest $machine $drive 'sys' 'sharing-guard' $st.Id '' 120) }
                if ($st.Action -eq 'prove-network') {
                    $mac = ''
                    $box.online = $true
                    try { $mac = Add-InternetAdapter $machine } catch { Say "    the VM could not be given the internet: $($_.Exception.Message)" }
                    [void](Invoke-Sharing $machine $drive 'sys' 'prove-network' $st.Id 900 $mac)
                    # without a proof sharing is never let out, so the VM has no more use for the internet (sharing is still turned off at the end)
                    $proof = Read-GuestJson $drive "$($st.Id).run.json"
                    if ($null -eq $proof -or $proof.ok -ne $true) { Remove-InternetAdapter $machine }
                } elseif ($st.Action -eq 'prove-sharing') {
                    Invoke-SharingProof $machine $drive $st
                    Remove-InternetAdapter $machine
                    $box.online = $false
                } elseif ($st.Action -ne 'state') { [void](Invoke-Guest $machine $drive $kind $st.Action $st.Id $st.Rules $limit $st.OpenedBy) }
                # the second copy, in session 0, opened with the first and left running for the job after it
                if ($st.Action -eq 'open-app' -and $otherSession) { [void](Invoke-Guest $machine $drive 'sys' 'open-other' $st.Id '' $quietSeconds) }
                # no state after an opening: taking a state ends the app's processes, and the job after it is to find them running
                # (save-places ends the app itself)
                if ($st.Expect -notin @('hash', 'started', 'running', 'network-proved', 'sharing-proved', 'places-saved', 'personal-put')) { [void](Invoke-Guest $machine $drive 'sys' 'state' $st.Id '' 120) }
            }
            Reset-Vm $machine $drive 'reset-end'
        } catch {
            $script:runError += "$name stopped: $($_.Exception.Message)"
            Say "  $($script:runError[-1])"
        } finally {
            Close-Vm $box
        }
    }
} finally {
    Exit-VmLocks
}
$runInfo.finished = (Get-Date).ToString('o')
$runInfo.problems = @($script:runError)
[IO.File]::WriteAllText((Join-Path $evidence 'run.json'), (($runInfo | ConvertTo-Json -Depth 6) + "`n"), $utf8)
$recordPath = New-LifecycleRecord $evidence
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
Say "Record: $recordPath"
Say "Verdict: $($record.verdict) (install $($record.install), repair $($record.repair), upgrade $($record.upgrade), uninstall $($record.uninstall)); Windows $(@($record.windows) -join ', ')"
if ($record.PSObject.Properties.Name -contains 'updateCommand') {
    Say "The previous release's own update command: $($record.updateCommand)$(if ($record.updateCommand -eq 'nothing to run yet') { ' (NOT A PASS: lifecycle.json says that no release before this one updates itself)' })"
}
foreach ($s in @($record.steps | Where-Object { $_.result -ne 'pass' })) { Say "  FAIL $($s.vm) $($s.step): $($s.why)" }
foreach ($e in $script:runError) { Say "  $e" }
if ($record.verdict -eq 'PASS') { exit 0 } else { exit 1 }
