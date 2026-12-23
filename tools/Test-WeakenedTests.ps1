# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Refuses a commit that takes tests away without saying so (sgc-labs/sgc-shared#185, #186, #187). The full check (tests\check.ps1) runs it over the commits
# not on origin/main yet, and GitHub's Build over those of the push or pull request it was started for. For Windows PowerShell 5.1 and PowerShell 7.
#
# It stops (exit code 1) when
# - a commit leaves a test file with fewer cases than before it: a test counts as one, or as its InlineData rows. The sources are read with comments left
#   out, so a row lost in a comment is lost. Go files are counted by their tests, PowerShell and Python ones by their asserts and tests.
#   C# counts only in a test project: a file moved where nothing builds it is lost. A merge made by hand must hold every test that both sides have or one side added.
#   Not a loss: a test that the same commit puts into another file, rows that became a data list; and, always listed, what another commit of the same push
#   puts back or an earlier one had added;
# - a Skip = "..." names no issue, or a warning is switched off with no reason beside it (every tracked C# file is read for these).
# A loss that is meant is said in the message of that same commit, one line a file, and shown in every report. The line ends with what tests it now, or why
# nothing has to (sgc-labs/sgc-shared#266):
#   Tests-Removed: sgc-labs/sgc-shared#123 SomeTests.cs -4 now: OtherTests.cs
#   Tests-Removed: sgc-labs/sgc-shared#123 SomeTests.cs -4 none: the button is gone
# The issue, the file and the number must all be there and match. A file after now: (more than one with commas between) is in that same commit and holds a test
# that is not skipped (a skip decided as it runs is not seen); whether it is good enough is for a reader. There is no switch.
#
# It lists, and never stops for: changed files that say what is checked; tests whose name went, or that have fewer rows or asserts, where the file has as many
# cases as before; tests that may skip themselves; a test attribute in a comment; code put under another #if. A test made weaker with as many cases as before is
# only in that list, or not even there: a reader has to look.
#
# -Counts: the "dotnet:" line of the check now ending. The real totals are then compared with those of the newest earlier commit that has a pass stamp
# (-Stamps, the folder they are in): a project whose total fell by more than its sources did stops the check too, and so do skips that rose, unless its tests
# that may skip themselves (no administrator rights, one screen) can account for all of them: those are listed.
# That sees what the sources do not show: a data list cut short, a class left out of the build. Said on purpose with the project's name:
#   Tests-Removed: sgc-labs/sgc-shared#123 Sgc.Core.Tests -4 none: the list was cut to the values in use
#   Tests-Skipped: sgc-labs/sgc-shared#123 Sgc.Core.Tests +2
# -Summary adds the report to a file as Markdown (GitHub's job summary).
[CmdletBinding()]
param([string]$Repo = '', [string]$Base = 'origin/main', [string]$Head = 'HEAD', [string]$Counts = '', [string]$Stamps = '', [string]$Summary = '')
$ErrorActionPreference = 'Stop'
$Repo = if ($Repo) { $PSCmdlet.GetUnresolvedProviderPathFromPSPath($Repo) } else { (Get-Location -PSProvider FileSystem).ProviderPath }
if (-not ('Sgc.Checks.TestSource' -as [type])) { Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SgcTestSource.cs'))) }

$stops = New-Object 'System.Collections.Generic.List[string]'
$said = New-Object 'System.Collections.Generic.List[string]'
$look = New-Object 'System.Collections.Generic.List[string]'
$checks = New-Object System.Collections.Specialized.OrderedDictionary ([StringComparer]::Ordinal)   # a changed file that says what is checked -> the commits

# git by its full path: a bare name is looked for in the current folder first
$gitExe = (Get-Command git -CommandType Application -TotalCount 1).Source
# git's answer as NUL-separated fields; a git that fails ends the check
function Get-GitFields([string[]]$GitArgs) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo $gitExe, (($GitArgs | ForEach-Object { '"' + $_ + '"' }) -join ' ')
    $psi.WorkingDirectory = $Repo; $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding $false
    $p = [Diagnostics.Process]::Start($psi)
    $err = $p.StandardError.ReadToEndAsync(); $text = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
    if ($p.ExitCode) { throw "git $($GitArgs[0]) failed: $($err.Result.Trim())" }
    @($text.Split([char]0) | ForEach-Object { $_.TrimStart("`n") } | Where-Object { $_ })
}

$checkFiles = '(^|/)(\.githooks/|\.github/workflows/|\.claude/|check-parts\.json$|global\.json$|\.editorconfig$|\.gitignore$)|\.(csproj|props|targets|user|rsp|runsettings|globalconfig|sln)$|(^|/)xunit\.runner\.json$|(^|/)tests?/[^/]+\.(ps1|json)$|^(lib/sgc-shared/)?tools/(Test-|SgcAudit|SgcTestSource|Invoke-[^/]*Audit)'
# the library's scripts that an app's check runs in place, as the library names them; not the library's tests of them, which no app runs
$libraryChecks = '^(tests/[^/]+\.ps1|tools/(Test-|Sync-AppFiles|SgcAudit|SgcTestSource|Invoke-[^/]*Audit)[^/]*)$'; $libraryOwn = '^tests/([^/]+\.Tests|Test-[^/]+)\.ps1$'
function New-Names { , (New-Object 'System.Collections.Generic.Dictionary[string,object]' ([StringComparer]::Ordinal)) }   # not @{}: its keys ignore capitals

