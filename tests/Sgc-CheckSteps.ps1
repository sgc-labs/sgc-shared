# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Sgc-CheckSteps.ps1 - the steps of tests\check.ps1 as units that can run side by side, for Windows PowerShell 5.1.
# check.ps1 and tests\fast.ps1 dot-source it; nothing here runs by itself.
#   A unit is one program run: check.ps1 -Visible -Step <name> -StepDir <folder>. It writes the tool's whole output to output.log and its lines (PASS, FAIL, SKIP, the
#   indented detail under them, then COUNT, TESTS and LISTED marks and a last line END) to result.txt, and exits with the number of its FAIL lines.
#   The parent starts the units in lanes (each lane one unit after another, the lanes side by side, each unit on a desktop of its own through tests\Run-Hidden.ps1),
#   then reads every result.txt and prints the lines in the order the check has always printed them. A unit that left no result, said nothing, ran no test or
#   was stopped is a FAIL, with the path of its full output.
# Units: pd (the personal-data check), weakened (tools\Test-WeakenedTests.ps1 on the commits not on origin/main yet), pushgate, attest, lifecycle, signoff, guard, checkertests, chappaai (the PowerShell tests), checkers (tools\checkers, the code checkers), small (the window tests on the runner's small screen),
#   debug (the Debug build still names its folder), test:<project> (one test project), part:<project>:<n> (one part of a test project, tests\check-parts.json),
#   listing:<project> (the test names of a project, for the parts guard), fast:<project> (the plain tests of a project, for tests\fast.ps1),
#   class:<project>:<class> (one test class, for tests\fast.ps1 -Test).

function Get-WindowsPowerShell { Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe' }

# a project file's text names it a test project: it takes Microsoft.NET.Test.Sdk (either quote, any case) or says <IsTestProject>true, and does not say false
function Test-IsTestProjectText([string]$Text) {
    if ($Text -match '(?i)<IsTestProject>\s*false\s*</IsTestProject>') { return $false }
    return ($Text -match '(?i)Include\s*=\s*["'']\s*Microsoft\.NET\.Test\.Sdk\s*["'']' -or $Text -match '(?i)<IsTestProject>\s*true\s*</IsTestProject>')
}

# the projects of the solution the check would leave out although they look like tests: they name a test framework (Test.Sdk, xunit, NUnit, MSTest) or
# IsTestProject, are not picked by Get-TestProjects, and do not say <IsTestProject>false. Also any Directory.Build.props or .targets of the repository that
# names Test.Sdk or IsTestProject, which the project files' text cannot show. dotnet test on the solution would run such a project; the check must not drop it
# without a word, so each one is a FAIL
function Get-UnpickedTestProjects([string]$Repo, [string]$Sln) {
    $picked = @(Get-TestProjects $Repo $Sln | ForEach-Object { $_.Path })
    foreach ($m in [regex]::Matches((Get-Content -LiteralPath $Sln -Raw), '(?m)^Project\("[^"]+"\) = "([^"]+)", "([^"]+\.csproj)"')) {
        $path = Join-Path $Repo $m.Groups[2].Value
        if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or $picked -contains $path) { continue }
        $text = Get-Content -LiteralPath $path -Raw
        if ($text -match '(?i)<IsTestProject>\s*false\s*</IsTestProject>') { continue }
        if ($text -match '(?i)Microsoft\.NET\.Test\.Sdk|["'']xunit|["'']NUnit|["'']MSTest|IsTestProject') { $m.Groups[1].Value }
    }
    $files = @(Get-GitLines $Repo @('ls-files', '--', '*Directory.Build.props', '*Directory.Build.targets'))
    if ($LASTEXITCODE -ne 0) { "Directory.Build.props (git could not list it: exit code $LASTEXITCODE$script:GitSaid)" }
    foreach ($f in $files) {
        $full = Join-Path $Repo $f
        if ((Test-Path -LiteralPath $full -PathType Leaf) -and (Get-Content -LiteralPath $full -Raw) -match '(?i)Microsoft\.NET\.Test\.Sdk|IsTestProject') { $f }
    }
}

# the test projects of the solution, in its order: the projects dotnet test runs (Test-IsTestProjectText). Window is true where a
# class is marked [Trait("Tier", "Window")]: such a project runs in a lane of its own
function Get-TestProjects([string]$Repo, [string]$Sln) {
    foreach ($m in [regex]::Matches((Get-Content -LiteralPath $Sln -Raw), '(?m)^Project\("[^"]+"\) = "([^"]+)", "([^"]+\.csproj)"')) {
        $path = Join-Path $Repo $m.Groups[2].Value
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
        $text = [string](Get-Content -LiteralPath $path -Raw)
        if (-not (Test-IsTestProjectText $text)) { continue }
        $dir = Split-Path -Parent $path
        $window = $false
        foreach ($f in @(Get-ChildItem -LiteralPath $dir -Filter '*.cs' -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' })) {
            if (([string](Get-Content -LiteralPath $f.FullName -Raw)).Contains('Trait("Tier", "Window")')) { $window = $true; break }
        }
        [pscustomobject]@{ Name = $m.Groups[1].Value; Path = $path; Dir = $dir; Window = $window }
    }
}

# tests\check-parts.json: {"projects": {"<project>": {"parts": [["Class", "Class.Method"], ...], "everyPart": ["Class"]}}}. Each listed part is the tests the
# entries name (a class, or one method of it, under the project's namespace, which is the project's name); one more part is the rest. everyPart entries run
# in every part (none so far). Returns @{ Projects = @{ name = @{ Parts; EveryPart } }; Problem = '' }
function Join-Problem([string]$Before, [string]$More) { if ($Before) { "$Before; $More" } else { $More } }
function Read-CheckParts([string]$Repo) {
    $file = Join-Path $Repo 'tests\check-parts.json'
    $result = @{ Projects = @{}; Problem = '' }
    if (-not (Test-Path -LiteralPath $file)) { return $result }
    try { $json = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json } catch { $result.Problem = "tests\check-parts.json does not read as JSON: $($_.Exception.Message)"; return $result }
    if (-not $json.projects) { return $result }
    foreach ($p in $json.projects.PSObject.Properties) {
        $parts = New-Object System.Collections.ArrayList
        foreach ($part in @($p.Value.parts)) { [void]$parts.Add([string[]]@($part | ForEach-Object { [string]$_ })) }
        $every = [string[]]@($p.Value.everyPart | Where-Object { $_ } | ForEach-Object { [string]$_ })
        $bad = @(@($parts | ForEach-Object { $_ }) + $every | Where-Object { $_ -notmatch '^[A-Za-z0-9_.]+$' })
        if ($p.Name -notmatch '^[A-Za-z0-9_.]+$' -or $bad.Count) { $result.Problem = Join-Problem $result.Problem "tests\check-parts.json: $($p.Name) has a name that is not letters, digits, dots and underscores: $(@($bad)[0])"; continue }
        if (-not $parts.Count -or @($parts | Where-Object { -not $_.Count }).Count) { $result.Problem = Join-Problem $result.Problem "tests\check-parts.json: $($p.Name) needs at least one listed part, and no empty one"; continue }
        $result.Projects[$p.Name] = @{ Parts = $parts; EveryPart = $every }
    }
    return $result
}

# the dotnet test filter of part $Number (1-based) of a project: a listed part is its entries; the last part is everything no part lists; everyPart joins each
function Get-PartFilter([string]$Root, $Parts, [string[]]$EveryPart, [int]$Number) {
    $one = { param($e) "FullyQualifiedName~$Root.$e.|FullyQualifiedName=$Root.$e" }
    $every = @($EveryPart | Where-Object { $_ } | ForEach-Object { & $one $_ })
    if ($Number -le $Parts.Count) { return (@($Parts[$Number - 1] | ForEach-Object { & $one $_ }) + $every) -join '|' }
    $not = @(foreach ($p in $Parts) { foreach ($e in $p) { "FullyQualifiedName!=$Root.$e&FullyQualifiedName!~$Root.$e." } }) -join '&'
    $f = '(' + $not + ')'
    if ($every.Count) { $f += '|' + ($every -join '|') }
    return $f
}

# the test methods a listing (dotnet test --list-tests) or a TRX names: Namespace.Class.Method, the arguments of a theory's cases left out. Every line after
# the heading counts, so a name of another shape (a DisplayName, a line dotnet added) is not dropped: it matches no part's results and the parts guard FAILs
function Get-ListedMethods([string]$File) {
    $lines = @(Get-Content -LiteralPath $File -ErrorAction SilentlyContinue)
    $at = -1
    for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match 'The following Tests are available:') { $at = $i; break } }
    if ($at -lt 0 -or $at -ge $lines.Count - 1) { return @() }
    @($lines[($at + 1)..($lines.Count - 1)] | ForEach-Object { ([string]$_ -replace '\(.*$', '').Trim() } | Where-Object { $_ } | Select-Object -Unique)
}
# a results file that does not read as XML (a run that was ended while it wrote it) names no test, so the parts guard and fast.ps1's count see it as such
function Get-TrxMethods([string]$File) {
    try { $x = [xml](Get-Content -LiteralPath $File -Raw -ErrorAction Stop) } catch { return @() }
    if (-not $x) { return @() }
    @(foreach ($t in @($x.TestRun.TestDefinitions.UnitTest)) {
        if (-not $t) { continue }
        $name = [string]$t.name
        if ($name -notmatch '\.') { $name = [string]$t.TestMethod.className + '.' + [string]$t.TestMethod.name }
        $name -replace '\(.*$', ''
    }) | Select-Object -Unique
}

