# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
Runs INSIDE a throwaway test VM only, put there by tools/Invoke-InstallerLifecycle.ps1. One action per call;
it writes what it saw to <Run>\out\ as JSON (and the setup's own logs and pictures), and the runner judges nothing here.

  prepare           (as SYSTEM) checks this is a test VM; keeps UAC's two settings and the reboot task as found, in C:\drop\lifecycle-before.json,
                    then lets UAC elevate without a prompt and turns the reboot task off for the run
  restore           (as SYSTEM) puts both back as found
  hash              (as SYSTEM) the SHA-256 of the installer, and of the previous release, as copied into the VM
  state             (as SYSTEM) everything of the app on the PC (what docs/audit/lifecycle.json says it owns), and any look it could not make; then ends the app's processes
  damage            (as SYSTEM) before a repair: ends the app and deletes its program (app.program), so the repair must put it back
  sharing-guard     (as SYSTEM) whether a firewall rule blocks the sharing program (lifecycle.json sharing.block) from the internet
  sharing-precheck  (as SYSTEM) before the run: whether the VM's own rule blocks the sharing program from the internet, as it must be
                    found before any step (an installer test's rules do not count), and no installer test's rules are left from another run
  open-app          (the signed-in person's session) before a job done with the app open: opens it and leaves it running
  open-other        (as SYSTEM) the same, a second copy in session 0 (lifecycle.json app.otherSession)
  quiet-install, quiet-repair, quiet-remove, previous-install, reset   (as SYSTEM)
  window-installer, window-apps, start-app, previous-open, set-up-sharing, save-places, reset-user   (in the signed-in person's session)
  save-places       (the signed-in person's session) before a removal, with lifecycle.json app.windowsFile: opens the app, closes its
                    window as a person closes it (the close message its system menu sends) and waits for that file in this profile
  put-personal      (the signed-in person's session) before a removal that asks about the person's files: writes those of lifecycle.json
                    personal that are not there, and notes the SHA-256 of all
  window-raised     (the signed-in person's session) the removal from Windows' list as Windows' Settings starts it, with administrator
                    rights: this script starts itself once more with them (-Raised), for a program without them may not press the
                    buttons of a window that has them. It follows the setup the removal starts, then notes the person's files again

A job done with the app open (-Opened, the step that opened it) also records when each copy that opening recorded ended, and
Windows' pending file renames before and after it.

Windows PowerShell 5.1 (what the VMs have).
#>
param(
    [Parameter(Mandatory)][string]$Action,
    [Parameter(Mandatory)][string]$Run,
    [string]$Step = '',
    [string]$Rules = '',
    [string[]]$Allowed = @(),
    [string]$RebootTask = '',
    [string]$Opened = '',
    [switch]$Raised
)
$ErrorActionPreference = 'Stop'
$names = @($Allowed | ForEach-Object { ([string]$_) -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($names -notcontains $env:COMPUTERNAME -or (Get-CimInstance Win32_ComputerSystem).Model -ne 'Virtual Machine') { throw 'Not a test VM.' }
$out = Join-Path $Run 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$config = Get-Content -LiteralPath (Join-Path $Run 'config.json') -Raw | ConvertFrom-Json
$files = Get-Content -LiteralPath (Join-Path $Run 'files.json') -Raw | ConvertFrom-Json
$installer = Join-Path $Run ([string]$files.installer)
$previous = if ($files.previous) { Join-Path $Run ([string]$files.previous) } else { '' }
$windowSeconds = if ($config.PSObject.Properties.Name -contains 'windowSeconds') { [int]$config.windowSeconds } else { 180 }
$quietSeconds = if ($config.PSObject.Properties.Name -contains 'quietSeconds') { [int]$config.quietSeconds } else { 300 }
$utf8 = New-Object Text.UTF8Encoding $false
function Save-Json([string]$Name, $Object) { [IO.File]::WriteAllText((Join-Path $out $Name), (($Object | ConvertTo-Json -Depth 8) + "`n"), $utf8) }
function Get-Owns([string]$Name) { if ($null -ne $config.owns.PSObject.Properties[$Name]) { return $config.owns.$Name } return $null }
$namePattern = [string](Get-Owns 'namePattern')
$processPattern = [string](Get-Owns 'processPathPattern')
$setupPattern = [string]$config.setupProcess
$uninstallRoots = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall')

# Names only: in the person's session the service accounts' hives (S-1-5-18, -19, -20) cannot be opened, so Get-ChildItem fails there.
function Get-UserSids { @([Microsoft.Win32.Registry]::Users.GetSubKeyNames() | Where-Object { $_ -match '^S-1-5-21-[\d-]+$' }) }

function Get-AppsEntries {
    $roots = @($uninstallRoots) + @(Get-UserSids | ForEach-Object { "Registry::HKEY_USERS\$_\Software\Microsoft\Windows\CurrentVersion\Uninstall" })
    foreach ($r in $roots) {
        foreach ($k in @(Get-ChildItem -LiteralPath $r -ErrorAction SilentlyContinue)) {
            $p = Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue
            if (-not $p -or -not ($p.PSObject.Properties.Name -contains 'DisplayName')) { continue }
            $n = [string]$p.DisplayName
            if ($n -ne [string]$config.displayName -and -not ($namePattern -and $n -match $namePattern)) { continue }
            $has = { param($x) $p.PSObject.Properties.Name -contains $x }
            [pscustomobject]@{
                name = $n; version = $(if (& $has 'DisplayVersion') { [string]$p.DisplayVersion } else { '' })
                systemComponent = [bool]((& $has 'SystemComponent') -and [int]$p.SystemComponent -eq 1)
                bundle = [bool](& $has 'BundleCachePath'); key = $k.Name; id = $k.PSChildName
                uninstall = $(if (& $has 'UninstallString') { [string]$p.UninstallString } else { '' })
            }
        }
    }
}

# An MSI upgrade code as Windows Installer keeps it in the registry ("packed": each part reversed).
function ConvertTo-Packed([string]$Guid) {
    $g = $Guid.Trim('{}').Replace('-', '').ToUpperInvariant()
    $rev = { param($s) -join ($s.ToCharArray()[($s.Length - 1)..0]) }
    $o = (& $rev $g.Substring(0, 8)) + (& $rev $g.Substring(8, 4)) + (& $rev $g.Substring(12, 4))
    for ($i = 16; $i -lt 32; $i += 2) { $o += $g.Substring($i + 1, 1) + $g.Substring($i, 1) }
    return $o
}

function Get-UpgradeCodes {
    $codes = @(@(Get-Owns 'upgradeCodes') | Where-Object { $_ })
    if ($config.PSObject.Properties.Name -contains 'previous' -and $config.previous) { $codes += [string]$config.previous.upgradeCode }
    $wi = New-Object -ComObject WindowsInstaller.Installer
    foreach ($c in ($codes | Select-Object -Unique)) {
        $packed = ConvertTo-Packed $c
        $where = @()
        if (Test-Path -LiteralPath "HKLM:\SOFTWARE\Classes\Installer\UpgradeCodes\$packed") { $where += 'machine' }
        foreach ($sid in Get-UserSids) { if (Test-Path -LiteralPath "Registry::HKEY_USERS\$sid\Software\Microsoft\Installer\UpgradeCodes\$packed") { $where += $sid } }
        $products = @(@($wi.RelatedProducts($c)) | ForEach-Object { "$_ $($wi.ProductInfo($_, 'VersionString'))" })
        [pscustomobject]@{ code = $c.ToUpperInvariant(); registered = [bool]($where.Count -or $products.Count); where = $where; products = $products }
    }
}

# The app's own processes. A setup that puts sharing on the PC (sharing.withInstall) leaves the sharing program's service there, as it
# must: that program, at its own path (sharing.block; by its name when Windows does not tell this account the path), is no copy of the
# app that was left open. -Sharing gives those alone, -All both.
function Get-AppProcesses([switch]$Sharing, [switch]$All) {
    $share = ''
    if ($config.PSObject.Properties.Name -contains 'sharing' -and $config.sharing -and $config.sharing.PSObject.Properties.Name -contains 'withInstall') { $share = [Environment]::ExpandEnvironmentVariables([string]$config.sharing.block) }
    @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
            $path = try { [string]$_.Path } catch { '' }
            $isShare = $share -and $(if ($path) { $path -eq $share } else { $_.Name -eq [IO.Path]::GetFileNameWithoutExtension($share) })
            ($isShare -or ($processPattern -and ($path -match $processPattern -or $_.Name -match $processPattern))) -and $path -notlike "$Run*" -and ($All -or $isShare -eq [bool]$Sharing)
        })
}
# Whether Windows says that every one of the services runs, from what the window driver reads of each ('MySharing=Running').
function Test-AllRunning([string[]]$States) { return ($States.Count -gt 0 -and -not @($States | Where-Object { $_ -notmatch '=Running$' }).Count) }
# app.windowsFile (relative to the profile), and those of owns.userPaths that hold it
function Get-WindowsFile { if ($config.app.PSObject.Properties.Name -contains 'windowsFile' -and $config.app.windowsFile -is [string]) { return [string]$config.app.windowsFile } return '' }
function Get-WindowsRoots {
    $w = Get-WindowsFile
    if (-not $w) { return @() }
    @(@(Get-Owns 'userPaths') | Where-Object { $_ -is [string] -and $_.TrimEnd('\') } | ForEach-Object { $_.TrimEnd('\') } |
            Where-Object { $w.Equals($_, [StringComparison]::OrdinalIgnoreCase) -or $w.StartsWith($_ + '\', [StringComparison]::OrdinalIgnoreCase) })
}
# What is at a path: 'file', 'folder', or '' when nothing is. A look that is refused, or at a drive that is not there, throws; Test-Path would say "not there".
function Get-PathKind([string]$Path) {
    try { $a = [IO.File]::GetAttributes($Path) }
    catch {
        $e = $_.Exception.GetBaseException()
        if ($e -is [IO.FileNotFoundException] -or $e -is [IO.DirectoryNotFoundException]) {
            $root = [IO.Path]::GetPathRoot($Path)
            if (-not [IO.Directory]::Exists($root)) { throw "$root is not there" }
            return ''
        }
        throw $e
    }
    if ($a -band [IO.FileAttributes]::Directory) { return 'folder' }
    return 'file'
}

# Every account's folder on this PC, wherever it is, as Windows lists them: people, service accounts, SYSTEM, the one a new account is
# copied from (Default) and Public; and every folder beside them, listed or not. A 32-bit program that runs as SYSTEM has its own
# (SysWOW64), which Windows does not list. errors: what could not be looked in, so it is never taken for clean.
function Get-ProfileFolders([string]$Key = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList', [string]$Users = 'C:\Users', [string]$Windows = $env:SystemRoot) {
    $named = New-Object System.Collections.Generic.List[string]
    $errs = New-Object System.Collections.Generic.List[string]
    $why = { param($e) $e.Exception.GetBaseException().Message }
    $parents = @($Users)
    # a value that is missing or is no full path is a folder this look does not know, not one that is not there
    $take = {
        param($From, $Name, $What)
        $v = if ($From.PSObject.Properties.Name -contains $Name) { [Environment]::ExpandEnvironmentVariables([string]$From.$Name).TrimEnd('\') } else { '' }
        if ($v -match '^(?:[A-Za-z]:|\\\\[^\\?.]+\\[^\\]+)\\[^\\]') { return $v }
        $errs.Add("the profile list's $What names no folder ('$v'), so that profile was not checked")
    }
    try {
        $list = Get-ItemProperty -LiteralPath $Key -ErrorAction Stop
        foreach ($n in 'Default', 'Public') { $v = & $take $list $n $n; if ($v) { $named.Add($v) } }
        $v = & $take $list 'ProfilesDirectory' 'ProfilesDirectory'; if ($v) { $parents += $v }
        foreach ($k in @(Get-ChildItem -LiteralPath $Key -ErrorAction Stop)) {
            try { $v = & $take (Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction Stop) 'ProfileImagePath' $k.PSChildName; if ($v) { $named.Add($v) } }
            catch { $errs.Add("the profile list's $($k.PSChildName) could not be read, so that profile was not checked: $(& $why $_)") }
        }
    } catch { $errs.Add("the list of profiles could not be read: $(& $why $_)") }
    foreach ($p in $parents) {
        # 'Default User' and 'All Users' are Windows' links to Default and to ProgramData
        try { if (Get-PathKind $p) { foreach ($d in [IO.Directory]::GetDirectories($p)) { if ([IO.Path]::GetFileName($d) -notin 'Default User', 'All Users') { $named.Add($d) } } } }
        catch { $errs.Add("the profiles in $p were not checked: $(& $why $_)") }
    }
    $system = "$Windows\System32\"
    foreach ($p in $named.ToArray()) { if ($p.StartsWith($system, [StringComparison]::OrdinalIgnoreCase)) { $named.Add("$Windows\SysWOW64\" + $p.Substring($system.Length)) } }
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $folders = @(foreach ($p in $named) {
            if (-not $seen.Add($p)) { continue }
            try { if (Get-PathKind $p) { $null = [IO.Directory]::GetFileSystemEntries($p); $p } }
            catch { $errs.Add("the profile $p was not checked: $(& $why $_)") }
        })
    return [pscustomobject]@{ folders = $folders; errors = $errs.ToArray() }
}

function Get-Setups { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $setupPattern }) }
function Stop-Setups { @(Get-Setups) |
    ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue; "$($_.Name)($($_.Id))" } }

# Whether a process has administrator rights: its token is elevated (GetTokenInformation, TokenElevation).
function Test-Raised([Diagnostics.Process]$Process) {
    if (-not ('SgcLife.Token' -as [type])) {
        Add-Type -Namespace SgcLife -Name Token -MemberDefinition @'
[DllImport("advapi32.dll", SetLastError = true)]
public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
[DllImport("advapi32.dll", SetLastError = true)]
public static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int needed);
[DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
'@
    }
    $tokenQuery = 0x0008; $tokenElevation = 20
    $token = [IntPtr]::Zero
    if (-not [SgcLife.Token]::OpenProcessToken($Process.Handle, $tokenQuery, [ref]$token)) {
        throw (New-Object ComponentModel.Win32Exception)
    }
    try {
        $elevated = 0; $needed = 0
        if (-not [SgcLife.Token]::GetTokenInformation($token, $tokenElevation, [ref]$elevated, 4, [ref]$needed)) {
            throw (New-Object ComponentModel.Win32Exception)
        }
        return ($elevated -ne 0)
    } finally { [void][SgcLife.Token]::CloseHandle($token) }
}

# Adds the setup programs not seen before, each with its rights. One Windows does not answer for is asked about again at the next look.
function Add-SetupRights([Collections.Generic.List[object]]$Seen) {
    foreach ($setup in @(Get-Setups)) {
        if (@($Seen | Where-Object { $_.id -eq $setup.Id }).Count) { continue }
        try { $Seen.Add([pscustomobject]@{ id = $setup.Id; name = $setup.Name; raised = (Test-Raised $setup) }) } catch { continue }
    }
}

# personal: the folder and each file of it, in this person's profile. A look that is refused is an error, never "not there".
function Get-PersonalFolder { return (Join-Path ([Environment]::GetFolderPath('UserProfile')) ([string]$config.personal.folder)) }
function Get-PersonalNames {
    $config.personal.files
    if ($config.personal.PSObject.Properties.Name -contains 'alwaysGo') { $config.personal.alwaysGo }
}
function Get-Personal {
    $folder = Get-PersonalFolder
    $noted = [ordered]@{ folder = $folder; kind = $null; files = @(); error = '' }
    try {
        $noted.kind = Get-PathKind $folder
        $noted.files = @(foreach ($name in @(Get-PersonalNames)) {
                $kind = Get-PathKind "$folder\$name"
                $sha = ''
                if ($kind -eq 'file') { $sha = (Get-FileHash -LiteralPath "$folder\$name" -Algorithm SHA256 -ErrorAction Stop).Hash }
                [pscustomobject]@{ name = $name; kind = $kind; sha256 = $sha }
            })
    } catch { $noted.error = $_.Exception.GetBaseException().Message }
    return [pscustomobject]$noted
}

function Get-State {
    $items = New-Object System.Collections.Generic.List[object]
    $errors = New-Object System.Collections.Generic.List[string]
    $add = { param($kind, $name) $items.Add([pscustomobject]@{ kind = $kind; name = [string]$name }) }
    # a look that fails is noted, so a step is never judged clean on a look the VM could not make; a key or folder that is simply not there is no error
    $note = { param($what, $errs) foreach ($e in @($errs)) { if ($e -and -not ($e -is [Management.Automation.ErrorRecord] -and [string]$e.CategoryInfo.Category -eq 'ObjectNotFound')) { $errors.Add("$($what): $(if ($e -is [Management.Automation.ErrorRecord]) { $e.Exception.Message } else { [string]$e })") } } }
    foreach ($p in @(Get-Owns 'paths')) { if ($p -and (Test-Path -LiteralPath ([Environment]::ExpandEnvironmentVariables($p)))) { & $add 'path' $p } }
    $found = Get-ProfileFolders
    $profiles = @($found.folders)
    foreach ($e in @($found.errors)) { $errors.Add($e) }
    $kind = { param($p) try { Get-PathKind $p } catch { $errors.Add("$p was not checked: $($_.Exception.GetBaseException().Message)") } }
    foreach ($u in $profiles) { foreach ($rel in @(Get-Owns 'userPaths')) { if ($rel -and (& $kind "$u\$rel")) { & $add 'userPath' "$u\$rel" } } }
    # app.windowsFile: where it is in each profile, and everything else under the userPaths that hold it, so a quiet removal may be
    # judged to have left that file and nothing beside it
    $windowsFiles = $null; $besideWindowsFile = $null
    $wf = Get-WindowsFile
    if ($wf) {
        $windowsFiles = @(foreach ($u in $profiles) { if ((& $kind "$u\$wf") -eq 'file') { "$u\$wf" } })
        $besideWindowsFile = @(foreach ($u in $profiles) {
                foreach ($r in @(Get-WindowsRoots)) {
                    $root = "$u\$r"
                    if ((& $kind $root) -ne 'folder') { continue }
                    # the file itself and the folders between it and this root
                    $keep = @(); $k = "$u\$wf"
                    while ($k.Length -gt $root.Length) { $keep += $k; $k = Split-Path -Path $k -Parent }
                    foreach ($e in @(Get-ChildItem -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue -ErrorVariable ev)) { if ($keep -notcontains $e.FullName) { $e.FullName } }
                    & $note "beside $wf in $root" $ev
                }
            })
    }
    # what the previous release leaves in a profile when it is opened, judged on its own after an update
    $previousLeft = @(foreach ($u in $profiles) { foreach ($rel in @(Get-PreviousUserPaths)) { if (& $kind "$u\$rel") { "$u\$rel" } } })
    foreach ($k in @(Get-Owns 'registry')) { if ($k -and (Test-Path -LiteralPath "Registry::$k")) { & $add 'registry' $k } }
    $sids = Get-UserSids
    foreach ($sid in $sids) { foreach ($k in @(Get-Owns 'userRegistry')) { if ($k -and (Test-Path -LiteralPath "Registry::HKEY_USERS\$sid\$k")) { & $add 'userRegistry' "HKU\$sid\$k" } } }
    $runPattern = [string](Get-Owns 'runValuePattern')
    if ($runPattern) {
        $runKeys = @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run') + @($sids | ForEach-Object { "Registry::HKEY_USERS\$_\Software\Microsoft\Windows\CurrentVersion\Run" })
        foreach ($rk in $runKeys) {
            $v = Get-ItemProperty -LiteralPath $rk -ErrorAction SilentlyContinue -ErrorVariable ev; & $note "run key $rk" $ev
            if ($v) { $v.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' -and ($_.Name -match $runPattern -or "$($_.Value)" -match $runPattern) } | ForEach-Object { & $add 'runValue' "$rk $($_.Name)" } }
        }
    }
    $apps = @(Get-AppsEntries)
    foreach ($a in $apps) { & $add 'appsEntry' "$($a.name) $($a.version) $($a.key)" }
    $pc = [string](Get-Owns 'packageCachePattern')
    $cache = 'C:\ProgramData\Package Cache'
    if ($pc -and (Test-Path -LiteralPath $cache)) {
        foreach ($d in @(Get-ChildItem -LiteralPath $cache -Directory -Force -ErrorAction SilentlyContinue -ErrorVariable ev)) {
            if (@(Get-ChildItem -LiteralPath $d.FullName -Recurse -File -Force -ErrorAction SilentlyContinue -ErrorVariable ev2 | Where-Object { $_.Name -match $pc }).Count) { & $add 'packageCache' $d.FullName }
            & $note "package cache $($d.Name)" $ev2
        }
        & $note 'package cache' $ev
    }
    if ($namePattern) {
        try { foreach ($s in @(Get-CimInstance Win32_Service | Where-Object { $_.Name -match $namePattern -or $_.DisplayName -match $namePattern -or ($processPattern -and [string]$_.PathName -match $processPattern) })) { & $add 'service' $s.Name } } catch { & $note 'services' $_ }
        try { foreach ($t in @(Get-ScheduledTask -ErrorAction Stop | Where-Object { $_.TaskName -match $namePattern })) { & $add 'task' "$($t.TaskPath)$($t.TaskName)" } } catch { & $note 'scheduled tasks' $_ }
        try { foreach ($f in @(Get-NetFirewallRule -ErrorAction Stop | Where-Object { $_.DisplayName -match $namePattern -or $_.Group -match $namePattern })) { & $add 'firewall' $f.DisplayName } } catch { & $note 'firewall rules' $_ }
        # an event source is a key under its log; a log a look is refused on is noted, except Security, where no app writes a source
        foreach ($log in @(Get-ChildItem -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog' -ErrorAction SilentlyContinue -ErrorVariable ev)) {
            if ($log.PSChildName -match $namePattern) { & $add 'eventSource' $log.Name }
            foreach ($e in @(Get-ChildItem -LiteralPath $log.PSPath -ErrorAction SilentlyContinue -ErrorVariable ev2 | Where-Object { $_.PSChildName -match $namePattern })) { & $add 'eventSource' $e.Name }
            if ($log.PSChildName -ne 'Security') { & $note "event log $($log.PSChildName)" $ev2 }
        }
        & $note 'event logs' $ev
        try { foreach ($q in @(Get-NetQosPolicy -PolicyStore ActiveStore -ErrorAction Stop | Where-Object { $_.Name -match $namePattern })) { & $add 'qos' $q.Name } } catch { & $note 'QoS policies' $_ }
    }
    $procs = @(Get-AppProcesses)
    foreach ($p in $procs) { & $add 'process' "$($p.Name)($($p.Id))" }
    # looked at, and left running as on a person's PC: what is judged next is the setup, not a service that was killed
    foreach ($p in @(Get-AppProcesses -Sharing)) { & $add 'sharingProcess' "$($p.Name)($($p.Id))" }
    $codes = @()
    try { $codes = @(Get-UpgradeCodes) } catch { & $note 'upgrade codes' $_ }
    foreach ($c in $codes) { if ($c.registered) { & $add 'upgradeCode' "$($c.code) $($c.products -join ', ')" } }
    $stopped = @($procs | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue; "$($_.Name)($($_.Id))" })
    $program = if ($config.app.PSObject.Properties.Name -contains 'program' -and [string]$config.app.program) { [bool](Test-Path -LiteralPath ([string]$config.app.program)) } else { $null }
    # the log the app's helper writes (sharing.supportLog): only looked for, never made here
    $supportLog = $null
    if ($config.PSObject.Properties.Name -contains 'sharing' -and $null -ne $config.sharing -and $config.sharing.PSObject.Properties.Name -contains 'supportLog' -and [string]$config.sharing.supportLog) {
        $supportLog = [bool](Test-Path -LiteralPath ([string]$config.sharing.supportLog) -PathType Leaf)
    }
    [pscustomobject]@{
        computer = $env:COMPUTERNAME; time = (Get-Date).ToString('o'); items = $items.ToArray(); appsEntries = $apps; upgradeCodes = $codes
        program = $program; stopped = $stopped; errors = $errors.ToArray(); previousLeft = $previousLeft; supportLog = $supportLog
        windowsFiles = $windowsFiles; besideWindowsFile = $besideWindowsFile; profiles = $profiles
    }
}

function Get-PreviousUserPaths {
    if (-not ($config.PSObject.Properties.Name -contains 'previous') -or -not $config.previous -or -not ($config.previous.PSObject.Properties.Name -contains 'userPaths')) { return @() }
    return @(@($config.previous.userPaths) | Where-Object { $_ } | ForEach-Object { [string]$_ })
}

function Get-BundleUninstall {
    $e = @(Get-AppsEntries | Where-Object { $_.name -eq [string]$config.displayName -and $_.bundle -and -not $_.systemComponent -and $_.uninstall }) | Select-Object -First 1
    if (-not $e) { return $null }
    $cmd = $e.uninstall.Trim()
    if ($cmd.StartsWith('"')) { $end = $cmd.IndexOf('"', 1); $exe = $cmd.Substring(1, $end - 1); $rest = $cmd.Substring($end + 1).Trim() }
    else { $sp = $cmd.IndexOf(' '); if ($sp -lt 0) { $exe = $cmd; $rest = '' } else { $exe = $cmd.Substring(0, $sp); $rest = $cmd.Substring($sp + 1).Trim() } }
    return [pscustomobject]@{ exe = $exe; args = $rest; command = $cmd }
}

# Starts a program and waits for it within a time limit; a program still running then is ended, with every setup process.
# -Elevate (in the person's session): through UAC, which prepare set to elevate without a prompt.
function Invoke-Waited([string]$Exe, [string]$Arguments, [int]$Seconds, [switch]$Elevate) {
    $t0 = Get-Date
    $sp = @{ FilePath = $Exe; ArgumentList = $Arguments; PassThru = $true }
    if ($Elevate) { $sp.Verb = 'RunAs' }
    $p = Start-Process @sp
    $null = $p.Handle
    $done = $p.WaitForExit($Seconds * 1000)
    $r = [ordered]@{ command = "`"$Exe`" $Arguments"; exitCode = $null; timedOut = -not $done; seconds = [math]::Round(((Get-Date) - $t0).TotalSeconds, 1); ended = @() }
    if ($done) { $p.WaitForExit(); $r.exitCode = $p.ExitCode } else { try { $p.Kill() } catch { }; $r.ended = @(Stop-Setups) }
    return $r
}

function Save-Run([hashtable]$Extra) {
    $o = [ordered]@{ computer = $env:COMPUTERNAME; step = $Step; action = $Action; time = (Get-Date).ToString('o') }
    foreach ($k in $Extra.Keys) { $o[$k] = $Extra[$k] }
    if ($null -ne $script:watched) {
        $o.exits = @(Get-Exits $script:watched)
        $o.pendingRenames = [ordered]@{ before = $script:renamesBefore; after = (Get-PendingRenames) }
        $o.programBefore = $script:programBefore
    }
    Save-Json "$Step.run.json" ([pscustomobject]$o)
}

# A time of day as the evidence keeps it: text PowerShell 7's ConvertFrom-Json leaves as text, to the millisecond, on the VM's clock
# (the clock Windows Installer's log lines carry).
function Get-Clock([datetime]$Time) { $Time.ToString('HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) }

function Get-ProgramHash([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path -PathType Leaf)) { return '' }
    try { return [string](Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash } catch { return '' }
}

# Windows' pending file renames (Microsoft Learn, MoveFileEx with MOVEFILE_DELAY_UNTIL_REBOOT): each entry as written, in order.
function Get-PendingRenames {
    $v = Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -ErrorAction SilentlyContinue
    $o = @()
    foreach ($n in @('PendingFileRenameOperations', 'PendingFileRenameOperations2')) {
        if ($v -and $v.PSObject.Properties.Name -contains $n) { $o += @(@($v.$n) | Where-Object { $_ } | ForEach-Object { [string]$_ }) }
    }
    return , $o
}

# Before a job done with the app open: each copy the opening (-Opened) recorded, held by a handle so the time it ended can be read
# after the job (from = run: the person's copy; other: the copy in session 0). A copy this account may not open is noted with why.
function Get-Watched {
    $list = @()
    foreach ($from in @('run', 'other')) {
        $p = Join-Path $out "$Opened.$from.json"
        if (-not (Test-Path -LiteralPath $p)) { continue }
        $o = Get-Content -LiteralPath $p -Raw | ConvertFrom-Json
        foreach ($name in @($o.processes)) {
            if ([string]$name -notmatch '^(.+)\((\d+)\)$') { continue }
            $want = $Matches[1]; $id = [int]$Matches[2]
            $w = [pscustomobject]@{ process = [string]$name; from = $from; proc = $null; error = '' }
            try {
                $pr = Get-Process -Id $id -ErrorAction Stop
                if ($pr.Name -ne $want) { throw "process $id is now $($pr.Name)" }
                $null = $pr.Handle
                $w.proc = $pr
            } catch { $w.error = $_.Exception.Message }
            $list += $w
        }
    }
    return , $list
}

# After the job: when each watched copy ended (exitClock), or why that is not known.
function Get-Exits($Watched) {
    foreach ($w in @($Watched)) {
        $clock = ''; $err = [string]$w.error
        if ($w.proc) { try { if ($w.proc.HasExited) { $clock = Get-Clock $w.proc.ExitTime } else { $err = 'still running' } } catch { $err = $_.Exception.Message } }
        [pscustomobject]@{ process = $w.process; from = $w.from; exitClock = $clock; error = $err }
    }
}

# After an update that opened the new release (window.updateOpen, or the app's own update command): the copies then running in this
# session, each with its program, that program's file version and when it started; the new ones are then ended, so nothing
# shares from the VM (a copy that was open before the job is left for the state to find).
function Get-AppAfter {
    $wait = if ($config.app.PSObject.Properties.Name -contains 'startSeconds') { [int]$config.app.startSeconds } else { 10 }
    Start-Sleep -Seconds $wait
    $session = (Get-Process -Id $PID).SessionId
    $before = @(@($script:watched) | ForEach-Object { $_.process })
    foreach ($p in @(Get-AppProcesses | Where-Object { $_.SessionId -eq $session })) {
        $path = try { [string]$p.Path } catch { '' }
        $version = try { [string](Get-Item -LiteralPath $path).VersionInfo.FileVersion } catch { '' }
        $start = try { Get-Clock $p.StartTime } catch { '' }
        $name = "$($p.Name)($($p.Id))"
        [pscustomobject]@{ process = $name; path = $path; fileVersion = $version; sha256 = (Get-ProgramHash $path); startClock = $start }
        if ($before -notcontains $name) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    }
}

# The window driver (the person's session): presses the setup window's buttons by rule ('AutomationId=regex', once each), notes
# each new page and every Windows message it shows, and takes a picture of each. Ends the setup if it is still running after the limit.
# -EndTitle (an app, which keeps running): the windows are those of the processes -Windows names; once every rule was pressed, the
# run ends at the first of them whose title matches -EndTitle, after pressing its -CloseId button; then the app's processes are ended.
# -StatusId, -StatusSaid and -Services (an app that opens no window of its own for this): the run ends once the words of that element
# match and Windows says every one of the services is running; the words and the services just before the first press are kept too.
# -UntilAllEnd (a removal whose question comes from a second setup): goes on until every setup program has ended, not only the first,
# and notes the rights of each and the one whose window each button was pressed in.
function Invoke-Window([string]$Exe, [string]$Arguments, [string[]]$RuleList, [int]$Seconds, [string]$Windows = $setupPattern, [string]$EndTitle = '', [string]$CloseId = '', [string]$StatusId = '', [string]$StatusSaid = '', [string[]]$Services = @(), [switch]$UntilAllEnd) {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
    if (-not ('SgcLife.N' -as [type])) {
        Add-Type -Namespace SgcLife -Name N -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);'
    }
    [void][SgcLife.N]::SetProcessDPIAware()
    $AE = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.Condition]::TrueCondition
    $shots = Join-Path $out 'shots'; New-Item -ItemType Directory -Force -Path $shots | Out-Null
    $log = New-Object System.Collections.Generic.List[string]
    $t0 = Get-Date
    $say = { param($t) $log.Add(('{0,6:0.0}s {1}' -f ((Get-Date) - $t0).TotalSeconds, $t)) }
    $script:shot = 0
    $picture = {
        param($what)
        $script:shot++
        $w = [SgcLife.N]::GetSystemMetrics(0); $h = [SgcLife.N]::GetSystemMetrics(1)
        $b = New-Object Drawing.Bitmap $w, $h; $g = [Drawing.Graphics]::FromImage($b)
        $f = ("$Step-{0:00}-$what.png" -f $script:shot) -replace '[^A-Za-z0-9.-]', '_'
        try { $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save((Join-Path $shots $f)); & $say "picture shots/$f" } catch { & $say "no picture: $($_.Exception.Message)" } finally { $g.Dispose(); $b.Dispose() }
    }
    $sp = @{ FilePath = $Exe; PassThru = $true }
    if ($Arguments) { $sp.ArgumentList = $Arguments }
    $p = Start-Process @sp
    $null = $p.Handle
    & $say "started `"$Exe`" $Arguments"
    $seen = @{}; $pressed = New-Object System.Collections.Generic.List[string]; $next = 0; $until = $t0.AddSeconds($Seconds); $ended = ''; $before = ''; $status = ''; $keepsRunning = [bool]($EndTitle -or $StatusId); $servicesBefore = @()
    $setups = New-Object System.Collections.Generic.List[object]; $pressedIn = @()
    # each service and what Windows says of it, such as 'MySharing=Paused' (nothing after the = when it is not there)
    $serviceStates = { @($Services | ForEach-Object { $n = $_; "$n=$(try { [string](Get-Service -Name $n -ErrorAction Stop).Status } catch { '' })" }) }
    # a setup ends when its process does; an app (which may hand over to a copy already running) when its window says so
    while (($keepsRunning -or -not $p.HasExited -or ($UntilAllEnd -and @(Get-Setups).Count)) -and -not $ended -and (Get-Date) -lt $until) {
        $ids = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $Windows } | ForEach-Object Id)
        if ($UntilAllEnd) { Add-SetupRights $setups }
        foreach ($w in $AE::RootElement.FindAll('Children', $T)) {
            try {
                $wc = $w.Current; if ($ids -notcontains $wc.ProcessId) { continue }
                $all = @($w.FindAll('Descendants', $T))
                if ($StatusId) {
                    $s = $all | Where-Object { $_.Current.AutomationId -eq $StatusId } | Select-Object -First 1
                    if ($s) { $status = [string]$s.Current.Name }
                    if ($s -and $next -ge $RuleList.Count -and $status -match $StatusSaid -and (Test-AllRunning @(& $serviceStates))) {
                        $ended = $status
                        & $say "ended on '$ended'"; Start-Sleep -Milliseconds 700; & $picture 'end'
                        break
                    }
                }
                if ($EndTitle -and $next -ge $RuleList.Count) {
                    # UI Automation lists a window another one owns (a progress dialog) inside its owner, so both are looked at
                    $end = @(@($w) + @($all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Window' }) | Where-Object { [string]$_.Current.Name -match $EndTitle }) | Select-Object -First 1
                    if ($end) {
                        $ended = [string]$end.Current.Name
                        & $say "ended on '$ended'"; Start-Sleep -Milliseconds 700; & $picture 'end'
                        $c = if ($CloseId) { @($end.FindAll('Descendants', $T) | Where-Object { $_.Current.AutomationId -eq $CloseId -and $_.Current.IsEnabled }) | Select-Object -First 1 } else { $null }
                        if ($c) { $c.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); & $say "pressed $CloseId '$($c.Current.Name)'" }
                        break
                    }
                }
                $btns = @($all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and -not $_.Current.IsOffscreen })
                $txt = (@($all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' -and -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name } | Where-Object { $_ } | Select-Object -First 8)) -join ' / '
                $vis = (@($btns | ForEach-Object { "$($_.Current.AutomationId):$($_.Current.Name)$(if (-not $_.Current.IsEnabled) { '[off]' })" })) -join ' | '
                $k = "$($wc.ClassName)|$($wc.Name)|$txt|$vis"
                if (-not $seen[$k]) {
                    $seen[$k] = 1
                    $kind = if ($wc.ClassName -eq '#32770') { 'WINDOWS MESSAGE' } else { 'PAGE' }
                    & $say "$kind '$($wc.Name)' text '$txt' buttons '$vis'"
                    Start-Sleep -Milliseconds 700; & $picture ($(if ($kind -eq 'PAGE') { 'page' } else { 'message' }))
                }
                if ($wc.ClassName -eq '#32770') { continue }   # a Windows message is noted, never answered: the step then ends by its time limit
                # The rules are pressed in their order, one each: the next only once the one before it was pressed.
                # A rule that starts with 'working:' waits for the job to be running: the setup window's progress bar (ABar) on show,
                # so a Cancel lands in the middle of the job, not on the page before it, which has a Cancel too.
                # Ids joined by '|' are alternatives: the first button among them whose words match is pressed.
                # A rule that starts with 'on:' turns a switch on. One that is on already is left, so the rule never counts as done, and
                # it counts only once the switch reads as on, so that a Save after it has the change to save.
                # A rule that starts with 'in[<regex>]:' looks only in the window whose title matches, one that another
                # window owns too, and in the windows it owns itself.
                # The prefixes stand in this order; the runner refuses a rule it cannot read (Get-LifecycleRuleProblem).
                if ($next -lt $RuleList.Count) {
                    $r = $RuleList[$next]
                    $working = $r.StartsWith('working:')
                    if ($working) { $r = $r.Substring(8) }
                    $switch = $r.StartsWith('on:')
                    if ($switch) { $r = $r.Substring(3) }
                    $look = $all
                    if ($r -cmatch '^in\[(.+?)\]:') {
                        $title = $Matches[1]; $r = $r.Substring($Matches[0].Length)
                        $at = @(@($w) + @($all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Window' }) | Where-Object { [string]$_.Current.Name -match $title }) | Select-Object -First 1
                        $look = @(if ($at) { $at.FindAll('Descendants', $T) })
                        $btns = @($look | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and -not $_.Current.IsOffscreen })
                    }
                    $idList, $re = $r -split '=', 2
                    $from = if ($switch) { @($look | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.CheckBox' -and -not $_.Current.IsOffscreen -and [string]$_.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'Off' }) } else { $btns }
                    $b = $from | Where-Object { ($idList -split '\|') -contains $_.Current.AutomationId -and $_.Current.IsEnabled -and $_.Current.Name -match $re } | Select-Object -First 1
                    $ready = -not $working -or @($all | Where-Object { $_.Current.AutomationId -eq 'ABar' -and -not $_.Current.IsOffscreen }).Count
                    if ($b -and $ready) {
                        $id = [string]$b.Current.AutomationId; $what = "$id '$($b.Current.Name)'"; $first = -not $next
                        if (-not $switch) { $next++; $pressed.Add($what) }
                        Start-Sleep -Milliseconds 500
                        $ip = if ($switch) { $b.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern) } else { $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern) }
                        if ($StatusId -and $first) {
                            # read again right before the first press: the picture above takes a while, and both may have changed since
                            $before = if ($s) { [string]$s.Current.Name } else { '' }
                            $servicesBefore = @(& $serviceStates)
                        }
                        $ps = [PowerShell]::Create(); [void]$ps.AddScript({ param($i, $toggle) if ($toggle) { $i.Toggle() } else { $i.Invoke() } }).AddArgument($ip).AddArgument($switch); [void]$ps.BeginInvoke()
                        & $say "pressed $what"
                        # not before: a window that went away first leaves this one short, and the judge fails the step
                        if (-not $switch) { $pressedIn += $wc.ProcessId }
                        if ($switch) {
                            for ($i = 0; $i -lt 50 -and [string]$ip.Current.ToggleState -ne 'On'; $i++) { Start-Sleep -Milliseconds 100 }
                            if ([string]$ip.Current.ToggleState -eq 'On') { $next++; $pressed.Add($what); $pressedIn += $wc.ProcessId }
                        }
                    }
                }
            } catch { }
        }
        Start-Sleep -Milliseconds 250
    }
    if ($keepsRunning) {
        $r = [ordered]@{ command = "`"$Exe`" $Arguments"; endTitle = $(if ($EndTitle) { $ended } else { '' }); statusBefore = $before; status = $status; servicesBefore = $servicesBefore; services = @(& $serviceStates); timedOut = -not $ended; seconds = [math]::Round(((Get-Date) - $t0).TotalSeconds, 1) }
        if (-not $ended) { & $picture 'not-ended'; & $say "the app did not say it ended after $Seconds s" }
        Start-Sleep -Seconds 2
        $r.ended = @(@(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $Windows }) | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue; "$($_.Name)($($_.Id))" })
        $r.window = $log.ToArray()
        $r.pressed = $pressed.ToArray()
        return $r
    }
    $left = @(if ($UntilAllEnd) { Get-Setups | ForEach-Object { "$($_.Name)($($_.Id))" } })
    $over = $p.HasExited -and -not $left.Count
    $r = [ordered]@{ command = "`"$Exe`" $Arguments"; exitCode = $null; timedOut = -not $over; seconds = [math]::Round(((Get-Date) - $t0).TotalSeconds, 1); ended = @() }
    if ($over) { $p.WaitForExit(); $r.exitCode = $p.ExitCode; & $say "ended with exit code $($p.ExitCode)" }
    else { & $picture 'still-running'; try { $p.Kill() } catch { }; $r.ended = @(Stop-Setups); & $say "still running after $Seconds s: ended" }
    $r.window = $log.ToArray()
    $r.pressed = $pressed.ToArray()
    if ($UntilAllEnd) { $r.first = $p.Id; $r.pressedIn = $pressedIn; $r.setups = $setups.ToArray(); $r.setupsLeft = $left }
    return $r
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

# The enabled rules that block a program from sending anything (Test-BlocksEverything). A narrower rule (the installer test's own
# LifecycleGuard rules leave WARP out) is not one.
# The firewall is read as it is in force (the active store: the sum of the PC's own and Group Policy's rules and settings), never the
# local store alone, which the cmdlets read by default.
function Get-AllBlockRules([string]$Program) {
    foreach ($f in @(Get-NetFirewallApplicationFilter -PolicyStore ActiveStore -ErrorAction Stop | Where-Object { [Environment]::ExpandEnvironmentVariables([string]$_.Program) -eq $Program })) {
        foreach ($r in @($f | Get-NetFirewallRule)) {
            if ([string]$r.Enabled -eq 'True' -and (Test-BlocksEverything $r)) { $r }
        }
    }
}

# What keeps a block rule from holding at all, one line each: a firewall profile turned off, off for some interfaces or closed to the
# PC's own rules, the firewall service stopped, or an enabled rule that overrides block rules (the same function is in Lifecycle-Sharing.ps1, for the sharing proof).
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

# Before the run, as SYSTEM: the VM's own rule (not one the installer test makes, LifecycleGuard-*) must block the sharing program
# from everything, and no LifecycleGuard rule may be left from a run that stopped part way. Anything it cannot read is not a pass.
function Get-SharingPrecheck([string]$Program) {
    $own = @(); $left = @(); $fw = @(); $err = ''
    $guard = { param($r) [string]$r.Name -like 'LifecycleGuard-*' -or [string]$r.DisplayName -like 'LifecycleGuard-*' }
    try {
        $fw = @(Get-FirewallProblem)
        # each by its name and the name shown, so the judge can leave out the installer test's own rules by either
        $own = @(@(Get-AllBlockRules $Program) | Where-Object { -not (& $guard $_) } | ForEach-Object { [pscustomobject]@{ name = [string]$_.Name; displayName = [string]$_.DisplayName } })
        $left = @(@(Get-NetFirewallRule -PolicyStore ActiveStore -ErrorAction Stop) | Where-Object { & $guard $_ } | ForEach-Object { [string]$_.Name })
    } catch { $err = $_.Exception.Message }
    return [pscustomobject]@{ program = $Program; ok = [bool]($own.Count -and -not $left.Count -and -not $fw.Count -and -not $err); rules = $own; leftovers = $left; firewall = $fw; error = $err }
}

$logPath = Join-Path $out "$Step.log"
$ruleList = @()
# (updateByApp, an update the app started, has no button to press: the setup is given the previous release's own command instead)
$byApp = $Rules -eq 'updateByApp'
if ($Rules -and -not $byApp) { $ruleList = @($config.window.$Rules) }
$script:watched = $null; $script:renamesBefore = @(); $script:programBefore = ''
if ($Opened) {
    $script:watched = Get-Watched; $script:renamesBefore = Get-PendingRenames
    # the program the open copies run, so the copy the setup starts is seen to be the new one (window.updateOpen, or the app's own update command)
    $script:programBefore = Get-ProgramHash ([string]$config.app.program)
}
switch ($Action) {
    'prepare' {
        $keep = 'C:\drop\lifecycle-before.json'
        $sys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
        if (-not (Test-Path -LiteralPath $keep)) {
            $k = Get-ItemProperty -LiteralPath $sys
            $task = if ($RebootTask) { Get-ScheduledTask -TaskName $RebootTask -ErrorAction SilentlyContinue } else { $null }
            [IO.File]::WriteAllText($keep, (([ordered]@{ consent = [int]$k.ConsentPromptBehaviorAdmin; secureDesktop = [int]$k.PromptOnSecureDesktop; rebootTask = $RebootTask; rebootTaskEnabled = $(if ($task) { [string]$task.State -ne 'Disabled' } else { $null }) }) | ConvertTo-Json), $utf8)
        }
        Set-ItemProperty -LiteralPath $sys -Name ConsentPromptBehaviorAdmin -Value 0
        Set-ItemProperty -LiteralPath $sys -Name PromptOnSecureDesktop -Value 0
        if ($RebootTask -and (Get-ScheduledTask -TaskName $RebootTask -ErrorAction SilentlyContinue)) { Disable-ScheduledTask -TaskName $RebootTask | Out-Null }
        $os = Get-CimInstance Win32_OperatingSystem
        $build = [int]$os.BuildNumber
        $ndp = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue
        Save-Json 'prepare.json' ([pscustomobject]@{
                computer = $env:COMPUTERNAME; time = (Get-Date).ToString('o'); windows = $(if ($build -ge 22000) { '11' } else { '10' })
                caption = [string]$os.Caption; build = $build; version = [string]$os.Version
                netFrameworkRelease = $(if ($ndp) { [int]$ndp.Release } else { 0 }); kept = (Get-Content -LiteralPath $keep -Raw | ConvertFrom-Json)
                rebootTaskFound = $(if ($RebootTask) { [bool](Get-ScheduledTask -TaskName $RebootTask -ErrorAction SilentlyContinue) } else { $null })
            })
        'prepared'
    }
    'restore' {
        $keep = 'C:\drop\lifecycle-before.json'
        if (Test-Path -LiteralPath $keep) {
            $b = Get-Content -LiteralPath $keep -Raw | ConvertFrom-Json
            $sys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
            Set-ItemProperty -LiteralPath $sys -Name ConsentPromptBehaviorAdmin -Value ([int]$b.consent)
            Set-ItemProperty -LiteralPath $sys -Name PromptOnSecureDesktop -Value ([int]$b.secureDesktop)
            if ($b.rebootTask -and $b.rebootTaskEnabled -eq $true) { Enable-ScheduledTask -TaskName ([string]$b.rebootTask) | Out-Null }
            Remove-Item -LiteralPath $keep -Force
            Save-Json 'restore.json' ([pscustomobject]@{ computer = $env:COMPUTERNAME; time = (Get-Date).ToString('o'); restored = $b })
        }
        'restored'
    }
    'hash' {
        $h = [ordered]@{ installer = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash }
        if ($previous) { $h.previous = (Get-FileHash -LiteralPath $previous -Algorithm SHA256).Hash }
        Save-Run $h; 'hashed'
    }
    'state' { Save-Json "$Step.state.json" (Get-State); 'state taken' }
    'damage' {
        # before a repair: the app's program is taken away, so the repair is seen to put it back
        $exe = [string]$config.app.program
        $err = ''
        @(Get-AppProcesses) | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
        try { if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force -ErrorAction Stop } } catch { $err = $_.Exception.Message }
        Save-Json "$Step.damage.json" ([pscustomobject]@{ computer = $env:COMPUTERNAME; time = (Get-Date).ToString('o'); program = $exe; removed = -not (Test-Path -LiteralPath $exe); error = $err })
        'damaged'
    }
    'quiet-install' { Save-Run (Invoke-Waited $installer "/quiet /norestart /log `"$logPath`"" $quietSeconds); 'done' }
    'quiet-repair' { Save-Run (Invoke-Waited $installer "/repair /quiet /norestart /log `"$logPath`"" $quietSeconds); 'done' }
    'quiet-remove' {
        $u = Get-BundleUninstall
        if (-not $u) { Save-Run @{ exitCode = $null; timedOut = $false; seconds = 0; error = "no Apps entry for $($config.displayName) from a setup program" } }
        else { Save-Run (Invoke-Waited $u.exe "/uninstall /quiet /norestart /log `"$logPath`"" $quietSeconds) }
        'done'
    }
    'previous-install' {
        $elevate = -not ([Security.Principal.WindowsIdentity]::GetCurrent().IsSystem)
        if ([string]$config.previous.kind -eq 'msi') { Save-Run (Invoke-Waited "$env:SystemRoot\System32\msiexec.exe" "/i `"$previous`" /qn /norestart /l*v `"$logPath`"" $quietSeconds -Elevate:$elevate) }
        else { Save-Run (Invoke-Waited $previous "/quiet /norestart /log `"$logPath`"" $quietSeconds -Elevate:$elevate) }
        'done'
    }
    'window-installer' {
        $given = if ($byApp) { "$([string]$config.previous.updateCommand) " } else { '' }
        $r = Invoke-Window $installer "$given/log `"$logPath`"" $ruleList $windowSeconds
        if ($byApp -or $Rules -eq 'updateOpen') { $r.openedAfter = @(Get-AppAfter) }
        Save-Run $r; 'done'
    }
    'window-apps' {
        $u = Get-BundleUninstall
        if (-not $u) { Save-Run @{ exitCode = $null; timedOut = $false; seconds = 0; error = "no Apps entry for $($config.displayName) from a setup program"; window = @() } }
        else { Save-Run (Invoke-Window $u.exe "$($u.args) /log `"$logPath`"" $ruleList $windowSeconds) }
        'done'
    }
    'window-raised' {
        if (-not $Raised) {
            $again = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`" -Raised -Action $Action"
            $again += " -Run `"$Run`" -Step $Step -Rules $Rules -Allowed `"$($names -join ',')`""
            $w = Invoke-Waited "$PSHOME\powershell.exe" $again ($windowSeconds + 60) -Elevate
            if (-not (Test-Path -LiteralPath (Join-Path $out "$Step.run.json"))) {
                $w.error = 'the removal with administrator rights left no evidence'
                Save-Run $w
            }
        }
        else {
            $u = Get-BundleUninstall
            if (-not $u) { Save-Run @{ exitCode = $null; error = "no Apps entry for $($config.displayName) from a setup program" } }
            else {
                $r = Invoke-Window $u.exe "$($u.args) /log `"$logPath`"" $ruleList $windowSeconds -UntilAllEnd
                $r.personal = Get-Personal
                Save-Run $r
            }
        }
        'done'
    }
    'put-personal' {
        # the test ends the app by force, so it may not have saved them; the setup goes by their names, not by what is in them
        $folder = Get-PersonalFolder; $err = ''; $made = @()
        try {
            foreach ($name in @(Get-PersonalNames)) {
                if (Get-PathKind "$folder\$name") { continue }
                New-Item -ItemType Directory -Force -Path (Split-Path -Path "$folder\$name" -Parent) | Out-Null
                [IO.File]::WriteAllText("$folder\$name", "{ `"installerTest`": `"$Step $([guid]::NewGuid())`" }", $utf8)
                $made += $name
            }
        } catch { $err = $_.Exception.GetBaseException().Message }
        $open = @(Get-AppProcesses | ForEach-Object { "$($_.Name)($($_.Id))" })
        Save-Run @{ made = $made; open = $open; personal = (Get-Personal); error = $err }
        'done'
    }
    'start-app' {
        $exe = [string]$config.app.program
        $wait = if ($config.app.PSObject.Properties.Name -contains 'startSeconds') { [int]$config.app.startSeconds } else { 10 }
        if (-not (Test-Path -LiteralPath $exe)) { Save-Run @{ alive = $false; exitCode = $null; seconds = 0; error = "$exe is not there" } }
        else {
            $p = Start-Process -FilePath $exe -PassThru; $null = $p.Handle
            Start-Sleep -Seconds $wait
            $alive = -not $p.HasExited
            $title = try { $p.Refresh(); [string]$p.MainWindowTitle } catch { '' }
            Save-Run @{ alive = $alive; exitCode = $(if ($alive) { $null } else { $p.ExitCode }); seconds = $wait; mainWindowTitle = $title }
            @(Get-AppProcesses) | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
        }
        'done'
    }
    'save-places' {
        # app.windowsFile: the app is opened and its main window sent the close message a person's closing sends (Process.CloseMainWindow),
        # so it saves its window places in this person's profile; it must be written after the opening, an older copy does not count
        $exe = [string]$config.app.program
        $wait = if ($config.app.PSObject.Properties.Name -contains 'startSeconds') { [int]$config.app.startSeconds } else { 10 }
        $file = Join-Path ([Environment]::GetFolderPath('UserProfile')) (Get-WindowsFile)
        $existed = Test-Path -LiteralPath $file -PathType Leaf
        $opened = [DateTime]::UtcNow.Ticks
        if (-not (Test-Path -LiteralPath $exe)) { Save-Run @{ file = $file; saved = $false; closed = $false; openedTicks = $opened; savedTicks = $null; existedBefore = $existed; error = "$exe is not there" } }
        else {
            $session = (Get-Process -Id $PID).SessionId
            $p = Start-Process -FilePath $exe -PassThru; $null = $p.Handle
            Start-Sleep -Seconds $wait
            $closed = $false
            $mine = @(@($p) + @(Get-AppProcesses) | Where-Object { $_.SessionId -eq $session -and -not $(try { $_.HasExited } catch { $true }) } | Sort-Object Id -Unique)
            foreach ($q in $mine) { try { $q.Refresh(); if ($q.MainWindowHandle -ne [IntPtr]::Zero -and $q.CloseMainWindow()) { $closed = $true } } catch { } }
            $saved = $false; $savedTicks = $null
            $until = (Get-Date).AddSeconds(15)
            while ($closed) {
                $f = Get-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
                if ($f -and -not $f.PSIsContainer -and $f.LastWriteTimeUtc.Ticks -ge $opened) { $saved = $true; $savedTicks = $f.LastWriteTimeUtc.Ticks; break }
                if ((Get-Date) -ge $until) { break }
                Start-Sleep -Milliseconds 500
            }
            $why = if (-not $closed) { "the app had no window to close $wait s after it was opened" } elseif (-not $saved) { "$file was not written within 15 s of closing the app's window" } else { '' }
            Save-Run @{ file = $file; saved = $saved; closed = $closed; openedTicks = $opened; savedTicks = $savedTicks; existedBefore = $existed; error = $why }
            @(Get-AppProcesses) | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
        }
        'done'
    }
    'sharing-guard' {
        # (as SYSTEM, which can read the firewall) before sharing is set up: an enabled Windows Firewall rule must block the sharing
        # program (sharing.block) from sending anything, to any address, on any network, so nothing is shared from the VM
        $block = [Environment]::ExpandEnvironmentVariables([string]$config.sharing.block)
        $found = @(); $err = ''
        try { $found = @(@(Get-AllBlockRules $block) | ForEach-Object { [string]$_.DisplayName }) } catch { $err = $_.Exception.Message }
        # and the firewall must hold it now, not only when it was checked before the run
        $fw = @(); if (-not $err) { try { $fw = @(Get-FirewallProblem) } catch { $err = $_.Exception.Message } }
        Save-Json "$Step.guard.json" ([pscustomobject]@{ computer = $env:COMPUTERNAME; time = (Get-Date).ToString('o'); program = $block; ok = [bool]($found.Count -and -not $fw.Count -and -not $err); rules = $found; firewall = $fw; error = $err })
        'guarded'
    }
    'sharing-precheck' {
        $c = Get-SharingPrecheck ([Environment]::ExpandEnvironmentVariables([string]$config.sharing.block))
        Save-Json 'sharing-precheck.json' ([pscustomobject]@{ computer = $env:COMPUTERNAME; time = (Get-Date).ToString('o'); program = $c.program; ok = $c.ok; rules = $c.rules; leftovers = $c.leftovers; firewall = $c.firewall; error = $c.error })
        'checked'
    }
    'set-up-sharing' {
        # (the person's session) sharing set up as a person does: the app started and its buttons pressed (sharing.rules), until one of
        # its windows says it is done or did not finish (sharing.endTitle), or its main window's words say so (sharing.started). Never without the guard's word, just before, in this run.
        $g = try { Get-Content -LiteralPath (Join-Path $out "$Step.guard.json") -Raw | ConvertFrom-Json } catch { $null }
        if (-not $g -or -not ($g.ok -is [bool] -and $g.ok)) { Save-Run @{ error = 'sharing was not set up: the firewall was not seen to block the sharing program first'; pressed = @(); window = @() } }
        else {
            $s = $config.sharing
            $close = if ($s.PSObject.Properties.Name -contains 'close') { [string]$s.close } else { '' }
            if ($s.PSObject.Properties.Name -contains 'started') { Save-Run (Invoke-Window ([string]$config.app.program) '' @($s.rules) $windowSeconds ([string]$s.processPattern) -StatusId ([string]$s.started.status) -StatusSaid ([string]$s.started.said) -Services @($s.services)) }
            else { Save-Run (Invoke-Window ([string]$config.app.program) '' @($s.rules) $windowSeconds ([string]$s.processPattern) ([string]$s.endTitle) $close) }
        }
        'done'
    }
    { $_ -in @('open-app', 'open-other') } {
        # before a job done with the app open (app.openBefore): open-app (the person's session) opens it as the person does, the
        # previous release by its shortcut (previous.open) when -Rules is 'previous'; open-other (as SYSTEM, app.otherSession) opens a
        # second copy in session 0. Both leave it running and save what runs in their own session as "Name(Id)".
        $target = if ($Action -eq 'open-app' -and $Rules -eq 'previous' -and $config.previous.PSObject.Properties.Name -contains 'open' -and [string]$config.previous.open) { [string]$config.previous.open } else { [string]$config.app.program }
        $wait = if ($config.app.PSObject.Properties.Name -contains 'startSeconds') { [int]$config.app.startSeconds } else { 10 }
        $session = (Get-Process -Id $PID).SessionId
        $o = @{ target = $target; session = $session; seconds = 0; alive = $false; processes = @(); error = '' }
        if (-not (Test-Path -LiteralPath $target)) { $o.error = "$target is not there" }
        else {
            try {
                Start-Process -FilePath $target
                Start-Sleep -Seconds $wait
                $procs = @(Get-AppProcesses | Where-Object { $_.SessionId -eq $session })
                $o.seconds = $wait; $o.alive = [bool]$procs.Count; $o.processes = @($procs | ForEach-Object { "$($_.Name)($($_.Id))" })
            } catch { $o.error = $_.Exception.Message }
        }
        if ($Action -eq 'open-app') { Save-Run $o }
        else { $o.computer = $env:COMPUTERNAME; $o.time = (Get-Date).ToString('o'); Save-Json "$Step.other.json" ([pscustomobject]$o) }
        'opened'
    }
    'previous-open' {
        # the previous release opened as the person opens it (its shortcut), so it leaves in their profile what it leaves; then it is closed
        $open = [string]$config.previous.open
        $wait = if ($config.previous.PSObject.Properties.Name -contains 'openSeconds') { [int]$config.previous.openSeconds } else { 20 }
        if (-not (Test-Path -LiteralPath $open)) { Save-Run @{ alive = $false; seconds = 0; error = "$open is not there" } }
        else {
            Start-Process -FilePath $open
            Start-Sleep -Seconds $wait
            $procs = @(Get-AppProcesses)
            Save-Run @{ alive = [bool]$procs.Count; seconds = $wait; processes = @($procs | ForEach-Object { "$($_.Name)($($_.Id))" }) }
            $procs | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
        }
        'done'
    }
    'reset' {
        # Removes what an earlier failure left: the setup's own quiet removal, then every MSI product of the app's upgrade codes,
        # then what the previous release left in a profile when it was opened (previous.userPaths; a throwaway test VM only, checked above).
        $did = @()
        $did += @(Stop-Setups | ForEach-Object { "ended $_" })
        @(Get-AppProcesses -All) | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue; $did += "ended $($_.Name)" }
        $u = Get-BundleUninstall
        if ($u) { $r = Invoke-Waited $u.exe "/uninstall /quiet /norestart /log `"$logPath`"" $quietSeconds; $did += "setup removal: exit $($r.exitCode)$(if ($r.timedOut) { ' (timed out)' })" }
        $wi = New-Object -ComObject WindowsInstaller.Installer
        foreach ($c in @(Get-UpgradeCodes)) {
            foreach ($pc in @($wi.RelatedProducts($c.code))) {
                $r = Invoke-Waited "$env:SystemRoot\System32\msiexec.exe" "/x $pc /qn /norestart" $quietSeconds
                $did += "msiexec /x $pc ($($c.code)): exit $($r.exitCode)"
            }
        }
        # an MSI of the app's name from an older build, under an upgrade code no longer listed
        foreach ($e in @(Get-AppsEntries | Where-Object { -not $_.bundle -and $_.id -match '^\{[0-9A-Fa-f-]{36}\}$' })) {
            $pc = $e.id
            $r = Invoke-Waited "$env:SystemRoot\System32\msiexec.exe" "/x $pc /qn /norestart" $quietSeconds
            $did += "msiexec /x $pc ($($e.name) $($e.version)): exit $($r.exitCode)"
        }
        # sharing never stays on after a failure: its own services (sharing.services) are stopped and deleted
        if ($config.PSObject.Properties.Name -contains 'sharing' -and $config.sharing -and $config.sharing.PSObject.Properties.Name -contains 'services') {
            foreach ($n in @($config.sharing.services | Where-Object { $_ })) {
                if (Get-Service -Name $n -ErrorAction SilentlyContinue) {
                    Stop-Service -Name $n -Force -ErrorAction SilentlyContinue
                    $o = & "$env:SystemRoot\System32\sc.exe" delete $n 2>&1
                    $did += "deleted the service $n (sc.exe exit $LASTEXITCODE)"
                }
            }
        }
        $found = Get-ProfileFolders
        $did += @($found.errors)
        foreach ($u in @($found.folders)) {
            foreach ($rel in @(Get-PreviousUserPaths)) {
                $p = "$u\$rel"
                if (Test-Path -LiteralPath $p) { try { Remove-Item -LiteralPath $p -Recurse -Force -ErrorAction Stop; $did += "removed $p" } catch { $did += "could not remove $p`: $($_.Exception.Message)" } }
            }
            # app.windowsFile, which a quiet removal may leave, and the folders it leaves empty up to the userPaths that hold it
            $wf = Get-WindowsFile
            if ($wf) {
                $p = "$u\$wf"
                if (Test-Path -LiteralPath $p -PathType Leaf) { try { Remove-Item -LiteralPath $p -Force -ErrorAction Stop; $did += "removed $p" } catch { $did += "could not remove $p`: $($_.Exception.Message)" } }
                $top = @(Get-WindowsRoots | Sort-Object Length | Select-Object -First 1)
                if ($top.Count) {
                    $stop = "$u\$($top[0])"; $d = Split-Path -Path $p -Parent
                    while ($d.Length -ge $stop.Length -and (Test-Path -LiteralPath $d -PathType Container) -and -not @(Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue).Count) {
                        try { Remove-Item -LiteralPath $d -Force -ErrorAction Stop; $did += "removed $d" } catch { break }
                        $d = Split-Path -Path $d -Parent
                    }
                }
            }
        }
        Save-Run @{ did = $did }
        'done'
    }
    'reset-user' {
        $did = @()
        $wi = New-Object -ComObject WindowsInstaller.Installer
        foreach ($c in @(Get-UpgradeCodes)) {
            foreach ($pc in @($wi.RelatedProducts($c.code))) {
                $r = Invoke-Waited "$env:SystemRoot\System32\msiexec.exe" "/x $pc /qn /norestart" $quietSeconds -Elevate
                $did += "msiexec /x $pc ($($c.code)): exit $($r.exitCode)"
            }
        }
        Save-Run @{ did = $did }
        'done'
    }
    default { throw "Unknown action $Action." }
}
