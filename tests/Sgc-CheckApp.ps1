# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Sgc-CheckApp.ps1 - the steps of tests\check.ps1 that start an app, publish it and pack it, for Windows PowerShell 5.1.
# check.ps1 dot-sources it after Sgc-CheckGate.ps1 and Sgc-CheckSteps.ps1; nothing here runs by itself. $App is the app's own
# tests\Sgc-CheckApp.json, which has to give the first seven names:
#   app       the project under src, and its program
#   runtime   the file that shows which .NET it runs on: coreclr.dll, or for a program in one file wpfgfx_cor3.dll beside it
#   layout    the files a publish must hold
#   helpers   the programs that run as administrator, which must refuse the check's made-up command line
#   prebuilt  the programs a publish takes in and git does not track, each beside a build.ps1, in the order they are built
#   pack      the folder of the pack tool
#   setup     the name of the setup program, with * for the version
#   dataFolder       the folder under Local AppData that the app keeps its files in. Its copies then run with a person's folders of
#                    their own. PuddleJumper.App gives none: its choices are in the registry, which no folder moves
#   notStartedHere   only Chappaai.App gives it, and has to: why this check never starts the app. The reason is printed on every
#                    run and kept in the pass stamp
# Each step prints with check.ps1's Say and ends in a PASS or FAIL line, also when a program cannot be started.

# A program that crashed can still look running: Windows' error reporting holds it open for a while. Windows' Application log says whether
# this program crashed since it was started (Application Error 1000 names its path; .NET Runtime 1026 names its file).
function Test-CrashedSince([string]$Path, [datetime]$Since) {
    $leaf = 'Application: ' + (Split-Path -Leaf $Path)
    $log = @{ LogName = 'Application'; ProviderName = @('Application Error', '.NET Runtime'); StartTime = $Since }
    @(Get-WinEvent -FilterHashtable $log -ErrorAction SilentlyContinue | Where-Object {
            ($_.Id -eq 1000 -and $_.Message.Contains($Path)) -or ($_.Id -eq 1026 -and $_.Message.Contains($leaf))
        }).Count -gt 0
}

# %APPDATA% moves only what an app looks for there. $OwnFolders moves the folders Windows names too, through %USERPROFILE%. That is
# not a documented promise, so Get-StartProblem has to ask Windows before an app is started this way
function Start-AppCopy([string]$Exe, [string[]]$Arguments, [string]$Data, [bool]$OwnFolders) {
    if ($OwnFolders) {
        $how = New-Object Diagnostics.ProcessStartInfo $Exe, ($Arguments -join ' ')
        $how.UseShellExecute = $false
        $how.CreateNoWindow = $true
        $how.EnvironmentVariables['USERPROFILE'] = $Data
        $how.EnvironmentVariables['APPDATA'] = "$Data\AppData\Roaming"
        $how.EnvironmentVariables['LOCALAPPDATA'] = "$Data\AppData\Local"
        try { return @{ Process = [Diagnostics.Process]::Start($how); Error = '' } }
        catch { return @{ Process = $null; Error = (Get-NotStartedText $Exe $_) } }
    }
    $saved = $env:APPDATA
    $env:APPDATA = $Data
    try { Start-Program $Exe $Arguments }
    finally { $env:APPDATA = $saved }
}

# waits until it is gone: the next step takes one that is still ending for a copy of the person's
function Stop-AppCopy($Process) {
    try {
        if (-not $Process.HasExited) { $Process.Kill() }
        $null = $Process.WaitForExit(10000)
    }
    catch { }   # it ended by itself meanwhile
}

$AskWindows = @'
$ErrorActionPreference = 'Stop'
$shell = Add-Type -PassThru -Namespace Check -Name Shell -MemberDefinition @"
[DllImport("shell32.dll")] public static extern int SHGetKnownFolderPath(
    [MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] out string path);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string type, IntPtr title);