# the parts guard: every test method of the project ran in exactly one part (an everyPart one in all of them), every listed entry names a test, no part is empty
function Test-PartCoverage([string]$Project, $Config, [string]$Listing, [string[]]$Trx) {
    $m = $Trx.Count
    $all = @(Get-ListedMethods $Listing)
    if (-not $all.Count) { return @{ Ok = $false; Text = "$Project in $m parts: the listing of its tests is empty ($Listing)" } }
    $isEvery = { param($t) foreach ($e in $Config.EveryPart) { if ($t -eq "$Project.$e" -or $t.StartsWith("$Project.$e.")) { return $true } }; $false }
    # looked at before the sets are made: a return inside @( ) would leave the function with nothing
    $lost = @(for ($k = 0; $k -lt $m; $k++) { if (-not (Test-Path -LiteralPath $Trx[$k])) { $k + 1 } })
    if ($lost.Count) { return @{ Ok = $false; Text = "$Project in $m parts: part " + ($lost -join ', ') + ' left no results.trx' } }
    $ran = @(for ($k = 0; $k -lt $m; $k++) {
        $set = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($t in @(Get-TrxMethods $Trx[$k])) { [void]$set.Add($t) }
        , $set
    })
    $problems = @()
    $empty = @(for ($k = 0; $k -lt $m; $k++) { if (-not $ran[$k].Count) { $k + 1 } })
    if ($empty.Count) { $problems += 'part ' + ($empty -join ', ') + ' ran nothing' }
    $none = @(); $twice = @(); $notEvery = @()
    foreach ($t in $all) {
        $n = @($ran | Where-Object { $_.Contains($t) }).Count
        if (& $isEvery $t) { if ($n -ne $m) { $notEvery += $t } }
        elseif ($n -eq 0) { $none += $t }
        elseif ($n -gt 1) { $twice += $t }
    }
    if ($none.Count) { $problems += "$($none.Count) in no part: " + (($none | Select-Object -First 5) -join ', ') }
    if ($twice.Count) { $problems += "$($twice.Count) in more than one part: " + (($twice | Select-Object -First 5) -join ', ') }
    if ($notEvery.Count) { $problems += "$($notEvery.Count) of everyPart missing from a part: " + (($notEvery | Select-Object -First 5) -join ', ') }
    $unmatched = @(foreach ($e in @(@($Config.Parts | ForEach-Object { $_ }) + $Config.EveryPart)) {
        if (-not $e) { continue }
        if (-not @($all | Where-Object { $_ -eq "$Project.$e" -or $_.StartsWith("$Project.$e.") }).Count) { $e }
    })
    if ($unmatched.Count) { $problems += 'listed in tests\check-parts.json but no such test: ' + (($unmatched | Select-Object -First 5) -join ', ') }
    if ($problems.Count) { return @{ Ok = $false; Text = "$Project in $m parts: " + ($problems -join '; ') } }
    $everyCount = @($all | Where-Object { & $isEvery $_ }).Count
    return @{ Ok = $true; Text = "$Project in $m parts: every one of its $($all.Count - $everyCount) test methods ran in exactly one part" + $(if ($everyCount) { ", and $everyCount in every part" }) }
}

# ---- programs a step starts, and the steps that run the app ------------------------------------------------------------------------------------------------

# runs a program and returns what it prints, both streams, as lines; its exit code is in $LASTEXITCODE. A program Windows will not start (it is not there, or
# Defender took it) gives one line that says so, and exit code 127: left to itself, the call would leave the exit code of the program before it, often a 0
$script:NotStarted = ' could not be started: '
# (Windows PowerShell puts the place in the script after Windows' own words: that part is left out)
function Get-NotStartedText([string]$Path, $ErrorRecord) {
    (Split-Path -Leaf $Path) + $script:NotStarted + (([string]$ErrorRecord.Exception.Message) -replace '\s+', ' ' -replace '\s*At [A-Za-z]:\\[^:]*:\d+ char:\d+.*$', '').Trim()
}
function Invoke-Program([string]$Path, [string[]]$Arguments) {
    $global:LASTEXITCODE = 127
    try { & $Path @Arguments 2>&1 | ForEach-Object { [string]$_ } }
    catch { $global:LASTEXITCODE = 127; Get-NotStartedText $Path $_ }
}

# what a git listing prints, as lines; $LASTEXITCODE is git's, 127 when git could not be started, or 128 when it exited 0 but complained (a folder it could not
# open): such a list may be short. $script:GitSaid is git's first complaint, ready to follow an exit code
function Get-GitLines([string]$Dir, [string[]]$GitArgs) {
    $global:LASTEXITCODE = 127
    $script:GitSaid = ''
    try {
        $said = @(& git -C $Dir -c core.quotepath=off @GitArgs 2>&1)
        $code = $LASTEXITCODE
        $script:GitSaid = [string](@($said | Where-Object { $_ -is [System.Management.Automation.ErrorRecord] } | Select-Object -First 1 | ForEach-Object { ', ' + ([string]$_).Trim() }) -join '')
        $said | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] } | ForEach-Object { [string]$_ }
        $global:LASTEXITCODE = if ($code -eq 0 -and @($said | Where-Object { $_ -is [System.Management.Automation.ErrorRecord] }).Count) { 128 } else { $code }
    }
    catch { $global:LASTEXITCODE = 127 }
}

# the projects of the solution that are not committed whole: one that is not there, the files of one that git does not have, ignored or untracked (apart from what
# the build makes, bin and obj), and one whose files git could not list
function Get-NotCommitted([string]$Repo, [string]$Sln) {
    foreach ($m in [regex]::Matches((Get-Content -LiteralPath $Sln -Raw), '(?m)^Project\("[^"]+"\) = "[^"]+", "([^"]+\.csproj)"')) {
        $dir = Split-Path -Parent (Join-Path $Repo $m.Groups[1].Value)
        if (-not (Test-Path -LiteralPath $dir -PathType Container)) { $m.Groups[1].Value; continue }
        $leaf = Split-Path -Leaf $dir
        $others = @(Get-GitLines $dir @('ls-files', '--others', '--', '.'))
        if ($LASTEXITCODE -ne 0) { "$leaf (git could not list its files: exit code $LASTEXITCODE$script:GitSaid)"; continue }
        $others | Where-Object { $_ -notmatch '(^|/)(bin|obj)/' } | ForEach-Object { Join-Path $leaf $_ }
    }
}

# the versions of the programs the script tests use, as one line for the stamp: a pass with others says nothing about these
function Get-ToolVersions {
    $pwsh = Get-Command pwsh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $pester = Get-Module -ListAvailable Pester -ErrorAction SilentlyContinue | Where-Object { $_.Version.Major -lt 5 } | Sort-Object Version -Descending | Select-Object -First 1
    $git = @(Invoke-Program 'git' @('--version')) | Select-Object -First 1
    "Windows PowerShell $($PSVersionTable.PSVersion), PowerShell $(if ($pwsh) { $pwsh.Version } else { 'none' }), Pester $(if ($pester) { $pester.Version } else { 'none' }), $git"
}

# whether the script in $ScriptFolder is run in place, from the library an app carries (sgc-shared#251). Told by where it is, never by which files the app has
function Test-InPlace([string]$Repo, [string]$ScriptFolder) { [IO.Path]::GetFullPath($ScriptFolder).TrimEnd('\') -eq (Join-Path $Repo 'lib\sgc-shared\tests') }
# the personal-data check: the repository's own, else the library's; '' when there is neither
function Get-PersonalDataScript([string]$Repo) { [string](@('tools\Test-PersonalData.ps1', 'lib\sgc-shared\tools\Test-PersonalData.ps1') | ForEach-Object { Join-Path $Repo $_ } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1) }
# why the library in an app is not the one its HEAD pins, or '': missing, edited (also where git was told not to look), or at another commit. The app's stubs ask
# the same before they run anything of it; a check started without the stub asks here
function Get-LibraryProblem([string]$Repo) {
    $lib = Join-Path $Repo 'lib\sgc-shared'
    $quiet = '-c', 'core.fsmonitor=false', '-c', 'core.ignoreStat=false'
    # the top of a checkout of its own, as git sees it: paths compared as text differ by case, a junction or letters outside ASCII
    if (-not (Test-Path -LiteralPath $lib -PathType Container) -or (@(Get-GitLines $lib @('rev-parse', '--is-inside-work-tree', '--show-prefix')) -join '') -ne 'true') { return 'it is not in lib\sgc-shared. Run: git submodule update --init' }
    $edits = @(Get-GitLines $lib ($quiet + @('status', '--porcelain', '--untracked-files=all'))); $code = $LASTEXITCODE
    $hidden = @(Get-GitLines $lib ($quiet + @('ls-files', '-v')) | Where-Object { $_ -cnotmatch '^H ' })
    if ($code -ne 0 -or $LASTEXITCODE -ne 0 -or $edits.Count) { return 'it has edits. See them with: git -C lib/sgc-shared status. Undo them, or commit them in the library' }
    if ($hidden.Count) { return "git was told not to look for edits in $(($hidden | Select-Object -First 3 | ForEach-Object { $_.Substring(2) }) -join ', '). Undo that with: git -C lib/sgc-shared update-index --no-assume-unchanged --no-skip-worktree, and the names; then git status shows the edits" }
    # files the library's ignore rules hide, and that a build or a script would still pick up
    $ignored = @(Get-GitLines $lib @('ls-files', '--others', '--ignored', '--exclude-standard') | Where-Object { $_ -notmatch '(^|/)(bin|obj)/' -and $_ -match '(^|/)Directory\.(Build|Packages)\.(props|targets|rsp)$|\.(ps1|psm1|psd1|csproj\.user)$' })
    if ($LASTEXITCODE -ne 0 -or $ignored.Count) { return "it holds files git ignores and a build or a script would use: $(($ignored | Select-Object -First 3) -join ', '). Remove them" }
    $at = [string](@(Get-GitLines $lib @('rev-parse', '--verify', '-q', 'HEAD')) | Select-Object -First 1)
    $pin = [string](@(Get-GitLines $Repo @('rev-parse', '--verify', '-q', 'HEAD:lib/sgc-shared')) | Select-Object -First 1)
    if (-not $at -or $at -ne $pin) { return "it is at $at, but this commit pins $pin. Run: git submodule update, or, to take it, commit lib/sgc-shared first" }
    ''
}
# what an app with copies of its own lacks, one line each: nobody else compares or tests those copies
function Get-CopiesProblem([string]$Repo) {
    if (-not (Test-Path -LiteralPath (Join-Path $Repo 'lib\sgc-shared'))) { return }
    foreach ($f in 'tools\Sync-Shared.ps1', 'tests\Test-PushGate.ps1', 'tests\Test-AuditAttestation.ps1') { if (-not (Test-Path -LiteralPath (Join-Path $Repo $f) -PathType Leaf)) { "$f is missing: this app runs its own copies of the check's scripts, and that file compares or tests them" } }
}
# why the library's commit this repository's HEAD pins cannot be trusted, or '': it must be on the library's main, which takes only what the library's own check
# passed. Asked of GitHub by name every time: what a clone calls origin may be a folder on this PC, or out of date. $Address is for the tests of this function.
# $script:PinUnasked is true when GitHub could not be reached, and for no other reason: the check then runs, says so and writes no stamp
function Get-PinProblem([string]$Repo, [string]$Address = 'https://github.com/sgc-labs/sgc-shared.git') {
    $script:PinUnasked = $false
    $lib = Join-Path $Repo 'lib\sgc-shared'
    $pin = [string](@(Get-GitLines $Repo @('rev-parse', '--verify', '-q', 'HEAD:lib/sgc-shared')) | Select-Object -First 1)
    if ($LASTEXITCODE -ne 0 -or $pin -notmatch '^[0-9a-f]{40}$') { return 'this commit pins no library at lib/sgc-shared' }
    # a stand-in repository of the tests, in the temporary folder, names its own library
    $inTemp = { param([string]$p) try { [IO.Path]::GetFullPath($p).StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()), [StringComparison]::OrdinalIgnoreCase) } catch { $false } }
    if ($env:SGC_TEST_LIBRARY -and (& $inTemp $Repo) -and ((& $inTemp $env:SGC_TEST_LIBRARY) -or $env:SGC_TEST_LIBRARY -like 'http://127.0.0.1:*')) { $Address = $env:SGC_TEST_LIBRARY; Write-Host "NOTE  SGC_TEST_LIBRARY is set: the library's main is asked of $Address" }
    # a setting of git (url.<other>.insteadOf) may send the address elsewhere
    $goes = [string](@(Get-GitLines $lib @('ls-remote', '--get-url', $Address)) | Select-Object -First 1)
    if ($goes -ne $Address) { return "git's settings send $Address to $goes, so the library's main cannot be asked. Remove that setting (git config --show-origin --get-regexp insteadof)" }
    # a ref of this run's own: FETCH_HEAD is overwritten by any other fetch in the library
    $ref = 'refs/sgc-check/' + [guid]::NewGuid().ToString('N')
    [void]@(Get-GitLines $lib @('fetch', '-q', '--no-tags', $Address, "+refs/heads/main:$ref"))
    $why = $script:GitSaid
    # fetched when the ref is there, whatever git had to say beside it
    [void]@(Get-GitLines $lib @('rev-parse', '--verify', '-q', $ref))
    if ($LASTEXITCODE -ne 0) {
        $script:PinUnasked = $why -match 'Could not resolve host|Failed to connect|Could ?n.t connect|Could not connect|Connection (timed out|was reset|refused|reset)|Operation timed out|Network is unreachable'
        return "the library's main could not be fetched from $Address$why. Try again when it can"
    }
    [void]@(Get-GitLines $lib @('merge-base', '--is-ancestor', $pin, $ref)); $code = $LASTEXITCODE; $why = $script:GitSaid
    [void]@(Get-GitLines $lib @('update-ref', '-d', $ref))
    if ($code -eq 0) { return '' }
    if (@(Get-GitLines $lib @('rev-parse', '--is-shallow-repository')) -join '' -ne 'false') { return 'the library here is a shallow clone, so git cannot tell. Run: git -C lib/sgc-shared fetch --unshallow' }
    if ($code -ne 1) { return "git could not tell (exit code $code$why)" }
    "$($pin.Substring(0, 7)) is not. Push it to the library first, or pin a commit that is there"
}

