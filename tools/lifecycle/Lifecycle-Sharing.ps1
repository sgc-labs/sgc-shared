# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
Runs INSIDE a throwaway test VM only, put there by tools/Invoke-InstallerLifecycle.ps1 beside Lifecycle-Guest.ps1: the proof that sharing
really works, through Cloudflare WARP and no other way. One action per call; it writes what it saw to <Run>\out\
as JSON and pictures, and the runner judges nothing here (tools/SgcLifecycle.psm1 does, from those files).

  prove-network (SYSTEM) -InternetMac <the internet adapter's MAC>: Cloudflare WARP (installed from Cloudflare's own address, only if its
                signature is valid and Cloudflare's, when the VM has none), then a firewall rule that blocks the sharing program on every
                adapter but WARP's, proved by the proof program (Probe.cs) at the sharing program's own path, with WARP connected and
                disconnected. The VM's own all-program block is put back before it ends.
  sharing-on    (SYSTEM) only after a proof in this run: turns the VM's all-program block off, the narrower rules staying, and restarts the
                sharing services
  guard         (SYSTEM) WARP connected, the trace says warp=on, the rules on and covering every adapter but WARP's, firewall on, nothing
                overriding block rules, and no program of the sharing program's name run from anywhere the rules do not name. When any
                of that fails, sharing is stopped at once.
  status        (the signed-in person's session) what the app's status says (lifecycle.json sharing.prove.status), and a picture
  sharing-off   (SYSTEM) ends the app, stops sharing, turns the VM's block on again, removes this run's rules and the WARP it installed

No address is ever written: text from outside goes through Hide-Address, and the proof program prints only salted hashes of what the
internet saw. Windows PowerShell 5.1.
#>
param(
    [Parameter(Mandatory)][string]$Action,
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$Step,
    [string[]]$Allowed = @(),
    [string]$InternetMac = '',
    [int]$Number = 0
)
$ErrorActionPreference = 'Stop'
$names = @($Allowed | ForEach-Object { ([string]$_) -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($names -notcontains $env:COMPUTERNAME -or (Get-CimInstance Win32_ComputerSystem).Model -ne 'Virtual Machine') { throw 'Not a test VM.' }
$out = Join-Path $Run 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$utf8 = New-Object Text.UTF8Encoding $false
$config = Get-Content -LiteralPath (Join-Path $Run 'config.json') -Raw | ConvertFrom-Json
$program = [Environment]::ExpandEnvironmentVariables([string]$config.sharing.block)
$services = @($config.sharing.services | Where-Object { $_ } | ForEach-Object { [string]$_ })
$programName = [IO.Path]::GetFileNameWithoutExtension($program)
$warpCli = Join-Path $env:ProgramFiles 'Cloudflare\Cloudflare WARP\warp-cli.exe'
# neither name matches what the app owns (owns.namePattern), so the state taken after the removal never counts them as the app's
$ruleOut = 'LifecycleGuard-Out'
$ruleIn = 'LifecycleGuard-In'
$work = Join-Path $Run 'warp'
$statePath = Join-Path $Run 'sharing-state.json'

function Save-Json([string]$Name, $Object) { [IO.File]::WriteAllText((Join-Path $out $Name), (($Object | ConvertTo-Json -Depth 8) + "`n"), $utf8) }
function Get-Now { (Get-Date).ToString('o') }

# What this run changed in the VM, written before each change, so that sharing-off can undo it even after a failure.
function Get-RunState {
    $s = [ordered]@{ disabledBlocks = @(); warpInstalledByRun = $false; warpConnectedByRun = $false; proven = $false; msi = '' }
    if (Test-Path -LiteralPath $statePath) {
        $j = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        foreach ($p in $j.PSObject.Properties) { $s[$p.Name] = $p.Value }
    }
    return $s
}
function Save-RunState($State) { [IO.File]::WriteAllText($statePath, (($State | ConvertTo-Json -Depth 4) + "`n"), $utf8) }

# Every address-looking piece of outside text is replaced, private ones too: nothing here needs an address.
function Hide-Address([string]$Text) {
    if (-not $Text) { return $Text }
    $t = [regex]::Replace($Text, '(?<![0-9.])(?:[0-9]{1,3}\.){3}[0-9]{1,3}(?![0-9])', '[address]')
    # IPv6: the full form (8 groups), or any form with '::' next to a group (times such as 12:34:56 are left alone)
    $t = [regex]::Replace($t, '(?i)(?<![0-9a-f:])(?:[0-9a-f]{1,4}:){7}[0-9a-f]{1,4}(?![0-9a-f:])', '[address]')
    $t = [regex]::Replace($t, '(?i)(?<![0-9a-f:])(?:(?:[0-9a-f]{1,4}:)+:(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*)?|::[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*)(?![0-9a-f:])', '[address]')
    return $t
}

function Invoke-Cli([string]$Exe, [string[]]$Arguments, [int]$Seconds = 60) {
    $psi = New-Object Diagnostics.ProcessStartInfo $Exe
    $psi.Arguments = ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
    $p = [Diagnostics.Process]::Start($psi)
    $so = $p.StandardOutput.ReadToEndAsync(); $se = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($Seconds * 1000)) { try { $p.Kill() } catch { }; return [pscustomobject]@{ exit = -1; text = 'timed out' } }
    $p.WaitForExit()
    return [pscustomobject]@{ exit = $p.ExitCode; text = (([string]$so.Result + [string]$se.Result).Trim()) }
}
function Invoke-Warp([string[]]$Arguments) { Invoke-Cli $warpCli (@('--accept-tos') + $Arguments) 60 }
function Get-WarpStatus {
    if (-not (Test-Path -LiteralPath $warpCli)) { return 'not installed' }
    return (Hide-Address (Invoke-Warp @('status')).text)
}
function Test-WarpConnected { (Get-WarpStatus) -match '(?m)Status update:\s*Connected' }
function Wait-Warp([bool]$Connected, [int]$Seconds) {
    $until = (Get-Date).AddSeconds($Seconds)
    while ((Test-WarpConnected) -ne $Connected -and (Get-Date) -lt $until) { Start-Sleep -Seconds 3 }
}

# Cloudflare's trace as Windows' own route sees it: warp=on|off and the place, never the address.
function Get-Trace {
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $b = (Invoke-WebRequest -UseBasicParsing -Uri 'https://www.cloudflare.com/cdn-cgi/trace' -TimeoutSec 15).Content
        $o = @{}
        foreach ($l in ($b -split "`n")) { if ($l -match '^(warp|colo|loc)=(.*)$') { $o[$Matches[1]] = $Matches[2].Trim() } }
        return [pscustomobject]@{ ok = $true; warp = [string]$o['warp']; colo = [string]$o['colo']; loc = [string]$o['loc']; error = '' }
    } catch { return [pscustomobject]@{ ok = $false; warp = ''; colo = ''; loc = ''; error = (Hide-Address $_.Exception.Message) } }
}

function Get-WarpAdapter { @(Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.InterfaceDescription -match 'Cloudflare WARP' -or $_.Name -eq 'CloudflareWARP' }) | Select-Object -First 1 }