# the files of a commit, path -> git's id of the text (no links, no submodules), its projects, folder -> @{ Name; Test }, and the library's commit it pins
$trees = New-Names; $texts = New-Names
function Get-Tree([string]$Commit) {
    if (-not $script:trees.ContainsKey($Commit)) {
        $files = New-Names; $projects = New-Names; $library = ''
        foreach ($l in @(Get-GitFields @('ls-tree', '-r', '-z', $Commit))) { if ($l -match '^100\d+ blob ([0-9a-f]+)\t([\s\S]+)$') { $files[$Matches[2]] = $Matches[1] } elseif ($l -cmatch '^160000 commit ([0-9a-f]+)\tlib/sgc-shared$') { $library = $Matches[1] } }
        foreach ($f in $files.Keys) {
            if ($f -notmatch '^((?:.*/)?)([^/]+)\.csproj$') { continue }
            $dir = $Matches[1]; $name = $Matches[2]; $id = $files[$f]
            if (-not $script:texts.ContainsKey($id)) {
                $x = $script:git.Text($id)
                $script:texts[$id] = @{
                    Test = $x -match '(?i)Include\s*=\s*["'']\s*Microsoft\.NET\.Test\.Sdk\s*["'']|<IsTestProject>\s*true' -and $x -notmatch '(?i)<IsTestProject>\s*false'
                    Dll = if ($x -match '<AssemblyName>\s*([^<$]+?)\s*</AssemblyName>') { $Matches[1] }   # what the test run calls it
                }
            }
            $x = $script:texts[$id]
            if (-not $projects.ContainsKey($dir) -or ($x.Test -and -not $projects[$dir].Test)) { $projects[$dir] = @{ Name = $(if ($x.Dll) { $x.Dll } else { $name }); Test = $x.Test } }
        }
        $script:trees[$Commit] = @{ Files = $files; Projects = $projects; Library = $library }
    }
    $script:trees[$Commit]
}
# the test project a file is built in: that of the nearest folder above it with a project file, when that is a test project; else ''
function Get-ProjectOf([string]$Commit, [string]$Path) {
    $projects = (Get-Tree $Commit).Projects; $dir = $Path
    while ($dir) {
        $dir = $dir.TrimEnd('/'); $dir = $dir.Substring(0, $dir.LastIndexOf('/') + 1)
        if ($projects.ContainsKey($dir)) { return $(if ($projects[$dir].Test) { $projects[$dir].Name } else { '' }) }
    }
    ''
}

# what was read of one file; $null when the commit has none there. For C# and Go each test, for PowerShell and Python each assert or test, by its words
$read = New-Names
function Read-Tests([string]$Commit, [string]$Path) {
    if (-not $Path) { return $null }
    $files = (Get-Tree $Commit).Files; if (-not $files.ContainsKey($Path)) { return $null }
    $kind = [IO.Path]::GetExtension($Path).ToLowerInvariant(); $key = $files[$Path] + $kind
    if (-not $script:read.ContainsKey($key)) {
        $text = $script:git.Text($files[$Path])
        $script:read[$key] = if ($kind -eq '.cs') { try { [Sgc.Checks.TestSource]::Read($text) } catch { throw "could not read the tests of $Path in $(Get-Short $Commit): $($_.Exception.InnerException.Message)" } }
        else {
            $f = New-Object Sgc.Checks.TestFile
            $names = switch ($kind) {
                '.ps1' {
                    $none = $null
                    $calls = @([Management.Automation.Language.Parser]::ParseInput($text, [ref]$none, [ref]$none).FindAll({ param($a) $a -is [Management.Automation.Language.CommandAst] -and $a.GetCommandName() -match '^(Assert\w*|It|Should)$' }, $true))
                    # -Skip and -Pending as It's own switches, wherever they stand; one with a condition (-Skip:$x) only may skip
                    $off = @($calls | Where-Object { $_.GetCommandName() -eq 'It' } | ForEach-Object { , @($_.CommandElements | Where-Object { $_ -is [Management.Automation.Language.CommandParameterAst] -and $_.ParameterName -match '^(Skip|Pending)$' }) } | Where-Object { $_.Count })
                    $f.SkipCalls = $off.Count
                    $f.SkippedIts = @($off | Where-Object { @($_ | Where-Object { -not $_.Argument -or $_.Argument.Extent.Text -eq '$true' }).Count }).Count
                    # an It by its name, a Should by what it is said of, an assert by all of it
                    foreach ($c in $calls) { switch ($c.GetCommandName()) { 'It' { 'It ' + $(if ($c.CommandElements.Count -gt 1) { $c.CommandElements[1].Extent.Text }) } 'Should' { $c.Parent.Extent.Text } default { $c.Extent.Text } } }
                }
                '.go' { $f.SkipCalls = [regex]::Matches($text, '\bt\.Skip(Now|f)?\(').Count; [regex]::Matches($text, '(?m)^func ((?:Test|Fuzz)\w*)\(') | ForEach-Object { $_.Groups[1].Value } }
                '.py' { $f.SkipCalls = [regex]::Matches($text, '(?m)^\s*@.*\bskip|\bskipTest\(').Count; [regex]::Matches($text, '(?m)^\s*((?:async\s+)?def test_\w+|(?:check\(|assert\b).*)') | ForEach-Object { $_.Groups[1].Value } }
            }
            foreach ($n in $names) { $t = New-Object Sgc.Checks.TestEntry; $t.Name = ($n -replace '\s+', ' ').Trim(); $t.Attribute = 'Fact'; $t.Cases = 1; $f.Tests.Add($t) }
            $f
        }
    }
    $script:read[$key]
}
function Test-IsSource([string]$Path) { $Path -match '\.cs$|(^|/)tests/.*\.ps1$|\.[Tt]ests\.ps1$|_test\.go$|(^|/)test_\w+\.py$' }
# the tests of a file in a commit, name -> entry; a second method of one name gets a number. C# in no test project is never run, so it holds none
function Get-Table([string]$Commit, [string]$Path) {
    $h = New-Object System.Collections.Specialized.OrderedDictionary ([StringComparer]::Ordinal)
    if ($Commit -and $Path -and (Test-IsSource $Path) -and ($Path -notmatch '\.cs$' -or (Get-ProjectOf $Commit $Path))) {
        $f = Read-Tests $Commit $Path
        if ($f) { foreach ($t in $f.Tests) { $k = $t.Key; $i = 2; while ($h.Contains($k)) { $k = "$($t.Key)~$i"; $i++ }; $h.Add($k, $t) } }
    }
    , $h
}
function Get-Short([string]$Id) { $Id.Substring(0, 7) }
function Get-Cut([string]$Name) { if ($Name.Length -gt 70) { $Name.Substring(0, 70) + '...' } else { $Name } }