# Whether a script test may be left out (sgc-shared#249), decided from the changed files alone. An app leaves out the library's own script tests, and the library
# its audit tests, when every file changed since a commit where that test ran and passed is one the test does not cover. Returns that commit, or '' to run the
# test, with the reason in $script:RunBecause. It runs whenever something is not known: no such commit among the last 400, a run of it since that did not pass (Start-TestMark), a
# pass over a week old or with other versions of the programs these tests use (Get-ToolVersions), a deleted file, a list git could not give, or a file that is not on the short list below.
function Find-LeaveOut([string]$Repo, [string]$Common, [string]$TestFile) {
    $script:RunBecause = ''
    $no = { param($why) $script:RunBecause = $why; '' }
    $app = Test-Path -LiteralPath (Join-Path $Repo 'lib\sgc-shared\src\Sgc.Core\Sgc.Core.csproj')
    if ($TestFile -notin $(if ($app) { 'Test-PushGate.ps1', 'Test-AuditAttestation.ps1' } else { , 'AuditSignOff.Tests.ps1' })) { return (& $no 'it is always run here') }
    if (-not $Common) { return (& $no 'there is no git directory to look for an earlier pass in') }
    # the newest ancestor whose stamp counts this test's cases. A commit that has passed already is run again in full
    $line = '(?m)^' + [regex]::Escape($TestFile) + ': (.*: )?[1-9]\d* passed, 0 failed\s*$'
    $commits = @(Get-GitLines $Repo @('rev-list', '--max-count=400', 'HEAD'))
    if ($LASTEXITCODE -ne 0) { return (& $no 'git could not list the earlier commits') }
    if ($commits.Count -and (Test-Path -LiteralPath (Join-Path $Common "sgc-check\passed\$($commits[0])") -PathType Leaf)) { return (& $no 'this commit has passed already, so everything is run again') }
    $since = ''
    foreach ($c in $commits) {
        $stamp = Join-Path $Common "sgc-check\passed\$c"
        if (-not (Test-Path -LiteralPath $stamp -PathType Leaf)) { continue }
        $text = [IO.File]::ReadAllText($stamp)
        if ($text -notmatch $line) { continue }
        $when = [datetime]::MinValue
        if ($text -notmatch '(?m)^finished: (\S+)' -or -not [datetime]::TryParseExact($Matches[1], 's', [Globalization.CultureInfo]::InvariantCulture, 'None', [ref]$when)) { return (& $no "the pass on $($c.Substring(0, 7)) has no time") }
        if ($when -lt (Get-Date).AddDays(-7)) { return (& $no "it last passed over a week ago, on $($c.Substring(0, 7))") }
        if ($text -notmatch ('(?m)^tools: ' + [regex]::Escape((Get-ToolVersions)) + '\s*$')) { return (& $no "its last pass, on $($c.Substring(0, 7)), was with other versions of PowerShell, Pester or git, or does not say") }
        # a mark is left by a run that failed, was ended part way or ran on uncommitted work, on whatever commit and in whatever worktree
        $from = [datetime]::MinValue
        if ($text -notmatch '(?m)^started: (\S+)' -or -not [datetime]::TryParseExact($Matches[1], 's', [Globalization.CultureInfo]::InvariantCulture, 'None', [ref]$from)) { return (& $no "the pass on $($c.Substring(0, 7)) has no time") }
        if (@(Get-ChildItem -LiteralPath (Join-Path $Common 'sgc-check\unproven') -Filter "$TestFile.*" -File -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $from }).Count) { return (& $no 'a run of it since its last pass did not pass') }
        $since = $c; break
    }
    if (-not $since) { return (& $no 'no earlier commit has a pass of it') }
    # what is on disk against that commit: committed or not, a submodule's pin and its own edits included; then the files git does not have yet
    $changed = @(Get-GitLines $Repo @('diff', '--name-status', '--no-renames', '--ignore-submodules=none', $since, '--'))
    if ($LASTEXITCODE -ne 0) { return (& $no 'git could not list the changed files') }
    $new = @(Get-GitLines $Repo @('ls-files', '--others', '--exclude-standard'))
    if ($LASTEXITCODE -ne 0) { return (& $no 'git could not list the new files') }
    # the shared files an app carries, as its tools\Sync-Shared.ps1 lists them
    $synced = @()
    if ($app) {
        $sync = Join-Path $Repo 'tools\Sync-Shared.ps1'
        if (Test-Path -LiteralPath $sync) { $synced = @(Get-Content -LiteralPath $sync | ForEach-Object { if ($_ -match "^\s*'([^']+)',?\s*$") { $Matches[1] } }) }
        if ($synced -notcontains "tests/$TestFile") { return (& $no 'the list of shared files could not be read') }
    }
    foreach ($entry in @($changed) + @($new | ForEach-Object { "A`t$_" })) {
        $state, $file = $entry -split "`t", 2
        if (-not $file -or $state -notmatch '^[AM]$') { return (& $no "changed since $($since.Substring(0, 7)): $entry") }
        # not covered: the program's code, its test projects, its art, and the pages outside docs/audit. Never a project or build file, a script or settings
        $outside = $file -match '^(src/|assets/|tests/[^/]+/|docs/(?!audit/)|[^/]+\.md$)' -and $file -notmatch '\.(csproj|props|targets|sln|ps1|psm1|psd1|json|yml|yaml)$|(^|/)\.git[^/]*$'
        # (the audit tests read AGENTS.md, and the runner they start sends DESIGN_SYSTEM.md)
        if (-not $app) { $outside = ($outside -and $file -notin 'AGENTS.md', 'DESIGN_SYSTEM.md') -or $file -in 'tests/Test-PushGate.ps1', 'tests/Test-AuditAttestation.ps1', 'tests/Lifecycle.Tests.ps1', 'tests/LifecycleTestSupport.ps1' }
        if (-not $outside -or $synced -contains $file) { return (& $no "changed since $($since.Substring(0, 7)): $file") }
    }
    return $since
}

# the script test a step runs, one of its groups included, when it is one that may be left out some day; '' for any other step
function Get-MarkedTest([string]$StepName) { [string]@{ pushgate = 'Test-PushGate.ps1'; attest = 'Test-AuditAttestation.ps1'; signoff = 'AuditSignOff.Tests.ps1' }[($StepName -split ':')[0]] }
# a mark that a script test was started, written before it runs and taken away only when it has passed on a clean, unmoved commit (check.ps1). One that stays says
# the test failed, was ended part way or ran on uncommitted work: Find-LeaveOut then runs it until a newer pass. Marks over eight days old are cleared: a pass
# that old counts for nothing anyway
function Start-TestMark([string]$Common, [string]$TestFile) {
    if (-not $Common) { return '' }
    $dir = Join-Path $Common 'sgc-check\unproven'
    New-Item -ItemType Directory -Force -Path $dir -ErrorAction Stop | Out-Null
    Get-ChildItem -LiteralPath $dir -File -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-8) } | Remove-Item -Force -ErrorAction SilentlyContinue
    $mark = Join-Path $dir ("$TestFile." + (Get-Date).ToString('yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N'))
    [IO.File]::WriteAllText($mark, (Get-Date).ToString('s') + "`n")
    return $mark
}

# starts a program and does not wait for it: @{ Process; Error }, with Error a line that says why when Windows will not start it (sgc-shared#200)
function Start-Program([string]$Path, [string[]]$Arguments, [switch]$Hidden) {
    $how = @{ FilePath = $Path; PassThru = $true; ErrorAction = 'Stop' }
    if ($Arguments) { $how.ArgumentList = $Arguments }
    if ($Hidden) { $how.WindowStyle = 'Hidden' }
    try { $p = Start-Process @how; if (-not $p) { throw 'Windows gave no process for it' }; @{ Process = $p; Error = '' } }
    catch { @{ Process = $null; Error = (Get-NotStartedText $Path $_) } }
}

# The steps below run in check.ps1 itself and print with its Say. Each ends in a PASS or FAIL line, a program that cannot be started included.

# A program that crashed can still look running: Windows' error reporting holds it open for a while. Windows' Application log says whether
# this program crashed since it was started (Application Error 1000 names its path; .NET Runtime 1026 names its file).
function Test-CrashedSince([string]$Path, [datetime]$Since) {
    $leaf = 'Application: ' + (Split-Path -Leaf $Path)
    @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = @('Application Error', '.NET Runtime'); StartTime = $Since } -ErrorAction SilentlyContinue |
        Where-Object { ($_.Id -eq 1000 -and $_.Message.Contains($Path)) -or ($_.Id -eq 1026 -and $_.Message.Contains($leaf)) }).Count -gt 0
}