# Every interface Windows can send on (IP interfaces), but loopback and WARP's: what the kill switch must cover.
function Get-MustBlock {
    $warp = Get-WarpAdapter
    $all = @(Get-NetIPInterface -ErrorAction SilentlyContinue | ForEach-Object { [string]$_.InterfaceAlias } | Sort-Object -Unique)
    @($all | Where-Object { $_ -notmatch '^Loopback Pseudo-Interface' -and (-not $warp -or $_ -ne [string]$warp.Name) })
}

function Get-ProgramRules([string]$Store = 'PersistentStore') {
    @(Get-NetFirewallApplicationFilter -PolicyStore $Store -ErrorAction Stop | Where-Object { [Environment]::ExpandEnvironmentVariables([string]$_.Program) -eq $program } | ForEach-Object { $_ | Get-NetFirewallRule })
}

# Whether a rule (enabled or not) blocks a program from sending anything: outbound, to any address and port, through any interface and
# interface type, any protocol, every profile and platform, for every user, service, package and app, unauthenticated traffic
# included. Each other value is a condition the traffic must match for the rule to apply (New-NetFirewallRule), so a rule with any
# of them set is narrower. The same text is in Lifecycle-Guest.ps1 and Lifecycle-Sharing.ps1, and a test holds them equal.
function Test-BlocksEverything($Rule) {
    if ([string]$Rule.Direction -ne 'Outbound' -or [string]$Rule.Action -ne 'Block' -or [string]$Rule.Profile -ne 'Any') { return $false }
    $any = { param($v) (@($v) -join ',') -eq 'Any' }
    $none = { param($v) (@(@($v) | Where-Object { $null -ne $_ -and [string]$_ -ne '' }) -join '') -eq '' }
    # a condition this Windows does not have (an older name, or one added later) narrows nothing
    $anyIf = { param($o, $n) $o.PSObject.Properties.Name -notcontains $n -or (& $any $o.$n) }
    $app = $Rule | Get-NetFirewallApplicationFilter; $ad = $Rule | Get-NetFirewallAddressFilter; $if = $Rule | Get-NetFirewallInterfaceFilter
    $pf = $Rule | Get-NetFirewallPortFilter; $it = $Rule | Get-NetFirewallInterfaceTypeFilter; $sv = $Rule | Get-NetFirewallServiceFilter
    $sf = $Rule | Get-NetFirewallSecurityFilter
    return [bool]((& $none $Rule.Owner) -and (& $none $Rule.Platform) -and (& $none $Rule.PackageFamilyName) -and (& $none $Rule.PolicyAppId) -and
        (& $none $Rule.RemoteDynamicKeywordAddresses) -and (& $none $app.Package) -and
        (& $any $ad.RemoteAddress) -and (& $any $ad.LocalAddress) -and (& $any $if.InterfaceAlias) -and [string]$it.InterfaceType -eq 'Any' -and
        (& $any $pf.Protocol) -and (& $any $pf.LocalPort) -and (& $any $pf.RemotePort) -and (& $any $pf.IcmpType) -and (& $anyIf $pf 'DynamicTarget') -and (& $anyIf $pf 'DynamicTransport') -and
        (& $any $sv.Service) -and (& $any $sf.LocalUser) -and (& $any $sf.RemoteUser) -and (& $any $sf.RemoteMachine) -and
        [string]$sf.Authentication -eq 'NotRequired' -and [string]$sf.Encryption -eq 'NotRequired')
}