"@
$lines = foreach ($id in 'F1B32785-6FBA-4FCF-9D55-7B8E7F157091', '3EB685DB-65F9-4CF6-A03A-E3EF65729F3D') {
    $path = ''
    if ($shell::SHGetKnownFolderPath([guid]$id, 0, [IntPtr]::Zero, [ref]$path) -ne 0) { throw 'Windows named no folder' }
    $path
}
$bar = $shell::FindWindowW('Shell_TrayWnd', [IntPtr]::Zero)
$lines += $(if ($bar -eq [IntPtr]::Zero) { 'none' } else { 'taskbar' })
[IO.File]::WriteAllLines((Join-Path $PSScriptRoot 'answer.txt'), [string[]]$lines)
'@

# what Windows tells a program started as the app will be: its Local and Roaming AppData, by the call .NET makes for them, and
# whether the person's taskbar is on its desktop. $null without a whole answer
function Read-StartPlace([string]$Data) {
    $ask = Join-Path $Data 'ask.ps1'
    $answer = Join-Path $Data 'answer.txt'
    [IO.File]::WriteAllText($ask, $AskWindows)
    $shell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
    $asked = Start-AppCopy $shell @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$ask`"") $Data $true
    if ($asked.Error) { return $null }
    $null = $asked.Process.WaitForExit(30000)
    Stop-AppCopy $asked.Process
    $lines = @(if (Test-Path -LiteralPath $answer) { [IO.File]::ReadAllLines($answer) })
    if ($lines.Count -ne 3) { return $null }
    @{ Local = $lines[0]; Roaming = $lines[1]; Taskbar = $lines[2] -ne 'none' }
}

# why an app must not be started with folders of its own in $Data, or ''
function Get-StartProblem([string]$Data, [string]$Name) {
    $place = Read-StartPlace $Data
    if (-not $place) { return "Windows did not say which folders $Name would use" }
    if ($place.Local -ne "$Data\AppData\Local" -or $place.Roaming -ne "$Data\AppData\Roaming") {
        return "Windows would give $Name the person's own folders"
    }
    if ($place.Taskbar) { return "$Name would show on the person's desktop. Run the check without -Visible" }
    ''
}

function Get-PersonFolders([string]$Folder) {
    $roaming = [Environment]::GetFolderPath('ApplicationData')
    Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) $Folder
    @((Join-Path $roaming $Folder), (Join-Path $roaming (Split-Path -Leaf $Folder))) | Select-Object -Unique
}

# where Windows keeps the paths of a person's folders. A program with a moved profile could leave its own paths there
$KeptKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders'
function Get-KeptFolders {
    $kept = Get-ItemProperty -LiteralPath $KeptKey
    "$($kept.AppData)|$($kept.'Local AppData')"
}

# the person's own files as they are now, by number and newest write. To compare, never to print
function Get-PersonState([string]$Folder) {
    $state = foreach ($at in @(Get-PersonFolders $Folder)) {
        try {
            $all = @(if (Test-Path -LiteralPath $at) {
                    Get-Item -LiteralPath $at -Force -ErrorAction Stop
                    Get-ChildItem -LiteralPath $at -Recurse -Force -ErrorAction Stop
                })
            "$($all.Count) $(($all | Measure-Object LastWriteTimeUtc -Maximum).Maximum.Ticks)"
        }
        catch { 'not read ' + [guid]::NewGuid() }   # equal to no other
    }
    $state -join '|'
}

# what is wrong with an app that should be up, or ''. $Runtime is a file .NET loads into it: without it, only Windows'
# "install .NET" box may be up
function Get-StayProblem($Process, [string]$Exe, [datetime]$Since, [string]$Runtime, [string]$Beside) {
    if ($Process.HasExited) { return 'it ended within 6 s (exit code 0x{0:X})' -f $Process.ExitCode }
    if (Test-CrashedSince $Exe $Since) { return "it crashed (Windows' Application log)" }
    $loaded = ''
    try {
        $Process.Refresh()
        $loaded = [string]@($Process.Modules | Where-Object { $_.ModuleName -eq $Runtime } | ForEach-Object { $_.FileName })[0]
    }
    catch { }   # not readable is not loaded
    if (-not $loaded) { return ".NET did not start in it ($Runtime is not loaded)" }
    if ($Beside -and [IO.Path]::GetDirectoryName($loaded) -ne [IO.Path]::GetFullPath($Beside).TrimEnd('\', '/')) {
        return "it is not on the .NET beside it ($loaded)"
    }
    ''
}

# The app stays up for 6 seconds. With $Beside it has to run on the .NET in that folder; without it, a second copy has to exit by itself.
# A second copy brings the first one forward, so nothing is started while the person has the app open.
# With $Folder both run with folders of their own, and the person's files in $Folder have to stay as they were.
function Test-AppStaysUp([string]$What, [string]$Exe, [string[]]$Arguments, [string]$Runtime, [string]$Beside, [string]$Folder) {
    $data = Join-Path ([IO.Path]::GetTempPath()) ('sgc-check-data-' + [guid]::NewGuid().ToString('N'))
    try {
        New-Item -ItemType Directory -Force -Path "$data\AppData\Local", "$data\AppData\Roaming" | Out-Null
        $kept = Get-KeptFolders
        $files = if ($Folder) { Get-PersonState $Folder }
        $why = Get-NotRunText ([IO.Path]::GetFileNameWithoutExtension($Exe)) $data $Folder
        if ($why) {
            $script:NotRun = $why
            Skip "smoke $What`: not run: $why"
        }
        else {
            Test-AppRuns $What $Exe $Arguments $Runtime $Beside $data ([bool]$Folder)
            if ($Folder) { Test-FilesKept $What $Folder $data $files }
        }
        if ($Folder -and $kept -cne (Get-KeptFolders)) {
            Say $false "smoke $What`: the person's folders changed in the registry ($KeptKey)"
        }
    }
    finally { Remove-Item -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue }
}

