# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Sgc-CheckGate.ps1 - the pieces of tests\check.ps1 that make "nothing reaches main unless the full check passed on that commit", as
# functions check.ps1 dot-sources and tests\Test-PushGate.ps1 tests. Windows PowerShell 5.1. Nothing here runs by itself.
# The stamp is the file <git common dir>\sgc-check\passed\<full commit id>; .githooks\pre-push looks for it, so a pass in any worktree counts for that commit.

function Get-CheckCommon([string]$Repo) {
    $c = (& git -C $Repo rev-parse --path-format=absolute --git-common-dir 2>$null | Select-Object -First 1)
    if (-not $c) { return $null }
    return (([string]$c).Trim() -replace '/', '\')
}

# the state of the working tree: HEAD, and every uncommitted or untracked-but-not-ignored change
function Get-TreeState([string]$Repo) {
    $head = [string](& git -C $Repo rev-parse HEAD 2>$null | Select-Object -First 1)
    $dirty = @(& git -C $Repo status --porcelain --untracked-files=normal --ignore-submodules=none 2>$null | ForEach-Object { [string]$_ })
    return [pscustomobject]@{ Head = $head.Trim(); Dirty = $dirty }
}

# the switches a full run needs in this repository: -Ps only where git tracks a PowerShell file, -Publish only where an app is (a repository
# with neither must still be able to stamp). $Switches says it with NeedPs and NeedPublish; when it does not, both are needed
function Get-NeededSwitches($Switches) {
    @(@('Ps', 'Publish') | Where-Object { -not $Switches.ContainsKey('Need' + $_) -or $Switches['Need' + $_] })
}

# the PowerShell files git tracks in this repository (scripts, modules and data files), as full paths; a submodule's files are its own repository's.
# $LASTEXITCODE is git's, or 127 when it could not be started
function Get-PowerShellFiles([string]$Repo) {
    $global:LASTEXITCODE = 127
    $names = @(try { & git -C $Repo -c core.quotepath=off ls-files -- '*.ps1' '*.psm1' '*.psd1' 2>$null | ForEach-Object { [string]$_ } | Where-Object { $_ } } catch { })
    @($names | ForEach-Object { Join-Path $Repo ($_ -replace '/', '\') } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
}

# parses each file with the parser of the PowerShell running this (Windows PowerShell 5.1 under check.ps1) and returns one line per error, '<file>:<line>: <message>'
function Get-PowerShellParseErrors([string]$Repo, [string[]]$Files) {
    foreach ($f in $Files) {
        $tokens = $null; $errors = $null
        [void][Management.Automation.Language.Parser]::ParseFile($f, [ref]$tokens, [ref]$errors)
        foreach ($e in @($errors)) { '{0}:{1}: {2}' -f $f.Substring($Repo.TrimEnd('\').Length + 1), $e.Extent.StartLineNumber, $e.Message }
    }
}

# what an app says of itself for the full check, tests\Sgc-CheckApp.json: @{ App; Problem }, both empty where the repository has no app.
# Each name has to be there and no other, so a misspelt one never leaves a step out quietly
function Read-CheckApp([string]$Repo) {
    $file = Join-Path $Repo 'tests\Sgc-CheckApp.json'
    if (-not (Test-Path -LiteralPath $file)) {
        $why = ''
        if (Test-ShipsInstaller $Repo) {
            $why = 'it is missing, and docs\audit\release-gate.json does not say that this repository ships no installer'
        }
        return @{ App = $null; Problem = $why }
    }
    try { $app = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } catch { $app = $null }
    if ($app -isnot [Management.Automation.PSCustomObject]) { return @{ App = $null; Problem = 'it does not read as JSON' } }
    $why = Get-CheckAppProblem $Repo $app
    @{ App = $(if (-not $why) { $app }); Problem = $why }
}

# without the file a repository ships something where it has an app; one whose file cannot be read may ship something
function Test-ShipsInstaller([string]$Repo) {
    $file = Join-Path $Repo 'docs\audit\release-gate.json'
    if (-not (Test-Path -LiteralPath $file)) {
        $apps = Get-ChildItem -LiteralPath (Join-Path $Repo 'src') -Filter '*.App' -Directory -ErrorAction SilentlyContinue
        return @($apps).Count -gt 0
    }
    try { $gate = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } catch { return $true }
    -not ($gate.installer -is [bool] -and -not $gate.installer)
}

# why an app's Sgc-CheckApp.json cannot be used, or ''
function Get-CheckAppProblem([string]$Repo, $App) {
    $lists = 'layout', 'helpers', 'prebuilt'
    $names = @('app', 'runtime', 'pack', 'setup') + $lists
    $given = @($App.PSObject.Properties | ForEach-Object { $_.Name })
    $missing = @($names | Where-Object { $given -cnotcontains $_ })
    if ($missing.Count) { return "it does not name $($missing -join ', ')" }
    $unknown = @($given | Where-Object { $names + 'dataFolder', 'notStartedHere' -cnotcontains $_ })
    if ($unknown.Count) { return "it names something the check does not know: $($unknown -join ', ')" }
    foreach ($name in $names) {
        $list = $lists -ccontains $name
        if (($App.$name -is [array]) -ne $list) { return "$name must be $(if ($list) { 'a list' } else { 'one name' })" }
        # plain names under the repository: no drive, no .. and, but for the setup's version, no wildcard
        # nor a dot at the end, which Windows drops: 'App.exe.' starts App.exe
        $part = '[A-Za-z0-9_-]([A-Za-z0-9_.-]*[A-Za-z0-9_-])?'
        $plain = if ($name -ceq 'setup') { '\A[A-Za-z0-9_-]+\*\.exe\z' } else { "\A$part([\\/]$part)*\z" }
        $bad = @(@($App.$name) | Where-Object { $_ -isnot [string] -or $_ -cnotmatch $plain })
        if ($bad.Count) { return "$name holds a name that cannot be used: $($bad[0])" }
    }
    # a start of Chappa'ai reads the Tor relay of the PC it runs on, so it is never started here; every other app is
    if ($App.app -eq 'Chappaai.App') {
        $reason = $App.notStartedHere
        $told = $reason -is [string] -and $reason -match '\A\S[^\r\n]{18,}\S\z'
        if (-not $told) { return 'notStartedHere must give the reason why Chappaai.App is not started, on one line' }
    }
    elseif ($given -contains 'notStartedHere') { return 'notStartedHere is only for Chappaai.App: any other app is started' }
    # a started app's files are the person's own unless its folder is named, so only the two that have none to name may leave it out
    if ('Chappaai.App', 'PuddleJumper.App' -contains $App.app) {
        if ($given -contains 'dataFolder') { return "dataFolder is not for $($App.app)" }
    }
    elseif ($App.dataFolder -isnot [string] -or $App.dataFolder -notmatch '\A[A-Za-z0-9][A-Za-z0-9 _-]*(/[A-Za-z0-9][A-Za-z0-9 _-]*)*\z') {
        return 'dataFolder must name the folder under Local AppData that the app keeps its files in'
    }
    if (@($App.helpers) -contains "$($App.app).exe") { return 'helpers names the app itself' }
    $programs = @("$($App.app).exe") + @($App.helpers)
    $left = @($programs | Where-Object { @($App.layout) -notcontains $_ })
    if ($left.Count) { return "layout leaves out $($left -join ', ')" }
    $project = Join-Path $Repo "src\$($App.app)\$($App.app).csproj"
    if (-not (Test-Path -LiteralPath $project -PathType Leaf)) { return "there is no project src\$($App.app)" }
    $tool = @(Get-ChildItem -LiteralPath (Join-Path $Repo $App.pack) -Filter '*.csproj' -File -ErrorAction SilentlyContinue)
    if ($tool.Count -ne 1) { return "there is no pack project in $($App.pack)" }
    ''
}

# which steps this repository has: NeedPs where git tracks a PowerShell file (every repository of the family: its check and its
# tools), NeedPublish where an app is, or should be. check.ps1 uses it both to say SKIP (not FAIL) for a step with nothing to run
# and to tell Save-PassStamp what a full run needs, so the two always agree.
# When git cannot list the files, -Ps is needed: an unread list is not an empty one
function Get-RepoNeeds([string]$Repo) {
    $files = @(Get-PowerShellFiles $Repo)
    $needPs = $LASTEXITCODE -ne 0 -or $files.Count -gt 0
    $read = Read-CheckApp $Repo
    return @{ NeedPs = $needPs; NeedPublish = [bool]($read.App -or $read.Problem) }
}

# says why a pass stamp must not be written, or '' when it may be
function Get-StampRefusal($Switches, [int]$Fail, $Start, $End) {
    if ($Fail -gt 0) { return "$Fail step(s) failed" }
    $missing = @(Get-NeededSwitches $Switches | Where-Object { -not $Switches[$_] })
    if ($missing.Count) { return 'not run with -' + ($missing -join ' and -') }
    foreach ($s in 'Quick', 'NoSmoke') { if ($Switches[$s]) { return "run with -$s" } }
    if ($Switches['NoStamp']) { return [string]$Switches['NoStamp'] }   # something this run could not find out
    if (-not $Start.Head) { return 'no commit to stamp' }
    if ($Start.Dirty.Count) { return 'the tree had uncommitted or untracked changes at the start (' + $Start.Dirty[0].Trim() + ')' }
    if ($End.Dirty.Count) { return 'the tree had uncommitted or untracked changes at the end (' + $End.Dirty[0].Trim() + ')' }
    if ($Start.Head -ne $End.Head) { return 'HEAD changed during the run' }
    return ''
}

# writes the stamp when it may be written; returns the path, or $null (a stamp of an earlier pass on the same commit is removed then: it no longer holds)
function Save-PassStamp([string]$Common, $Switches, [int]$Fail, $Start, $End, [datetime]$StartedAt, [string]$Counts) {
    $file = Join-Path $Common ('sgc-check\passed\' + $Start.Head)
    $why = Get-StampRefusal $Switches $Fail $Start $End
    if ($why) {
        if ($Start.Head -and (-not @(Get-NeededSwitches $Switches | Where-Object { -not $Switches[$_] }).Count -and -not $Switches['Quick'] -and -not $Switches['NoSmoke']) -and (Test-Path -LiteralPath $file)) { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
        $script:StampRefusal = $why
        return $null
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $file) | Out-Null
    $on = @('Ps', 'Publish', 'Pack', 'EmulateAll' | Where-Object { $Switches[$_] }) -join ' '
    $text = "commit: $($Start.Head)`nswitches: $on`nstarted: $($StartedAt.ToString('s'))`nfinished: $((Get-Date).ToString('s'))`nworktree: $($Switches['Repo'])`n$Counts`n"
    $tmp = $file + '.tmp'
    [IO.File]::WriteAllText($tmp, $text)
    Move-Item -LiteralPath $tmp -Destination $file -Force
    return $file
}

# the mutex behind the lock, made with this account as its owner and the only one with any right to it; one that is there already is taken
# only when this account owns it. .NET Framework makes it with its constructor, .NET (PowerShell 7) with MutexAcl.
function New-CheckMutex([string]$Name, [Security.Principal.SecurityIdentifier]$Me = [Security.Principal.WindowsIdentity]::GetCurrent().User) {
    $acl = New-Object System.Security.AccessControl.MutexSecurity
    $acl.SetOwner($me)
    $acl.SetAccessRuleProtection($true, $false)
    $acl.AddAccessRule((New-Object System.Security.AccessControl.MutexAccessRule($me, [Security.AccessControl.MutexRights]::FullControl, [Security.AccessControl.AccessControlType]::Allow)))
    $created = $false
    if ($PSVersionTable.PSEdition -eq 'Core') {
        $m = [System.Threading.MutexAcl]::Create($false, $Name, [ref]$created, $acl)
        $owner = [System.Threading.ThreadingAclExtensions]::GetAccessControl($m).GetOwner([Security.Principal.SecurityIdentifier])
    } else {
        $m = New-Object System.Threading.Mutex($false, $Name, [ref]$created, $acl)
        $owner = $m.GetAccessControl().GetOwner([Security.Principal.SecurityIdentifier])
    }
    if ($owner -ne $me) { $m.Dispose(); throw "another account ($($owner.Value)) made $Name first" }
    return $m
}

# the machine-wide lock: one full check at a time (two at once made the smoke run fail: Puddle Jumper allows one copy per account).
# Returns the held mutex, or $null after $TimeoutSeconds. The holder's worktree is written to <common>\sgc-check\lock-holder.txt and said once while waiting.
# Only this account may open it, so no other can hold it; one another account made first under this name is not waited for: that is an error, which ends the check.
function Enter-CheckLock([string]$Common, [string]$Repo, [string]$Name = 'Global\SgcLabsFullCheck', [int]$TimeoutSeconds = 2700, [scriptblock]$Say = { param($t) Write-Host $t }) {
    $m = try { New-CheckMutex $Name } catch { throw "The lock for the full check cannot be used, so the check did not run: $($_.Exception.GetBaseException().Message)" }
    $holderFile = if ($Common) { Join-Path $Common 'sgc-check\lock-holder.txt' } else { $null }
    $told = $false
    $deadline = [datetime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ($true) {
        $got = $false
        try { $got = $m.WaitOne(1000) } catch [System.Threading.AbandonedMutexException] { $got = $true }   # the holder died: the lock is ours
        if ($got) {
            if ($holderFile) {
                try { New-Item -ItemType Directory -Force -Path (Split-Path -Parent $holderFile) | Out-Null; [IO.File]::WriteAllText($holderFile, "$Repo`npid $PID`nsince $((Get-Date).ToString('s'))`n") } catch { }
            }
            return $m
        }
        if (-not $told) {
            $told = $true
            $who = if ($holderFile -and (Test-Path -LiteralPath $holderFile)) { (Get-Content -LiteralPath $holderFile -TotalCount 1) } else { 'another worktree' }
            & $Say "waiting for the full check running in $who (one at a time on this PC; gives up after $([math]::Round($TimeoutSeconds / 60)) minutes)"
        }
        if ([datetime]::UtcNow -ge $deadline) { $m.Dispose(); return $null }
    }
}

function Exit-CheckLock($Mutex, [string]$Common) {
    if (-not $Mutex) { return }
    $holderFile = if ($Common) { Join-Path $Common 'sgc-check\lock-holder.txt' } else { $null }
    if ($holderFile) { Remove-Item -LiteralPath $holderFile -Force -ErrorAction SilentlyContinue }
    try { $Mutex.ReleaseMutex() } catch { }
    $Mutex.Dispose()
}

# The copies of a program (by process name) already running in this sign-in session, other than the ones in $Except. Puddle Jumper allows one copy per account, so a copy
# started while another is up hands over to it and exits by itself with code 0 (sgc-labs/PuddleJumper#197); the smoke run reads this before it starts its own.
function Get-OtherCopiesRunning([string]$ProcessName, [int[]]$Except = @()) {
    $session = (Get-Process -Id $PID).SessionId
    @(Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session -and $Except -notcontains $_.Id } | ForEach-Object {
        $path = ''
        try { $path = $_.Path } catch { }
        [pscustomobject]@{ Id = $_.Id; Path = $path }
    })
}

# what the person has to do when copies of the app are open, or '' when there are none
function Get-OpenCopiesText([string]$App, $Copies) {
    $list = @($Copies | Where-Object { $_ })
    if (-not $list.Count) { return '' }
    $who = ($list | ForEach-Object { "pid $($_.Id)" + $(if ($_.Path) { " at $($_.Path)" }) }) -join '; '
    $name = $App -replace '\.App$', ''
    "$name is open ($who). Close it from its icon by the clock, then run the check again"
}