# The VM's own rules that block the sharing program from everything (Test-BlocksEverything, as Lifecycle-Guest.ps1's sharing-guard
# judges them), enabled or not. A narrower rule, such as the app's own for the home network, is not one of them and is never touched.
function Get-AllBlocks([string]$Store = 'PersistentStore') {
    foreach ($r in @(Get-ProgramRules $Store)) {
        if ($r.Name -notin @($ruleOut, $ruleIn) -and (Test-BlocksEverything $r)) { $r }
    }
}

# What keeps a block rule from holding at all (the same function as Lifecycle-Guest.ps1's, where it is described).
function Get-FirewallProblem {
    # the interfaces a profile leaves out are read from the PC's own settings and from Group Policy's as well: nothing documents that
    # the active store carries them
    $skips = @{}
    $active = @(Get-NetFirewallProfile -PolicyStore ActiveStore -ErrorAction Stop)
    foreach ($p in @($active) + @(foreach ($store in 'PersistentStore', 'RSOP') { Get-NetFirewallProfile -PolicyStore $store -ErrorAction Stop })) {
        $skips["$($p.Name)"] = @(@($skips["$($p.Name)"]) + @(@($p.DisabledInterfaceAliases) | ForEach-Object { [string]$_ }) | Where-Object { $_ -and $_ -ne 'NotConfigured' } | Select-Object -Unique)
    }
    if (-not $active.Count) { 'the firewall has no profile in force' }
    foreach ($p in $active) {
        if ([string]$p.Enabled -ne 'True') { "firewall profile $($p.Name) is off" }
        # then only Group Policy's own rules apply, and a rule made on the PC, block or not, does nothing (AllowLocalFirewallRules)
        if ([string]$p.AllowLocalFirewallRules -eq 'False') { "firewall profile $($p.Name) leaves out the PC's own rules" }
        # the profile's settings, its rules among them, do not apply to these interfaces (Set-NetFirewallProfile -DisabledInterfaceAliases)
        $skip = @($skips["$($p.Name)"])
        if ($skip.Count) { "firewall profile $($p.Name) is off for $($skip -join ', ')" }
    }
    if ([string](Get-Service MpsSvc -ErrorAction Stop).Status -ne 'Running') { 'the Windows Defender Firewall service is not running' }
    $over = @(Get-NetFirewallSecurityFilter -All -PolicyStore ActiveStore -ErrorAction Stop | Where-Object { [string]$_.OverrideBlockRules -eq 'True' } | ForEach-Object {
            $r = $_ | Get-NetFirewallRule -ErrorAction Stop
            if ($r -and [string]$r.Enabled -eq 'True') { [string]$r.DisplayName }
        })
    if ($over.Count) { "rules override block rules: $($over -join ', ')" }
}

# Why the VM's own block is not on again, one line each; none when it is: a rule of its own in force, and a firewall that holds it.
# What cannot be read is a reason too.
function Get-BlockProblem {
    try {
        if (-not @(Get-AllBlocks 'ActiveStore' | Where-Object { [string]$_.Enabled -eq 'True' }).Count) { 'no rule blocks the sharing program from everything again' }
        Get-FirewallProblem
    } catch { "whether the sharing program is blocked again could not be read: $($_.Exception.Message)" }
}