# the app stays up for 6 seconds with .NET started in it, and a second copy of Puddle Jumper exits by itself
function Test-AppStaysUp([string]$App, [string]$Exe) {
    $started = Get-Date
    $already = @(Get-OtherCopiesRunning $App)   # a copy up in this sign-in session makes ours exit by itself (PuddleJumper#197): the failure then says so
    $s = Start-Program $Exe
    if ($s.Error) { Say $false "smoke $App`: $($s.Error)"; return }
    $p = $s.Process
    Start-Sleep -Seconds 6
    $up = -not $p.HasExited
    $net = $false   # .NET itself started in it, so it is the app that is up and not that box
    if ($up) { try { $p.Refresh(); $net = @($p.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' }).Count -gt 0 } catch { } }
    $crashed = Test-CrashedSince $Exe $started
    if ($crashed) { $net = $false }
    Say ($up -and $net) "smoke $App`: still running after 6 s$(if (-not $up) { ' (exit code 0x{0:X})' -f $p.ExitCode } elseif ($crashed) { ', but it crashed (Windows'' Application log)' } elseif (-not $net) { ', but .NET did not start in it' })$(if (-not $up) { Get-OtherCopiesNote $App $already })"
    if ($up -and $net -and $App -eq 'PuddleJumper.App') { Test-SecondCopyExits $App $Exe }
    if ($up) { try { $p.Kill() } catch { } }
}
function Test-SecondCopyExits([string]$App, [string]$Exe) {
    $s = Start-Program $Exe
    if ($s.Error) { Say $false "smoke $App`: a second copy: $($s.Error)"; return }
    $null = $s.Process.WaitForExit(5000)
    Say $s.Process.HasExited "smoke $App`: a second copy exits by itself"
    if (-not $s.Process.HasExited) { try { $s.Process.Kill() } catch { } }
}

# the published app stays up with --tray, on the .NET that is in its folder ($Out)
function Test-PublishedAppStaysUp([string]$Exe, [string]$Out) {
    $started = Get-Date
    $already = @(Get-OtherCopiesRunning 'PuddleJumper.App')
    $s = Start-Program $Exe @('--tray')
    if ($s.Error) { Say $false "smoke published PuddleJumper.App --tray: $($s.Error)"; return }
    $p = $s.Process
    Start-Sleep -Seconds 6
    $up = -not $p.HasExited
    $crashed = Test-CrashedSince $Exe $started   # the log tells a crash held open (Windows Error Reporting) from a running app
    # the app runs on the .NET the layout carries beside it, not on one installed on this PC: its runtime is loaded from that folder
    $runtime = ''
    if ($up) { try { $runtime = @($p.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' } | ForEach-Object { $_.FileName })[0] } catch { } }
    $own = [bool]$runtime -and ([System.IO.Path]::GetDirectoryName($runtime) -eq [System.IO.Path]::GetFullPath($Out).TrimEnd('\', '/'))
    Say ($up -and -not $crashed -and $own) "smoke published PuddleJumper.App --tray: still running after 6 s$(if (-not $up) { ' (exit code 0x{0:X})' -f $p.ExitCode } elseif ($crashed) { ', but it crashed (Windows'' Application log)' } elseif (-not $own) { ', but not on the .NET beside it (coreclr.dll: ' + $(if ($runtime) { $runtime } else { 'not loaded' }) + ')' } else { ', on the .NET beside it' })$(if (-not $up) { Get-OtherCopiesNote 'PuddleJumper.App' $already })"
    if ($up) { try { $p.Kill() } catch { } }
}

# no .NET where the environment says ($NoDotnet): the helper must still run its own code, alone and through the launcher, and refuse outside an install (2; the
# launcher's own failure is 3)
function Test-PublishedHelperRefuses([string]$Helper, [string]$NoDotnet) {
    $what = "published $(Split-Path -Leaf $Helper) with a made-up DOTNET_ROOT"
    $saved = $env:DOTNET_ROOT
    $env:DOTNET_ROOT = $NoDotnet
    try {
        $s = Start-Program $Helper @('--pipe', 'check', '--op', 'snowflake-setup') -Hidden
        if ($s.Error) { Say $false "$what`: $($s.Error)"; return }
        $h = $s.Process
        $done = $h.WaitForExit(30000)
        if (-not $done) { try { $h.Kill() } catch { } }
        Say ($done -and $h.ExitCode -eq 2) "$what`: $(if ($done) { 'exit code ' + $h.ExitCode + ' (2 is right: the helper refused)' } else { 'did not end' })"
    }
    finally { $env:DOTNET_ROOT = $saved }
}

# a full check of this worktree is running: the holder file (Enter-CheckLock) names the worktree, and its process number is a PowerShell's that was already running
# when the file was written. A number Windows has given to another program since, another PowerShell included, holds no lock
function Test-CheckRunsHere([string]$HolderFile, [string]$Repo) {
    if (-not $HolderFile -or -not (Test-Path -LiteralPath $HolderFile)) { return $false }
    $h = @(Get-Content -LiteralPath $HolderFile -ErrorAction SilentlyContinue)
    if (-not $h.Count -or ([string]$h[0]).Trim().TrimEnd('\') -ne $Repo.TrimEnd('\')) { return $false }
    $text = $h -join "`n"
    $number = 0
    if ($text -notmatch '(?m)^pid (\d+)' -or -not [int]::TryParse($Matches[1], [ref]$number)) { return $false }
    $p = Get-Process -Id $number -ErrorAction SilentlyContinue
    if (-not $p -or $p.ProcessName -notin 'powershell', 'pwsh') { return $false }
    $since = [datetime]::MinValue
    if ($text -match '(?m)^since (\S+)' -and [datetime]::TryParseExact($Matches[1], 's', [Globalization.CultureInfo]::InvariantCulture, 'None', [ref]$since)) {
        # a start time Windows will not give (another account's process) leaves the answer at yes
        try { if ($p.StartTime -gt $since.AddSeconds(5)) { return $false } } catch { }
    }
    return $true
}

# ---- one unit, in the child ------------------------------------------------------------------------------------------------------------------------------

function New-UnitResult { @{ Lines = New-Object System.Collections.Generic.List[string]; Counts = New-Object System.Collections.Generic.List[string]; Total = 0; Failed = 0; Listed = -1; Fails = 0 } }
function Add-UnitSay($R, [bool]$Ok, [string]$Text) { if (-not $Ok) { $R.Fails++ }; $R.Lines.Add(('{0}  {1}' -f $(if ($Ok) { 'PASS' } else { 'FAIL' }), $Text)) }

# what dotnet test said, as the check has always said it: one line per summary ('Passed!' or 'Failed!'), the failing tests' names under it (with the first lines of
# each one's error), then the aborted-run and no-result lines. Returns $true when it found a summary
function Add-DotnetTestLines($R, [string[]]$Lines, [string]$Prefix, [switch]$Count) {
    $summary = @($Lines | Where-Object { $_ -match '^\s*(Passed|Failed)!\s' })
    foreach ($l in $summary) {
        $t = $l.Trim() -replace '\s+', ' '
        Add-UnitSay $R ($l -match 'Passed!' -and $l -match 'Failed:\s+0,') ($Prefix + $t)
        if ($Count) { $R.Counts.Add('dotnet ' + $Prefix + $t) }
        $mt = [regex]::Match($l, 'Total:\s+(\d+)'); if ($mt.Success) { $R.Total += [int]$mt.Groups[1].Value }
        $mf = [regex]::Match($l, 'Failed:\s+(\d+)'); if ($mf.Success) { $R.Failed += [int]$mf.Groups[1].Value }
    }
    # the failing tests' names, which the summary line does not give ("  Failed Namespace.Class.Method [12 ms]"; the summary lines are "Failed!"), at most 30
    $shown = 0
    for ($i = 0; $i -lt $Lines.Count -and $shown -lt 30; $i++) {
        if ($Lines[$i] -notmatch '^\s*Failed\s+[^!\s].*\[[^\]]*\]\s*$') { continue }
        $R.Lines.Add('      ' + $Lines[$i].Trim()); $shown++
        if ($i + 1 -lt $Lines.Count -and $Lines[$i + 1].Trim() -eq 'Error Message:') {
            $said = 0
            for ($j = $i + 2; $j -lt $Lines.Count -and $said -lt 4; $j++) {
                $e = $Lines[$j].Trim()
                if (-not $e -or $e -eq 'Stack Trace:' -or $e -match '^(Failed|Passed|Skipped)\s') { break }
                $R.Lines.Add('        ' + $e); $said++
            }
        }
    }
    return [bool]$summary.Count
}

# a run dotnet test says was aborted, in any of the words it uses for it
function Test-DotnetAborted([string[]]$Lines) { [bool]@($Lines | Where-Object { $_ -match 'Test Run Aborted|test run was aborted|test host process crashed' }).Count }

# the test projects of the solution that a run of the whole solution said nothing about: neither a summary line nor 'No test matches' names their program (it has
# the project's name). dotnet test prints one or the other for every project it runs, so a silent one did not run, whatever the others said
function Get-SilentProjects([string]$Repo, [string]$Sln, [string[]]$Lines) {
    foreach ($p in @(Get-TestProjects $Repo $Sln)) {
        $dll = [regex]::Escape($p.Name) + '\.dll'
        if (-not @($Lines | Where-Object { $_ -match "^\s*(Passed|Failed|Skipped)!.* - $dll\b" -or $_ -match "^\s*No test matches the given testcase filter.*[\\/ ]$dll\s*$" }).Count) { $p.Name }
    }
}

# every test project said that no test matches the filter, and none skipped one: a skipped test is there, and did not run
function Test-NoSuchTest([string]$Repo, [string]$Sln, [string[]]$Lines) {
    $none = @($Lines | Where-Object { $_ -match '^\s*No test matches the given testcase filter' })
    $none.Count -gt 0 -and -not @($Lines | Where-Object { $_ -match '^\s*(Passed|Failed|Skipped)!' }).Count -and -not @(Get-SilentProjects $Repo $Sln $Lines).Count
}

# dotnet test's own exit code: a run that said no FAIL but exited with an error (a test host that ended after its summary, an abort in words the lines above do
# not know, a logger that could not write) is a FAIL that says so. It exits 0 when no test matches the filter, so that needs no exception
function Add-DotnetExit($R, [int]$Code, [string]$Prefix) {
    if ($Code -ne 0 -and -not $R.Fails) { Add-UnitSay $R $false ($Prefix + "dotnet test exited $Code, though it said no test failed") }
}

# the groups a script test is run in, side by side, or $null when tests\check-parts.json does not split it (sgc-shared#254): {"scripts": {"<file>": [["<name>", ...],
# ...]}}, the listed groups and one more with every name no group lists. The names are a Pester file's Describes, and Test-PushGate.ps1's sections (Enter-Section). The names are read from the file itself, so a new one is never left out.
# Returns @{ Groups; Problem }: a listed name the file has not, one listed twice, two of one name, one whose name is not plain text, and a case outside every section are problems
function Read-ScriptParts([string]$Repo, [string]$TestFile) {
    $config = Join-Path $Repo 'tests\check-parts.json'
    if (-not (Test-Path -LiteralPath $config)) { return $null }
    try { $json = Get-Content -LiteralPath $config -Raw | ConvertFrom-Json } catch { return @{ Groups = @(); Problem = 'tests\check-parts.json does not read as JSON' } }
    if (-not $json.scripts -or -not $json.scripts.PSObject.Properties[$TestFile]) { return $null }
    $problems = @(); $word = if ($TestFile -eq 'Test-PushGate.ps1') { 'Enter-Section' } else { 'Describe' }
    $listed = New-Object System.Collections.ArrayList
    foreach ($g in @($json.scripts.$TestFile)) { [void]$listed.Add([string[]]@($g)) }
    $ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $Repo "tests\$TestFile"), [ref]$null, [ref]$null)
    $has = @(foreach ($d in $ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.CommandAst] -and $a.GetCommandName() -eq $word }, $true)) {
        $name = if ($d.CommandElements.Count -gt 1) { $d.CommandElements[1] }
        if ($name -is [System.Management.Automation.Language.StringConstantExpressionAst]) { $name.Value } else { $problems += "the $word at line $($d.Extent.StartLineNumber) has no plain name" }
    })
    # a Describe called by a longer name (Pester\Describe) or by an alias would be in no group
    foreach ($d in $ast.FindAll({ param($a) ($a -is [System.Management.Automation.Language.CommandAst] -and [string]$a.GetCommandName() -like "*\$word") -or ($a -is [System.Management.Automation.Language.StringConstantExpressionAst] -and $a.Value -eq $word -and -not ($a.Parent -is [System.Management.Automation.Language.CommandAst] -and $a.Parent.CommandElements[0] -eq $a)) }, $true)) { $problems += "line $($d.Extent.StartLineNumber) names $word in a way the groups cannot follow: write it plainly" }
    # a section stands right under the script's try, and nothing else does: a case outside them would run in every part, and one inside another only with that other
    if ($word -eq 'Enter-Section') {
        $try = @($ast.EndBlock.Statements | Where-Object { $_ -is [System.Management.Automation.Language.TryStatementAst] })
        $odd = @($try | ForEach-Object { $_.Body.Statements } | Where-Object { -not ($_ -is [System.Management.Automation.Language.IfStatementAst] -and $_.Clauses.Count -eq 1 -and -not $_.ElseClause -and $_.Clauses[0].Item1.PipelineElements.Count -eq 1 -and $_.Clauses[0].Item1.PipelineElements[0] -is [System.Management.Automation.Language.CommandAst] -and $_.Clauses[0].Item1.PipelineElements[0].GetCommandName() -eq $word) })
        $loose = @($ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.CommandAst] -and $a.GetCommandName() -eq 'Assert' }, $true) | Where-Object {
            for ($p = $_.Parent; $p; $p = $p.Parent) { if ($p -is [System.Management.Automation.Language.FunctionDefinitionAst] -or $p -is [System.Management.Automation.Language.CatchClauseAst] -or ($try.Count -and $p -eq $try[0].Body)) { break } }
            -not $p
        })
        foreach ($l in $loose) { $problems += "line $($l.Extent.StartLineNumber) stands outside every section" }
        if ($try.Count -ne 1) { $problems += "$TestFile has $($try.Count) try blocks at its top, not one" }
        elseif ($odd.Count) { $problems += "line $($odd[0].Extent.StartLineNumber) stands outside every section" }
        elseif ($has.Count -ne $try[0].Body.Statements.Count) { $problems += 'a section stands inside another' }
    }
    $all = @($listed | ForEach-Object { $_ })
    foreach ($n in @($has | Group-Object | Where-Object { $_.Count -gt 1 })) { $problems += "two ${word}s are named '$($n.Name)'" }
    foreach ($n in @($all | Group-Object | Where-Object { $_.Count -gt 1 })) { $problems += "'$($n.Name)' is listed twice" }
    foreach ($n in $all) { if ($has -cnotcontains $n) { $problems += "'$n' is listed, but $TestFile has no such $word" } }
    $rest = [string[]]@($has | Where-Object { $all -cnotcontains $_ })
    if ($rest.Count) { [void]$listed.Add($rest) }
    if (@($listed | Where-Object { -not $_.Count }).Count) { $problems += 'an empty group is listed' }
    @{ Groups = $listed; Problem = $(if ($problems.Count) { "tests\check-parts.json, ${TestFile}: " + ($problems -join '; ') } else { '' }) }
}

# One Pester file in its own Windows PowerShell; the exit code is the number of failures. The file's path reaches the script block as an argument, through the
# child's environment, and is never pasted into the command's text: an apostrophe in the path of the checkout is then only a letter.
# With $Names only those Describes run (Pester takes them as patterns, so each is escaped). Every Describe that ran a case is named on a line of its own.
function Invoke-PesterFile([string]$File, [string]$Label, [string[]]$Names) {
    $savedArgs = $env:SGC_PESTER_FILE, $env:SGC_PESTER_LABEL, $env:SGC_PESTER_NAMES
    $env:SGC_PESTER_FILE = $File; $env:SGC_PESTER_LABEL = $Label
    $env:SGC_PESTER_NAMES = (@($Names | Where-Object { $_ } | ForEach-Object { [System.Management.Automation.WildcardPattern]::Escape($_) }) -join "`n")
    $command = '& { param($File, $Label) Import-Module Pester -MaximumVersion 4.99 -ErrorAction Stop; $only = @{}; if ($env:SGC_PESTER_NAMES) { $only.TestName = $env:SGC_PESTER_NAMES -split [char]10 }; $r = Invoke-Pester -Script $File -PassThru @only; $r.TestResult | ForEach-Object { $_.Describe } | Select-Object -Unique | ForEach-Object { ''DESCRIBED '' + $_ }; ''{0}: {1} passed, {2} failed'' -f $Label, $r.PassedCount, $r.FailedCount; exit $r.FailedCount } $env:SGC_PESTER_FILE $env:SGC_PESTER_LABEL'
    try { Invoke-Program (Get-WindowsPowerShell) @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $command) }
    finally { $env:SGC_PESTER_FILE, $env:SGC_PESTER_LABEL, $env:SGC_PESTER_NAMES = $savedArgs }
}

# the Python the review tools run on (tools\claude\ClaudeTools.ps1 makes it, with every package pinned by its hash, on first use and when the pins change), and why
# there is none. Asked of a Windows PowerShell of its own: that file sets strict mode for whoever loads it
function Get-ClaudePython([string]$Folder) {
    $script = Join-Path $Folder 'ClaudeTools.ps1'
    if (-not (Test-Path -LiteralPath $script -PathType Leaf)) { return '', "$script is not there" }
    $saved = $env:SGC_CLAUDE_TOOLS; $env:SGC_CLAUDE_TOOLS = $script
    $command = '& { $ErrorActionPreference = ''Stop''; try { . $env:SGC_CLAUDE_TOOLS; ''PYTHON '' + (Get-SgcClaudePython) } catch { ''WHY '' + $_.Exception.Message; exit 1 } }'
    try { $out = @(Invoke-Program (Get-WindowsPowerShell) @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $command)); $code = $LASTEXITCODE }
    finally { $env:SGC_CLAUDE_TOOLS = $saved }
    $path = [string](@($out | Where-Object { $_ -clike 'PYTHON ?*' } | Select-Object -Last 1) -replace '^PYTHON ', '')
    if ($code -eq 0 -and $path -and (Test-Path -LiteralPath $path -PathType Leaf)) { return $path, '' }
    $said = @($out | Where-Object { $_ -clike 'WHY ?*' } | Select-Object -Last 1) -replace '^WHY ', ''
    '', $(if ($said) { [string]$said } else { "no Python (exit code $code): " + ((@($out | Where-Object { $_ -match '\S' }) | Select-Object -Last 3) -join ' | ') })
}
# the two test files by name, so that one that went is missed, and any other beside them
function Get-ClaudeTests([string]$Folder) {
    @(@('test_review.py', 'test_cachediag.py') + @(Get-ChildItem -LiteralPath $Folder -Filter 'test_*.py' -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) | Select-Object -Unique)
}