# how many cases a commit holds of each test name, one kind of file at a time: only asked when a test seems lost
$held = New-Names
function Get-Held([string]$Commit, [string]$Kind) {
    $key = "$Commit $Kind"
    if (-not $script:held.ContainsKey($key)) {
        $h = New-Names
        foreach ($p in @((Get-Tree $Commit).Files.Keys)) {
            if ([IO.Path]::GetExtension($p) -ne $Kind) { continue }
            foreach ($t in (Get-Table $Commit $p).Values) { if (-not $h.ContainsKey($t.Name)) { $h[$t.Name] = 0 }; $h[$t.Name] += $t.Cases + 1000 * $t.Lists }
        }
        $script:held[$key] = $h
    }
    , $script:held[$key]
}
# whether the tip has as many cases of this name as there should be: another commit of the push puts it back, in this file or another. What it brings back is
# then nothing new ($owed). Whoever asks lists what it let go
$owed = New-Names
function Test-PutBack([string]$Tip, [string]$Kind, [string]$Name, [int]$Should, [int]$Cases) {
    $is = Get-Held $Tip $Kind
    if (-not $is.ContainsKey($Name) -or $is[$Name] -lt $Should) { return $false }
    $key = "$Kind $Name"; if (-not $script:owed.ContainsKey($key)) { $script:owed[$key] = 0 }
    $script:owed[$key] += $Cases
    $true
}
# the part of these cases that is new, once what is owed is taken off
function Get-Fresh([string]$Kind, [string]$Name, [int]$Cases) {
    $key = "$Kind $Name"
    if ($Cases -le 0 -or -not $script:owed.ContainsKey($key)) { return [Math]::Max(0, $Cases) }
    $back = [Math]::Min($Cases, $script:owed[$key]); $script:owed[$key] -= $back; $Cases - $back
}
# what earlier commits of this push left in a file over and above what they took: when that goes again, nothing that was there before the push is lost by it.
# file -> @{ Left = how many; Names = name -> cases }. A name is taken from its own file, or from another it was copied to, and never when the tip has fewer of
# it than the push began with. Whoever asks lists what it let go
$spare = New-Names
function Add-Spare([string]$Path, $Fresh, [int]$Over) {
    if ($Over -le 0) { return }
    if (-not $script:spare.ContainsKey($Path)) { $script:spare[$Path] = @{ Left = 0; Names = (New-Names) } }
    $s = $script:spare[$Path]; $s.Left += $Over
    foreach ($f in $Fresh) { if ($f[1] -gt 0) { if (-not $s.Names.ContainsKey($f[0])) { $s.Names[$f[0]] = 0 }; $s.Names[$f[0]] += $f[1] } }
}
function Test-Spare([string]$Tip, [string]$Path, [string]$Name, [int]$Cases) {
    $kind = [IO.Path]::GetExtension($Path); $was = if ($script:from) { Get-Held $script:from $kind }; $is = Get-Held $Tip $kind
    if ($was -and $was.ContainsKey($Name) -and (-not $is.ContainsKey($Name) -or $is[$Name] -lt $was[$Name])) { return $false }
    foreach ($f in @($Path) + @($script:spare.Keys | Where-Object { $_ -cne $Path -and [IO.Path]::GetExtension($_) -eq $kind })) {
        $s = if ($script:spare.ContainsKey($f)) { $script:spare[$f] }
        if (-not $s -or $s.Left -lt $Cases -or -not $s.Names.ContainsKey($Name) -or $s.Names[$Name] -lt $Cases) { continue }
        $s.Left -= $Cases; $s.Names[$Name] -= $Cases; return $true
    }
    $false
}

# what is wrong with the files named after now:, or ''. Each is in this commit, by its path or by a name no other file there has, and holds a test that is
# not skipped. $Found gets their paths
function Get-NowFault([string]$Id, [string]$Text, $Found) {
    $files = (Get-Tree $Id).Files
    foreach ($n in @($Text.Split(',') | ForEach-Object { $_.Trim() })) {
        if (-not $n) { return 'has a comma after now: with no file on one side of it' }
        $at = @(if ($files.ContainsKey($n)) { $n } else { $files.Keys | Where-Object { $_.Split('/')[-1] -ceq $n } })
        if (-not $at.Count) { return "says $n tests it now, and that commit has no such file" }
        if ($at.Count -gt 1) { return "says $n tests it now, and that commit has $($at.Count) files of that name: write the path" }
        $runs = @((Get-Table $Id $at[0]).Values | Where-Object { -not $_.Skips.Count })
        if ($at[0] -match '\.ps1$') {   # there a skip is on the It, and is only counted
            $its = @($runs | Where-Object { $_.Name.StartsWith('It ') }).Count
            if ($its -and (Read-Tests $Id $at[0]).SkippedIts -ge $its) { $runs = @() }
        }
        if (-not $runs.Count) { return "says $n tests it now, and it holds no test that runs" }
        if (-not $Found.Contains($at[0])) { [void]$Found.Add($at[0]) }
    }
    ''
}
# the lines that say a loss is meant, in one commit's message
function Read-SaidLines([string]$Message, [string]$Id) {
    foreach ($l in ($Message -split "`r?`n")) {
        $l = $l.TrimEnd()
        if ($l -notmatch '^Tests-(Removed|Skipped)\b') { continue }
        $short = Get-Short $Id; $end = ''
        if ($l -cmatch '^(Tests-(Removed|Skipped): ((?:[\w.-]+/[\w.-]+)?#[1-9]\d*) (\S.*?) ([+-])([1-9]\d{0,5}))(?: (now|none): (\S.*))?$' -and ($Matches[5] -eq '-') -eq ($Matches[2] -ceq 'Removed') -and -not ($Matches[2] -ceq 'Skipped' -and $Matches[7])) {
            $m = $Matches; $found = New-Object 'System.Collections.Generic.List[string]'
            if ($m[2] -ceq 'Removed') {
                if (-not $m[7]) { $script:stops.Add("${short}: this line cannot be read: '$l'. It does not say what tests it now, or why nothing has to. End it like one of these: $($m[1]) now: OtherTests.cs, or $($m[1]) none: the button is gone") }
                elseif ($m[7] -ceq 'now') {
                    $fault = Get-NowFault $Id $m[8] $found
                    if ($fault) { $script:stops.Add("$short $fault. Name a test file of that commit, or end the line with none: and the reason: correct the line or take it out") }
                    if ($found.Count) { $end = ". Now: $($found -join ', ')" }
                }
                else {
                    if (@($m[8] -split '\s+' -match '\p{L}').Count -lt 2) { $script:stops.Add("${short}: this line cannot be read: '$l'. Say in a few words why nothing has to test it now, like: none: the button is gone") }
                    $end = ". None: $($m[8])"
                }
            }
            @{ What = $m[2]; Issue = $m[3]; Name = $m[4]; Number = [int]$m[6]; End = $end; Used = $false; Commit = $Id }
        }
        else { $script:stops.Add("${short}: this line cannot be read: '$l'. It is: Tests-Removed: owner/repository#123 SomeTests.cs -4 now: OtherTests.cs, or with none: and the reason at its end") }
    }
}
$allSaid = New-Object 'System.Collections.Generic.List[object]'
function Format-Cases([int]$N) { if ($N -eq 1) { '1 case' } else { "$N cases" } }