# What is wrong with this run's two rules and the firewall under them, one line each, as the firewall is in force (the active store,
# with Group Policy's settings and rules merged in), not as the local store alone says.
function Get-RuleProblem {
    $must = @(Get-MustBlock)
    foreach ($n in @($ruleOut, $ruleIn)) {
        $r = Get-NetFirewallRule -Name $n -PolicyStore ActiveStore -ErrorAction SilentlyContinue
        if (-not $r) { "rule $n is missing"; continue }
        $app = $r | Get-NetFirewallApplicationFilter; $if = $r | Get-NetFirewallInterfaceFilter; $ad = $r | Get-NetFirewallAddressFilter; $pf = $r | Get-NetFirewallPortFilter
        if ([string]$r.Enabled -ne 'True' -or [string]$r.Action -ne 'Block' -or [string]$r.Profile -ne 'Any') { "rule $n is $($r.Enabled) $($r.Action) $($r.Profile)" }
        if ([Environment]::ExpandEnvironmentVariables([string]$app.Program) -ne $program) { "rule $n names another program" }
        if ((@($ad.RemoteAddress) -join ',') -ne 'Any' -or [string]$pf.Protocol -ne 'Any') { "rule $n is narrowed" }
        $covered = @(@($if.InterfaceAlias) | ForEach-Object { [string]$_ })
        $missing = @($must | Where-Object { $covered -notcontains $_ })
        if ($missing.Count) { "rule $n does not cover: $($missing -join ', ')" }
    }
    Get-FirewallProblem
}

function Get-SharingProcesses { @(Get-Process -Name $programName -ErrorAction SilentlyContinue) }
# Those of them that are the sharing program itself. The rules are on its path, so one run from anywhere else, or from a path that
# cannot be read, goes wherever it likes.
function Get-AtProgram($Processes, [string]$Path) { @(@($Processes) | Where-Object { $null -ne $_ -and [string]$_.Path -eq $Path }) }
# The app the status step opened must not outlive the proof: what follows removes a closed app, as the rest of this phase does.
function Stop-App {
    $find = { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match [string]$config.sharing.processPattern }) }
    & $find | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
    return (-not @(& $find).Count)
}
function Stop-Sharing {
    foreach ($n in $services) { if (Get-Service -Name $n -ErrorAction SilentlyContinue) { try { Stop-Service -Name $n -Force -ErrorAction Stop } catch { } } }
    Get-SharingProcesses | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 3
    return (-not (Get-SharingProcesses).Count)
}

# Cloudflare's own installer, from Cloudflare's own address, installed only when Windows says its signature is valid and Cloudflare's.
function Install-Warp($State, $Seen) {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $req = [Net.HttpWebRequest]::Create('https://downloads.cloudflareclient.com/v1/download/windows/ga')
    $req.AllowAutoRedirect = $true; $req.UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'
    $resp = $req.GetResponse()
    $final = $resp.ResponseUri
    if ($final.Scheme -ne 'https' -or $final.Host -notmatch '(^|\.)cloudflareclient\.com$') { $resp.Close(); throw "the download went to $($final.Host), not Cloudflare's own address" }
    $file = Join-Path $work 'Cloudflare_WARP.msi'
    $fs = [IO.File]::Create($file)
    try { $resp.GetResponseStream().CopyTo($fs) } finally { $fs.Dispose(); $resp.Close() }
    $sig = Get-AuthenticodeSignature -LiteralPath $file
    $Seen.url = $final.AbsoluteUri; $Seen.sha256 = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    $Seen.signature = [string]$sig.Status; $Seen.signer = [string]$sig.SignerCertificate.Subject
    if ($Seen.signature -ne 'Valid' -or $Seen.signer -notmatch 'O="?Cloudflare, Inc\.?"?') { throw "the download's signature is $($Seen.signature) by '$($Seen.signer)': not installed" }
    $State.warpInstalledByRun = $true; $State.msi = $file; Save-RunState $State
    $p = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList "/i `"$file`" /qn /norestart /l*v `"$(Join-Path $out "$Step.warp.msi.log")`"" -PassThru -Wait
    $Seen.msiExit = $p.ExitCode
    $until = (Get-Date).AddSeconds(90)
    while (-not (Test-Path -LiteralPath $warpCli) -and (Get-Date) -lt $until) { Start-Sleep -Seconds 2 }
    if (-not (Test-Path -LiteralPath $warpCli)) { throw "WARP is not installed (msiexec exit $($p.ExitCode))" }
}

function Connect-Warp($State, $Seen) {
    if (-not (Test-Path -LiteralPath $warpCli)) { Install-Warp $State $Seen }
    $until = (Get-Date).AddSeconds(60)
    while ([string](Get-Service -Name 'CloudflareWARP' -ErrorAction SilentlyContinue).Status -ne 'Running' -and (Get-Date) -lt $until) { Start-Sleep -Seconds 2 }
    Start-Sleep -Seconds 5
    if (-not (Test-WarpConnected)) {
        $State.warpConnectedByRun = $true; Save-RunState $State
        if ($State.warpInstalledByRun) { [void](Invoke-Warp @('registration', 'new')); [void](Invoke-Warp @('mode', 'warp')) }
        [void](Invoke-Warp @('connect'))
        Wait-Warp $true 90
    }
    $Seen.status = Get-WarpStatus
    if (-not (Test-WarpConnected)) { throw 'WARP did not connect' }
}