# the guard against weakened tests: this repository's (the library), or the one in the library it pins; '' when there is none
function Get-WeakenedGuard([string]$Repo) {
    foreach ($f in 'tools\Test-WeakenedTests.ps1', 'lib\sgc-shared\tools\Test-WeakenedTests.ps1') { $p = Join-Path $Repo $f; if (Test-Path -LiteralPath $p -PathType Leaf) { return $p } }
    ''
}

# what the guard said as the lines of a step: PASS or FAIL with its first line, what it stopped for and what was taken away and said so in full, and the rest,
# which a person should look at, up to twenty lines (all of it is in the step's log)
function Add-GuardLines($R, [string[]]$Out, [int]$Code) {
    $said = @($Out | Where-Object { $_ -match '\S' })
    $ok = $Code -eq 0 -and $said.Count -and $said[0] -match '^Weakened tests: '
    Add-UnitSay $R $ok $(if ($said.Count) { $said[0].Trim() } else { "the guard against weakened tests said nothing (exit code $Code)" })
    $look = $false; $n = 0
    foreach ($l in @($said | Select-Object -Skip 1)) {
        if ($l -match '^To look at') { $look = $true }
        if ($look -and ++$n -gt 21) { continue }
        $R.Lines.Add('      ' + $l.TrimEnd())
    }
    if ($n -gt 21) { $R.Lines.Add("        ... and $($n - 21) more, in the step's log") }
}

# the names of group $Number of a script test and what to call it, or the whole file when there is no number; a FAIL line and nothing when there is no such group
function Get-ScriptGroup($R, [string]$Repo, [string]$TestFile, [string]$Number) {
    if (-not $Number) { return @{ Names = [string[]]@(); Said = $TestFile } }
    $split = Read-ScriptParts $Repo $TestFile
    if (-not $split -or $split.Problem -or [int]$Number -lt 1 -or [int]$Number -gt $split.Groups.Count) { Add-UnitSay $R $false "$TestFile part $Number`: $(if ($split -and $split.Problem) { $split.Problem } else { 'tests\check-parts.json has no such part' })"; return }
    @{ Names = [string[]]@($split.Groups[[int]$Number - 1]); Said = "$TestFile part $Number of $($split.Groups.Count)" }
}
# a group must have run a case of each of its names, and of no other: the output says each on a line of its own, after $Mark
function Add-GroupProblem($R, $Group, [string[]]$Out, [string]$Mark) {
    if (-not $Group.Names.Count) { return }
    $ran = @($Out | Where-Object { $_ -clike "$Mark*" } | ForEach-Object { $_.Substring($Mark.Length) })
    $odd = @($Group.Names | Where-Object { $ran -cnotcontains $_ } | ForEach-Object { "'$_' ran no case" }) + @($ran | Where-Object { $Group.Names -cnotcontains $_ } | ForEach-Object { "'$_' is another part's" })
    if ($odd.Count) { Add-UnitSay $R $false "$($Group.Said)`: $($odd -join '; ')" }
}