# the files a commit changed against one parent (or against nothing): @(path before, path after), '' where it is not there
function Get-Changes([string]$Parent, [string]$Id) {
    $f = if ($Parent) { @(Get-GitFields @('diff-tree', '-r', '-M', '--name-status', '-z', $Parent, $Id)) } else { @(Get-GitFields @('diff-tree', '-r', '--root', '--name-status', '--no-commit-id', '-z', $Id)) }
    for ($i = 0; $i -lt $f.Count;) {
        if ($f[$i] -cmatch '^R') { , @($f[$i + 1], $f[$i + 2]); $i += 3 }
        else { , @($(if ($f[$i] -cne 'A') { $f[$i + 1] } else { '' }), $(if ($f[$i] -cne 'D') { $f[$i + 1] } else { '' })); $i += 2 }
    }
}

# the message's line for this loss, if it has one: the file (its path, or its name where no other changed file has it) and the number
function Find-Said($Lines, [string]$Path, [bool]$Alone, [int]$Fall) {
    @($Lines | Where-Object { $_.What -ceq 'Removed' -and -not $_.Used -and $_.Number -eq $Fall -and ($_.Name -ceq $Path -or ($Alone -and $_.Name -ceq $Path.Split('/')[-1])) }) | Select-Object -First 1
}
function Add-Loss([string]$Short, $Lines, [string]$Path, [bool]$Alone, [int]$Fall, [string[]]$Lost) {
    $names = (@($Lost | Select-Object -First 5) -join '; ') + $(if ($Lost.Count -gt 5) { "; and $($Lost.Count - 5) more" })
    $names = $names.Replace('). None: ', ') None: ')   # the audit's list cuts a row at the reason, which starts so
    $line = Find-Said $Lines $Path $Alone $Fall
    if ($line) { $line.Used = $true; $script:said.Add("$Short $($line.Issue): $(Format-Cases $Fall) fewer in $Path ($names)$($line.End)") }
    else { $script:stops.Add("$Short takes $(Format-Cases $Fall) out of $Path ($names). Put them back, or say why in that commit's message: Tests-Removed: owner/repository#123 $(if ($Alone) { $Path.Split('/')[-1] } else { $Path }) -$Fall now: OtherTests.cs (what tests it now), or in its place none: and why nothing has to") }
}

# A merge, by the names of the tests in the whole commit, so a file that one side moved or renamed is no loss. Where git makes the same merge by itself nobody
# took anything away, so a loss is only listed (a project file gone on one side, a new test on the other). Of each name it must hold what the side that changed it since they parted has. Where both changed it, the
# larger number when both added, else the smaller, and a number under what the two changes come to is listed
function Compare-Merge([string]$Id, [string[]]$Parents, $Lines, [string]$Tip) {
    $short = Get-Short $Id; $look = $script:look; $clean = $false
    if ($Parents.Count -eq 2) {
        try { $own = (@(Get-GitFields (@('merge-tree', '--write-tree', '--no-messages') + $Parents))[0] -split "`n")[0].Trim() } catch { $own = '' }   # a conflict, or a git too old
        $clean = $own -and $own -ceq @(Get-GitFields @('rev-parse', "$Id^{tree}"))[0].Trim()
    }
    try { $forks = @((Get-GitFields (@('merge-base', $(if ($Parents.Count -gt 2) { '--octopus' } else { '--all' })) + $Parents)) -split "`n" | Where-Object { $_ }) } catch { $forks = @() }   # none in common
    $files = (Get-Tree $Id).Files; $sides = @(foreach ($q in $Parents) { , (Get-Tree $q).Files })
    foreach ($f in @($files.Keys)) {
        if (@($sides | Where-Object { $_.ContainsKey($f) -and $_[$f] -ceq $files[$f] }).Count) { continue }
        if ($f -match $script:checkFiles) { Add-CheckFile $f $short }
        if ($clean -or -not (Test-IsSource $f)) { continue }
        # written by hand in the merge: what is weaker in it than on every side
        $is = Read-Tests $Id $f; $was = @(foreach ($q in $Parents) { if ((Get-Tree $q).Files.ContainsKey($f)) { Read-Tests $q $f } })
        if ($is) {
            if ($is.SkipCalls -gt [int]($was | ForEach-Object { $_.SkipCalls } | Measure-Object -Maximum).Maximum) { $look.Add("$short a test may now skip itself: $f") }
            if ($is.Commented.Count -gt [int]($was | ForEach-Object { $_.Commented.Count } | Measure-Object -Maximum).Maximum) { $look.Add("$short a test attribute is inside a comment: $f, line $($is.Commented -join ', ')") }
            if ($is.Suppressions -gt [int]($was | ForEach-Object { $_.Suppressions } | Measure-Object -Maximum).Maximum) { $look.Add("$short switches a warning off: $f") }
            if (@($is.Conditions | Where-Object { $one = $_; -not @($was | Where-Object { $_.Conditions.Contains($one) }).Count }).Count) { $look.Add("$short puts part of a test file under another #if: $f") }
        }
        $now = Get-Table $Id $f; $then = @(foreach ($q in $Parents) { if ((Get-Tree $q).Files.ContainsKey($f)) { , (Get-Table $q $f) } })
        foreach ($k in $now.Keys) {
            $n = $now[$k]; $o = @(foreach ($h in $then) { if ($h.Contains($k)) { $h[$k] } })
            if (-not $o.Count) { if ($n.MaySkip) { $look.Add("$short may skip itself: $f $($n.Name) [$($n.Attribute)]") }; if ($n.Skips.Count) { $look.Add("$short is skipped: $f $($n.Name)") }; continue }
            $most = ($o | ForEach-Object { $_.Asserts } | Measure-Object -Maximum).Maximum
            if ($n.Asserts -lt $most) { $look.Add("$short fewer asserts: $f $($n.Name), $most to $($n.Asserts)") }
            if ($n.MaySkip -and -not @($o | Where-Object { $_.Attribute -ceq $n.Attribute }).Count) { $look.Add("$short may now skip itself: $f $($n.Name) [$($n.Attribute)]") }
            if ($n.Skips.Count -gt ($o | ForEach-Object { $_.Skips.Count } | Measure-Object -Maximum).Maximum) { $look.Add("$short is now skipped: $f $($n.Name)") }
        }
    }
    foreach ($f in @($sides[0].Keys | Where-Object { $_ -match $script:checkFiles -and -not $files.ContainsKey($_) })) { if (-not @($sides | Where-Object { -not $_.ContainsKey($f) }).Count) { Add-CheckFile $f $short } }
    foreach ($kind in '.cs', '.ps1', '.go', '.py') {
        $has = Get-Held $Id $kind; $side = @(foreach ($q in $Parents) { , (Get-Held $q $kind) }); $fork = @(foreach ($q in $forks) { , (Get-Held $q $kind) })
        $names = New-Object 'System.Collections.Generic.HashSet[string]'; foreach ($h in $side + @($has)) { foreach ($n in $h.Keys) { [void]$names.Add($n) } }
        $fall = 0; $lost = New-Object 'System.Collections.Generic.List[string]'; $byName = New-Names; $fewer = New-Object 'System.Collections.Generic.List[string]'; $back = New-Object 'System.Collections.Generic.List[string]'
        foreach ($n in $names) {
            $at = @(foreach ($h in $side) { if ($h.ContainsKey($n)) { $h[$n] } else { 0 } }); $is = if ($has.ContainsKey($n)) { $has[$n] } else { 0 }
            if (-not @($at | Where-Object { $_ -ne $is }).Count -and $fork.Count -and $fork[0].ContainsKey($n) -and $fork[0][$n] -eq $is) { continue }
            $were = @(foreach ($h in $fork) { if ($h.ContainsKey($n)) { $h[$n] } else { 0 } }); if (-not $were.Count) { $were = @(0) }
            $new = @($at | Where-Object { $were -notcontains $_ }); if (-not $new.Count) { $new = $at }
            $top = ($new | Measure-Object -Maximum).Maximum; $low = ($new | Measure-Object -Minimum).Minimum
            $should = [int]$(if ($low -gt ($were | Measure-Object -Maximum).Maximum) { $top } else { $low })
            $both = $were[0]; foreach ($v in $at) { $both += $v - $were[0] }   # what both changes come to
            if ($is -lt $should) {
                $less = $should % 1000 - $is % 1000   # Get-Held adds 1000 for a data list
                if ($less -gt 0 -and (Test-PutBack $Tip $kind $n $should $less)) { $back.Add((Get-Cut $n)); continue }
                $lost.Add($n); $byName[$n] = [Math]::Max(0, $less); $fall += $byName[$n]
            }
            elseif ($is -lt $both) { $fewer.Add((Get-Cut $n)) }
            else { $fall -= Get-Fresh $kind $n ($is % 1000 - [Math]::Max($top, $both) % 1000) }
        }
        if ($back.Count) { $look.Add("$short takes out what another commit here puts back: $($back -join '; ')") }
        if ($fewer.Count -and -not $clean) { $look.Add("$short both sides changed how many there are, and the merge has fewer than both come to: $($fewer -join '; ')") }
        # an assert reworded on both sides, and once more in the merge, is no loss: those files have as many as before and what both sides added
        if ($fall -gt 0 -and $kind -in '.ps1', '.py') {
            $count = { param($h) $k = 0; foreach ($v in $h.Values) { $k += $v }; $k }
            $before = if ($fork.Count) { & $count $fork[0] } else { 0 }; $should = $before; foreach ($h in $side) { $should += (& $count $h) - $before }
            $fall = [Math]::Min($fall, $should - (& $count $has))
        }
        $cut = @($lost | ForEach-Object { Get-Cut $_ })
        if ($fall -le 0) { if ($cut.Count) { $look.Add("$short no longer there, or fewer, after the merge: $($cut -join '; ')") }; continue }
        # said by the file of the first one, or by a line for each file that held one, with its own number
        $homes = New-Object System.Collections.Specialized.OrderedDictionary ([StringComparer]::Ordinal)
        foreach ($n in $lost) {
            $where = ''; foreach ($q in $Parents) { foreach ($f in (Get-Tree $q).Files.Keys) { if (-not $where -and [IO.Path]::GetExtension($f) -eq $kind -and @((Get-Table $q $f).Values | Where-Object { $_.Name -ceq $n }).Count) { $where = $f } } }
            if (-not $homes.Contains($where)) { $homes.Add($where, 0) }; $homes[$where] += $byName[$n]
        }
        $where = @($homes.Keys)[0]; $sum = 0; foreach ($v in $homes.Values) { $sum += $v }
        if ($homes.Count -gt 1 -and $sum -eq $fall -and -not @($homes.Keys | Where-Object { -not (Find-Said $Lines $_ $true $homes[$_]) }).Count) {
            foreach ($f in @($homes.Keys)) { Add-Loss $short $Lines $f $true $homes[$f] $cut }; continue
        }
        if ($clean -and -not (Find-Said $Lines $where $true $fall)) { $look.Add("$short no longer there, or fewer, after git's own merge: $($cut -join '; ')"); continue }
        Add-Loss $short $Lines $where $true $fall $cut
    }
}
function Add-CheckFile([string]$Path, [string]$Short) {
    if (-not $script:checks.Contains($Path)) { $script:checks.Add($Path, (New-Object System.Collections.ArrayList)) }
    [void]$script:checks[$Path].Add($Short)
}