# The topmost folder on the way to $Path that is not there yet, or ''.
function Get-FirstMissingFolder([string]$Path) {
    $missing = ''
    for ($d = Split-Path $Path; $d -and -not (Test-Path -LiteralPath $d); $d = Split-Path $d) { $missing = $d }
    return $missing
}
function Remove-MadeFolder([string]$Folder) {
    if (-not $Folder -or -not (Test-Path -LiteralPath $Folder)) { return }
    if (@(Get-ChildItem -LiteralPath $Folder -Recurse -Force -File -ErrorAction SilentlyContinue).Count) { return }
    Remove-Item -LiteralPath $Folder -Recurse -Force -ErrorAction SilentlyContinue
}

# ------------------------------------------------------------------------------------------------------------------------------------------
# The proof. The tries are judged by Get-LifecycleKillSwitchProblem (SgcLifecycle.psm1, copied here by the runner), the same function the
# record's judge and the release gate run over them afterwards.
function Invoke-NetworkProof($O, $State) {
    Import-Module (Join-Path $Run 'SgcLifecycle.psm1') -Force
    $made = Get-FirstMissingFolder $program   # what putting the proof program there will add, and so what goes again
    $free = Join-Path $work 'probe-free.exe'
    $put = $false   # true once the proof program is at the sharing program's path: only then is it removed
    try {
        if (Test-Path -LiteralPath $program) { throw 'the sharing program is already there: the proof runs before sharing is set up' }
        Connect-Warp $State $O.warp
        $warp = Get-WarpAdapter
        if (-not $warp) { throw 'no WARP adapter' }
        $mac = ($InternetMac -replace '[^0-9A-Fa-f]', '').ToUpperInvariant()
        if (-not $mac) { throw 'the runner gave no internet adapter to this VM' }
        $net = @(Get-NetAdapter | Where-Object { ($_.MacAddress -replace '[^0-9A-Fa-f]', '').ToUpperInvariant() -eq $mac }) | Select-Object -First 1
        if (-not $net) { throw "no adapter with the internet adapter's MAC" }
        $O.warpAdapter = $warp.Name; $O.internetAdapter = $net.Name
        $until = (Get-Date).AddSeconds(90)
        do { $v4 = @(Get-NetIPAddress -InterfaceIndex $net.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.PrefixOrigin -ne 'WellKnown' -and $_.IPAddress -notmatch '^169\.254\.' }) | Select-Object -First 1; if ($v4) { break }; Start-Sleep -Seconds 3 } while ((Get-Date) -lt $until)
        if (-not $v4) { throw 'the internet adapter has no IPv4 address' }
        $bind = [string]$v4.IPAddress   # kept in memory only, passed to the proof program; never written

        $must = @(Get-MustBlock)
        if ($must -notcontains $net.Name) { throw "the internet adapter $($net.Name) is not among the adapters to block" }
        foreach ($n in @($ruleOut, $ruleIn)) { Remove-NetFirewallRule -Name $n -ErrorAction SilentlyContinue }
        New-NetFirewallRule -Name $ruleOut -DisplayName 'Installer test: kept off every adapter but WARP (out)' -Group 'SGC installer test' -Direction Outbound -Action Block -Program $program -InterfaceAlias $must -Profile Any -Enabled True | Out-Null
        New-NetFirewallRule -Name $ruleIn -DisplayName 'Installer test: kept off every adapter but WARP (in)' -Group 'SGC installer test' -Direction Inbound -Action Block -Program $program -InterfaceAlias $must -Profile Any -Enabled True | Out-Null
        # the VM's all-program block, turned off for the proof only
        $blocks = @(Get-AllBlocks | Where-Object { [string]$_.Enabled -eq 'True' })
        $State.disabledBlocks = @($blocks | ForEach-Object { [string]$_.Name }); Save-RunState $State
        $O.blocksTurnedOff = @($blocks | ForEach-Object { [string]$_.DisplayName })
        foreach ($r in $blocks) { Disable-NetFirewallRule -Name $r.Name }
        $O.ruleProblems = @(Get-RuleProblem)
        if ($O.ruleProblems.Count) { throw "the firewall is not as it must be: $($O.ruleProblems -join '; ')" }

        New-Item -ItemType Directory -Force -Path (Split-Path $program), $work | Out-Null
        $c = Invoke-Cli (Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') @('/nologo', '/optimize+', '/target:exe', "/out:$free", (Join-Path $Run 'Probe.cs')) 120
        if ($c.exit -ne 0) { throw "the proof program did not compile: $($c.text)" }
        Copy-Item -LiteralPath $free -Destination $program
        $put = $true
        $salt = [Guid]::NewGuid().ToString('N')   # in memory only
        $try = {
            param($label, $exe, $mode, $from, [int]$most = 1)   # more than 1 only for the tries that must succeed
            for ($n = 1; ; $n++) {
                $r = Invoke-Cli $exe @($mode, $from, $salt) 60
                $line = $r.text -split "`n" | Where-Object { $_ -match '^result=' } | Select-Object -First 1
                $p = @{}; foreach ($kv in ("$line".Trim() -split ' ')) { $a = $kv -split '=', 2; if ($a.Count -eq 2) { $p[$a[0]] = $a[1] } }
                if (-not $p['result']) { $p['result'] = 'none'; $p['code'] = Hide-Address "exit $($r.exit) $($r.text)" }
                if ($p['result'] -eq 'ok' -or $n -ge $most) { break }
                Start-Sleep -Seconds 10
            }
            $O.tries[$label] = [pscustomobject]@{ time = (Get-Date).ToString('HH:mm:ss'); result = [string]$p['result']; code = [string]$p['code']; warp = [string]$p['warp']; seen = [string]$p['seen']; attempts = $n }
        }
        # WARP connected
        & $try 'warpOn-ruled-tcp' $program 'tcp' '-' 3
        & $try 'warpOn-ruled-udp' $program 'udp' '-'
        & $try 'warpOn-ruled-tcp-bound' $program 'tcp' $bind
        & $try 'warpOn-ruled-udp-bound' $program 'udp' $bind
        & $try 'warpOn-free-tcp-bound' $free 'tcp' $bind
        # WARP disconnected; the network settles before anything is tried: a block only means something where the internet answers
        [void](Invoke-Warp @('disconnect'))
        Wait-Warp $false 60
        $until = (Get-Date).AddSeconds(180); do { $t = Get-Trace; if ($t.ok -and $t.warp -eq 'off') { break }; Start-Sleep -Seconds 5 } while ((Get-Date) -lt $until)
        $O.traceOff = $t
        & $try 'warpOff-ruled-tcp' $program 'tcp' '-'
        & $try 'warpOff-ruled-udp' $program 'udp' '-'
        & $try 'warpOff-free-tcp' $free 'tcp' '-' 3
        & $try 'warpOff-free-udp' $free 'udp' '-' 3
        # connected again
        [void](Invoke-Warp @('connect'))
        Wait-Warp $true 90
        Start-Sleep -Seconds 5
        & $try 'warpOnAgain-ruled-tcp' $program 'tcp' '-' 3
        if (-not (Test-WarpConnected)) { throw 'WARP did not connect again' }
        $O.problems = @(Get-LifecycleKillSwitchProblem ([pscustomobject]$O.tries))
    } finally {
        # the proof program goes; the folders made for it go, unless a file is in them; the VM's block goes back on, whatever happened
        if ($put) { Remove-Item -LiteralPath $program -Force -ErrorAction SilentlyContinue }
        Remove-MadeFolder $made
        Remove-Item -LiteralPath $free -Force -ErrorAction SilentlyContinue
        foreach ($n in @($State.disabledBlocks)) { Enable-NetFirewallRule -Name $n -ErrorAction SilentlyContinue }
        $O.blockPutBack = -not @(Get-BlockProblem).Count
        $O.probeLeft = [bool]($put -and (Test-Path -LiteralPath $program))
    }
}