# why the app must not be started now, or ''
function Get-NotRunText([string]$Name, [string]$Data, [string]$Folder) {
    $why = Get-OpenCopiesText $Name @(Get-OtherCopiesRunning $Name)
    if ($why -or -not $Folder) { return $why }
    $why = Get-StartProblem $Data ($Name -replace '\.App$', '')
    if ($why) { return $why }
    # Windows takes seconds to answer, in which the person may have opened it
    Get-OpenCopiesText $Name @(Get-OtherCopiesRunning $Name)
}

function Test-FilesKept([string]$What, [string]$Folder, [string]$Data, [string]$Before) {
    $own = (Join-Path "$Data\AppData\Local" $Folder), (Join-Path "$Data\AppData\Roaming" (Split-Path -Leaf $Folder))
    $used = @($own | Where-Object { Test-Path -LiteralPath $_ -PathType Container }).Count -gt 0
    Say $used "smoke $What`: it $(if ($used) { 'kept' } else { 'did not keep' }) its files in the check's folder"
    $same = $Before -ceq (Get-PersonState $Folder)
    Say $same "smoke $What`: the person's own files $(if ($same) { 'are as they were' } else { 'changed while it ran' })"
}

function Test-AppRuns([string]$What, [string]$Exe, [string[]]$Arguments, [string]$Runtime, [string]$Beside, [string]$Data, [bool]$Own) {
    $started = Get-Date
    $first = Start-AppCopy $Exe $Arguments $Data $Own
    try {
        if ($first.Error) { Say $false "smoke $What`: $($first.Error)"; return }
        Start-Sleep -Seconds 6
        $why = Get-StayProblem $first.Process $Exe $started $Runtime $Beside
        $good = 'still running after 6 s' + $(if ($Beside) { ', on the .NET beside it' })
        Say (-not $why) "smoke $What`: $(if ($why) { $why } else { $good })"
        if (-not $why -and -not $Beside) { Test-SecondCopyExits $What $Exe $Arguments $Data $Own }
    }
    finally { if ($first.Process) { Stop-AppCopy $first.Process } }
}

