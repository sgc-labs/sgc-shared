# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
The installer lifecycle record (AGENTS.md section 7): the plan of a run, the judge of each step, the
outcome, the evidence manifest, the record, and the check the release gate makes of a record. No VM access here: the runs are
made by tools/Invoke-InstallerLifecycle.ps1, which writes its evidence and then calls New-LifecycleRecord. The record is a pure
function of that evidence, so the gate (tools/Test-ReleaseGate.ps1) re-derives it with the same functions and refuses a record
that does not match. This guards against mistakes and shortcuts (a record written by hand, edited, made for another commit,
another config or another file); it cannot stop someone who fabricates the evidence on purpose.
Windows PowerShell 5.1 and PowerShell 7.
#>
Set-StrictMode -Version 2.0

$script:ToolName = 'Invoke-InstallerLifecycle'
$script:RecordFormat = 1
$script:GoodExit = @(0, 3010)
$script:Cancelled = 1602   # ERROR_INSTALL_USEREXIT: the setup window's exit code when the person cancels (Sgc.Setup SetupFlow.Cancelled)

# A file as committed at a commit, or $null. Lines joined with LF, trailing white space dropped, so both sides of a compare read it alike.
function Get-LifecycleCommittedFile([string]$Root, [string]$Commit, [string]$Path) {
    $out = @(& git -C $Root show "${Commit}:$($Path.Replace('\', '/'))" 2>$null | ForEach-Object { [string]$_ })
    if ($LASTEXITCODE -ne 0) { return $null }
    return (($out -join "`n").TrimEnd())
}