# ------------------------------------------------------------------------------------------------------------------------------------------
# The app's window (the person's session), after Lifecycle-Guest.ps1's window driver: opened as the person opens it, never ended.
function Get-AppStatus {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
    if (-not ('SgcShare.N' -as [type])) {
        Add-Type -Namespace SgcShare -Name N -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);'
    }
    [void][SgcShare.N]::SetProcessDPIAware()
    $id = [string]$config.sharing.prove.status
    $byId = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::AutomationIdProperty), $id
    $find = {
        $ids = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match [string]$config.sharing.processPattern } | ForEach-Object Id)
        foreach ($w in @([Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition))) {
            try {
                if ($ids -notcontains $w.Current.ProcessId) { continue }
                $e = $w.FindFirst('Descendants', $byId)
                if ($e) { return [pscustomobject]@{ window = $w; element = $e } }
            } catch { }
        }
    }
    $hit = & $find
    if (-not $hit -and (Test-Path -LiteralPath ([string]$config.app.program))) {
        Start-Process -FilePath ([string]$config.app.program) | Out-Null
        $until = (Get-Date).AddSeconds(40)
        while (-not $hit -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 500; $hit = & $find }
        if ($hit) { Start-Sleep -Seconds 2; $hit = & $find }
    }
    $o = [ordered]@{ computer = $env:COMPUTERNAME; time = (Get-Now); number = $Number; window = [bool]$hit; status = ''; level = ''; picture = '' }
    if (-not $hit) { return $o }
    try { $wp = $hit.window.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern); if ([string]$wp.Current.WindowVisualState -eq 'Minimized') { $wp.SetWindowVisualState('Normal') } } catch { }
    $o.status = Hide-Address ([string]$hit.element.Current.Name)
    $o.level = [string]$hit.element.Current.ItemStatus
    # a picture whenever the words change
    $last = Join-Path $Run 'sharing-last.txt'
    $was = if (Test-Path -LiteralPath $last) { Get-Content -LiteralPath $last -Raw } else { '' }
    if ($was -ne $o.status) {
        [IO.File]::WriteAllText($last, $o.status, $utf8)
        try { $hit.window.SetFocus(); Start-Sleep -Milliseconds 500 } catch { }
        $shots = Join-Path $out 'shots'; New-Item -ItemType Directory -Force -Path $shots | Out-Null
        $b = New-Object Drawing.Bitmap ([SgcShare.N]::GetSystemMetrics(0)), ([SgcShare.N]::GetSystemMetrics(1))
        $g = [Drawing.Graphics]::FromImage($b)
        try { $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $name = "$Step-status-$Number.png"; $b.Save((Join-Path $shots $name)); $o.picture = "shots/$name" } catch { $o.picture = '' } finally { $g.Dispose(); $b.Dispose() }
    }
    return $o
}