# the code checkers: this repository's (the library), or those of the library it pins; '' when there are none
function Get-CodeCheckers([string]$Repo) {
    foreach ($f in 'tools\checkers\Invoke-CodeCheckers.ps1', 'lib\sgc-shared\tools\checkers\Invoke-CodeCheckers.ps1') {
        $p = Join-Path $Repo $f
        if (Test-Path -LiteralPath $p -PathType Leaf) { return $p }
    }
    ''
}

# what the code checkers said, as the lines of a step: exactly one PASS, FAIL or SKIP line for each of the four, and an exit code that agrees
function Add-CheckerLines($R, [string[]]$Out, [int]$Code) {
    foreach ($l in $Out) {
        if ($l -cmatch '^(PASS|FAIL|SKIP)  |^      ') { $R.Lines.Add($l) }
        if ($l -cmatch '^FAIL  ') { $R.Fails++ }
    }
    if ($R.Fails -ne $Code) { Add-UnitSay $R $false "the code checkers ended with exit code $Code after $($R.Fails) FAIL line(s)" }
    if ($Code) { return }
    foreach ($name in 'golangci-lint', 'zizmor', 'PSScriptAnalyzer', 'InspectCode') {
        $lines = @($Out | Where-Object { $_ -cmatch "^(PASS|SKIP)  ${name}: " })
        if ($lines.Count -ne 1) { Add-UnitSay $R $false "the code checker $name said nothing of what it found" }
    }
}