# an app runs the check's scripts from the library it pins (sgc-shared#251), so a commit that moves the pin changes those scripts with no file of the app changed
function Add-LibraryChecks([string]$Id, [string[]]$Parents, [string]$Short) {
    $now = (Get-Tree $Id).Library; $was = @($Parents | ForEach-Object { (Get-Tree $_).Library } | Where-Object { $_ })
    if (-not $now -or -not $was.Count -or $was -ccontains $now) { return }
    try { $names = @(Get-GitFields @('-C', 'lib/sgc-shared', 'diff', '--name-only', '--no-renames', '-z', $was[0], $now)) }
    catch { $script:look.Add("$Short moves the shared library from $(Get-Short $was[0]) to $(Get-Short $now), and what that changes in the check could not be read here"); return }
    foreach ($f in $names) { if ($f -match $script:libraryChecks -and $f -notmatch $script:libraryOwn) { Add-CheckFile "lib/sgc-shared/$f" $Short } }
}
function Compare-Commit([string]$Id, [string[]]$Parents, [string]$Message, [string]$Tip) {
    $short = Get-Short $Id; $look = $script:look
    $lines = @(Read-SaidLines $Message $Id); foreach ($l in $lines) { $script:allSaid.Add($l) }
    if ($Parents.Count -gt 1) { Add-LibraryChecks $Id $Parents $short; Compare-Merge $Id $Parents $lines $Tip; return }
    $first = if ($Parents.Count) { $Parents[0] } else { '' }
    $changes = New-Object 'System.Collections.Generic.List[object]'
    $pairs = @(Get-Changes $first $Id)
    # a project file that changed can take the files beside it out of the tests, so they are compared too
    $have = New-Object 'System.Collections.Generic.HashSet[string]'; foreach ($p in $pairs) { foreach ($n in $p) { [void]$have.Add($n) } }
    foreach ($q in @($have | Where-Object { $_ -match '\.csproj$' })) {
        $dir = $q.Substring(0, $q.LastIndexOf('/') + 1)
        foreach ($f in @((Get-Tree $Id).Files.Keys)) { if ($f.EndsWith('.cs') -and $f.StartsWith($dir, [StringComparison]::Ordinal) -and $have.Add($f)) { $pairs += , @($f, $f) } }
    }
    foreach ($p in $pairs) {
        $name = if ($p[1]) { $p[1] } else { $p[0] }
        if ($name -ceq 'lib/sgc-shared') { Add-LibraryChecks $Id $Parents $short }
        if ($name -match $script:checkFiles) { Add-CheckFile $name $short }
        if (-not (Test-IsSource $name) -and -not ($p[0] -and (Test-IsSource $p[0]))) { continue }
        $changes.Add(@{ Name = $name; From = $p[0]; Old = (Get-Table $first $p[0]); New = (Get-Table $Id $p[1]); Kind = [IO.Path]::GetExtension($name) })
        $was = if ($first) { Read-Tests $first $p[0] }; $is = Read-Tests $Id $p[1]
        if (-not $is) { continue }
        if (-not $was) { $was = New-Object Sgc.Checks.TestFile }
        if ($is.SkipCalls -gt $was.SkipCalls) { $look.Add("$short a test may now skip itself: $name") }
        if ($is.Commented.Count -gt $was.Commented.Count) { $look.Add("$short a test attribute is inside a comment: $name, line $($is.Commented -join ', ')") }
        if ($is.Suppressions -gt $was.Suppressions) { $look.Add("$short switches a warning off: $name") }
        if ($is.Tests.Count -and @($is.Conditions | Where-Object { -not $was.Conditions.Contains($_) }).Count) { $look.Add("$short puts part of a test file under another #if: $name") }
    }
    # a test that left one file for another is no loss there and no gain here
    $arrived = New-Names
    foreach ($c in $changes) {
        foreach ($k in $c.New.Keys) {
            if ($c.Old.Contains($k)) { continue }
            $n = $c.New[$k].Name; if (-not $arrived.ContainsKey($n)) { $arrived[$n] = New-Object System.Collections.ArrayList }
            [void]$arrived[$n].Add(@{ File = $c.Name; Kind = $c.Kind; Key = $k; Test = $c.New[$k]; Taken = $false })
        }
    }
    foreach ($c in $changes) {
        $c.Losses = New-Object System.Collections.ArrayList; $c.Fresh = New-Object System.Collections.ArrayList
        # how many more tests of each name the file has now: under 0, one of them went
        $c.More = New-Names
        foreach ($k in $c.New.Keys) { $n = $c.New[$k].Name; if (-not $c.More.ContainsKey($n)) { $c.More[$n] = 0 }; $c.More[$n]++ }
        foreach ($k in $c.Old.Keys) { $n = $c.Old[$k].Name; if (-not $c.More.ContainsKey($n)) { $c.More[$n] = 0 }; $c.More[$n]-- }
        if ($c.From -and $c.From -cne $c.Name -and $script:spare.ContainsKey($c.From) -and -not $script:spare.ContainsKey($c.Name)) { $script:spare[$c.Name] = $script:spare[$c.From]; [void]$script:spare.Remove($c.From) }
        foreach ($k in $c.Old.Keys) {
            $o = $c.Old[$k]; $n = $null; $to = $null
            if ($c.New.Contains($k)) { $n = $c.New[$k] }
            else {
                $to = @($(if ($arrived.ContainsKey($o.Name)) { $arrived[$o.Name] }) | Where-Object { $_ -and -not $_.Taken -and $_.Kind -eq $c.Kind -and $_.File -cne $c.Name -and ($_.Test.Cases -ge $o.Cases -or $_.Test.Lists -gt $o.Lists) }) | Select-Object -First 1
                if ($to) { $to.Taken = $true; $n = $to.Test; }
            }
            if ($n) {
                $where = "$(if ($to) { $to.File } else { $c.Name }) $($o.Name)"
                if ($n.Asserts -lt $o.Asserts) { $look.Add("$short fewer asserts: $where, $($o.Asserts) to $($n.Asserts)") }
                if ($n.MaySkip -and $n.Attribute -cne $o.Attribute) { $look.Add("$short may now skip itself: $where [$($n.Attribute)]") }
                if ($n.Skips.Count -gt $o.Skips.Count) { $look.Add("$short is now skipped: $where") }
                if ($n.Cases -lt $o.Cases) { $look.Add("$short fewer rows: $where, $($o.Cases) to $($n.Cases)$(if ($n.Lists -gt $o.Lists) { ' and a data list' })") }
                if ($to) { continue }
                if ($n.Cases -ge $o.Cases -or $n.Lists -gt $o.Lists) { [void]$c.Fresh.Add(@($o.Name, [Math]::Max(0, $n.Cases - $o.Cases))) }
                else { [void]$c.Losses.Add(@{ Name = $o.Name; Cases = $o.Cases - $n.Cases; Text = "$($o.Name) $($o.Cases) to $($n.Cases)" }) }
            }
            else { [void]$c.Losses.Add(@{ Name = $o.Name; Cases = $o.Cases; Text = (Get-Cut $o.Name) }) }
        }
    }
    foreach ($c in $changes) {
        foreach ($k in $c.New.Keys) {
            if ($c.Old.Contains($k)) { continue }
            $n = $c.New[$k]
            if (@($arrived[$n.Name] | Where-Object { $_.Taken -and $_.File -ceq $c.Name -and $_.Key -ceq $k }).Count) { continue }
            [void]$c.Fresh.Add(@($n.Name, $n.Cases))
            if ($n.MaySkip) { $look.Add("$short may skip itself: $($c.Name) $($n.Name) [$($n.Attribute)]") }
            if ($n.Skips.Count) { $look.Add("$short is skipped: $($c.Name) $($n.Name)") }
        }
        $leaf = $c.Name.Split('/')[-1]; $c.Alone = @($changes | Where-Object { $_.Name.Split('/')[-1] -eq $leaf }).Count -eq 1
        $fall = 0; foreach ($l in $c.Losses) { $fall += $l.Cases }; foreach ($f in $c.Fresh) { $fall -= $f[1] }
        $c.Said = $fall -gt 0 -and (Find-Said $lines $c.Name $c.Alone $fall)
        if ($c.Said) { Add-Loss $short $lines $c.Name $c.Alone $fall @($c.Losses | ForEach-Object { $_.Text }); continue }
        $keep = New-Object System.Collections.ArrayList; $back = @(); $brief = @()
        foreach ($l in $c.Losses) {
            # the same name in another class of this file: the class was renamed
            foreach ($f in $c.Fresh) { if ($f[0] -ceq $l.Name) { $m = [Math]::Min($l.Cases, $f[1]); $l.Cases -= $m; $f[1] -= $m } }
            if (-not $l.Cases) { continue }
            if (Test-PutBack $Tip $c.Kind $l.Name (Get-Held $first $c.Kind)[$l.Name] $l.Cases) { $back += $l.Text }
            elseif (Test-Spare $Tip $c.Name $l.Name $l.Cases) { $brief += $l.Text }
            else { [void]$keep.Add($l) }
        }
        $c.Losses = $keep
        if ($back.Count) { $look.Add("$short takes out what another commit here puts back: $($c.Name) $($back -join '; ')") }
        if ($brief.Count) { $look.Add("$short takes out what an earlier commit here added: $($c.Name) $($brief -join '; ')") }
    }
    foreach ($c in $changes) {
        if ($c.Said) { continue }
        $fall = 0; foreach ($l in $c.Losses) { $fall += $l.Cases }
        $fresh = @(foreach ($f in $c.Fresh) { , @($f[0], (Get-Fresh $c.Kind $f[0] $f[1])) }); foreach ($f in $fresh) { $fall -= $f[1] }
        if ($fall -gt 0) { Add-Loss $short $lines $c.Name $c.Alone $fall @($c.Losses | ForEach-Object { $_.Text }); continue }
        Add-Spare $c.Name $fresh (-$fall)
        # reworded asserts are everyday work, and there are as many as before: only C# and Go tests are named
        $names = @($c.Losses | Where-Object { $c.Kind -in '.cs', '.go' -and $c.More[$_.Name] -lt 0 } | ForEach-Object { $_.Name })
        if ($names.Count) { $look.Add("$short no longer there: $($c.Name) $($names -join ', ')") }
    }
}