# ------------------------------------------------------------------------------------------------------------------------------------------
$head = [ordered]@{ computer = $env:COMPUTERNAME; step = $Step; action = $Action; time = (Get-Now) }
switch ($Action) {
    'prove-network' {
        $o = [ordered]@{}; foreach ($k in $head.Keys) { $o[$k] = $head[$k] }
        $o.program = [string]$config.sharing.block; $o.warp = [ordered]@{}; $o.tries = [ordered]@{}; $o.problems = @(); $o.error = ''
        $state = Get-RunState
        try { Invoke-NetworkProof $o $state }
        catch { $o.error = Hide-Address "stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" }
        $o.ok = (-not $o.error -and -not @($o.problems).Count -and $o.blockPutBack -eq $true -and -not $o.probeLeft)
        $state.proven = [bool]$o.ok; Save-RunState $state
        if (-not $o.ok) { foreach ($n in @($ruleOut, $ruleIn)) { if ($o.blockPutBack -eq $true) { Remove-NetFirewallRule -Name $n -ErrorAction SilentlyContinue } } }
        Save-Json "$Step.run.json" ([pscustomobject]$o)
        if ($o.ok) { 'proven' } else { "NOT proven: $($o.error) $($o.problems -join '; ')" }
    }
    'sharing-on' {
        $o = [ordered]@{}; foreach ($k in $head.Keys) { $o[$k] = $head[$k] }
        $o.action = 'prove-sharing'; $o.ok = $false; $o.error = ''
        try {
            $state = Get-RunState
            if (-not $state.proven) { throw 'sharing was not let out: the network was not proven in this run' }
            if (-not (Test-WarpConnected)) { throw 'WARP is not connected' }
            $trace = Get-Trace
            if (-not $trace.ok -or $trace.warp -notin @('on', 'plus')) { throw "the trace does not say warp is on (warp=$($trace.warp))" }
            $problems = @(Get-RuleProblem)
            if ($problems.Count) { throw "the firewall is not as it must be: $($problems -join '; ')" }
            $blocks = @(Get-AllBlocks | Where-Object { [string]$_.Enabled -eq 'True' })
            $state.disabledBlocks = @(@($state.disabledBlocks) + @($blocks | ForEach-Object { [string]$_.Name }) | Where-Object { $_ } | Select-Object -Unique); Save-RunState $state
            foreach ($r in $blocks) { Disable-NetFirewallRule -Name $r.Name }
            $o.blocksTurnedOff = @($blocks | ForEach-Object { [string]$_.DisplayName })
            foreach ($n in $services) { Restart-Service -Name $n -Force }
            $o.ok = $true
        } catch { $o.error = Hide-Address $_.Exception.Message }
        Save-Json "$Step.run.json" ([pscustomobject]$o)
        if ($o.ok) { 'sharing on' } else { "sharing NOT let out: $($o.error)" }
    }
    'guard' {
        $fail = New-Object System.Collections.Generic.List[string]
        try {
            if (-not (Test-WarpConnected)) { $fail.Add('WARP is not connected') }
            $warp = Get-WarpAdapter
            if (-not $warp) { $fail.Add('no WARP adapter') } elseif ([string]$warp.Status -ne 'Up') { $fail.Add("the WARP adapter is $($warp.Status)") }
            $trace = Get-Trace
            if (-not $trace.ok) { $fail.Add("the trace failed: $($trace.error)") } elseif ($trace.warp -notin @('on', 'plus')) { $fail.Add("the trace says warp=$($trace.warp)") }
            foreach ($p in @(Get-RuleProblem)) { $fail.Add($p) }
        } catch { $fail.Add((Hide-Address "the guard could not look: $($_.Exception.Message)")) }
        $found = @(Get-SharingProcesses)
        $ours = @(Get-AtProgram $found $program)
        if ($found.Count -gt $ours.Count) { $fail.Add("$($found.Count - $ours.Count) process(es) named $programName do not run from $($config.sharing.block), where the rules are") }
        $running = @($services | Where-Object { [string](Get-Service -Name $_ -ErrorAction SilentlyContinue).Status -eq 'Running' })
        $o = [ordered]@{ computer = $env:COMPUTERNAME; time = (Get-Now); number = $Number; ok = ($fail.Count -eq 0); failures = $fail.ToArray()
            servicesRunning = ($services.Count -gt 0 -and $running.Count -eq $services.Count); sharingProcesses = $ours.Count; stopped = $false }
        # the block is not certain: sharing stops at once
        if (-not $o.ok) { $o.stopped = Stop-Sharing }
        Save-Json ('{0}.guard-{1:D3}.json' -f $Step, $Number) ([pscustomobject]$o)
        if ($o.ok) { 'guard ok' } else { "guard FAILED: $($o.failures -join '; ')" }
    }
    'status' {
        $o = try { Get-AppStatus } catch { [ordered]@{ computer = $env:COMPUTERNAME; time = (Get-Now); number = $Number; window = $false; status = ''; level = ''; picture = ''; error = (Hide-Address $_.Exception.Message) } }
        Save-Json ('{0}.status-{1:D3}.json' -f $Step, $Number) ([pscustomobject]$o)
        "status: $($o.status)"
    }
    'sharing-off' {
        $o = [ordered]@{ computer = $env:COMPUTERNAME; time = (Get-Now); ok = $false; errors = @() }
        $errors = New-Object System.Collections.Generic.List[string]
        $state = Get-RunState
        $o.appEnded = Stop-App   # first, so the app is not there to start anything again
        if (-not $o.appEnded) { $errors.Add('the app is still running') }
        $o.sharingStopped = Stop-Sharing
        if (-not $o.sharingStopped) { $errors.Add('the sharing program is still running') }
        foreach ($n in @($state.disabledBlocks | Where-Object { $_ })) { Enable-NetFirewallRule -Name $n -ErrorAction SilentlyContinue }
        $not = @(Get-BlockProblem)
        $o.blockOn = -not $not.Count
        foreach ($p in $not) { $errors.Add((Hide-Address $p)) }
        # this run's rules stay, and the services stay stopped, while nothing else blocks the program
        if ($o.blockOn) { foreach ($n in @($ruleOut, $ruleIn)) { Remove-NetFirewallRule -Name $n -ErrorAction SilentlyContinue } }
        try {
            if ($state.warpInstalledByRun) {
                if (Test-Path -LiteralPath $warpCli) { [void](Invoke-Warp @('disconnect')); [void](Invoke-Warp @('registration', 'delete')) }
                $p = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList "/x `"$($state.msi)`" /qn /norestart" -PassThru -Wait
                $o.warpRemovalExit = $p.ExitCode
                if (Test-Path -LiteralPath $warpCli) { $errors.Add("WARP is still installed (msiexec exit $($p.ExitCode))") } else { $state.warpInstalledByRun = $false; Save-RunState $state }
            } elseif ($state.warpConnectedByRun) { [void](Invoke-Warp @('disconnect')) }
        } catch { $errors.Add((Hide-Address $_.Exception.Message)) }
        # the services as they were before: running behind the VM's block
        if ($o.blockOn) { foreach ($n in $services) { if (Get-Service -Name $n -ErrorAction SilentlyContinue) { try { Start-Service -Name $n } catch { $errors.Add((Hide-Address "the service $n did not start again: $($_.Exception.Message)")) } } } }
        $o.errors = $errors.ToArray()
        $o.ok = ($errors.Count -eq 0)
        Save-Json "$Step.off.json" ([pscustomobject]$o)
        if ($o.ok) { 'sharing off' } else { "sharing off FAILED: $($o.errors -join '; ')" }
    }
    default { throw "Unknown action $Action." }
}