# runs one unit and writes output.log and result.txt into $Dir; returns the number of FAIL lines
function Invoke-CheckUnit([string]$Name, [string]$Dir, [string]$Repo, [string]$Dotnet, [string]$Sln, [bool]$Quick, [bool]$EmulateAll) {
    New-Item -ItemType Directory -Force -Path $Dir | Out-Null
    $R = New-UnitResult
    $out = @()
    $kind, $arg1, $arg2 = $Name -split ':', 3
    $tests = { param($p) @(Get-TestProjects $Repo $Sln) | Where-Object { $_.Name -eq $p } | Select-Object -First 1 }
    switch ($kind) {
        'pd' {
            $pdScript = Get-PersonalDataScript $Repo
            # in this process, as the Build runs it; *>&1 keeps what it says with Write-Host, and an
            # error it throws (it runs with $ErrorActionPreference Stop) is a FAIL here, not the end of the check
            try {
                $out = @(& $pdScript -GenericOnly -Tracked -Repo $Repo *>&1 | ForEach-Object { [string]$_ })
                $clean = ($LASTEXITCODE -eq 0)
            }
            catch { $out = @("it stopped: $($_.Exception.Message)"); $clean = $false }
            Add-UnitSay $R $clean ("the personal-data check's generic rules on every tracked file, as the Build runs them" + $(if (-not $clean) { ': ' + (($out | Where-Object { $_.Trim() } | Select-Object -First 3) -join ' | ') }))
        }
        { $_ -in 'pushgate', 'attest', 'chappaai' } {
            $file = @{ pushgate = 'Test-PushGate.ps1'; attest = 'Test-AuditAttestation.ps1'; chappaai = 'Test-Chappaai.ps1' }[$kind]
            # pushgate:<n>: one group of the file's sections
            $g = Get-ScriptGroup $R $Repo $file $arg1; if (-not $g) { break }
            $savedOnly = $env:SGC_PUSHGATE_SECTIONS; $env:SGC_PUSHGATE_SECTIONS = $g.Names -join "`n"
            try { $out = @(Invoke-Program (Get-WindowsPowerShell) @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Repo "tests\$file"))); $code = $LASTEXITCODE }
            finally { $env:SGC_PUSHGATE_SECTIONS = $savedOnly }
            # the push gate's tests end with their count on a line of its own; the text of a case is never taken for it
            $count = if ($kind -eq 'pushgate') { '^\d+ passed, \d+ failed$' } else { '\d+ passed, \d+ failed' }
            $last = ($out | Where-Object { $_ -match $count } | Select-Object -Last 1)
            $counted = [bool]$last   # what is said when there is none quotes the output, and that may hold the words of a count
            if (-not $counted) { $last = 'printed no count of passed and failed tests: ' + ((@($out | Where-Object { [string]$_ -match '\S' }) | Select-Object -Last 3) -join ' | ') }
            Add-UnitSay $R ($counted -and $code -eq 0 -and $last -match '(?<!\d)[1-9]\d* passed, 0 failed') "$($g.Said)`: $last"
            $R.Counts.Add("other $($g.Said)`: $last")
            Add-GroupProblem $R $g $out 'SECTION '
            $mc = [regex]::Match([string]$last, '(\d+) passed, (\d+) failed'); if ($counted -and $mc.Success) { $R.Total += [int]$mc.Groups[1].Value + [int]$mc.Groups[2].Value; $R.Failed += [int]$mc.Groups[2].Value }
            foreach ($l in @($out | Where-Object { $_ -match '^\s*FAIL\s' } | Select-Object -First 20)) { $R.Lines.Add('      ' + $l.Trim()) }
        }
        'checkers' {
            $pwsh = Get-Command pwsh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
            if (-not $pwsh) { Add-UnitSay $R $false 'the code checkers need PowerShell 7. Get it with: winget install Microsoft.PowerShell'; break }
            $out = @(Invoke-Program $pwsh.Source @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Get-CodeCheckers $Repo), '-Repo', $Repo))
            Add-CheckerLines $R $out $LASTEXITCODE
        }
        'weakened' {
            $out = @(Invoke-Program (Get-WindowsPowerShell) @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Get-WeakenedGuard $Repo), '-Repo', $Repo))
            Add-GuardLines $R $out $LASTEXITCODE
            # a commit can change the guard as well as the tests, and what it changed says nothing of itself: said here
            $own = @(Get-GitLines $Repo @('log', '--no-show-signature', '--format=%h', 'origin/main..HEAD', '--', 'tools/Test-WeakenedTests.ps1', 'tools/SgcTestSource.cs'))
            if ($own.Count) { $R.Lines.Add('      the guard itself changed, read it: ' + ($own -join ', ')) }
        }
        'claude' {
            # sgc-shared#255: the tests of the review tools (tools\claude), with the Python those tools run on. The library's own: no app carries the folder.
            # No Python is a FAIL that says so, never a step left out
            $folder = Join-Path $Repo 'tools\claude'
            $py, $why = Get-ClaudePython $folder
            if (-not $py) { Add-UnitSay $R $false "the tests of tools\claude did not run: $why"; break }
            foreach ($file in @(Get-ClaudeTests $folder)) {
                $path = Join-Path $folder $file
                if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { Add-UnitSay $R $false "tools\claude\$file is not there"; continue }
                $said = @(Invoke-Program $py @('-I', $path)); $code = $LASTEXITCODE; $out = @($out) + $said
                $last = [string]($said | Where-Object { $_ -match '\S' } | Select-Object -Last 1)
                $counted = $last -match '^(\d+) passed, (\d+) failed$'
                if ($counted) { $R.Total += [int]$Matches[1] + [int]$Matches[2]; $R.Failed += [int]$Matches[2] }
                else { $last = "ended with exit code $code and no count of passed and failed tests: " + ((@($said | Where-Object { $_ -match '\S' }) | Select-Object -Last 3) -join ' | ') }
                Add-UnitSay $R ($counted -and $code -eq 0 -and $last -match '^[1-9]\d* passed, 0 failed$') "tools\claude\$file`: $last"
                $R.Counts.Add("other $file`: $last")
                foreach ($l in @($said | Where-Object { $_ -match '^FAIL\s' } | Select-Object -First 20)) { $R.Lines.Add('      ' + $l.Trim()) }
            }
        }
        { $_ -in 'lifecycle', 'signoff', 'guard', 'checkertests' } {
            $label, $file = @{ lifecycle = @('Lifecycle', 'Lifecycle.Tests.ps1'); signoff = @('SignOff', 'AuditSignOff.Tests.ps1'); guard = @('WeakenedTests', 'WeakenedTests.Tests.ps1')
                checkertests = @('CodeCheckers', 'CodeCheckers.Tests.ps1') }[$kind]
            # signoff:<n>: one group of the file's Describes, and it must have run each of them and no other
            $g = Get-ScriptGroup $R $Repo $file $arg1; if (-not $g) { break }
            $out = @(Invoke-PesterFile (Join-Path $Repo "tests\$file") $label $g.Names)
            $code = $LASTEXITCODE
            $last = ($out | Where-Object { $_ -match "^$label`: \d+ passed, \d+ failed" } | Select-Object -Last 1)
            if (-not $last) { $last = 'did not run: ' + (($out | Select-Object -Last 3) -join ' ') }
            $text = $last -replace "^$label`: ", ''
            Add-UnitSay $R ($code -eq 0 -and $text -match '^[1-9]\d* passed, 0 failed') "$($g.Said)`: $text"
            $R.Counts.Add("other $($g.Said)`: $text")
            Add-GroupProblem $R $g $out 'DESCRIBED '
            $mc = [regex]::Match($text, '^(\d+) passed, (\d+) failed'); if ($mc.Success) { $R.Total += [int]$mc.Groups[1].Value + [int]$mc.Groups[2].Value; $R.Failed += [int]$mc.Groups[2].Value }
            foreach ($l in @($out | Where-Object { $_ -match '^\s*\[-\]' } | Select-Object -First 20)) { $R.Lines.Add('      ' + $l.Trim()) }
        }
        'small' {
            # the window tests whose answer depends on the screen (marked [Trait("Screen", "Size")]) once more on the small screen GitHub's runner has (1024 x 768),
            # emulated: the parent set SGC_EMULATE_SMALL_SCREEN for this unit only. -EmulateAll leaves the Screen=Size mark out of the filter
            $emulated = if ($EmulateAll) { if ($Quick) { @('--filter', 'Tier!=Slow') } else { @() } } else { @('--filter', $(if ($Quick) { 'Tier!=Slow&Screen=Size' } else { 'Screen=Size' })) }
            # and at its 100% scaling, whatever this PC's is: Windows draws a program started with __COMPAT_LAYER=DPIUNAWARE at 100%, and so the ones it starts. Frames
            # and rounding differ by a unit or two between 100% and 150%, and tests that passed here failed there. It is set here, not by the parent: Windows
            # PowerShell started with it no longer has it for what it starts
            $env:__COMPAT_LAYER = 'DPIUNAWARE'
            try {
                $out = @(Invoke-Program $Dotnet (@('test', $Sln, '-c', 'Release', '--no-build', '--nologo', '-m:1') + @($emulated | Where-Object { $_ })))
                $code = $LASTEXITCODE
            } finally { Remove-Item Env:\__COMPAT_LAYER -ErrorAction SilentlyContinue }
            $found = Add-DotnetTestLines $R $out 'on the runner''s small screen, emulated: '
            # a repository whose tests make up no screen (MALP's, so far) has no test marked Screen=Size: dotnet then says so for each test project and exits 0, which
            # is a pass. A project that says nothing at all did not run, though another one had no such test
            $silent = @(Get-SilentProjects $Repo $Sln $out)
            $nothing = ($code -eq 0 -and -not $EmulateAll -and (Test-NoSuchTest $Repo $Sln $out))
            if ($nothing) { Add-UnitSay $R $true 'on the runner''s small screen, emulated: no test in this repository is marked [Trait("Screen", "Size")], so there is nothing to run again' }
            elseif ($silent.Count) { Add-UnitSay $R $false ('on the runner''s small screen, emulated: no result from ' + ($silent -join ', ') + ': did it run?') }
            elseif (-not $found) { Add-UnitSay $R $false 'on the runner''s small screen, emulated: no test results found (no test is marked [Trait("Screen", "Size")], or the run was aborted?)' }
            foreach ($l in @($out | Where-Object { $_ -match '^\s*Skipped!' })) { $R.Lines.Add('      every test skipped: ' + ($l.Trim() -replace '\s+', ' ')) }
            if (Test-DotnetAborted $out) { Add-UnitSay $R $false 'a test run on the small screen was aborted' }
            Add-DotnetExit $R $code 'on the runner''s small screen, emulated: '
        }
        'debug' {
            # the build-output checks are not blind: on a Debug build, which keeps real paths, the /_/ and user-folder checks must find them. The Release build is mapped
            # to /_/, so these tests skip there and on GitHub; this is the one place they run (each repository's *.BuildOutputTests DebugBuildStillNamesItsFolder).
            # The parent made the Debug build before the units started, so no two programs build at once
            $out = @(Invoke-Program $Dotnet @('test', $Sln, '-c', 'Debug', '--no-build', '--nologo', '-m:1', '--filter', 'FullyQualifiedName~DebugBuildStillNamesItsFolder'))
            $code = $LASTEXITCODE
            $summary = @($out | Where-Object { $_ -match '^\s*(Passed|Failed)!\s' })
            $ran = @($summary | Where-Object { $_ -match 'Passed:\s+[1-9]' })
            $ok = ($summary.Count -gt 0) -and -not @($summary | Where-Object { $_ -notmatch 'Passed!' -or $_ -notmatch 'Failed:\s+0,' }).Count
            foreach ($l in $summary) { $mt = [regex]::Match($l, 'Total:\s+(\d+)'); if ($mt.Success) { $R.Total += [int]$mt.Groups[1].Value }; $mf = [regex]::Match($l, 'Failed:\s+(\d+)'); if ($mf.Success) { $R.Failed += [int]$mf.Groups[1].Value } }
            $silent = @(Get-SilentProjects $Repo $Sln $out)
            $nothing = ($code -eq 0 -and (Test-NoSuchTest $Repo $Sln $out) -and -not @($out | Where-Object { $_ -match ' error [A-Z]+\d+' }).Count)
            if ($nothing) { Add-UnitSay $R $true 'the Debug build still names its folder: no such test in this repository' }
            else { Add-UnitSay $R ($ok -and $ran.Count -gt 0) ('the Debug build still names its folder, so the build-output checks can see one: ' + $(if ($summary.Count) { ($summary | ForEach-Object { $_.Trim() -replace '\s+', ' ' -replace ', Duration: .*$', '' }) -join ' ; ' } else { (@($out | Where-Object { $_ -match ' error [A-Z]+\d+' } | Select-Object -First 1) + @('no test results') | Select-Object -First 1).Trim() })) }
            foreach ($l in @($out | Where-Object { $_ -match '^\s*Failed\s+[^!\s].*\[[^\]]*\]\s*$' } | Select-Object -First 10)) { $R.Lines.Add('      ' + $l.Trim()) }
            if ($summary.Count -and $silent.Count) { Add-UnitSay $R $false ('the Debug build still names its folder: no result from ' + ($silent -join ', ') + ': did it run?') }
            # the test skips itself on a build that names no folder, which is what this step is there to find; with no other result the line above is that FAIL
            foreach ($l in @($out | Where-Object { $_ -match '^\s*Skipped!' } | ForEach-Object { $_.Trim() -replace '\s+', ' ' })) {
                if ($summary.Count) { Add-UnitSay $R $false "the Debug build still names its folder: the test was skipped: $l" } else { $R.Lines.Add("      the test was skipped: $l") }
            }
            if (Test-DotnetAborted $out) { Add-UnitSay $R $false 'the Debug build''s test run was aborted' }
            Add-DotnetExit $R $code 'the Debug build still names its folder: '
        }
        { $_ -in 'test', 'part', 'fast', 'class' } {
            $p = & $tests $arg1
            if (-not $p) { Add-UnitSay $R $false "$arg1`: no such test project in the solution"; break }
            $filter = @(); $prefix = ''; $trx = @()
            if ($kind -eq 'test' -and $Quick) { $filter = @('--filter', 'Tier!=Slow') }
            if ($kind -eq 'fast') { $filter = @('--filter', 'Tier!=Window&Tier!=Slow') }
            if ($kind -eq 'class') { $filter = @('--filter', "FullyQualifiedName~.$arg2.") }
            if ($kind -eq 'part') {
                $config = (Read-CheckParts $Repo).Projects[$arg1]
                if (-not $config) { Add-UnitSay $R $false "$arg1 part $arg2`: tests\check-parts.json does not split it"; break }
                $m = $config.Parts.Count + 1
                $filter = @('--filter', (Get-PartFilter $arg1 $config.Parts $config.EveryPart ([int]$arg2)))
                $prefix = "$arg1 part $arg2 of $m`: "
            }
            # a part's and a fast run's results: for the parts guard, and for fast.ps1's count of the tests it left to the full check
            if ($kind -in 'part', 'fast') { $trx = @('--logger', 'trx;LogFileName=results.trx', '--results-directory', $Dir) }
            $out = @(Invoke-Program $Dotnet (@('test', $p.Path, '-c', 'Release', '--no-build', '--nologo', '-m:1') + $filter + $trx))
            $code = $LASTEXITCODE
            $noMatch = @($out | Where-Object { $_ -match '^\s*No test matches the given testcase filter' }).Count -gt 0
            $found = Add-DotnetTestLines $R $out $prefix -Count:($kind -in 'test', 'part')
            $nothing = ($code -eq 0 -and -not $found -and $noMatch -and ($kind -eq 'fast' -or ($kind -eq 'test' -and $Quick)))
            if ($nothing -and $kind -eq 'fast') { Add-UnitSay $R $true "$arg1`: every test is marked Tier=Window or Tier=Slow, so the full check runs them all" }
            elseif ($nothing) { Add-UnitSay $R $true "$arg1`: every test is marked Tier=Slow, so the quick run has none of them" }
            elseif (-not $found -and $noMatch -and $kind -eq 'class') { Add-UnitSay $R $false "$arg1`: no test in a class named $arg2" }
            elseif (-not $found) { Add-UnitSay $R $false ($prefix + 'no test results found (the run was aborted?)') }
            elseif ($R.Total -eq 0) { Add-UnitSay $R $false ($prefix + 'no test ran') }
            if (Test-DotnetAborted $out) { Add-UnitSay $R $false ($prefix + 'a test run was aborted') }
            Add-DotnetExit $R $code $prefix
        }
        'listing' {
            $p = & $tests $arg1
            if (-not $p) { Add-UnitSay $R $false "$arg1`: no such test project in the solution"; break }
            $out = @(Invoke-Program $Dotnet @('test', $p.Path, '-c', 'Release', '--no-build', '--nologo', '--list-tests'))
            $code = $LASTEXITCODE
            [IO.File]::WriteAllLines((Join-Path $Dir 'listing.txt'), [string[]]$out)
            $R.Listed = @(Get-ListedMethods (Join-Path $Dir 'listing.txt')).Count
            if ($code -ne 0 -or $R.Listed -le 0) { Add-UnitSay $R $false ("the test names of $arg1 could not be listed: " + ((@($out | Where-Object { $_ -match ' error ' } | Select-Object -First 1) + @("dotnet test --list-tests exited $code") | Select-Object -First 1).Trim())) }
        }
        default { Add-UnitSay $R $false "no such step: $Name" }
    }
    # a program that could not be started: why, under the step's FAIL line
    if ($R.Fails) { foreach ($l in @($out | Where-Object { $_ -match "^[^\s:][^:]*$($script:NotStarted)" } | Select-Object -First 3)) { $R.Lines.Add('      ' + ([string]$l).Trim()) } }
    [IO.File]::WriteAllLines((Join-Path $Dir 'output.log'), [string[]]@($out), (New-Object System.Text.UTF8Encoding($false)))
    $text = @($R.Lines) + @($R.Counts | ForEach-Object { "COUNT $_" }) + @("TESTS $($R.Total) $($R.Failed)")
    if ($R.Listed -ge 0) { $text += "LISTED $($R.Listed)" }
    $text += 'END'
    [IO.File]::WriteAllLines((Join-Path $Dir 'result.txt'), [string[]]$text, (New-Object System.Text.UTF8Encoding($false)))
    return $R.Fails
}

# ---- the parent: start the units, run the lanes, read the results ------------------------------------------------------------------------------------------

# one argument as Windows' command-line rules read it back (CommandLineToArgvW): quoted when it has a space or a quote, backslashes before a quote doubled
function ConvertTo-ArgText([string]$a) {
    if ($a -ne '' -and $a -notmatch '[\s"]') { return $a }
    '"' + (($a -replace '(\\*)"', '$1$1\"') -replace '(\\+)$', '$1$1') + '"'
}

# the folder of this run's logs, beside the pass stamps in the git directory (never in the working tree): <common>\sgc-check\logs\<when>-<pid>; fast runs start
# with fast-. The newest five of each kind are kept; an older one is removed only when it is over three hours old, so a run still going is never touched
function New-CheckLogFolder([string]$Common, [string]$Kind = '') {
    $root = Join-Path $Common 'sgc-check\logs'
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    $pattern = if ($Kind) { "^$Kind-\d{8}-\d{6}-\d+$" } else { '^\d{8}-\d{6}-\d+$' }
    $old = @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $pattern } | Sort-Object Name -Descending | Select-Object -Skip 4)
    foreach ($d in $old) { if ($d.LastWriteTime -lt (Get-Date).AddHours(-3)) { Remove-Item -LiteralPath $d.FullName -Recurse -Force -ErrorAction SilentlyContinue } }
    $name = $(if ($Kind) { "$Kind-" }) + (Get-Date).ToString('yyyyMMdd-HHmmss') + "-$PID"
    $dir = Join-Path $root $name
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    return $dir
}