function Test-SecondCopyExits([string]$What, [string]$Exe, [string[]]$Arguments, [string]$Data, [bool]$Own) {
    $second = Start-AppCopy $Exe $Arguments $Data $Own
    if ($second.Error) { Say $false "smoke $What`: a second copy: $($second.Error)"; return }
    $null = $second.Process.WaitForExit(5000)
    Say $second.Process.HasExited "smoke $What`: a second copy exits by itself"
    Stop-AppCopy $second.Process
}

# the app the solution's Release build made and the tests tested
function Test-BuiltApp($App, [string]$Repo, [string]$Dotnet) {
    $name = $App.app
    if ($App.notStartedHere) { Skip "smoke $name`: not started here: $($App.notStartedHere)"; return }
    $exe = Join-Path $Repo "src\$name\bin\Release\net11.0-windows\$name.exe"
    if (-not (Test-Path -LiteralPath $exe)) { Say $false "smoke $name`: no exe at $exe (build first)"; return }
    # a user-level SDK's runtime is not where the program looks on its own
    $saved = $env:DOTNET_ROOT
    $env:DOTNET_ROOT = Split-Path -Parent $Dotnet
    try { Test-AppStaysUp $name $exe @() 'coreclr.dll' '' $App.dataFolder }
    finally { $env:DOTNET_ROOT = $saved }
}

# no .NET where the environment says ($NoDotnet): the helper must still run its own code, alone and through the launcher, and
# refuse the command line (2; the launcher's own failure is 3), which it reads before it looks at or changes anything
function Test-PublishedHelperRefuses([string]$Helper, [string]$NoDotnet) {
    $what = "published $(Split-Path -Leaf $Helper) with a made-up DOTNET_ROOT"
    $saved = $env:DOTNET_ROOT
    $env:DOTNET_ROOT = $NoDotnet
    try {
        $s = Start-Program $Helper @('--pipe', 'check', '--op', 'check') -Hidden
        if ($s.Error) { Say $false "$what`: $($s.Error)"; return }
        $h = $s.Process
        $done = $h.WaitForExit(30000)
        if (-not $done) { Stop-AppCopy $h }
        $said = if ($done) { "exit code $($h.ExitCode) (2 is right: the helper refused)" } else { 'did not end' }
        Say ($done -and $h.ExitCode -eq 2) "$what`: $said"
    }
    finally { $env:DOTNET_ROOT = $saved }
}

# builds the prebuilt programs a publish takes in where they are missing, in the order the app names them. They are not tracked,
# and each build script checks its own pinned SHA256SUMS. Each is in the repository or in the library it pins
function Initialize-Prebuilt($App, [string]$Repo, [string]$WindowsPs) {
    foreach ($program in $App.prebuilt) {
        $folder, $file = (Split-Path -Parent $program), (Split-Path -Leaf $program)
        $at = @($folder, "lib\sgc-shared\$folder") | ForEach-Object { Join-Path $Repo $_ } |
            Where-Object { Test-Path -LiteralPath (Join-Path $_ 'build.ps1') } | Select-Object -First 1
        if (-not $at) { Say $false "built $program`: no build.ps1 for it, here or in lib\sgc-shared"; continue }
        if (Test-Path -LiteralPath (Join-Path $at $file)) { continue }
        $said = @(Invoke-Program $WindowsPs @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $at 'build.ps1')))
        $made = $LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath (Join-Path $at $file))
        Say $made "built $program (it was missing)$(if (-not $made) { ': ' + (($said | Select-Object -Last 3) -join ' | ') })"
    }
}

# publishes the app as an installer takes it. Returns '' when it was made, else why not
function Invoke-AppPublish($App, [string]$Repo, [string]$Dotnet, [string]$Work, [string]$Out) {
    # in MSBuild an apostrophe in these paths would end a text, and a % begin a letter's number
    $Work, $Out = $Work, $Out | ForEach-Object { $_.Replace('%', '%25').Replace("'", '%27') }
    $said = @(Invoke-Program $Dotnet @('publish', (Join-Path $Repo "src\$($App.app)"), '-c', 'Release', '-p:ReleasePublish=true',
            '-p:UseArtifactsOutput=true', "-p:ArtifactsPath=$Work\artifacts", '-o', $Out,
            '--nologo', '--disable-build-servers', '-v:minimal'))
    $code = $LASTEXITCODE
    if ($code -eq 0) { return '' }
    [string](@($said | Where-Object { $_ -match " error |$NotStarted" }) + "it ended with exit code $code" | Select-Object -First 1)
}