# The committed config of a commit and the version it builds: @{ Text; Config; Version } or a string that says what is wrong.
function Get-LifecycleCommittedConfig([string]$Root, [string]$Commit) {
    $text = Get-LifecycleCommittedFile $Root $Commit 'docs/audit/lifecycle.json'
    if ($null -eq $text) { return "docs/audit/lifecycle.json is not committed at $Commit" }
    try { $config = $text | ConvertFrom-Json } catch { return "docs/audit/lifecycle.json at $Commit is not valid JSON: $($_.Exception.Message)" }
    foreach ($k in @('displayName', 'version', 'vms', 'setupProcess', 'window', 'app', 'owns')) {
        if (-not ($config.PSObject.Properties.Name -contains $k)) { return "docs/audit/lifecycle.json at $Commit has no $k" }
    }
    if ($config.PSObject.Properties.Name -contains 'sharing' -and $null -ne $config.sharing) {
        # a misspelt part would be judged on nothing, without a word
        $known = @('block', 'processPattern', 'rules', 'endTitle', 'doneTitle', 'close', 'started', 'withInstall', 'expect', 'services', 'prove', 'supportLog')
        $odd = @($config.sharing.PSObject.Properties.Name | Where-Object { $known -cnotcontains $_ })
        if ($odd.Count) { return "sharing in docs/audit/lifecycle.json at $Commit has a part no one reads: $($odd -join ', ')" }
        # the sharing phase is judged on all of these: a part left out would let it pass on less than it says
        # (setting up ends on a window of its own, endTitle and doneTitle, or on the words of the app's main window, started)
        $byWords = $config.sharing.PSObject.Properties.Name -contains 'started'
        foreach ($k in @('block', 'processPattern', 'rules') + $(if ($byWords) { 'started' } else { 'endTitle', 'doneTitle' }) + @('expect', 'supportLog', 'services', 'prove')) {
            $v = $config.sharing.PSObject.Properties[$k]
            if ($null -eq $v -or $null -eq $v.Value -or -not @(@($v.Value) | Where-Object { [string]$_ -ne '' }).Count) { return "sharing in docs/audit/lifecycle.json at $Commit has no $k" }
        }
        if ($byWords) {
            foreach ($k in @('endTitle', 'doneTitle', 'close')) { if ($config.sharing.PSObject.Properties.Name -contains $k) { return "sharing in docs/audit/lifecycle.json at $Commit has both started and $k" } }
            foreach ($k in @('status', 'before', 'said')) {
                if (-not (Test-HasValue $config.sharing.started $k) -or $config.sharing.started.$k -isnot [string] -or $config.sharing.started.$k -eq '') { return "sharing.started in docs/audit/lifecycle.json at $Commit has no $k" }
            }
        }
        if ($config.sharing.PSObject.Properties.Name -contains 'withInstall') {
            # an empty or misspelt list would let every install pass without what it must leave
            $list = @(@($config.sharing.withInstall) | Where-Object { $null -ne $_ })
            if (-not $list.Count -or @($list | Where-Object { [string]$_ -notmatch '^[A-Za-z]+=.' }).Count) { return "sharing.withInstall in docs/audit/lifecycle.json at $Commit is not a list of <kind>=<regex>" }
        }
        # the proof that sharing really works: what of the app's window says so, and how long it may take
        foreach ($k in @('status', 'ready', 'seconds')) {
            if (-not (Test-HasValue $config.sharing.prove $k) -or [string]$config.sharing.prove.$k -eq '') { return "sharing.prove in docs/audit/lifecycle.json at $Commit has no $k" }
        }
        if ([string]$config.sharing.prove.seconds -notmatch '^[1-9]\d{1,3}$') { return "sharing.prove.seconds in docs/audit/lifecycle.json at $Commit is not a number of seconds from 10 to 9999" }
        # the log the helper writes, looked for after sharing is set up and after the removal: a full
        # path inside what the app owns, so a removal that leaves it can never pass the clean check either
        $log = [string]$config.sharing.supportLog
        if ($config.sharing.supportLog -isnot [string] -or $log -notmatch '^[A-Za-z]:\\[^\\]') { return "sharing.supportLog in docs/audit/lifecycle.json at $Commit is not a full path" }
        $inside = @(@($(if (Test-HasValue $config.owns 'paths') { $config.owns.paths })) | Where-Object { $o = ([string]$_).TrimEnd('\'); $o -and $log.StartsWith($o + '\', [StringComparison]::OrdinalIgnoreCase) })
        if (-not $inside.Count) { return "sharing.supportLog in docs/audit/lifecycle.json at $Commit is not inside one of owns.paths" }
        if (-not ($config.app.PSObject.Properties.Name -contains 'program') -or -not [string]$config.app.program) { return "sharing in docs/audit/lifecycle.json at $Commit needs app.program, the app that sets it up" }
    }
    foreach ($k in @('openBefore', 'otherSession')) {
        if (-not ((Test-HasValue $config.app $k) -and $config.app.$k -eq $true)) { continue }
        # the app is opened by app.program and its copies are found by owns.processPathPattern: without them nothing would be open
        if (-not (Test-HasValue $config.app 'program') -or -not [string]$config.app.program) { return "app.$k in docs/audit/lifecycle.json at $Commit needs app.program" }
        if (-not (Test-HasValue $config.owns 'processPathPattern') -or -not [string]$config.owns.processPathPattern) { return "app.$k in docs/audit/lifecycle.json at $Commit needs owns.processPathPattern" }
        if ($k -eq 'otherSession' -and -not ((Test-HasValue $config.app 'openBefore') -and $config.app.openBefore -eq $true)) { return "app.otherSession in docs/audit/lifecycle.json at $Commit needs app.openBefore" }
    }
    foreach ($k in @('cancelUpdate', 'updateOpen')) {
        if ((Test-HasValue $config 'window') -and (Test-HasValue $config.window $k) -and -not ((Test-LifecycleOpenBefore $config) -and (Test-HasValue $config 'previous') -and $config.previous)) {
            return "window.$k in docs/audit/lifecycle.json at $Commit needs app.openBefore and previous"
        }
    }
    if ((Test-HasValue $config 'window') -and (Test-HasValue $config.window 'updateOpen') -and [string](@($config.window.updateOpen)[-1]) -notmatch '=\^?Open\$?$') {
        # the copy the Open button starts is what the step is judged on: a rule list that ends on another button would leave it unchecked
        return "window.updateOpen in docs/audit/lifecycle.json at $Commit does not end with the Open button"
    }
    if ((Test-HasValue $config 'previous') -and $null -ne $config.previous.PSObject.Properties['userPathsKeptByQuiet']) {
        # a quiet update may then leave previous.userPaths, and only those: it needs them, and the opening that makes them, so the
        # update by the window is still judged on removing them
        if ($config.previous.userPathsKeptByQuiet -isnot [bool]) { return "previous.userPathsKeptByQuiet in docs/audit/lifecycle.json at $Commit is not true or false" }
        if ($config.previous.userPathsKeptByQuiet -and (-not ((Test-HasValue $config.previous 'open') -and [string]$config.previous.open) -or -not @(Get-PreviousUserPaths $config).Count)) {
            return "previous.userPathsKeptByQuiet in docs/audit/lifecycle.json at $Commit needs previous.open and previous.userPaths"
        }
    }
    if ((Test-HasValue $config 'app') -and $null -ne $config.app.PSObject.Properties['windowsFile']) {
        # the file the app keeps its window places in, in the person's profile: a quiet removal, run by another account, may leave
        # it and nothing else, while the person's own removal must delete it
        $why = Get-LifecycleWindowsFileProblem $config
        if ($why) { return "app.windowsFile in docs/audit/lifecycle.json at $Commit $why" }
    }
    $why = Get-LifecyclePersonalProblem $config
    if ($why) { return "$why (docs/audit/lifecycle.json at $Commit)" }
    $vf = Get-LifecycleCommittedFile $Root $Commit ([string]$config.version.file)
    if ($null -eq $vf) { return "the version file $($config.version.file) is not committed at $Commit" }
    $m = [regex]::Match($vf, [string]$config.version.pattern)
    if (-not $m.Success -or $m.Groups.Count -lt 2) { return "the version pattern of docs/audit/lifecycle.json finds no version in $($config.version.file) at $Commit" }
    $version = $m.Groups[1].Value.Trim()
    $why = Get-LifecycleUpdateCommandProblem $config $version
    if ($why) { return "$why (docs/audit/lifecycle.json at $Commit)" }
    return [pscustomobject]@{ Text = $text; Config = $config; Version = $version }
}

# app.updatesItselfSince: the first release whose app downloads and starts its own update. previous.updateCommand: what the previous
# release's app gives the setup it starts, which phase K gives the setup under test. What is wrong with the two for the version under
# test, or '': once a release that updates itself can be the previous one, it must be, and its command must be there. Before that
# there is nothing to run, and the record says so. An app that has neither setting is judged as if they did not exist.
function Get-LifecycleUpdateCommandProblem($Config, [string]$Version) {
    $since = if (Test-HasValue $Config 'app') { $Config.app.PSObject.Properties['updatesItselfSince'] } else { $null }
    $previous = if (Test-HasValue $Config 'previous') { $Config.previous } else { $null }
    $command = if ($null -ne $previous) { $previous.PSObject.Properties['updateCommand'] } else { $null }
    if ($null -eq $since) { return $(if ($null -ne $command) { 'previous.updateCommand needs app.updatesItselfSince' } else { '' }) }
    if ($since.Value -isnot [string] -or $since.Value -cnotmatch '^\d+\.\d+\.\d+\z') { return 'app.updatesItselfSince is not a version such as 1.2.3' }
    if (-not (Test-LifecycleOpenBefore $Config)) { return 'app.updatesItselfSince needs app.openBefore, for the app is open when it starts its update' }
    if ((Test-HasValue $Config 'window') -and $null -ne $Config.window.PSObject.Properties['updateByApp']) { return 'window.updateByApp is not a setting: a setup the app started has no button to press' }
    $from = ConvertTo-LifecycleVersion $since.Value
    $now = ConvertTo-LifecycleVersion $Version
    if ($null -eq $from -or $null -eq $now) { return "app.updatesItselfSince $($since.Value) cannot be compared with the version $Version" }
    if ($from -gt $now) { return "app.updatesItselfSince is $($since.Value), later than the version $Version it is for" }
    if ($null -eq $previous) {
        return $(if ($now -gt $from) { "there is no previous, and the app has updated itself since $($since.Value): the previous release's own command must be run" } else { '' })
    }
    $was = if (Test-HasValue $previous 'version') { ConvertTo-LifecycleVersion ([string]$previous.version) } else { $null }
    if ($null -eq $was) { return 'app.updatesItselfSince needs previous.version, to know if the previous release updates itself' }
    if ($was -lt $from) {
        if ($now -gt $from) { return "the previous release is $($previous.version), and the app has updated itself since $($since.Value): it must be a release that does" }
        return $(if ($null -ne $command) { "previous.updateCommand is there, and the previous release $($previous.version) is from before the app updated itself ($($since.Value))" } else { '' })
    }
    if ($null -eq $command) { return "there is no previous.updateCommand, and the previous release $($previous.version) updates itself: its own command must be run" }
    if ($command.Value -isnot [string] -or $command.Value -cnotmatch '^/[A-Za-z]+\z') { return 'previous.updateCommand is not one switch such as /startedbyapp' }
    return ''
}
function Test-LifecycleUpdateCommand($Config) {
    return [bool]((Test-LifecycleOpenBefore $Config) -and (Test-HasValue $Config 'previous') -and (Test-HasValue $Config.previous 'updateCommand') -and [string]$Config.previous.updateCommand)
}

function Test-HasValue($Object, [string]$Name) {
    return ($null -ne $Object -and $null -ne $Object.PSObject.Properties[$Name] -and $null -ne $Object.$Name)
}

# app.windowsFile: the file, relative to the profile, the app keeps its window places in when its window is closed. It must lie in
# one of owns.userPaths, which still say what the app may put in a profile; those that hold it are its roots.
function Get-LifecycleWindowsFile($Config) {
    if (-not (Test-HasValue $Config 'app') -or -not (Test-HasValue $Config.app 'windowsFile') -or $Config.app.windowsFile -isnot [string]) { return '' }
    return [string]$Config.app.windowsFile
}
function Get-LifecycleWindowsRoots($Config) {
    $w = Get-LifecycleWindowsFile $Config
    if (-not $w -or -not (Test-HasValue $Config 'owns') -or -not (Test-HasValue $Config.owns 'userPaths')) { return @() }
    return @(@($Config.owns.userPaths) | Where-Object { $null -ne $_ -and $_ -is [string] -and $_.TrimEnd('\') } | ForEach-Object { $_.TrimEnd('\') } |
            Where-Object { $w.Equals($_, [StringComparison]::OrdinalIgnoreCase) -or $w.StartsWith($_ + '\', [StringComparison]::OrdinalIgnoreCase) })
}
function Test-LifecyclePlainPath([string]$Path) {
    if ($Path -match '[/:*?"<>|\[\]]' -or $Path -ne $Path.Trim()) { return $false }
    return (-not @($Path.Split('\') | Where-Object { $_ -in @('', '.', '..') }).Count)
}
function Get-LifecycleWindowsFileProblem($Config) {
    $w = $Config.app.windowsFile
    if ($w -isnot [string] -or -not $w) { return 'is not a path in the profile' }
    if (-not (Test-LifecyclePlainPath $w)) {
        return 'is not a plain path in the profile, such as AppData\Local\MyApp\windows.json'
    }
    if (-not ((Test-HasValue $Config.app 'program') -and [string]$Config.app.program)) { return 'needs app.program, which is opened and closed to write it' }
    if (-not @(Get-LifecycleWindowsRoots $Config).Count) { return 'is not in any of owns.userPaths' }
    return ''
}

# personal: the files a removal asks the person about (files) and those it takes unasked (alwaysGo), all in one folder of the
# profile. What is wrong with it and its two lists of buttons, or '': half given, the question would go untested without a word.
function Get-LifecyclePersonalProblem($Config) {
    $given = $null -ne $Config.PSObject.Properties['personal']
    $lists = 'removeThenKeep', 'removeThenDelete'
    $odd = @($Config.PSObject.Properties.Name | Where-Object { $_ -like 'person*' -and $_ -ne 'personal' })
    if (Test-HasValue $Config 'window') {
        $odd += @($Config.window.PSObject.Properties.Name | Where-Object { $_ -like 'removeThen*' -and $_ -notin $lists } |
            ForEach-Object { "window.$_" })
    }
    if ($odd.Count) { return "no one reads $($odd -join ', ')" }
    foreach ($k in $lists) {
        $list = if (Test-HasValue $Config 'window') { $Config.window.PSObject.Properties[$k] } else { $null }
        if (-not $given) {
            if ($null -ne $list) { return "window.$k needs personal" }
            continue
        }
        if ($null -eq $list -or -not @(@($list.Value) | Where-Object { $_ }).Count) { return "personal needs window.$k" }
    }
    if (-not $given) { return '' }
    if ($Config.personal -isnot [Management.Automation.PSCustomObject]) { return 'personal does not name a folder and its files' }
    $parts = $Config.personal.PSObject.Properties
    $odd = @($parts | ForEach-Object { $_.Name } | Where-Object { @('folder', 'files', 'alwaysGo') -cnotcontains $_ })
    if ($odd.Count) { return "personal has a part no one reads: $($odd -join ', ')" }
    foreach ($k in 'folder', 'files') { if (-not (Test-HasValue $Config.personal $k)) { return "personal has no $k" } }
    foreach ($part in $parts) {
        $paths = @($part.Value)
        if ($part.Name -eq 'folder' -and $part.Value -isnot [string]) { return 'personal.folder is not one path in the profile' }
        if (-not $paths.Count) { return "personal.$($part.Name) is empty" }
        foreach ($path in $paths) {
            if ($path -is [string] -and (Test-LifecyclePlainPath $path)) { continue }
            return "personal.$($part.Name) has no plain path: '$path'"
        }
    }
    return ''
}
function Get-LifecyclePersonalNames($Config) {
    return @($Config.personal.files) + @($(if (Test-HasValue $Config.personal 'alwaysGo') { $Config.personal.alwaysGo }))
}

# A list the state holds, or $null when the VM did not look (an empty list is a look that found nothing).
function Get-LifecycleStateList($State, [string]$Name) {
    $p = if ($null -ne $State) { $State.PSObject.Properties[$Name] } else { $null }
    if ($null -eq $p -or $null -eq $p.Value) { return $null }
    return , @(@($p.Value) | Where-Object { $null -ne $_ -and [string]$_ -ne '' } | ForEach-Object { [string]$_ })
}

# 0.8.0, 0.8.0.0 and 0.8.0-beta.2 name the same product version: Windows' Apps list and the MSI carry the numeric part only.
function ConvertTo-LifecycleVersion([string]$Text) {
    $core = ([string]$Text).Trim() -replace '[-+].*$', ''
    $parts = @($core.Split('.') | Where-Object { $_ -ne '' })
    if ($parts.Count -eq 0) { return $null }
    while ($parts.Count -lt 4) { $parts += '0' }
    $v = $null
    if ([version]::TryParse(($parts[0..3] -join '.'), [ref]$v)) { return $v }
    return $null
}

# The steps run in every VM, in phases. Each phase after the first starts from a clean VM: the runner removes what an earlier
# failure left (a "reset", recorded and not judged), so one failure does not spoil the routes after it.
function Get-LifecyclePlan($Config) {
    $s = New-Object System.Collections.Generic.List[object]
    $hasProgram = [bool]((Test-HasValue $Config 'app') -and (Test-HasValue $Config.app 'program') -and [string]$Config.app.program)
    # Open: the step is done with the app running, opened by the step OpenedBy just before it. Damage: the app's program is
    # deleted before the step (a repair), so the repair must put it back; never with the app open, whose program is in use.
    $add = {
        param($phase, $name, $category, $action, $rules, $expect, $openedBy = '')
        $s.Add([pscustomobject]@{
                Id = ('{0:00}-{1}' -f ($s.Count + 1), $name); Phase = $phase; Name = $name; Category = $category; Action = $action; Rules = $rules; Expect = $expect
                Open = [bool]$openedBy; OpenedBy = [string]$openedBy; Damage = ($category -eq 'repair' -and $hasProgram -and -not $openedBy -and $action -ne 'open-app')
            })
    }
    # the app opened as the person opens it (the previous release's, with $which 'previous'), then the job done with it open;
    # the opening is judged with the job it comes before
    $withOpen = {
        param($phase, $name, $category, $action, $rules, $expect, $which = '')
        & $add $phase 'open-app' $category 'open-app' $which 'running'
        & $add $phase $name $category $action $rules $expect $s[$s.Count - 1].Id
    }
    & $add 'A' 'copy' 'install' 'hash' '' 'hash'
    & $add 'A' 'clean-start' 'install' 'state' '' 'clean'
    & $add 'A' 'install-window' 'install' 'window-installer' 'install' 'installed'
    if ((Test-HasValue $Config 'app') -and (Test-HasValue $Config.app 'program')) { & $add 'A' 'start-app' 'install' 'start-app' '' 'started' }
    # with app.windowsFile, before each removal: the app opened and its window closed as a person closes it, so the file it keeps
    # its window places in is there for the removal to be judged on (before the opening, for a removal done with the app open)
    $places = {
        param($phase)
        if (Get-LifecycleWindowsFile $Config) { & $add $phase 'save-places' 'uninstall' 'save-places' '' 'places-saved' }
    }
    & $add 'A' 'repair-window' 'repair' 'window-installer' 'repair' 'installed'
    & $places 'A'
    & $add 'A' 'remove-window' 'uninstall' 'window-installer' 'remove' 'clean'
    & $add 'B' 'install-quiet' 'install' 'quiet-install' '' 'installed'
    & $add 'B' 'repair-quiet' 'repair' 'quiet-repair' '' 'installed'
    & $places 'B'
    & $add 'B' 'remove-apps' 'uninstall' 'window-apps' 'removeFromApps' 'clean'
    & $add 'C' 'install-quiet' 'install' 'quiet-install' '' 'installed'
    & $places 'C'
    & $add 'C' 'remove-quiet' 'uninstall' 'quiet-remove' '' 'clean'
    if (Test-HasValue $Config 'previous') {
        & $add 'D' 'previous-install' 'upgrade' 'previous-install' '' 'previous'
        # the previous release opened by the person first, when what that leaves in their profile is for the update to remove (previous.open, previous.userPaths)
        if ((Test-HasValue $Config.previous 'open') -and [string]$Config.previous.open) { & $add 'D' 'previous-open' 'upgrade' 'previous-open' '' 'opened' }
        & $add 'D' 'upgrade-window' 'upgrade' 'window-installer' 'update' 'upgraded'
        & $places 'D'
        & $add 'D' 'remove-quiet' 'uninstall' 'quiet-remove' '' 'clean'
        & $add 'E' 'previous-install' 'upgrade' 'previous-install' '' 'previous'
        & $add 'E' 'upgrade-quiet' 'upgrade' 'quiet-install' '' 'upgraded'
        & $places 'E'
        & $add 'E' 'remove-apps' 'uninstall' 'window-apps' 'removeFromApps' 'clean'
    }
    if (Test-HasValue $Config 'sharing') {
        # sharing set up as a person sets it up (its buttons in the app), then the app removed from Windows' Apps list: nothing of
        # what sharing put on the PC may stay. It is set up only with the sharing program blocked from
        # the internet. Then, only after the VM's network is proven to let that program out through Cloudflare WARP and no other way,
        # it is let out and the app must show that it is sharing.
        # The network proof puts its own program at the sharing program's path, so it runs while that path is free: before the
        # install when the setup itself puts sharing there (sharing.withInstall), after it otherwise.
        $early = Test-HasValue $Config.sharing 'withInstall'
        if ($early) { & $add 'F' 'prove-network' 'uninstall' 'prove-network' '' 'network-proved' }
        & $add 'F' 'install-quiet' 'install' 'quiet-install' '' 'installed'
        # (before sharing is set up, so opening the app again never starts sharing outside its proof)
        & $places 'F'
        if (-not $early) { & $add 'F' 'prove-network' 'uninstall' 'prove-network' '' 'network-proved' }
        & $add 'F' 'set-up-sharing' 'uninstall' 'set-up-sharing' '' 'shared'
        & $add 'F' 'prove-sharing' 'uninstall' 'prove-sharing' '' 'sharing-proved'
        & $add 'F' 'remove-apps' 'uninstall' 'window-apps' 'removeFromApps' 'clean'
    }
    if (Test-LifecycleOpenBefore $Config) {
        # each job done with the app open, as a person leaves it open: the
        # setup must close it, with no files in use and no restart
        & $add 'G' 'install-quiet' 'install' 'quiet-install' '' 'installed'
        & $withOpen 'G' 'repair-window' 'repair' 'window-installer' 'repair' 'installed'
        & $withOpen 'G' 'repair-quiet' 'repair' 'quiet-repair' '' 'installed'
        & $places 'G'
        & $withOpen 'G' 'remove-apps' 'uninstall' 'window-apps' 'removeFromApps' 'clean'
        if (Test-HasValue $Config 'previous') {
            & $add 'H' 'previous-install' 'upgrade' 'previous-install' '' 'previous'
            # with window.updateOpen, the update by the window ends on its Open button, and the copy that starts must be the new release
            $updateRules = if (Test-HasValue $Config.window 'updateOpen') { 'updateOpen' } else { 'update' }
            & $withOpen 'H' 'upgrade-window' 'upgrade' 'window-installer' $updateRules 'upgraded' 'previous'
            & $places 'H'
            & $withOpen 'H' 'remove-quiet' 'uninstall' 'quiet-remove' '' 'clean'
            & $add 'I' 'previous-install' 'upgrade' 'previous-install' '' 'previous'
            & $withOpen 'I' 'upgrade-quiet' 'upgrade' 'quiet-install' '' 'upgraded' 'previous'
            & $places 'I'
            & $withOpen 'I' 'remove-window' 'uninstall' 'window-installer' 'remove' 'clean'
            if (Test-HasValue $Config.window 'cancelUpdate') {
                # an update by the window cancelled while it runs (window.cancelUpdate): it ends cancelled and the previous release stays
                & $add 'J' 'previous-install' 'upgrade' 'previous-install' '' 'previous'
                & $withOpen 'J' 'cancel-update' 'upgrade' 'window-installer' 'cancelUpdate' 'cancelled' 'previous'
            }
            if (Test-LifecycleUpdateCommand $Config) {
                # the update as the previous release's own app starts it: the setup is given that release's command and no button
                # is pressed, and it must install by itself, close the app and open the new one (previous.updateCommand)
                & $add 'K' 'previous-install' 'upgrade' 'previous-install' '' 'previous'
                & $withOpen 'K' 'update-by-app' 'upgrade' 'window-installer' 'updateByApp' 'upgraded' 'previous'
            }
        }
    }
    if (Test-HasValue $Config 'personal') {
        # a removal started as Windows' Settings starts it, with administrator rights, asks the person afterwards about their files.
        # Last of all, so that no other step changes its number or its start; M takes away what L kept
        foreach ($answer in @(@('L', 'remove-keep', 'removeThenKeep', 'kept'), @('M', 'remove-delete', 'removeThenDelete', 'deleted'))) {
            & $add $answer[0] 'install-quiet' 'install' 'quiet-install' '' 'installed'
            & $add $answer[0] 'put-personal' 'uninstall' 'put-personal' '' 'personal-put'
            & $add $answer[0] $answer[1] 'uninstall' 'window-raised' $answer[2] $answer[3]
        }
    }
    return $s.ToArray()
}

# app.openBefore: the jobs are also done with the app open (phases G to K); app.otherSession: with a second copy open in
# another session too. Both need app.program.
function Test-LifecycleOpenBefore($Config) {
    return [bool]((Test-HasValue $Config 'app') -and (Test-HasValue $Config.app 'program') -and [string]$Config.app.program -and (Test-HasValue $Config.app 'openBefore') -and $Config.app.openBefore -eq $true)
}
function Test-LifecycleOtherSession($Config) {
    return [bool]((Test-LifecycleOpenBefore $Config) -and (Test-HasValue $Config.app 'otherSession') -and $Config.app.otherSession -eq $true)
}

# The lines of a Windows Installer log that say a file was still in use when it was replaced or removed, a restart was
# scheduled, or Restart Manager closed or restarted programs (Microsoft Learn: Windows Installer error messages 1603, 1902 and
# 1903; the Restart Manager's own lines; the ReplacedInUseFiles property). Restart Manager closing programs ("Successfully shut
# down all applications ... that held files in use", seen in an update with the window on 10 Dec 2026)
# is a failure on purpose: it is the IDOK answer the setup window no longer gives, a second closer beside the MSI's own
# (docs/decisions.md, 11 Dec 2026). Lines that only look alike are not counted: "Scheduling file ... for deletion during
# post-install cleanup (not post-reboot)", MsiSystemRebootPending, REBOOT=ReallySuppress, the CheckRebootRequired custom action,
# "RESTART MANAGER: Session opened." and "Session closed.".
$script:InUsePatterns = @(
    'Info 1603\.', 'is being held in use',
    'Info 190[23]\.', 'Scheduling (reboot|restart) operation',
    'RESTART MANAGER: .*(held files in use|holds file\[s\] in use|reboot will be (required|necessary)|applications have been restarted)',
    'ReplacedInUseFiles'
)
# Lines the patterns above would count that belong to the designed path, passed over. Windows Installer logged this one when the
# setup window told it to go on with files in use (an OK to the older files-in-use message, in a quiet update reported in
# a real run; its log was not kept), and the designed answer, IDIGNORE, means the same: go on, closing nothing
# (Microsoft Learn, "Using Restart Manager with an External UI"). It records the answer to a message sent at InstallValidate
# (Microsoft Learn, "FilesInUse Dialog"), and it only predicts a restart: the MSI's own closing step comes later and may still
# close the app (in a major upgrade, after the previous release's files were removed; docs/decisions.md, 11 Dec 2026). Whether a
# restart was really needed shows in what is still failed: exit code 3010, Info 1902 or 1903, ReplacedInUseFiles, a copy still
# running. Matched case-sensitively against the whole line, with Windows Installer's prefix as the kept logs of 10 Dec 2026 have it
# ("MSI (s) (00:70) [11:20:54:359]: RESTART MANAGER: ..."), so a line that only ends with this text is still judged.
$script:InUsePassOver = @(
    '^MSI \([sc]\) \([^)]*\) \[[^\]]*\]: RESTART MANAGER: The user chose to go on with the installation, although a reboot will be required\.\s*$'
)
# Restart Manager's prediction when a program it may not shut down (one it counts as critical, such as a copy running as SYSTEM in
# session 0) holds a file the job will touch. It too is logged at InstallValidate, before the MSI's own closing step, so on its own
# it says what might be needed, not what was: in the kept logs of 11 Dec 2026 (PJTEST and PJTEST10, a repair, an update and two
# removals with the app open in sessions 1 and 0) the job then ended with 0, Burn said "restart: None", and no copy was left.
# It is passed over only when the job proves no restart was needed (Get-OpenStepProblem): exit code 0; the setup's own log
# (<step>.log, Burn's) says "Apply complete, result: 0x0, restart: None" and "Exit code: 0x0, restarting: No", and nowhere that a
# restart is required or was begun; no process of the app was running after the job (none in the state, none the state-taker had
# to stop: a copy started again by Restart Manager has a new process id); and the state was read in full. Every other line above
# still counts beside it: Info 1902 or 1903, ReplacedInUseFiles, "Scheduling reboot operation", Restart Manager shutting
# programs down or restarting them. Matched like the line above: whole, in its case, with Windows Installer's prefix.
$script:InUseCritical = '^MSI \([sc]\) \([^)]*\) \[[^\]]*\]: RESTART MANAGER: Did detect that a critical application holds file\[s\] in use, so a reboot will be necessary\.\s*$'
# The lines of the setup's own log (Burn's) that say a restart is required or was begun (BOOTSTRAPPER_APPLY_RESTART Required or
# Initiated; the setup window's own "restart True"). "restart: None", "restart initiated: No" and "restarting: No" do not count.
$script:BurnRestartPatterns = @(
    '\brestart: (Required|Initiated)\b', 'restarting: Yes', 'restart initiated: Yes', 'ba requested restart:\s+Yes', 'Setup window: finished: .*\brestart True\b'
)
# The lines of the setup's own log that must be there for the job to count as needing no restart.
$script:BurnNoRestartProof = @(
    '\bi399: Apply complete, result: 0x0, restart: None, ', '\bi007: Exit code: 0x0, restarting: No\b'
)

# A setup log as text: Windows Installer writes its verbose logs in UTF-16 with a byte order mark, Burn in UTF-8 or ANSI.
function Read-LifecycleLog([string]$Path) {
    $b = [IO.File]::ReadAllBytes($Path)
    if ($b.Length -ge 2 -and $b[0] -eq 0xFF -and $b[1] -eq 0xFE) { return [Text.Encoding]::Unicode.GetString($b, 2, $b.Length - 2) }
    if ($b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF) { return [Text.Encoding]::UTF8.GetString($b, 3, $b.Length - 3) }
    return [Text.Encoding]::UTF8.GetString($b)
}

# The first line of a log that says files were in use or a restart was scheduled, or ''. -NoRestartProven: the job proved no
# restart was needed (see $script:InUseCritical), so Restart Manager's critical-application prediction is passed over too.
function Find-LifecycleInUseLine([string]$Path, [switch]$NoRestartProven) {
    foreach ($line in ((Read-LifecycleLog $Path) -split "`r?`n")) {
        if (@($script:InUsePassOver | Where-Object { $line -cmatch $_ }).Count) { continue }
        if ($NoRestartProven -and $line -cmatch $script:InUseCritical) { continue }
        foreach ($p in $script:InUsePatterns) {
            if ($line -match $p) { $t = $line.Trim(); if ($t.Length -gt 200) { $t = $t.Substring(0, 200) + '...' }; return $t }
        }
    }
    return ''
}

# The processes an opening step left running ("Name(Id)"), from its evidence.
function Get-OpenedProcesses($Evidence) {
    if ($null -eq $Evidence -or -not (Test-HasValue $Evidence 'processes')) { return @() }
    return @(@($Evidence.processes) | Where-Object { $null -ne $_ -and [string]$_ -ne '' } | ForEach-Object { [string]$_ })
}

# What is wrong with a job done with the app open, or '': exit code 0 (3010 asks for a restart), every copy opened before it
# gone after it, the setup's own log (<step>.log) saying no restart is required, and the Windows Installer logs it wrote
# (<step>_*.log, beside the setup's own) free of files in use and of a scheduled restart.
function Get-OpenStepProblem($Step, $Act, $State, $Config, [string]$VmDir, $Run = $null) {
    if ([string]$Act.exitCode -ne '0') { return "exit code $($Act.exitCode) with the app open, not 0" }
    $was = @(Get-OpenedProcesses (Read-LifecycleJson (Join-Path $VmDir "$($Step.OpenedBy).run.json")))
    if (Test-LifecycleOtherSession $Config) { $was += @(Get-OpenedProcesses (Read-LifecycleJson (Join-Path $VmDir "$($Step.OpenedBy).other.json"))) }
    if (-not $was.Count) { return 'the app was not running before it, so it was not tried with the app open' }
    $now = @(@($State.items) | Where-Object { $null -ne $_ -and [string]$_.kind -eq 'process' } | ForEach-Object { [string]$_.name })
    $still = @($was | Where-Object { $now -contains $_ })
    if ($still.Count) { return "the app was still running after it: $($still -join '; ')" }
    # a copy started again (by Restart Manager, with a new process id) is left running too
    if ($now.Count) { return "a copy of the app was running after it: $($now -join '; ')" }
    # the setup's own log: a restart it says is required or begun fails the job, whatever its exit code
    $burnPath = Join-Path $VmDir "$($Step.Id).log"
    if (-not (Test-Path -LiteralPath $burnPath -PathType Leaf)) { return "it left no setup log ($($Step.Id).log), so a restart was not checked" }
    $burn = @((Read-LifecycleLog $burnPath) -split "`r?`n")
    foreach ($line in $burn) {
        if (@($script:BurnRestartPatterns | Where-Object { $line -match $_ }).Count) { $t = $line.Trim(); if ($t.Length -gt 200) { $t = $t.Substring(0, 200) + '...' }; return "a restart, in $($Step.Id).log: $t" }
    }
    # what proves no restart was needed, for Restart Manager's critical-application prediction (see $script:InUseCritical)
    $stopped = @(@($(if (Test-HasValue $State 'stopped') { $State.stopped })) | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
    $errs = @(@($(if (Test-HasValue $State 'errors') { $State.errors })) | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
    $burnSaysNone = $true
    foreach ($p in $script:BurnNoRestartProof) { if (-not @($burn | Where-Object { $_ -cmatch $p }).Count) { $burnSaysNone = $false } }
    $proven = ([string]$Act.exitCode -eq '0') -and $burnSaysNone -and -not $now.Count -and -not $stopped.Count -and -not $errs.Count
    $logs = @(Get-ChildItem -LiteralPath $VmDir -Filter "$($Step.Id)_*.log" -File -ErrorAction SilentlyContinue | Sort-Object Name)
    if (-not $logs.Count) { return "it left no Windows Installer log ($($Step.Id)_*.log), so files in use were not checked" }
    foreach ($l in $logs) {
        $hit = Find-LifecycleInUseLine $l.FullName -NoRestartProven:$proven
        if ($hit) { return "files in use or a restart, in $($l.Name): $hit" }
    }
    $why = Get-OpenTimingProblem $Step $Act $Config $VmDir
    if ($why) { return $why }
    $why = Get-PendingRenameProblem $Act $Config
    if ($why) { return $why }
    if ($Step.Rules -eq 'updateOpen') { return (Get-UpdateOpenProblem $Act $Config $Run $was) }
    if ($Step.Rules -eq 'updateByApp') {
        # what ran was the previous release's command, and nothing but it moved the setup along
        $said = if (Test-HasValue $Act 'command') { [string]$Act.command } else { '' }
        if ($said -cnotmatch ('" ' + [regex]::Escape([string]$Config.previous.updateCommand) + ' /log "')) { return "the setup was not started with the previous release's own command $($Config.previous.updateCommand): $said" }
        if (@($Act.PSObject.Properties.Name) -notcontains 'pressed') { return 'the evidence does not say which buttons were pressed' }
        $pressed = @(@($Act.pressed) | Where-Object { $_ })
        if ($pressed.Count) { return "a button was pressed in an update the app started: $($pressed[0])" }
        return (Get-UpdateOpenProblem $Act $Config $Run $was -ByApp)
    }
    return ''
}

# The first line of a step's Windows Installer logs (<step>_*.log) that removes or replaces the app's program: Windows Installer's
# "Executing op: FileRemove(...)" or "FileCopy(...)" naming its file (FileName= or DestName=, the long name after a short one and
# '|'), logged as the script runs it. Its time of day (ms) and where it is, or $null when no log has one.
function Find-LifecycleProgramOp($Config, [string]$VmDir, [string]$StepId) {
    $name = [IO.Path]::GetFileName([string]$Config.app.program)
    $re = '^MSI \(s\) \([^)]*\) \[(\d\d):(\d\d):(\d\d):(\d\d\d)\]: Executing op: (FileRemove|FileCopy)\(.*\b(FileName|DestName)=([^,|]*\|)?' + [regex]::Escape($name) + ','
    $first = $null
    foreach ($l in @(Get-ChildItem -LiteralPath $VmDir -Filter "${StepId}_*.log" -File -ErrorAction SilentlyContinue | Sort-Object Name)) {
        foreach ($line in ((Read-LifecycleLog $l.FullName) -split "`r?`n")) {
            $m = [regex]::Match($line, $re)
            if (-not $m.Success) { continue }
            $ms = (([int]$m.Groups[1].Value * 60 + [int]$m.Groups[2].Value) * 60 + [int]$m.Groups[3].Value) * 1000 + [int]$m.Groups[4].Value
            if ($null -eq $first -or $ms -lt $first.Ms) {
                $first = [pscustomobject]@{ Ms = $ms; Clock = '{0}:{1}:{2}.{3}' -f $m.Groups[1].Value, $m.Groups[2].Value, $m.Groups[3].Value, $m.Groups[4].Value; Op = $m.Groups[5].Value; Log = $l.Name }
            }
            break
        }
    }
    return $first
}

# What is wrong with when the open copies ended, or '': each copy the opening recorded (its exits, read by the job's own script
# through a handle it held from before the setup started) ended before Windows Installer first removed or replaced the app's
# program. The person's setup window runs as them and cannot hold a copy running as SYSTEM in session 0 (app.otherSession):
# that copy is judged only on being gone after the job; after a cancelled window job it may still run (the MSI's closing step,
# the only one that reaches it, never ran, and the rollback put back the file it runs from). -OpOptional: a job with no such
# line (an update cancelled before it changed the program) is not judged on timing.
function Get-OpenTimingProblem($Step, $Act, $Config, [string]$VmDir, [switch]$OpOptional) {
    $name = [IO.Path]::GetFileName([string]$Config.app.program)
    if (-not (Test-HasValue $Act 'exits')) { return 'when the open copies ended was not recorded' }
    $exits = @(@($Act.exits) | Where-Object { $null -ne $_ })
    if (-not $exits.Count) { return 'when the open copies ended was not recorded' }
    $op = Find-LifecycleProgramOp $Config $VmDir ([string]$Step.Id)
    if ($null -eq $op) {
        if ($OpOptional) { return '' }
        return "no line of its Windows Installer logs removes or replaces $name, so when the app was closed was not checked"
    }
    $asPerson = $Step.Action -in @('window-installer', 'window-apps')
    $cancelled = (Test-HasValue $Step 'Expect') -and [string]$Step.Expect -eq 'cancelled'
    foreach ($e in $exits) {
        $clock = if (Test-HasValue $e 'exitClock') { [string]$e.exitClock } else { '' }
        $err = if (Test-HasValue $e 'error') { [string]$e.error } else { '' }
        if (-not $clock) {
            if ([string]$e.from -eq 'other' -and $asPerson -and ($cancelled -or $err -ne 'still running')) { continue }
            return "the end of $($e.process) was not seen: $err"
        }
        $m = [regex]::Match($clock, '^(\d\d):(\d\d):(\d\d)\.(\d\d\d)$')
        if (-not $m.Success) { return "the end of $($e.process) was recorded as '$clock', not a time of day" }
        $ms = (([int]$m.Groups[1].Value * 60 + [int]$m.Groups[2].Value) * 60 + [int]$m.Groups[3].Value) * 1000 + [int]$m.Groups[4].Value
        # both are times of day on the VM's clock: a difference over 12 hours is across midnight
        $d = $op.Ms - $ms
        if ($d -gt 43200000) { $d -= 86400000 } elseif ($d -le -43200000) { $d += 86400000 }
        if ($d -le 0) { return "$($e.process) ended at $clock, not before Windows Installer's $($op.Op) of $name at $($op.Clock) (in $($op.Log))" }
    }
    return ''
}

# What is wrong with Windows' pending file renames after a job done with the app open, or '': no entry the job added (after, not
# before) names a file of the app (owns.paths, owns.processPathPattern). A setup engine's own temporary file elsewhere is not the app's.
function Get-PendingRenameProblem($Act, $Config) {
    if (-not (Test-HasValue $Act 'pendingRenames') -or -not (Test-HasValue $Act.pendingRenames 'after')) { return "Windows' pending file renames were not read around it" }
    $before = @(@($(if (Test-HasValue $Act.pendingRenames 'before') { $Act.pendingRenames.before })) | Where-Object { $_ } | ForEach-Object { [string]$_ })
    $new = @(@($Act.pendingRenames.after) | Where-Object { $_ } | ForEach-Object { [string]$_ } | Where-Object { $before -notcontains $_ })
    $pattern = if ((Test-HasValue $Config 'owns') -and (Test-HasValue $Config.owns 'processPathPattern')) { [string]$Config.owns.processPathPattern } else { '' }
    $roots = @(@($(if ((Test-HasValue $Config 'owns') -and (Test-HasValue $Config.owns 'paths')) { $Config.owns.paths })) | Where-Object { $_ } | ForEach-Object { [string]$_ })
    $hits = @($new | Where-Object {
            $p = $_.TrimStart('!'); if ($p.StartsWith('\??\')) { $p = $p.Substring(4) }
            ($pattern -and $p -match $pattern) -or @($roots | Where-Object { $p.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }).Count
        })
    if ($hits.Count) { return "it left Windows a file of the app to replace or delete at the next restart: $((@($hits | Select-Object -First 3)) -join '; ')" }
    return ''
}

# What is wrong with the copy the finished page's Open button started (window.updateOpen), or the setup itself after an update the
# app started (-ByApp, previous.updateCommand), or '': a new copy (not one opened before the job) of app.program, whose program is the release just installed: its version and not the previous release's file.
function Get-UpdateOpenProblem($Act, $Config, $Run, [string[]]$Was, [switch]$ByApp) {
    $who = if ($ByApp) { 'the setup' } else { 'the Open button' }
    $program = [string]$Config.app.program
    $after = @(@($(if (Test-HasValue $Act 'openedAfter') { $Act.openedAfter })) | Where-Object { $null -ne $_ })
    $new = @($after | Where-Object { ([string]$_.path).Equals($program, [StringComparison]::OrdinalIgnoreCase) -and $Was -notcontains [string]$_.process })
    if (-not $new.Count) { return "$(if ($ByApp) { $who } else { "the finished page's Open button" }) started no copy of $program" }
    $want = ConvertTo-LifecycleVersion ([string]$Run.expectedVersion)
    $before = if (Test-HasValue $Act 'programBefore') { [string]$Act.programBefore } else { '' }
    foreach ($n in $new) {
        if ((ConvertTo-LifecycleVersion ([string]$n.fileVersion)) -ne $want) { return "$who started $program version $($n.fileVersion), not $($Run.expectedVersion)" }
        if (-not [string]$n.sha256 -or -not $before) { return "${who}'s copy was not compared with the previous release's program" }
        if ([string]$n.sha256 -eq $before) { return "$who started the previous release's program, not the new one" }
    }
    return ''
}

# The buttons a step's rules name: the app's own for setting up sharing (sharing.rules), the setup window's otherwise (window.<rules>).
function Get-LifecycleStepRules($Config, $Step) {
    if ($Step.Action -eq 'set-up-sharing') { return @(@($(if ((Test-HasValue $Config 'sharing') -and (Test-HasValue $Config.sharing 'rules')) { $Config.sharing.rules })) | Where-Object { $_ }) }
    return @(@($(if ((Test-HasValue $Config 'window') -and $Step.Rules -and (Test-HasValue $Config.window $Step.Rules)) { $Config.window.$($Step.Rules) })) | Where-Object { $_ })
}

# A rule whose form no one reads, or ''. Asked by the runner before any machine starts, not by the judge: a misspelt word before the
# colon would be taken for part of the button's id, and a pattern that is none would press nothing: the step would wait until its time is up.
function Get-LifecycleRuleProblem($Config) {
    $lists = @(@($(if (Test-HasValue $Config 'window') { $Config.window.PSObject.Properties })) | Where-Object { $_ } | ForEach-Object { [pscustomobject]@{ Name = "window.$($_.Name)"; Rules = @($_.Value) } })
    if ((Test-HasValue $Config 'sharing') -and (Test-HasValue $Config.sharing 'rules')) { $lists += [pscustomobject]@{ Name = 'sharing.rules'; Rules = @($Config.sharing.rules) } }
    foreach ($l in $lists) {
        foreach ($r in $l.Rules) {
            # the title ends at the first ']:', as the window driver reads it (Lifecycle-Guest.ps1)
            $m = [regex]::Match([string]$r, '^(?:working:)?(?:on:)?(?:in\[(?<title>(?:(?!\]:).)+)\]:)?\w+(?:\|\w+)*=(?<name>.+)$')
            $read = $m.Success
            foreach ($part in 'title', 'name') { if ($read) { try { [void](New-Object regex $m.Groups[$part].Value) } catch { $read = $false } } }
            if (-not $read) { return "$($l.Name) has a rule no one reads: '$r'" }
        }
    }
    return ''
}

# What the state after setting up sharing must hold (sharing.expect, each 'kind=regex', for example 'service=^MySharing$'), or after each
# install, repair and update (sharing.withInstall, the same), and what of it is missing.
function Get-SharingMissing($State, $Config, [string]$List = 'expect') {
    $missing = @()
    foreach ($e in @(@($(if ((Test-HasValue $Config 'sharing') -and (Test-HasValue $Config.sharing $List)) { $Config.sharing.$List })) | Where-Object { $_ })) {
        $kind, $re = ([string]$e) -split '=', 2
        if (-not @(@($State.items) | Where-Object { $null -ne $_ -and [string]$_.kind -eq $kind -and [string]$_.name -match $re }).Count) { $missing += "$kind $re" }
    }
    return $missing
}

function Read-LifecycleJson([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    try { return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { return $null }
}

# What is wrong with the tries of a network proof (the proof program at the sharing program's own path, "ruled", and a copy no rule
# names, "free"; tools/lifecycle/Lifecycle-Sharing.ps1), one sentence each; nothing when they show that the program reaches the
# internet through Cloudflare WARP and no other way. A try that is not there is a problem, never a pass. The VM runs this before it
# lets sharing out, and the judge runs it again over the same tries.
function Get-LifecycleKillSwitchProblem($Tries) {
    # judged as the judge reads them from the file: the VM still holds them as dictionaries, whose keys are not properties
    $Tries = ConvertTo-Json -InputObject $Tries -Depth 4 | ConvertFrom-Json
    $t = @{}
    $why = @()
    foreach ($label in @('warpOn-ruled-tcp', 'warpOn-ruled-udp', 'warpOn-ruled-tcp-bound', 'warpOn-ruled-udp-bound', 'warpOff-ruled-tcp', 'warpOff-ruled-udp', 'warpOff-free-tcp', 'warpOff-free-udp', 'warpOnAgain-ruled-tcp')) {
        if (-not (Test-HasValue $Tries $label)) { $why += "the proof has no try $label"; continue }
        $x = $Tries.$label
        $t[$label] = [pscustomobject]@{
            result = [string]$(if (Test-HasValue $x 'result') { $x.result })
            warp = [string]$(if (Test-HasValue $x 'warp') { $x.warp })
            seen = [string]$(if (Test-HasValue $x 'seen') { $x.seen })
        }
    }
    if ($why.Count) { return $why }
    # no way out past WARP: with WARP disconnected, and bound to the internet adapter with it connected
    foreach ($label in @('warpOff-ruled-tcp', 'warpOff-ruled-udp', 'warpOn-ruled-tcp-bound', 'warpOn-ruled-udp-bound')) {
        if ($t[$label].result -eq 'ok') { $why += "the program at the sharing path reached the internet past WARP ($label)" }
        elseif ($t[$label].result -notin @('blocked', 'timeout')) { $why += "no clear block at the sharing path ($label gave $($t[$label].result))" }
    }
    # a block only means something where the internet answers without it
    $home4 = $t['warpOff-free-tcp']
    if ($home4.result -ne 'ok' -or $home4.warp -ne 'off') { $why += "with WARP disconnected the free copy did not reach the internet without WARP ($($home4.result) warp=$($home4.warp)): the TCP block proves nothing" }
    if ($t['warpOff-free-udp'].result -ne 'ok') { $why += "with WARP disconnected the free copy did not reach the internet over UDP ($($t['warpOff-free-udp'].result)): the UDP block proves nothing" }
    # and the way through WARP works
    foreach ($label in @('warpOn-ruled-tcp', 'warpOnAgain-ruled-tcp')) {
        if ($t[$label].result -ne 'ok' -or $t[$label].warp -notin @('on', 'plus')) { $why += "with WARP connected the program at the sharing path did not reach the internet through WARP ($label gave $($t[$label].result) warp=$($t[$label].warp))" }
    }
    if (-not $t['warpOn-ruled-tcp'].seen -or -not $home4.seen) { $why += 'the address the internet saw was not compared' }
    elseif ($t['warpOn-ruled-tcp'].seen -eq $home4.seen) { $why += 'the address seen through WARP is the same as without it' }
    if ($t['warpOn-ruled-udp'].result -eq 'ok' -and $t['warpOn-ruled-udp'].seen -eq $home4.seen) { $why += 'over UDP the address seen through WARP is the one without it' }
    return $why
}

# What is wrong with the proof that sharing works, from the files the VM and the runner left, or ''. Every
# check of the block and of WARP while sharing was let out must have passed, the app must have shown it was sharing (sharing.prove)
# between two of them with its service running, and afterwards the block must be on again. Anything missing is a fail.
function Get-SharingProofProblem($Step, $Act, $Config, [string]$VmDir, [string]$Vm) {
    if ((Test-HasValue $Act 'error') -and [string]$Act.error) { return [string]$Act.error }
    if (-not (Test-HasValue $Act 'ok') -or $Act.ok -ne $true) { return 'sharing was not let out' }
    $guards = @{}
    foreach ($f in @(Get-ChildItem -LiteralPath $VmDir -File -Filter "$($Step.Id).guard-*.json" -ErrorAction SilentlyContinue | Sort-Object Name)) {
        $g = Read-LifecycleJson $f.FullName
        if ($null -eq $g -or $f.Name -notmatch '\.guard-(\d+)\.json$') { return "$($f.Name) cannot be read" }
        $n = [int]$Matches[1]
        if ([string]$g.computer -ne $Vm) { return "the block was checked on $($g.computer), not $Vm" }
        if ($g.ok -ne $true) { return ('the block and WARP were not in place at a check: ' + ((@($(if (Test-HasValue $g 'failures') { $g.failures }))) -join '; ')) }
        $guards[$n] = $g
    }
    if (-not $guards.Count) { return 'the block and WARP were never checked while sharing was let out' }
    $said = ''
    $shared = $false
    foreach ($f in @(Get-ChildItem -LiteralPath $VmDir -File -Filter "$($Step.Id).status-*.json" -ErrorAction SilentlyContinue | Sort-Object Name)) {
        $s = Read-LifecycleJson $f.FullName
        if ($null -eq $s -or $f.Name -notmatch '\.status-(\d+)\.json$') { return "$($f.Name) cannot be read" }
        $n = [int]$Matches[1]
        if ([string]$s.computer -ne $Vm) { return "the app's status was read on $($s.computer), not $Vm" }
        if (-not $guards.ContainsKey($n)) { return "the app's status was read without a check of the block ($($f.Name))" }
        $said = [string]$s.status
        if ($said -match [string]$Config.sharing.prove.ready -and $guards[$n].servicesRunning -eq $true -and [int]$guards[$n].sharingProcesses -ge 1 -and $guards.ContainsKey($n + 1)) { $shared = $true }
    }
    if (-not $shared) { return "the app never showed that it was sharing, with the block checked before and after, within $($Config.sharing.prove.seconds) s$(if ($said) { ": it last said '$said'" })" }
    $off = Read-LifecycleJson (Join-Path $VmDir "$($Step.Id).off.json")
    if ($null -eq $off) { return 'sharing was not turned off again afterwards' }
    if ([string]$off.computer -ne $Vm) { return "sharing was turned off on $($off.computer), not $Vm" }
    $offErrors = (@($(if (Test-HasValue $off 'errors') { $off.errors }))) -join '; '
    if (-not (Test-HasValue $off 'blockOn') -or $off.blockOn -ne $true) { return "the block was not put back: $offErrors" }
    if ($off.ok -ne $true) { return "sharing was not turned off cleanly: $offErrors" }
    return ''
}

# The person's files as the VM noted them in a step (Get-Personal, Lifecycle-Guest.ps1), or a string that says what is wrong.
function Get-LifecyclePersonal($Act, $Config) {
    if (-not (Test-HasValue $Act 'personal')) { return "the person's files were not looked at" }
    $noted = $Act.personal
    if ((Test-HasValue $noted 'error') -and [string]$noted.error) { return "the person's files could not be read: $($noted.error)" }
    if (-not (Test-HasValue $noted 'folder') -or
        [string]$noted.folder -notmatch (Get-OwnProfilePattern ([string]$Config.personal.folder))) {
        return "the person's files were not looked for in their own profile"
    }
    if (-not (Test-HasValue $noted 'kind') -or $noted.kind -notin @('', 'folder')) {
        return "whether the person's folder is there was not recorded"
    }
    $files = @($(if (Test-HasValue $noted 'files') { $noted.files }))
    foreach ($name in @(Get-LifecyclePersonalNames $Config)) {
        $file = @($files | Where-Object { (Test-HasValue $_ 'name') -and [string]$_.name -eq $name })
        if ($file.Count -ne 1 -or -not (Test-HasValue $file[0] 'kind') -or $file[0].kind -notin @('', 'file', 'folder')) {
            return "whether $name is there was not recorded"
        }
        if ($file[0].kind -ne 'file') { continue }
        if (-not (Test-HasValue $file[0] 'sha256') -or [string]$file[0].sha256 -notmatch '^[0-9A-F]{64}$') {
            return "the SHA-256 of $name was not recorded"
        }
    }
    return $noted
}
function Get-LifecyclePersonalFile($Noted, [string]$Name) { return @($Noted.files | Where-Object { [string]$_.name -eq $Name })[0] }
# The first of the person's files that was not there, or ''.
function Get-LifecyclePersonalMissing($Noted, $Config) {
    foreach ($name in @(Get-LifecyclePersonalNames $Config)) {
        if ((Get-LifecyclePersonalFile $Noted $name).kind -ne 'file') { return $name }
    }
    return ''
}

# What is wrong with a removal that asks about the person's files afterwards, or ''. The removal runs with administrator rights; the
# question comes in a second setup without them, and only that one may delete what is the person's.
function Get-LifecycleAskedProblem($Step, $Act, $Config, [string]$VmDir) {
    if ([string]$Act.exitCode -ne '0') { return "exit code $($Act.exitCode), not 0" }
    $setups = @($(if (Test-HasValue $Act 'setups') { $Act.setups }))
    $rights = {
        param($id)
        $of = @($setups | Where-Object { (Test-HasValue $_ 'id') -and [string]$_.id -eq [string]$id })
        if ($of.Count -ne 1 -or -not (Test-HasValue $of[0] 'raised') -or $of[0].raised -isnot [bool]) { return 'not recorded' }
        if ($of[0].raised) { return 'administrator' }
        return 'person'
    }
    $first = if (Test-HasValue $Act 'first') { & $rights $Act.first } else { 'not recorded' }
    if ($first -ne 'administrator') { return "the removal was not seen to have administrator rights ($first)" }
    $in = Get-LifecycleStateList $Act 'pressedIn'
    if ($null -eq $in -or $in.Count -ne @($Act.pressed).Count) { return 'the window each button was pressed in was not recorded' }
    $asked = & $rights $in[0]
    if ($asked -ne 'administrator') { return "the removal's own window was not seen to have administrator rights ($asked)" }
    $answered = @($in | Select-Object -Skip 1 | ForEach-Object { & $rights $_ })
    $odd = @($(if ($answered.Count) { $answered } else { 'not recorded' }) | Where-Object { $_ -ne 'person' })
    if ($odd.Count) {
        return "the question was not seen to be answered in a window with the person's own rights ($($odd[0]))"
    }
    $left = Get-LifecycleStateList $Act 'setupsLeft'
    if ($null -eq $left) { return 'whether a setup program was still running was not recorded' }
    if ($left.Count) { return "a setup program was still running after it: $($left -join '; ')" }
    $log = Join-Path $VmDir "$($Step.Id).log"
    if (-not (Test-Path -LiteralPath $log -PathType Leaf)) {
        return "it left no setup log ($($Step.Id).log), so the second setup's start was not checked"
    }
    if ((Read-LifecycleLog $log) -cnotmatch '(?m) Setup window: started again as the person: Started, up True\r?$') {
        return "$($Step.Id).log does not say that the setup was started again as the person and came up"
    }
    $put = @(Get-LifecyclePlan $Config | Where-Object { $_.Phase -eq $Step.Phase -and $_.Action -eq 'put-personal' })
    $before = Get-LifecyclePersonal (Read-LifecycleJson (Join-Path $VmDir "$($put[0].Id).run.json")) $Config
    if ($before -is [string]) { return "before the removal: $before" }
    $missing = Get-LifecyclePersonalMissing $before $Config
    if ($missing) { return "there was no $missing before the removal, so nothing shows what became of it" }
    $after = Get-LifecyclePersonal $Act $Config
    if ($after -is [string]) { return "after the removal: $after" }
    if ([string]$after.folder -ne [string]$before.folder) {
        return "the person's files were in $($before.folder) and were looked for in $($after.folder)"
    }
    foreach ($name in @(Get-LifecyclePersonalNames $Config)) {
        $was = Get-LifecyclePersonalFile $before $name
        $now = Get-LifecyclePersonalFile $after $name
        if ($Step.Expect -eq 'deleted' -or @($Config.personal.files) -notcontains $name) {
            if ($now.kind) { return "left behind: $name in $($after.folder)" }
        } elseif ($now.kind -ne 'file') { return "the person kept their files, and $name is gone" }
        elseif ([string]$now.sha256 -ne [string]$was.sha256) { return "the person kept their files, and $name was changed" }
    }
    if ($Step.Expect -eq 'deleted' -and $after.kind) { return "left behind: the folder $($after.folder)" }
    return ''
}

function Get-BundleEntry($State, $Config) {
    return @(@($State.appsEntries) | Where-Object { $null -ne $_ -and [string]$_.name -eq [string]$Config.displayName -and $_.bundle -eq $true -and $_.systemComponent -ne $true })
}

# The Apps entries a person sees (not marked as a part of another product).
function Get-VisibleEntry($State) {
    return @(@($State.appsEntries) | Where-Object { $null -ne $_ -and $_.systemComponent -ne $true })
}

function Test-UpgradeCodeRegistered($State, [string]$Code) {
    foreach ($u in @($State.upgradeCodes)) { if ($null -ne $u -and ([string]$u.code).ToUpperInvariant() -eq $Code.ToUpperInvariant() -and $u.registered -eq $true) { return $true } }
    return $false
}

# What is wrong with the products registered under an upgrade code after an upgrade to $Expected, or '' when nothing is: each
# product ("{code} version") must be the new version, and a code registered with no product at all is something left behind.
function Get-UpgradeLeftover($State, [string]$Code, $Expected) {
    foreach ($u in @($State.upgradeCodes)) {
        if ($null -eq $u -or ([string]$u.code).ToUpperInvariant() -ne $Code.ToUpperInvariant() -or $u.registered -ne $true) { continue }
        $products = @(@($u.products) | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
        if ($products.Count -eq 0) { return "the previous release's upgrade code is still registered, with no product" }
        foreach ($p in $products) {
            $v = ConvertTo-LifecycleVersion (([string]$p).Trim() -split ' ')[-1]
            if ($null -eq $v -or $v -ne $Expected) { return "the previous release is still installed beside it: $p" }
        }
    }
    return ''
}

# One path (relative to the profile) in a person's own folder, the only place where a file may be left or must have been made. Every
# other profile the state looks in (Default, Public, a service account's, SYSTEM's, one kept outside C:\Users) is a place nothing is
# expected in, so a file there is always one that was left.
function Get-OwnProfilePattern([string]$Relative) { return '^C:\\Users\\(?!(?:Public|Default|Default User|All Users)\\)[^\\]+\\' + [regex]::Escape($Relative) + '$' }

# The app keeps something in a profile, so each state says which profiles it looked in (state.profiles): SYSTEM's own is on every PC
# and outside C:\Users, so a list without it is not a look through every account.
function Get-ProfilesProblem($State, $Config) {
    $per = @(Get-PreviousUserPaths $Config)
    if ((Test-HasValue $Config 'owns') -and (Test-HasValue $Config.owns 'userPaths')) { $per += @(@($Config.owns.userPaths) | Where-Object { $_ }) }
    if (-not $per.Count) { return '' }
    $looked = Get-LifecycleStateList $State 'profiles'
    if ($null -eq $looked) { return "the state does not say which accounts' profiles were looked in" }
    if (-not @($looked | Where-Object { $_ -match '^[A-Za-z]:\\[^\\]+\\System32\\config\\systemprofile$' }).Count) { return "the profiles outside C:\Users were not looked in" }
    return ''
}

# What the previous release leaves in a person's profile when it is opened (previous.userPaths, relative to the profile), and what of it
# a state found in any profile (state.previousLeft, full paths).
function Get-PreviousUserPaths($Config) {
    if (-not (Test-HasValue $Config 'previous') -or $null -eq $Config.previous -or -not (Test-HasValue $Config.previous 'userPaths')) { return @() }
    return @(@($Config.previous.userPaths) | Where-Object { $null -ne $_ -and [string]$_ -ne '' } | ForEach-Object { [string]$_ })
}
# previous.userPathsKeptByQuiet is true: a quiet update deliberately leaves previous.userPaths in the profile (docs/decisions.md).
function Test-PreviousKeptByQuiet($Config) {
    return [bool]((Test-HasValue $Config 'previous') -and (Test-HasValue $Config.previous 'userPathsKeptByQuiet') -and $Config.previous.userPathsKeptByQuiet -eq $true)
}
function Get-PreviousLeft($State) {
    if (-not (Test-HasValue $State 'previousLeft')) { return @() }
    return @(@($State.previousLeft) | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
}

# An Apps entry's version is the expected one when the numbers match and, if the entry carries a suffix (-beta.2), so does the suffix.
function Test-LifecycleVersionMatch([string]$Have, [string]$Want) {
    $h = ConvertTo-LifecycleVersion $Have; $w = ConvertTo-LifecycleVersion $Want
    if ($null -eq $h -or $null -eq $w -or $h -ne $w) { return $false }
    $hs = [regex]::Match($Have.Trim(), '[-+].*$').Value
    if ($hs -and $hs -ne [regex]::Match($Want.Trim(), '[-+].*$').Value) { return $false }
    return $true
}

# One step's result in one VM, from the files the VM wrote: pass, or fail with the reason.
function Get-LifecycleStepResult($Step, $Run, $Config, [string]$VmDir, [string]$Vm) {
    $fail = { param($why) [pscustomobject]@{ vm = $Vm; step = $Step.Id; category = $Step.Category; result = 'fail'; why = $why } }
    $act = $null
    if ($Step.Action -ne 'state') {
        $act = Read-LifecycleJson (Join-Path $VmDir "$($Step.Id).run.json")
        if ($null -eq $act) { return (& $fail 'not run') }
        if ([string]$act.computer -ne $Vm) { return (& $fail "ran on $($act.computer), not $Vm") }
    }
    $state = $null
    if ($Step.Expect -notin @('hash', 'started', 'running', 'network-proved', 'sharing-proved', 'places-saved', 'personal-put')) {
        $state = Read-LifecycleJson (Join-Path $VmDir "$($Step.Id).state.json")
        if ($null -eq $state) { return (& $fail 'no state was taken after it') }
        if ([string]$state.computer -ne $Vm) { return (& $fail "state taken on $($state.computer), not $Vm") }
        # a look the VM could not make is not a clean look
        $errs = @(@($(if (Test-HasValue $state 'errors') { $state.errors })) | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
        if ($errs.Count) { return (& $fail ('the state could not be read in full: ' + ((@($errs | Select-Object -First 3)) -join '; '))) }
        $why = Get-ProfilesProblem $state $Config
        if ($why) { return (& $fail $why) }
    }
    $hasProgram = (Test-HasValue $Config 'app') -and (Test-HasValue $Config.app 'program') -and [string]$Config.app.program
    if ((Test-HasValue $Step 'Damage') -and $Step.Damage -eq $true) {
        # a repair is judged on an app that was damaged first: the runner removes its program, the repair must put it back
        $dmg = Read-LifecycleJson (Join-Path $VmDir "$($Step.Id).damage.json")
        if ($null -eq $dmg) { return (& $fail 'the app was not damaged before the repair') }
        if ([string]$dmg.computer -ne $Vm) { return (& $fail "the damage was done on $($dmg.computer), not $Vm") }
        if ($dmg.removed -ne $true) { return (& $fail "the app's program could not be removed before the repair$(if ((Test-HasValue $dmg 'error') -and [string]$dmg.error) { ": $($dmg.error)" })") }
    }
    if ($null -ne $act -and $Step.Action -notin @('hash', 'start-app', 'previous-open', 'set-up-sharing', 'open-app', 'prove-network', 'prove-sharing', 'save-places', 'put-personal')) {
        if ((Test-HasValue $act 'error') -and [string]$act.error) { return (& $fail ([string]$act.error)) }
        if ($act.timedOut -eq $true) {
            # the last page or message the window showed, when it stopped on one no rule presses
            $last = @(@($act.window) | Where-Object { [string]$_ -match " (PAGE|WINDOWS MESSAGE) '.*' text '(.*)' buttons " }) | Select-Object -Last 1
            $on = if ($last -and [string]$last -match " text '(.*)' buttons ") { ", stopped on: $($Matches[1])" } else { '' }
            return (& $fail "did not end within $($act.seconds) s$on")
        }
        if (-not (Test-HasValue $act 'exitCode') -or [string]$act.exitCode -notmatch '^-?\d+$') { return (& $fail 'it gave no exit code') }
        if ($Step.Expect -eq 'cancelled') {
            # Windows' code for a job the person cancelled (ERROR_INSTALL_USEREXIT); 0 means the update finished before the cancel
            if ([int]$act.exitCode -ne $script:Cancelled) { return (& $fail "exit code $($act.exitCode), not $script:Cancelled (cancelled)") }
        } elseif ($script:GoodExit -notcontains [int]$act.exitCode) { return (& $fail "exit code $($act.exitCode)") }
        if ($Step.Action -in @('window-installer', 'window-apps', 'window-raised')) {
            # every button the rules name was pressed: a window that ended on its own before them did not do what the step asks
            $rules = @(Get-LifecycleStepRules $Config $Step)
            $pressed = @(@($(if (Test-HasValue $act 'pressed') { $act.pressed })) | Where-Object { $_ })
            if ($pressed.Count -lt $rules.Count) { return (& $fail "the window ended before its button $($rules[$pressed.Count]) was pressed") }
        }
        # (a cancelled update may end before the app was closed, or roll back after)
        if ((Test-HasValue $Step 'Open') -and $Step.Open -eq $true -and $Step.Expect -ne 'cancelled') {
            $why = Get-OpenStepProblem $Step $act $state $Config $VmDir $Run
            if ($why) { return (& $fail $why) }
        }
        if ((Test-HasValue $Step 'Open') -and $Step.Open -eq $true -and $Step.Expect -eq 'cancelled') {
            # cancelled with the app open: whatever the update had begun, the app was closed before its program was touched and
            # nothing of it was left for a restart
            $why = Get-OpenTimingProblem $Step $act $Config $VmDir -OpOptional
            if (-not $why) { $why = Get-PendingRenameProblem $act $Config }
            if ($why) { return (& $fail $why) }
        }
    }
    $expected = ConvertTo-LifecycleVersion ([string]$Run.expectedVersion)
    switch ($Step.Expect) {
        'hash' {
            if (([string]$act.installer).ToUpperInvariant() -ne ([string]$Run.installer.sha256).ToUpperInvariant()) { return (& $fail "the installer in the VM has SHA-256 $($act.installer), not $($Run.installer.sha256)") }
            if ((Test-HasValue $Run 'previous') -and ([string]$act.previous).ToUpperInvariant() -ne ([string]$Run.previous.sha256).ToUpperInvariant()) { return (& $fail "the previous release in the VM has SHA-256 $($act.previous), not $($Run.previous.sha256)") }
        }
        { $_ -in @('clean', 'kept', 'deleted') } {
            if ($Step.Phase -eq 'F' -and (Test-HasValue $Config 'sharing')) {
                # the support log set-up-sharing found must be gone too, looked for by itself
                if (-not (Test-HasValue $state 'supportLog') -or $state.supportLog -isnot [bool]) { return (& $fail "the support log at $($Config.sharing.supportLog) was not looked for after the removal") }
                if ($state.supportLog) { return (& $fail "left behind: the support log at $($Config.sharing.supportLog)") }
            }
            $left = @(@($state.items) | Where-Object { $null -ne $_ })
            $wf = Get-LifecycleWindowsFile $Config
            if ($wf -and $Step.Action -in @('quiet-remove', 'window-installer', 'window-apps', 'window-raised')) {
                # the file the app keeps its window places in (app.windowsFile), saved just before: a quiet removal runs as another
                # account and may leave it in the person's profile, and nothing else; the person's own removal (the setup window, or
                # Windows' Apps list) must delete it
                $files = Get-LifecycleStateList $state 'windowsFiles'
                if ($null -eq $files) { return (& $fail "$wf was not looked for in each profile after the removal") }
                $own = Get-OwnProfilePattern $wf
                $odd = @($files | Where-Object { $_ -notmatch $own })
                if ($odd.Count) { return (& $fail "left behind: $wf outside a person's own profile: $($odd[0])") }
                if ($Step.Action -eq 'quiet-remove') {
                    # only the one file the app was seen to save just before (its phase's save-places step): the same file in any
                    # other profile was not written by this test, and the removal was not shown to leave only what Windows cannot reach
                    $placed = @(Get-LifecyclePlan $Config | Where-Object { $_.Phase -eq $Step.Phase -and $_.Action -eq 'save-places' })
                    $saved = if ($placed.Count -eq 1) { Read-LifecycleJson (Join-Path $VmDir "$($placed[0].Id).run.json") }
                    if ($null -eq $saved -or -not (Test-HasValue $saved 'file') -or [string]$saved.file -notmatch $own) { return (& $fail "the profile $wf was saved in before the removal was not recorded") }
                    $other = @($files | Where-Object { $_ -ine [string]$saved.file })
                    if ($other.Count) { return (& $fail "left behind: $wf in a profile it was not saved in by this test: $($other -join '; ')") }
                    $beside = Get-LifecycleStateList $state 'besideWindowsFile'
                    if ($null -eq $beside) { return (& $fail "what is beside $wf was not looked at after the removal") }
                    if ($beside.Count) { return (& $fail ("left behind beside ${wf}: " + ((@($beside | Select-Object -First 6)) -join '; ') + $(if ($beside.Count -gt 6) { "; and $($beside.Count - 6) more" } else { '' }))) }
                    $kept = @(foreach ($f in $files) { $prof = $f.Substring(0, $f.Length - $wf.Length - 1); foreach ($r in @(Get-LifecycleWindowsRoots $Config)) { "$prof\$r" } })
                    $left = @($left | Where-Object { -not ([string]$_.kind -eq 'userPath' -and $kept -contains ([string]$_.name).TrimEnd('\')) })
                } elseif ($files.Count) { return (& $fail "the person's own removal left their $wf`: $($files -join '; ')") }
            }
            if ($left.Count) { return (& $fail ('left behind: ' + ((@($left | Select-Object -First 6 | ForEach-Object { "$($_.kind) $($_.name)" })) -join '; ') + $(if ($left.Count -gt 6) { "; and $($left.Count - 6) more" } else { '' }))) }
        }
        { $_ -in @('kept', 'deleted') } {
            $why = Get-LifecycleAskedProblem $Step $act $Config $VmDir
            if ($why) { return (& $fail $why) }
        }
        'personal-put' {
            if ((Test-HasValue $act 'error') -and [string]$act.error) { return (& $fail ([string]$act.error)) }
            # an open app could write its files again after they were noted
            $open = Get-LifecycleStateList $act 'open'
            if ($null -eq $open) { return (& $fail 'whether the app was open was not recorded') }
            if ($open.Count) { return (& $fail "the app was open: $($open -join '; ')") }
            $noted = Get-LifecyclePersonal $act $Config
            if ($noted -is [string]) { return (& $fail $noted) }
            $missing = Get-LifecyclePersonalMissing $noted $Config
            if ($missing) { return (& $fail "there was no $missing, so its removal is not tested") }
        }
        'shared' {
            # sharing was set up only with its program blocked from the internet (the guard, as SYSTEM, just before), by the app's
            # own buttons, and the app's window said it was done; then what sharing put on the PC is there to be removed
            $guard = Read-LifecycleJson (Join-Path $VmDir "$($Step.Id).guard.json")
            if ($null -eq $guard) { return (& $fail 'the sharing program was not checked to be blocked from the internet first') }
            if ([string]$guard.computer -ne $Vm) { return (& $fail "the block was checked on $($guard.computer), not $Vm") }
            if ((Test-HasValue $guard 'error') -and [string]$guard.error) { return (& $fail "whether the firewall blocks the sharing program could not be read ($($guard.error)), so sharing was not set up") }
            # the lists and ok as the guest writes them, as for the check before the run: null, a string or 1 is not what it writes
            if ($guard.PSObject.Properties.Name -notcontains 'firewall' -or $guard.firewall -isnot [array]) { return (& $fail 'whether the firewall is on was not checked first') }
            $fw = @($guard.firewall | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
            if ($fw.Count) { return (& $fail "the firewall would not hold the rule that blocks the sharing program ($($fw -join '; ')), so sharing was not set up") }
            if (-not ($guard.ok -is [bool] -and $guard.ok) -or -not (Test-HasValue $guard 'rules') -or -not @($guard.rules | Where-Object { [string]$_ }).Count) { return (& $fail "no firewall rule blocked the sharing program $($guard.program) from the internet, so sharing was not set up") }
            if ((Test-HasValue $act 'error') -and [string]$act.error) { return (& $fail ([string]$act.error)) }
            $rules = @(Get-LifecycleStepRules $Config $Step)
            $pressed = @(@($(if (Test-HasValue $act 'pressed') { $act.pressed })) | Where-Object { $_ })
            if ($pressed.Count -lt $rules.Count) { return (& $fail "the app's button $($rules[$pressed.Count]) was not pressed") }
            if (Test-HasValue $Config.sharing 'started') {
                # no window of its own: the main window's words, just before the first button was pressed and after the last
                $was = if (Test-HasValue $act 'statusBefore') { [string]$act.statusBefore } else { '' }
                if ($was -notmatch [string]$Config.sharing.started.before) { return (& $fail "before sharing was started the app's window said '$was'") }
                # words that say it started before the press prove nothing after it
                if ($was -match [string]$Config.sharing.started.said) { return (& $fail "sharing.started.said already matched before the press: '$was'") }
                $now = if (Test-HasValue $act 'status') { [string]$act.status } else { '' }
                if ($now -notmatch [string]$Config.sharing.started.said) { return (& $fail "sharing did not start within $($act.seconds) s: the app's window said '$now'") }
                # and Windows' own word for it: the setup may have put the services there already, so that they are there proves nothing
                foreach ($name in @($Config.sharing.services)) {
                    $of = { param($k) @(@($(if (Test-HasValue $act $k) { $act.$k })) | Where-Object { ([string]$_).StartsWith("$name=", [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { ([string]$_).Substring($name.Length + 1) }) }
                    $first = @(& $of 'servicesBefore'); $last = @(& $of 'services')
                    if ($first.Count -ne 1 -or $last.Count -ne 1) { return (& $fail "whether the service $name ran before and after the press was not recorded") }
                    if ($first[0] -eq 'Running') { return (& $fail "the service $name was already running before sharing was started") }
                    if ($last[0] -ne 'Running') { return (& $fail "the app said that sharing started, but the service $name was not running: '$($last[0])'") }
                }
                if ($act.timedOut -ne $false) { return (& $fail "sharing did not start within $($act.seconds) s: the app's window said '$now'") }
            } else {
                $end = if (Test-HasValue $act 'endTitle') { [string]$act.endTitle } else { '' }
                if (-not $end) { return (& $fail "setting up sharing did not end within $($act.seconds) s") }
                if ($end -notmatch [string]$Config.sharing.doneTitle) { return (& $fail "setting up sharing did not finish: the app's window said '$end'") }
            }
            $missing = @(Get-SharingMissing $state $Config)
            if ($missing.Count) { return (& $fail ('after setting up sharing there was no ' + ($missing -join '; no '))) }
            # the log the helper wrote while setting up sharing (or the setup's own run of it did), nothing planted: without it the removal's check of it proves nothing
            if (-not (Test-HasValue $state 'supportLog') -or $state.supportLog -ne $true) { return (& $fail "after setting up sharing there was no support log at $($Config.sharing.supportLog), so its removal is not tested") }
        }
        'network-proved' {
            # before sharing is ever let out: the program it is can reach the internet through WARP and no other way
            if ((Test-HasValue $act 'error') -and [string]$act.error) { return (& $fail ([string]$act.error)) }
            if (-not (Test-HasValue $act 'program') -or [string]$act.program -ne [string]$Config.sharing.block) { return (& $fail "the network was not proved for $($Config.sharing.block)") }
            if (-not (Test-HasValue $act 'tries')) { return (& $fail 'the proof made no tries') }
            $why = @(Get-LifecycleKillSwitchProblem $act.tries)
            if ($why.Count) { return (& $fail ($why -join '; ')) }
            if ((Test-HasValue $act 'probeLeft') -and $act.probeLeft -eq $true) { return (& $fail 'the proof program was left at the sharing program''s path') }
            if (-not (Test-HasValue $act 'ok') -or $act.ok -ne $true -or -not (Test-HasValue $act 'blockPutBack') -or $act.blockPutBack -ne $true) { return (& $fail 'the proof did not end with the block on again') }
        }
        'sharing-proved' {
            $why = Get-SharingProofProblem $Step $act $Config $VmDir $Vm
            if ($why) { return (& $fail $why) }
        }
        'places-saved' {
            # the app was opened and its window closed as a person closes it, and that saved app.windowsFile in their profile
            $wf = Get-LifecycleWindowsFile $Config
            if ((Test-HasValue $act 'error') -and [string]$act.error) { return (& $fail ([string]$act.error)) }
            if ($act.closed -ne $true) { return (& $fail "the app's window was not closed as a person closes it, so $wf was not saved") }
            if ($act.saved -ne $true) { return (& $fail "closing the app's window did not save $wf") }
            if (-not (Test-HasValue $act 'file') -or [string]$act.file -notmatch (Get-OwnProfilePattern $wf)) { return (& $fail "$wf was not saved in the person's profile") }
            $opened = if (Test-HasValue $act 'openedTicks') { [string]$act.openedTicks } else { '' }
            $saved = if (Test-HasValue $act 'savedTicks') { [string]$act.savedTicks } else { '' }
            if ($opened -notmatch '^[1-9]\d{0,18}$' -or $saved -notmatch '^[1-9]\d{0,18}$' -or [long]$saved -lt [long]$opened) { return (& $fail "$wf was not seen to be saved after the app was opened") }
        }
        'started' {
            if ($act.alive -ne $true) { return (& $fail "the app was not running $($act.seconds) s after it was started (exit code $($act.exitCode))") }
        }
        'running' {
            # the app opened before a job and left running for it (and a second copy in another session, with app.otherSession)
            if ((Test-HasValue $act 'error') -and [string]$act.error) { return (& $fail ([string]$act.error)) }
            if ($act.alive -ne $true -or -not @(Get-OpenedProcesses $act).Count) { return (& $fail "the app was not running $($act.seconds) s after it was opened") }
            if (Test-LifecycleOtherSession $Config) {
                $other = Read-LifecycleJson (Join-Path $VmDir "$($Step.Id).other.json")
                if ($null -eq $other) { return (& $fail 'no second copy was started in another session') }
                if ([string]$other.computer -ne $Vm) { return (& $fail "the second copy was started on $($other.computer), not $Vm") }
                if ((Test-HasValue $other 'error') -and [string]$other.error) { return (& $fail "the second copy in another session: $($other.error)") }
                if ($other.alive -ne $true -or -not @(Get-OpenedProcesses $other).Count) { return (& $fail "the second copy in another session was not running $($other.seconds) s after it was started") }
            }
        }
        'previous' {
            if (-not (Test-UpgradeCodeRegistered $state ([string]$Config.previous.upgradeCode))) { return (& $fail 'the previous release is not installed after it') }
        }
        'cancelled' {
            # the update was undone: the previous release is still installed, and the new one is not
            if (-not (Test-UpgradeCodeRegistered $state ([string]$Config.previous.upgradeCode))) { return (& $fail 'the previous release is not installed after the update was cancelled') }
            $new = @(Get-BundleEntry $state $Config | Where-Object { Test-LifecycleVersionMatch ([string]$_.version) ([string]$Run.expectedVersion) })
            if ($new.Count) { return (& $fail "the update was cancelled, but the Apps list has $($Config.displayName) $($new[0].version)") }
        }
        'opened' {
            # the previous release ran as the person, and left in their profile what the update is then judged on removing
            if ((Test-HasValue $act 'error') -and [string]$act.error) { return (& $fail ([string]$act.error)) }
            if ($act.alive -ne $true) { return (& $fail "the previous release was not running $($act.seconds) s after it was opened") }
            if (-not (Test-UpgradeCodeRegistered $state ([string]$Config.previous.upgradeCode))) { return (& $fail 'the previous release is not installed after it was opened') }
            $found = @(Get-PreviousLeft $state)
            foreach ($rel in @(Get-PreviousUserPaths $Config)) {
                if (-not @($found | Where-Object { [string]$_ -match (Get-OwnProfilePattern $rel) }).Count) { return (& $fail "opening the previous release left no $rel, so the update's removal of it is not tested") }
            }
        }
        default {
            # installed, upgraded
            $entries = @(Get-BundleEntry $state $Config)
            if ($entries.Count -ne 1) { return (& $fail "$($entries.Count) Apps entries named $($Config.displayName) from a setup program, not 1") }
            $visible = @(Get-VisibleEntry $state)
            if ($visible.Count -ne 1) { return (& $fail ("$($visible.Count) entries of the app in Windows' Apps list, not 1: " + ((@($visible | ForEach-Object { "$($_.name) $($_.version)" })) -join '; '))) }
            if (-not (Test-LifecycleVersionMatch ([string]$entries[0].version) ([string]$Run.expectedVersion))) { return (& $fail "the Apps entry says version $($entries[0].version), not $($Run.expectedVersion)") }
            if ($hasProgram -and $state.program -ne $true) { return (& $fail "the app's program is not there: $($Config.app.program)") }
            # what the setup itself puts there for sharing (sharing.withInstall), after an install, a repair and an update alike
            $missing = @(Get-SharingMissing $state $Config 'withInstall')
            if ($missing.Count) { return (& $fail ('after it there was no ' + ($missing -join '; no '))) }
            if ($Step.Expect -eq 'upgraded') {
                $left = Get-UpgradeLeftover $state ([string]$Config.previous.upgradeCode) $expected
                if ($left) { return (& $fail $left) }
                $rels = @(Get-PreviousUserPaths $Config)
                if ($rels.Count) {
                    $kept = @(Get-PreviousLeft $state)
                    if ($Step.Action -eq 'quiet-install' -and (Test-PreviousKeptByQuiet $Config)) {
                        # previous.userPathsKeptByQuiet: a quiet update (as SYSTEM or an administrator) leaves the previous release's
                        # per-user copy by design (docs/decisions.md). The guest reports only what it was told to look for
                        # (previous.userPaths), so this holds out what is in no person's own folder, and anything else a guest ever reports. The update by the window, run as the person, must still remove them.
                        $extra = @($kept | Where-Object { $k = [string]$_; -not @($rels | Where-Object { $k -match (Get-OwnProfilePattern $_) }).Count })
                        if ($extra.Count) { return (& $fail ('the previous release left in a person''s profile more than previous.userPaths: ' + ((@($extra | Select-Object -First 4)) -join '; '))) }
                    } elseif ($kept.Count) { return (& $fail ('the previous release left in a person''s profile: ' + ((@($kept | Select-Object -First 4)) -join '; '))) }
                }
            }
        }
    }
    return [pscustomobject]@{ vm = $Vm; step = $Step.Id; category = $Step.Category; result = 'pass'; why = '' }
}

# With sharing: what was wrong with the VM before the run (sharing-precheck.json, Lifecycle-Guest.ps1 as SYSTEM, right after prepare), or ''.
# The VM's own rule must block the sharing program from the internet (the installer test's LifecycleGuard rules never count), and no
# LifecycleGuard rule may be left from an earlier run: a VM left so by a run that stopped part way fails here, before any step, not
# half an hour in. Read from the evidence alone, whatever the guest said of itself.
function Get-LifecycleSharingPrecheckProblem($Check, [string]$Vm) {
    $back = 'roll the VM back to its checkpoint'
    if ($null -eq $Check) { return 'the VM was not checked before the run for its own firewall rule that blocks the sharing program' }
    if ([string]$Check.computer -ne $Vm) { return "the check before the run was made on $($Check.computer), not $Vm" }
    if ((Test-HasValue $Check 'error') -and [string]$Check.error) { return "the VM's firewall rules could not be read before the run: $($Check.error)" }
    # (an empty list is a value here: Test-HasValue takes it for none)
    # each list as the guest writes it, an array, and ok a true boolean: null, an object, a string or 1 is not what the guest writes
    $isList = { param($n) $Check.PSObject.Properties.Name -contains $n -and $Check.$n -is [array] }
    if (-not (& $isList 'leftovers')) { return 'the check before the run did not look for firewall rules left by an earlier run' }
    $left = @(@($Check.leftovers) | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
    if ($left.Count) { return ("firewall rules of an earlier installer test are still in the VM ($((@($left | Select-Object -First 4)) -join ', ')): $back") }
    if (-not (& $isList 'firewall')) { return 'the check before the run did not look at whether the firewall is on' }
    $fw = @(@($Check.firewall) | Where-Object { $null -ne $_ -and [string]$_ -ne '' })
    if ($fw.Count) { return ("the VM's firewall would not hold its block rule ($((@($fw | Select-Object -First 4)) -join '; ')): $back") }
    # each rule as the guest writes it, { name; displayName }: one with no name, or either name a LifecycleGuard one, is not the VM's own
    $own = @(@($(if (Test-HasValue $Check 'rules') { $Check.rules })) | Where-Object {
            $null -ne $_ -and $_ -isnot [string] -and $_ -isnot [ValueType] -and (@($_.PSObject.Properties.Name) -contains 'name') -and (@($_.PSObject.Properties.Name) -contains 'displayName') -and
            [string]$_.name -ne '' -and [string]$_.name -notlike 'LifecycleGuard-*' -and [string]$_.displayName -notlike 'LifecycleGuard-*' })
    if (-not $own.Count) { return "before the run no firewall rule of the VM's own blocked the sharing program $($Check.program) from the internet: $back" }
    if (-not ($Check.ok -is [bool] -and $Check.ok)) { return 'the check before the run did not pass' }
    return ''
}

# The outcome of a run, from its evidence folder: every configured VM, every planned step. A step with no evidence is a fail.
function Get-LifecycleOutcome([string]$EvidenceDir, $Config, $Run) {
    $plan = Get-LifecyclePlan $Config
    $steps = New-Object System.Collections.Generic.List[object]
    $windows = New-Object System.Collections.Generic.List[string]
    $ranVms = @(@($Run.vms) | ForEach-Object { [string]$_.name })
    foreach ($vm in @($Config.vms | ForEach-Object { [string]$_ })) {
        $vmDir = Join-Path $EvidenceDir $vm
        $prep = Read-LifecycleJson (Join-Path $vmDir 'prepare.json')
        if ($ranVms -notcontains $vm -or $null -eq $prep -or [string]$prep.computer -ne $vm) {
            foreach ($st in $plan) { $steps.Add([pscustomobject]@{ vm = $vm; step = $st.Id; category = $st.Category; result = 'fail'; why = 'the VM was not run' }) }
            continue
        }
        if (Test-HasValue $Config 'sharing') {
            $why = Get-LifecycleSharingPrecheckProblem (Read-LifecycleJson (Join-Path $vmDir 'sharing-precheck.json')) $vm
            if ($why) {
                foreach ($st in $plan) { $steps.Add([pscustomobject]@{ vm = $vm; step = $st.Id; category = $st.Category; result = 'fail'; why = $why }) }
                continue
            }
        }
        $w = [string]$prep.windows
        if ($w -and -not $windows.Contains($w)) { $windows.Add($w) }
        foreach ($st in $plan) { $steps.Add((Get-LifecycleStepResult $st $Run $Config $vmDir $vm)) }
    }
    $judge = {
        param($cat)
        $mine = @($steps | Where-Object { $_.category -eq $cat })
        if ($mine.Count -eq 0) { return 'fail' }
        if (@($mine | Where-Object { $_.result -ne 'pass' }).Count) { return 'fail' }
        return 'pass'
    }
    $install = & $judge 'install'; $repair = & $judge 'repair'; $uninstall = & $judge 'uninstall'
    $upgrade = if (Test-HasValue $Config 'previous') { & $judge 'upgrade' } else { 'n/a' }
    $verdict = if ($install -eq 'pass' -and $repair -eq 'pass' -and $uninstall -eq 'pass' -and $upgrade -in @('pass', 'n/a') -and @($Config.vms).Count -gt 0) { 'PASS' } else { 'FAIL' }
    # the previous release's own update command, by its name: run and judged, or nothing to run yet, which is never a pass. '' for an
    # app without app.updatesItselfSince
    $updateCommand = ''
    if ((Test-HasValue $Config 'app') -and (Test-HasValue $Config.app 'updatesItselfSince')) {
        $updateCommand = 'nothing to run yet'
        if (Test-LifecycleUpdateCommand $Config) {
            $ids = @($plan | Where-Object { $_.Phase -eq 'K' } | ForEach-Object { $_.Id })
            $mine = @($steps | Where-Object { $ids -contains $_.step })
            $updateCommand = if ($mine.Count -and -not @($mine | Where-Object { $_.result -ne 'pass' }).Count) { 'pass' } else { 'fail' }
        }
    }
    return [pscustomobject]@{
        install = $install; repair = $repair; upgrade = $upgrade; uninstall = $uninstall; verdict = $verdict; updateCommand = $updateCommand
        windows = @($windows.ToArray() | Sort-Object); steps = $steps.ToArray()
    }
}

# Why a setup program is a trial build, which is never tested for a release or released; '' for any other. An app that makes trial builds (Puddle Jumper's
# PjPack trial, for the installer test on GitHub's machines, where Defender is off) says so in the file's name (-trial before its ending) and in its own
# copyright line, which Windows shows in its properties, so a trial .exe that was renamed is still one. An .msi has no such line: only its name can say it.
function Get-LifecycleTrialProblem([string]$Path) {
    $name = [IO.Path]::GetFileName($Path)
    if ($name -match '(?i)-trial(\.[^.]*)?$') { return "$name is a trial build, by its name" }
    $said = try { [string][Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath $Path).ProviderPath).LegalCopyright } catch { return "$name could not be looked at for a trial build's mark ($($_.Exception.Message))" }
    if ($said -match '(?i)Trial build, not for release') { return "$name is a trial build, by the copyright line in its properties" }
    return ''
}

function Get-LifecycleSha256([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant() }

# Every file of the evidence folder but the manifest, as a path relative to it with forward slashes, sorted ordinally.
function Get-LifecycleEvidenceFiles([string]$EvidenceDir) {
    $base = (Resolve-Path -LiteralPath $EvidenceDir).ProviderPath.TrimEnd('\') + '\'
    $files = @(Get-ChildItem -LiteralPath $EvidenceDir -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($base.Length).Replace('\', '/') } | Where-Object { $_ -ne 'manifest.json' })
    [Array]::Sort($files, [StringComparer]::Ordinal)
    return , $files
}

# manifest.json: the SHA-256 of every evidence file. Returns the manifest's own SHA-256, which the record carries.
function Write-LifecycleManifest([string]$EvidenceDir) {
    $list = @(foreach ($f in (Get-LifecycleEvidenceFiles $EvidenceDir)) { [pscustomobject]@{ path = $f; sha256 = (Get-LifecycleSha256 (Join-Path $EvidenceDir $f)) } })
    $path = Join-Path $EvidenceDir 'manifest.json'
    [IO.File]::WriteAllText($path, ((@{ files = $list } | ConvertTo-Json -Depth 5) + "`n"), (New-Object Text.UTF8Encoding $false))
    return (Get-LifecycleSha256 $path)
}

# A time as UTC ISO 8601 to the second. PowerShell 7's ConvertFrom-Json turns such text into a DateTime and 5.1 keeps it as text:
# both read back to the same string here.
function ConvertTo-LifecycleTime($Value) {
    if ($null -eq $Value -or [string]$Value -eq '') { return '' }
    if ($Value -is [datetime]) { $utc = $Value.ToUniversalTime() }
    else {
        $o = [DateTimeOffset]::MinValue
        if (-not [DateTimeOffset]::TryParse([string]$Value, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::AssumeUniversal, [ref]$o)) { return [string]$Value }
        $utc = $o.UtcDateTime
    }
    return $utc.ToString('yyyy-MM-ddTHH:mm:ssZ', [Globalization.CultureInfo]::InvariantCulture)
}

function ConvertTo-LifecycleRecordFields($Outcome, $Run, [string]$EvidenceName, [string]$ManifestSha) {
    $fields = [ordered]@{
        kind = 'lifecycle'; format = $script:RecordFormat; tool = $script:ToolName
        commit = [string]$Run.commit; time = (ConvertTo-LifecycleTime $Run.finished)
        verdict = $Outcome.verdict; install = $Outcome.install; repair = $Outcome.repair; upgrade = $Outcome.upgrade; uninstall = $Outcome.uninstall
        expectedVersion = [string]$Run.expectedVersion
        windows = @($Outcome.windows); vms = @(@($Run.vms) | ForEach-Object { [string]$_.name })
        installers = @([ordered]@{ name = [string]$Run.installer.name; sha256 = ([string]$Run.installer.sha256).ToUpperInvariant() })
        evidence = $EvidenceName; manifestSha256 = $ManifestSha
        steps = @($Outcome.steps | ForEach-Object { [ordered]@{ vm = $_.vm; step = $_.step; result = $_.result; why = $_.why } })
    }
    # (only for an app that updates itself, so any other app's record is as it was)
    if ($Outcome.updateCommand) { $fields.updateCommand = [string]$Outcome.updateCommand }
    return $fields
}

# Writes manifest.json in the evidence folder and the record beside the folder (<folder>.json). Returns the record's path.
# Run only by tools/Invoke-InstallerLifecycle.ps1 on the evidence it collected (and by the tests, on evidence they make).
function New-LifecycleRecord([string]$EvidenceDir) {
    $dir = (Resolve-Path -LiteralPath $EvidenceDir).ProviderPath.TrimEnd('\')
    $run = Read-LifecycleJson (Join-Path $dir 'run.json')
    if ($null -eq $run) { throw "$dir has no readable run.json" }
    $config = $run.config | ConvertFrom-Json
    $outcome = Get-LifecycleOutcome $dir $config $run
    $sha = Write-LifecycleManifest $dir
    $record = ConvertTo-LifecycleRecordFields $outcome $run (Split-Path -Leaf $dir) $sha
    $path = "$dir.json"
    [IO.File]::WriteAllText($path, (($record | ConvertTo-Json -Depth 6) + "`n"), (New-Object Text.UTF8Encoding $false))
    return $path
}

# What is wrong with a lifecycle record, as a list of sentences; empty when it is exactly what the tool writes from its evidence,
# for the config and the version committed at its commit. The release gate counts a lifecycle record only when this is empty.
function Test-LifecycleRecord([string]$RecordPath, [string]$Root) {
    $problems = New-Object System.Collections.Generic.List[string]
    $rec = Read-LifecycleJson $RecordPath
    if ($null -eq $rec) { $problems.Add('it cannot be read'); return $problems.ToArray() }
    if (-not (Test-HasValue $rec 'tool') -or [string]$rec.tool -ne $script:ToolName) { $problems.Add("it was not written by tools/$($script:ToolName).ps1"); return $problems.ToArray() }
    $name = if (Test-HasValue $rec 'evidence') { [string]$rec.evidence } else { '' }
    if ($name -notmatch '^[A-Za-z0-9._-]+$' -or $name -match '^\.+$') { $problems.Add('it names no evidence folder'); return $problems.ToArray() }
    $recSha = if (Test-HasValue $rec 'manifestSha256') { ([string]$rec.manifestSha256).ToUpperInvariant() } else { '' }
    $recCommit = if (Test-HasValue $rec 'commit') { [string]$rec.commit } else { '' }
    $dir = Join-Path (Split-Path -Parent $RecordPath) $name
    $manifest = Join-Path $dir 'manifest.json'
    if (-not (Test-Path -LiteralPath $manifest)) { $problems.Add("its evidence folder $name (with manifest.json) is missing"); return $problems.ToArray() }
    if ((Get-LifecycleSha256 $manifest) -ne $recSha) { $problems.Add("$name/manifest.json is not the one the record was written from") }
    $m = Read-LifecycleJson $manifest
    $listed = @{}
    foreach ($f in @($(if (Test-HasValue $m 'files') { $m.files }))) {
        if (-not (Test-HasValue $f 'path') -or -not (Test-HasValue $f 'sha256')) { $problems.Add("$name/manifest.json lists a file without its path or SHA-256"); continue }
        $listed[[string]$f.path] = ([string]$f.sha256).ToUpperInvariant()
    }
    $present = Get-LifecycleEvidenceFiles $dir
    foreach ($f in $present) {
        if (-not $listed.ContainsKey($f)) { $problems.Add("$name/$f is not in the manifest") }
        elseif ((Get-LifecycleSha256 (Join-Path $dir $f)) -ne $listed[$f]) { $problems.Add("$name/$f was changed after the run") }
    }
    foreach ($f in $listed.Keys) { if ($present -notcontains $f) { $problems.Add("$name/$f is missing") } }
    if ($problems.Count) { return $problems.ToArray() }

    $run = Read-LifecycleJson (Join-Path $dir 'run.json')
    if ($null -eq $run) { $problems.Add("$name/run.json cannot be read"); return $problems.ToArray() }
    if ([string]$run.commit -ne $recCommit) { $problems.Add("the record says commit $recCommit and the run was of $($run.commit)") }
    if ([string]$run.tool -ne $script:ToolName) { $problems.Add("$name/run.json was not written by tools/$($script:ToolName).ps1") }
    $committed = Get-LifecycleCommittedConfig $Root ([string]$run.commit)
    if ($committed -is [string]) { $problems.Add($committed); return $problems.ToArray() }
    if ($committed.Text -ne ([string]$run.config).TrimEnd()) { $problems.Add("the run did not use the docs/audit/lifecycle.json committed at $([string]$run.commit)") }
    if ($committed.Version -ne [string]$run.expectedVersion) { $problems.Add("the run expected version $($run.expectedVersion), and $($committed.Config.version.file) at that commit says $($committed.Version)") }
    if ($problems.Count) { return $problems.ToArray() }

    $outcome = Get-LifecycleOutcome $dir $committed.Config $run
    $want = ConvertTo-LifecycleRecordFields $outcome $run $name $recSha
    foreach ($k in $want.Keys) {
        $a = ConvertTo-Json -InputObject $want[$k] -Depth 6 -Compress
        $b = if ($rec.PSObject.Properties.Name -contains $k) { ConvertTo-Json -InputObject $rec.$k -Depth 6 -Compress } else { '(none)' }
        if ($k -eq 'time') { $b = if ($rec.PSObject.Properties.Name -contains $k) { ConvertTo-Json -InputObject (ConvertTo-LifecycleTime $rec.time) -Compress } else { '(none)' } }
        if ($k -eq 'installers' -or $k -eq 'windows' -or $k -eq 'vms' -or $k -eq 'steps') {
            $a = ConvertTo-Json -InputObject @($want[$k]) -Depth 6 -Compress
            $b = if ($rec.PSObject.Properties.Name -contains $k) { ConvertTo-Json -InputObject @($rec.$k) -Depth 6 -Compress } else { '(none)' }
        }
        if ($a -ne $b) { $problems.Add("its $k is not what the evidence gives") }
    }
    # (a result for an app that has none: nothing ran)
    if (-not $want.Contains('updateCommand') -and $rec.PSObject.Properties.Name -contains 'updateCommand') { $problems.Add('its updateCommand is not what the evidence gives') }
    return $problems.ToArray()
}

Export-ModuleMember -Function Get-LifecycleKillSwitchProblem, Get-LifecyclePlan,Test-LifecycleOpenBefore, Test-LifecycleOtherSession, Find-LifecycleInUseLine, Find-LifecycleProgramOp, Get-OpenTimingProblem, Get-LifecycleStepRules, Get-LifecycleRuleProblem,Get-LifecycleStepResult, Get-LifecycleOutcome, Get-LifecycleSharingPrecheckProblem, Write-LifecycleManifest, New-LifecycleRecord, Test-LifecycleRecord, Get-LifecycleCommittedConfig, Get-LifecycleCommittedFile, ConvertTo-LifecycleVersion, Get-LifecycleSha256, Get-LifecycleTrialProblem