function New-CheckUnit([string]$Name, [string]$LogDir) {
    # After: the units that must have ended before this one starts (the small-screen step runs the same test assemblies, which write the same files)
    @{ Name = $Name; Dir = (Join-Path $LogDir ($Name -replace ':', '-')); Small = ($Name -eq 'small'); Process = $null; Exit = $null; Seconds = 0.0; TimedOut = $false; After = @() }
}

# starts one unit: check.ps1 -Visible -Step, on a desktop of its own through Run-Hidden.ps1 when $Hidden (side by side), in view otherwise (one at a time). Only
# the small-screen unit gets SGC_EMULATE_SMALL_SCREEN, and none starts with __COMPAT_LAYER, which that unit sets for its tests. In view, Run-Hidden's build settings are set here: no build servers or reused nodes outlive the unit
function Start-CheckUnit($Unit, [string]$Repo, [string]$CheckScript, [bool]$Hidden, [string[]]$Pass) {
    New-Item -ItemType Directory -Force -Path $Unit.Dir | Out-Null
    $ps = Get-WindowsPowerShell
    $inner = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $CheckScript, '-Visible', '-Step', $Unit.Name, '-StepDir', $Unit.Dir, '-Repo', $Repo) + @($Pass)
    $list = if ($Hidden) { @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path (Split-Path -Parent $CheckScript) 'Run-Hidden.ps1'), $ps) + $inner } else { $inner }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $ps
    $psi.Arguments = (@($list | ForEach-Object { ConvertTo-ArgText ([string]$_) }) -join ' ')
    $psi.WorkingDirectory = $Repo
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.RedirectStandardInput = $true
    if ($Unit.Small) { $psi.EnvironmentVariables['SGC_EMULATE_SMALL_SCREEN'] = '1' } else { $psi.EnvironmentVariables.Remove('SGC_EMULATE_SMALL_SCREEN') }
    $psi.EnvironmentVariables.Remove('__COMPAT_LAYER')
    if (-not $Hidden) { $psi.EnvironmentVariables['MSBUILDDISABLENODEREUSE'] = '1'; $psi.EnvironmentVariables['UseSharedCompilation'] = 'false'; $psi.EnvironmentVariables['DOTNET_CLI_USE_MSBUILD_SERVER'] = '0' }
    $Unit.Started = Get-Date
    # a unit that cannot be started has ended at once, with a FAIL that says why (Read-CheckUnit), and its lane goes on
    try { $Unit.Process = [System.Diagnostics.Process]::Start($psi) }
    catch { $Unit.Process = $null; $Unit.StartError = $_.Exception.Message; $Unit.Exit = 127; return }
    $Unit.Process.StandardInput.Close()
    $Unit.Out = $Unit.Process.StandardOutput.ReadToEndAsync()
    $Unit.Err = $Unit.Process.StandardError.ReadToEndAsync()
}

# the unit has ended (or was ended): its exit code and what it printed. Every wait has a limit: a program it started that still holds its output (or a unit that
# would not end) is a FAIL that says so (Read-CheckUnit), never a check that hangs
function Complete-CheckUnit($Unit) {
    $ended = $Unit.Process.WaitForExit(60000)
    $Unit.Exit = if ($Unit.TimedOut) { 124 } elseif (-not $ended) { 125 } else { $Unit.Process.ExitCode }
    $Unit.Seconds = ((Get-Date) - $Unit.Started).TotalSeconds
    $console = ''
    $Unit.OutputOpen = -not [System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]@($Unit.Out, $Unit.Err), 60000)
    if ($Unit.OutputOpen) { $console = 'its output was still open a minute after it ended: a program it started still holds it' }
    else { try { $console = [string]$Unit.Out.Result + [string]$Unit.Err.Result } catch { } }
    try { [IO.File]::WriteAllText((Join-Path $Unit.Dir 'console.log'), $console) } catch { }
    $Unit.Process.Dispose()
    $Unit.Process = $null
}

# true while a unit in the After list of $Unit has not ended
function Test-CheckUnitWaits($Unit) { [bool]@(@($Unit.After) | Where-Object { $_ -and $null -eq $_.Exit }).Count }

# runs the lanes side by side: in each lane one unit after another, a unit only once every unit in its After list has ended. A unit still going after
# $TimeoutSeconds is ended with everything it started, and is a FAIL that names it: 40 minutes, four times the longest step, and well inside the 90 minutes
# after which Run-Hidden ends the whole check (which would say only that it ran too long)
function Invoke-CheckLanes($Lanes, [string]$Repo, [string]$CheckScript, [bool]$Hidden, [string[]]$Pass, [int]$TimeoutSeconds = 2400) {
    # reading a step's output holds two threads while it runs: enough of them from the start, or a step that ends waits for its own output (sgc-shared#278).
    # 100 serves 50 programs at once, far more than the lanes run
    $w = 0; $io = 0; [Threading.ThreadPool]::GetMinThreads([ref]$w, [ref]$io); [void][Threading.ThreadPool]::SetMinThreads([math]::Max(100, $w), $io)
    $state = @(foreach ($l in $Lanes) { @{ Units = @($l); Next = 0; Cur = $null } })
    while ($true) {
        $busy = $false
        $waiting = @()
        foreach ($s in $state) {
            if ($s.Cur) {
                $u = $s.Cur
                if (-not $u.Process.HasExited) {
                    if (((Get-Date) - $u.Started).TotalSeconds -lt $TimeoutSeconds) { $busy = $true; continue }
                    $u.TimedOut = $true
                    & (Join-Path ([Environment]::SystemDirectory) 'taskkill.exe') /T /F /PID $u.Process.Id 2>&1 | Out-Null
                    [void]$u.Process.WaitForExit(30000)
                }
                Complete-CheckUnit $u
                $s.Cur = $null
            }
            if ($s.Next -lt $s.Units.Count) {
                $u = $s.Units[$s.Next]
                if (Test-CheckUnitWaits $u) { $waiting += $s; $busy = $true; continue }
                $s.Next++
                Start-CheckUnit $u $Repo $CheckScript $Hidden $Pass
                if ($u.Process) { $s.Cur = $u }
                $busy = $true
            }
        }
        # a unit waiting for units that no lane runs any more would wait for ever: when nothing runs, every lane with units left is waiting, and each still waits
        # (a unit it waits on may have ended later in this same pass), it ends, unstarted, as a FAIL that says so
        if ($waiting.Count -and -not @($state | Where-Object { $_.Cur }).Count -and $waiting.Count -eq @($state | Where-Object { $_.Next -lt $_.Units.Count }).Count -and
            -not @($waiting | Where-Object { -not (Test-CheckUnitWaits $_.Units[$_.Next]) }).Count) {
            foreach ($s in $waiting) { $u = $s.Units[$s.Next]; $s.Next++; $u.Exit = 126 }
        }
        if (-not $busy) { break }
        Start-Sleep -Milliseconds 250
    }
}

# what a unit said, with the guard against a lost result: no result.txt or no END (it crashed or was ended), stopped after the time limit, an exit code that
# does not match its FAIL lines, or no PASS, FAIL or SKIP line (a listing says none when it passes). Returns @{ Lines; Counts; Total; Failed; Listed; Fails }
function Read-CheckUnit($Unit) {
    $R = New-UnitResult
    $file = Join-Path $Unit.Dir 'result.txt'
    $lines = @(if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Encoding UTF8 })
    $label = "the step $($Unit.Name)"
    if ($Unit.TimedOut -or $Unit.Exit -eq 124) { Add-UnitSay $R $false "$label was stopped: it ran past the time limit" }
    elseif ($Unit.Exit -eq 125) { Add-UnitSay $R $false "$label did not end when it was ended" }
    elseif ($Unit.Exit -eq 126) { Add-UnitSay $R $false "$label never started: the steps it runs after never ended" }
    elseif ($Unit.Exit -eq 127) { Add-UnitSay $R $false "$label could not be started: $($Unit.StartError)" }
    elseif ($Unit.OutputOpen) { Add-UnitSay $R $false "$label ended, but a program it started still held its output a minute later" }
    elseif (-not $lines.Count -or $lines[-1] -ne 'END') { Add-UnitSay $R $false "$label left no result (it ended with exit code $($Unit.Exit))" }
    else {
        foreach ($l in $lines) {
            if ($l -eq 'END') { continue }
            if ($l -match '^COUNT (.*)$') { $R.Counts.Add($Matches[1]); continue }
            if ($l -match '^TESTS (\d+) (\d+)$') { $R.Total += [int]$Matches[1]; $R.Failed += [int]$Matches[2]; continue }
            if ($l -match '^LISTED (-?\d+)$') { $R.Listed = [int]$Matches[1]; continue }
            if ($l -match '^FAIL  ') { $R.Fails++ }
            $R.Lines.Add($l)
        }
        $said = @($R.Lines | Where-Object { $_ -match '^(PASS|FAIL|SKIP)  ' }).Count
        if (-not $said -and -not $Unit.Name.StartsWith('listing:')) { Add-UnitSay $R $false "$label said nothing (exit code $($Unit.Exit))" }
        elseif ($Unit.Exit -ne $R.Fails) { Add-UnitSay $R $false "$label ended with exit code $($Unit.Exit), but said $($R.Fails) FAIL line(s)" }
    }
    return $R
}

# where a unit's whole output is: what the tool printed (output.log), else what the unit printed (console.log), else its folder
function Get-CheckUnitLog($Unit) {
    $f = @(@((Join-Path $Unit.Dir 'output.log'), (Join-Path $Unit.Dir 'console.log')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1)
    if ($f.Count) { $f[0] } else { $Unit.Dir }
}

# a unit's lines for the screen, for check.ps1 and fast.ps1 alike: every PASS, FAIL or SKIP line; of the indented detail under them at most 30 lines a unit and
# $Budget.Left in all (a hashtable the caller keeps for its whole run), the rest counted in one line; then, for a unit that failed, the path of its whole output
function Format-CheckUnitLines($R, $Unit, [hashtable]$Budget) {
    $shown = 0; $cut = 0
    foreach ($l in $R.Lines) {
        if ($l -notmatch '^\s') { $l; continue }
        if ($shown -lt 30 -and $Budget.Left -gt 0) { $l; $shown++; $Budget.Left-- } else { $cut++ }
    }
    if ($cut) { "      ... and $cut more line(s) in the full output" }
    if ($R.Fails) { '      full output: ' + (Get-CheckUnitLog $Unit) }
}

function Format-Seconds([double]$s) {
    $s = [math]::Round($s)
    if ($s -lt 60) { return "$s s" }
    return ('{0} m {1} s' -f [math]::Floor($s / 60), ($s % 60))
}