function New-CheckFolder([string]$Path) {
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Recurse -Force }
    $Path
}

# publishes the app and runs what was published
function Test-PublishedApp($App, [string]$Repo, [string]$Dotnet) {
    $tmp = New-CheckFolder (Join-Path $Repo '.publish-check')
    $out = Join-Path $tmp 'out'
    try {
        $why = Invoke-AppPublish $App $Repo $Dotnet $tmp $out
        Say (-not $why) "publish: $(if ($why) { $why } else { 'made' })"
        if ($why) { return }
        $missing = @($App.layout | Where-Object { -not (Test-Path -LiteralPath (Join-Path $out $_) -PathType Leaf) })
        $said = "the $(@($App.layout).Count) files it must hold are there"
        if ($missing.Count) { $said = 'missing ' + ($missing -join ', ') }
        Say (-not $missing.Count) "publish layout: $said"
        $size = (Get-ChildItem -LiteralPath $out -Recurse -File | Measure-Object Length -Sum).Sum
        Say $true "publish size: $([math]::Round($size / 1MB)) MB on disk"
        $exe = "$($App.app).exe"
        if ($App.notStartedHere) { Skip "smoke published $($App.app): not started here: $($App.notStartedHere)" }
        elseif ($missing -notcontains $exe) {
            Test-AppStaysUp "published $($App.app) --tray" (Join-Path $out $exe) @('--tray') $App.runtime $out $App.dataFolder
        }
        foreach ($helper in @($App.helpers | Where-Object { $missing -notcontains $_ })) {
            Test-PublishedHelperRefuses (Join-Path $out $helper) (Join-Path $tmp 'no-dotnet-here')
        }
    }
    finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

# builds the setup program with the app's pack tool, which reads it back. Nothing is installed
function Test-PackedApp($App, [string]$Repo, [string]$Dotnet) {
    $tmp = New-CheckFolder (Join-Path $Repo '.pack-check')
    try {
        $why = Invoke-AppPublish $App $Repo $Dotnet $tmp "$tmp\publish"
        Say (-not $why) "publish for the installer: $(if ($why) { $why } else { 'made' })"
        if ($why) { return }
        $said = @(Invoke-Program $Dotnet @('run', '-c', 'Release', '--project', (Join-Path $Repo $App.pack), '--', 'pack',
                '--publish', "$tmp\publish", '--out', "$tmp\releases", '--work', "$tmp\work"))
        $code = $LASTEXITCODE
        $good = @($said | Where-Object { $_ -match 'The release is as the design needs' })
        $packed = $code -eq 0 -and $good.Count
        $bad = @($said | Where-Object { $_ -match "^(Problem|Not packed)| error |$NotStarted" }) + "it ended with exit code $code"
        Say $packed "pack and read back: $(if ($packed) { $good[0] } else { ($bad | Select-Object -First 3) -join ' | ' })"
        if (-not $packed) { return }
        $files = @(Get-ChildItem -LiteralPath "$tmp\releases" -File -ErrorAction SilentlyContinue)
        $setup = $files | Where-Object { $_.Name -like $App.setup } | Select-Object -First 1   # the version is in the name
        $what = if (-not $setup) { "no $($App.setup)" }
        elseif ($files.Count -ne 1) { "$($files.Count) files in the release folder, where only $($setup.Name) belongs" }
        else { "$($setup.Name), $([math]::Round($setup.Length / 1MB, 1)) MB, the only file in the release folder" }
        Say ($setup -and $files.Count -eq 1) "installer: $what"
    }
    finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