# the real totals of a "dotnet:" line: project -> total and skipped, the parts of a split project added up
function Read-Totals([string]$Text) {
    $h = @{}
    foreach ($m in [regex]::Matches($Text, 'Failed:\s*\d+, Passed:\s*\d+, Skipped:\s*(\d+), Total:\s*(\d+)[^;\r\n]*? - ([^\s;]+)\.dll')) {
        $n = $m.Groups[3].Value; if (-not $h[$n]) { $h[$n] = @{ Total = 0; Skipped = 0 } }
        $h[$n].Total += [int]$m.Groups[2].Value; $h[$n].Skipped += [int]$m.Groups[1].Value
    }
    $h
}

# what the sources of one commit hold, by test project: name -> @{ Cases; MaySkip; Tests = name -> entry }
function Get-SourceTotals([string]$Commit) {
    $h = @{}
    foreach ($n in @((Get-Tree $Commit).Files.Keys | Where-Object { $_ -match '\.cs$' })) {
        $p = Get-ProjectOf $Commit $n; if (-not $p) { continue }
        if (-not $h[$p]) { $h[$p] = @{ Cases = 0; MaySkip = 0; Tests = (New-Names) } }
        $table = Get-Table $Commit $n
        foreach ($k in $table.Keys) {
            $t = $table[$k]; $h[$p].Cases += $t.Cases; if ($t.MaySkip -or $t.Skips.Count) { $h[$p].MaySkip += $t.Cases }
            $id = $k; $i = 2; while ($h[$p].Tests.ContainsKey($id)) { $id = "$k+$i"; $i++ }; $h[$p].Tests[$id] = $t
        }
    }
    $h
}

$git = New-Object Sgc.Checks.GitFiles $gitExe, $Repo
try {
    $tip = @(Get-GitFields @('rev-parse', '--verify', "$Head^{commit}"))[0].Trim()
    $from = ''; $note = ''
    if ($Counts) {
        # the newest earlier commit whose stamp says how many tests ran, of every project that ran now if there is one: a shorter check may have left some out
        $before = $null; $now = Read-Totals $Counts
        foreach ($c in @((Get-GitFields @('rev-list', '--max-count=400', "$tip^@")) -split "`n" | Where-Object { $_ })) {
            $f = Join-Path $Stamps $c; if (-not (Test-Path -LiteralPath $f -PathType Leaf)) { continue }
            $t = Read-Totals ([IO.File]::ReadAllText($f)); if (-not $t.Count) { continue }
            $all = -not @($now.Keys | Where-Object { -not $t[$_] }).Count
            if ($all -or -not $from) { $before = $t; $from = $c }; if ($all) { break }
        }
        if (-not $from) { Write-Host 'Weakened tests: no earlier commit here has a pass stamp, so the real totals were not compared.'; exit 0 }
    }
    else {
        try { $from = @(Get-GitFields @('merge-base', $Base, $tip))[0].Trim() } catch { Write-Host "Weakened tests: $Base is not here, or shares no commit with $Head ($($_.Exception.Message)), so the check fails." -ForegroundColor Red; exit 1 }
    }
    $commits = @(Get-GitFields @('log', '--no-show-signature', '-z', '--reverse', '--topo-order', '--format=%H%n%P%n%B', "$from..$tip"))
    if ($Counts) {
        $was = Get-SourceTotals $from; $is = Get-SourceTotals $tip
        foreach ($c in $commits) { $p = $c -split "`n", 3; foreach ($l in @(Read-SaidLines $p[2] $p[0])) { $allSaid.Add($l) } }
        $stops.Clear()   # a line that cannot be read has stopped the check of the sources
        # a project with tests that did not run at all: one that ran before, or one that tests came to
        $still = @($is.Keys | Where-Object { -not $now[$_] -and $is[$_].Cases -and ($before[$_] -or $is[$_].Cases -gt $(if ($was[$_]) { $was[$_].Cases } else { 0 })) } | Sort-Object)
        foreach ($n in $still) {
            $k = if ($before[$n]) { $before[$n].Total } else { $is[$n].Cases }
            $own = @($allSaid | Where-Object { $_.Name -ceq $n -and $_.What -ceq 'Removed' -and $_.Number -eq $k }) | Select-Object -First 1
            if ($own) { $said.Add("$(Get-Short $own.Commit) $($own.Issue): $n did not run ($(Format-Cases $k))$($own.End)") }
            else { $stops.Add("$n has tests, and none of them ran ($(Format-Cases $k)): is it in the solution? If it is meant, say why in a commit's message: Tests-Removed: owner/repository#123 $n -$k now: OtherTests.cs (what tests it now), or in its place none: and why nothing has to") }
        }
        # a project that both runs have is compared with itself, and those that came or went, or were given another name, together
        $both = @($before.Keys | Where-Object { $now[$_] } | Sort-Object); $others = @(@($before.Keys) + @($now.Keys) | Where-Object { $both -notcontains $_ -and $still -notcontains $_ } | Sort-Object -Unique)
        $groups = New-Object System.Collections.ArrayList; foreach ($n in $both) { [void]$groups.Add(@($n)) }; if ($others.Count) { [void]$groups.Add($others) }
        foreach ($group in $groups) {
            $n = $group -join ' and '; $wasRun = 0; $ran = 0; $wasSkipped = 0; $skipped = 0; $change = 0; $skipChange = 0; $list = $false; $skipList = $false; $mayAll = 0
            foreach ($g in $group) {
                if ($before[$g]) { $wasRun += $before[$g].Total; $wasSkipped += $before[$g].Skipped }; if ($now[$g]) { $ran += $now[$g].Total; $skipped += $now[$g].Skipped }
                $w = if ($was[$g]) { $was[$g].Tests } else { New-Names }; $i = if ($is[$g]) { $is[$g].Tests } else { New-Names }
                foreach ($k in $w.Keys) { if ($w[$k].Lists -and (-not $i.ContainsKey($k) -or $i[$k].Lists -lt $w[$k].Lists)) { $list = $true } }
                foreach ($k in $i.Keys) {
                    if ($i[$k].Lists -and $i[$k].MaySkip -and -not ($w.ContainsKey($k) -and $w[$k].MaySkip)) { $skipList = $true }
                    # rows that became a data list: as many cases must still run, though the sources show fewer
                    if ($w.ContainsKey($k) -and $i[$k].Lists -gt $w[$k].Lists) { $change += [Math]::Max(0, $w[$k].Cases - $i[$k].Cases) }
                }
                if ($was[$g]) { $change -= $was[$g].Cases; $skipChange -= $was[$g].MaySkip }; if ($is[$g]) { $change += $is[$g].Cases; $skipChange += $is[$g].MaySkip; $mayAll += $is[$g].MaySkip }
            }
            # how many cases fewer than the sources say ran, and how many more were skipped
            foreach ($q in @(@('Removed', ($change - $ran + $wasRun), '-', $list), @('Skipped', [Math]::Min($skipped - $wasSkipped - $skipChange, $skipped - $wasSkipped), '+', $skipList))) {
                if ($q[1] -le 0) { continue }
                $own = @($allSaid | Where-Object { $_.Name -ceq $group[0] -and $_.What -ceq $q[0] }); $sum = 0; foreach ($l in $own) { $sum += $l.Number }
                $what = if ($q[0] -eq 'Removed') { "$n ran $ran cases, $wasRun on $(Get-Short $from): $($q[1]) fewer than the change in the sources says" } else { "$n skipped $skipped cases, $wasSkipped on $(Get-Short $from): $($q[1]) more than the change in the sources says" }
                if ($sum -eq $q[1]) { foreach ($l in $own) { $said.Add("$(Get-Short $l.Commit) $($l.Issue): $what$($l.End)") } }
                # as many cases as before, or more: one went where others came, which a person should look at
                elseif ($q[0] -eq 'Removed' -and $ran -ge $wasRun) { $look.Add($what) }
                elseif ($q[0] -eq 'Skipped' -and $skipped -le $mayAll) { $look.Add("$what. Its tests that may skip themselves can account for them all") }
                elseif ($q[3]) { $look.Add("$what. A test with a data list went, moved or came, and the sources do not show how long a list is") }
                else { $stops.Add("$what. Find them, or say why in a commit's message: Tests-$($q[0]): owner/repository#123 $($group[0]) $($q[2])$($q[1])$(if ($q[0] -eq 'Removed') { ' now: OtherTests.cs (what tests it now), or in its place none: and why nothing has to' })") }
            }
        }
        $note = "real totals against $(Get-Short $from), $($commits.Count) commit(s) back"
    }
    else {
        foreach ($c in $commits) { $p = $c -split "`n", 3; Compare-Commit $p[0] @($p[1].Split(' ') | Where-Object { $_ }) $p[2] $tip }
        # every C# file of the tip: a skip names an issue, a warning is switched off for a reason
        foreach ($n in @((Get-Tree $tip).Files.Keys | Where-Object { $_ -match '\.cs$' } | Sort-Object)) {
            $f = Read-Tests $tip $n
            foreach ($r in $f.NoReason) { $stops.Add("$n, line ${r}: nothing beside it says why") }
            foreach ($t in $f.Tests) { foreach ($s in $t.Skips) { if ($s -notmatch '#[1-9]\d*') { $stops.Add("$n, line $($t.Line): $($t.Name) is skipped and names no issue: write it in the Skip text itself, as owner/repository#123") } } }
        }
        foreach ($l in $allSaid) { if (-not $l.Used -and $l.Name -match '\.(cs|ps1|go|py)$') { $stops.Add("$(Get-Short $l.Commit) says $($l.Name) lost $($l.Number), and it did not: correct the line or take it out") } }
        $note = "$($commits.Count) commit(s) since $(Get-Short $from)"
    }
}
finally { $git.Dispose() }

$out = New-Object 'System.Collections.Generic.List[string]'
if ($stops.Count) { $out.Add("Stopped: tests or checks were made weaker ($note):"); foreach ($s in $stops) { $out.Add("  $s") } }
else { $out.Add("Weakened tests: none found ($note)") }
if ($said.Count) { $out.Add('Taken away and said so:'); foreach ($s in $said) { $out.Add("  $s") } }
if ($checks.Count) { $look.Insert(0, 'changes what is checked: ' + (@($checks.Keys | ForEach-Object { "$_ ($($checks[$_] -join ', '))" }) -join '; ')) }
if ($look.Count) { $out.Add('To look at (nothing here stops the check):'); foreach ($s in $look) { $out.Add("  $s") } }
# a file's name and a commit's words are other people's text: no line breaks of theirs, and nothing GitHub's log takes for a command. The last two become
# line breaks in a console's older code pages (437, 850)
$out = @($out | ForEach-Object { ($_ -replace '[\x00-\x1f\x7f\x85\u2028\u2029\u25d9\u266a]', '?') -replace '##\[', '## [' -replace '^(\s*)::', '$1: :' })
$out | ForEach-Object { Write-Host $_ }
if ($Summary) {
    $md = @("### $($out[0])", '') + @($out | Select-Object -Skip 1 | ForEach-Object { if ($_.StartsWith('  ')) { '- ' + ($_.Trim() -replace '([\\`*_<>\[\]|])', '\$1') } else { ''; "**$_**"; '' } })
    [IO.File]::AppendAllText($Summary, ($md -join "`n") + "`n", (New-Object System.Text.UTF8Encoding $false))
}
exit $(if ($stops.Count) { 1 } else { 0 })
