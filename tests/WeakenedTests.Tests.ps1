# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# WeakenedTests.Tests.ps1 - Pester tests of tools\Test-WeakenedTests.ps1 and its reader, tools\SgcTestSource.cs: what stops a commit that takes tests
# away, what does not, and how a loss that is meant is said. Throwaway repositories; the guard runs in this process.
# Pester 3.4 to 4 (Windows PowerShell 5.1); tests\check.ps1 runs it:
#   powershell -NoProfile -Command "Import-Module Pester -MaximumVersion 4.99; Invoke-Pester tests\WeakenedTests.Tests.ps1"
$guard = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools\Test-WeakenedTests.ps1'
$base = Join-Path ([IO.Path]::GetTempPath()) "sgc-weakened-tests-$PID"

function Invoke-G([string]$Repo, [string[]]$GitArgs) {
    $o = @(& git -C $Repo @GitArgs 2>&1 | ForEach-Object { [string]$_ })
    if ($LASTEXITCODE) { throw "git $($GitArgs -join ' '): $($o -join ' ')" }
    $o -join "`n"
}
# copies a ready folder to a new one; a file outside .git keeps its times, which git compares
function Copy-Ready([string]$From, [string]$To) {
    [void][IO.Directory]::CreateDirectory($To)
    foreach ($d in [IO.Directory]::GetDirectories($From, '*', 'AllDirectories')) { [void][IO.Directory]::CreateDirectory($To + $d.Substring($From.Length)) }
    foreach ($f in [IO.Directory]::GetFiles($From, '*', 'AllDirectories')) {
        $t = $To + $f.Substring($From.Length)
        [IO.File]::Copy($f, $t)
        if ($t -notlike '*\.git\*') { [IO.File]::SetCreationTimeUtc($t, [IO.File]::GetCreationTimeUtc($f)) }
    }
}
# Making a repository starts git six times. The first is made in full and kept; each test gets a copy of its own, which nothing else has touched
$script:made = 0; $script:ready = ''
function New-Repo {
    if (-not $script:ready) { $k = Join-Path $base 'ready'; Initialize-Repo $k; $script:ready = $k }
    $r = Join-Path $base "r$(($script:made++))"
    Copy-Ready $script:ready $r
    $r
}
function Initialize-Repo([string]$r) {
    New-Item -ItemType Directory -Force -Path $r | Out-Null
    [void](Invoke-G $r @('init', '-q', '-b', 'main'))
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'guard-test'), @('commit.gpgsign', 'false'), @('core.autocrlf', 'false'), @('core.hooksPath', 'no-hooks'))) { [void](Invoke-G $r @('config', $kv[0], $kv[1])) }
    foreach ($p in 'P.Tests', 'Q.Tests') { Write-Text $r "tests/$p/$p.csproj" '<Project><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>' }
}
function Write-Text([string]$Repo, [string]$Path, [string]$Text) {
    $f = Join-Path $Repo $Path; New-Item -ItemType Directory -Force -Path (Split-Path -Parent $f) | Out-Null
    [IO.File]::WriteAllText($f, $Text)
}
# commits what is there; returns the commit
function Save-Commit([string]$Repo, [string]$Message = 'a change') {
    $m = Join-Path $base 'message.txt'; [IO.File]::WriteAllText($m, $Message)
    [void](Invoke-G $Repo @('add', '-A')); [void](Invoke-G $Repo @('commit', '-q', '--allow-empty', '-F', $m))
    Invoke-G $Repo @('rev-parse', 'HEAD')
}
function Invoke-Guard([string]$Repo, [string]$From, [hashtable]$More = @{}) {
    $o = @(& $guard -Repo $Repo -Base $From @More 6>&1 | ForEach-Object { [string]$_ })
    [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join "`n") }
}
function Get-Class([string[]]$Body, [string]$Name = 'T') { "namespace N;`npublic class $Name`n{`n" + ($Body -join "`n") + "`n}`n" }
function Get-Fact([string]$Name, [string]$Attribute = 'Fact') { "    [$Attribute]`n    public void $Name() { Assert.True(true); }" }
$three = Get-Class @((Get-Fact 'A'), (Get-Fact 'B'), (Get-Fact 'C'))
$rows = "    [Theory]`n    [InlineData(1)]`n    [InlineData(2)]`n    [InlineData(3)]`n    public void R(int n) => Assert.True(n > 0);"
# one commit that turns the first text of tests/P.Tests/T.cs into the second
function Test-Change([string]$Before, [string]$After, [string]$Message = 'a change') {
    $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $Before; $a = Save-Commit $r
    Write-Text $r 'tests/P.Tests/T.cs' $After; [void](Save-Commit $r $Message)
    Invoke-Guard $r $a
}

try {
    New-Item -ItemType Directory -Force -Path $base | Out-Null

    Describe 'The reader' {
        [void](Invoke-Guard (& { $r = New-Repo; [void](Save-Commit $r); $r }) 'HEAD')   # loads it
        function Read-Source([string]$Text) { [Sgc.Checks.TestSource]::Read($Text) }
        It 'finds each kind of test, its cases, its class and its asserts' {
            $f = Read-Source (Get-Class @((Get-Fact 'A'), $rows, "    [SymlinkFact, Trait(`"a`", `"b`")]`n    public async Task<int> S<T>() { Assert.Equal(1, 1); await Assert.ThrowsAsync<X>(() => F()); }",
                "    [Xunit.TheoryAttribute]`n    [MemberData(nameof(Rows))]`n    [InlineData(new[] { 1, 2 }, `"]`")]`n    internal static void M((int, string)[] x) { }", "    public void NoTest() { Assert.Fail(); }"))
            ($f.Tests | ForEach-Object { "$($_.Key) $($_.Attribute) $($_.Cases) $($_.Lists) $($_.Asserts)" }) -join '; ' | Should Be 'T.A Fact 1 0 1; T.R Theory 3 0 1; T.S SymlinkFact 1 0 2; T.M Theory 1 1 1'
        }
        It 'takes nothing in a comment or a string for a test' {
            $q = '"""'
            $f = Read-Source (Get-Class @('    // [Fact] public void X() { }', '    /* [Fact]', '    public void Y() { } */', "    string a = @`"`n    [Fact]`n    public void Z() { }`"`"`";", "    string b = $q`n    [Fact] public void W() { } `" `n    $q;", '    string c = $"{(x ? "[Fact] public void V() { }" : $@"""{1}")}";', "    char d = '`"', e = '\'', g = '\\';", (Get-Fact 'Real')))
            ($f.Tests | ForEach-Object { $_.Name }) -join ' ' | Should Be 'Real'
            $f.Commented.Count | Should Be 2
        }
        It 'reads the rarer ways to write an attribute, a name and a string' {
            $f = Read-Source (Get-Class @((Get-Fact 'A' 'global::Xunit.Fact'), (Get-Fact 'B' 'method: Fact'), (Get-Fact '@event'), '    string d = $"{x:dd//MM} {global::N.X} {(a ? 1 : 2)}";', (Get-Fact 'E')))
            ($f.Tests | ForEach-Object { $_.Name }) -join ' ' | Should Be 'A B event E'
        }
        It 'does not run for long on a file made to slow it down' {
            foreach ($s in ("[Fact]" + ' ' * 60000 + '!'), ('[ ' * 30000), ('[' + '[1, 2], ' * 9000 + ']'), ("[Fact] public " + 'a ' * 5000 + ';')) { (Measure-Command { [void](Read-Source $s) }).TotalSeconds | Should BeLessThan 5 }
        }
        It 'keeps the tests of nested and neighbouring classes apart' {
            $f = Read-Source ((Get-Class @('    class In {', (Get-Fact 'A'), '    }', (Get-Fact 'A'))) + (Get-Class @((Get-Fact 'A')) 'U'))
            ($f.Tests | ForEach-Object { $_.Key }) -join ' ' | Should Be 'In.A T.A U.A'
        }
    }

    Describe 'Tests that go' {
        It 'stops a commit with a test gone, and names the commit, the file and the test' {
            $r = Test-Change $three (Get-Class @((Get-Fact 'A'), (Get-Fact 'C')))
            $r.Code | Should Be 1; $r.Out | Should Match '[0-9a-f]{7} takes 1 case out of tests/P\.Tests/T\.cs \(B\)'
        }
        It 'stops a commit with a row lost in a comment' {
            $r = Test-Change (Get-Class @($rows)) (Get-Class @($rows.Replace('    [InlineData(2)]', '    // [InlineData(2)]')))
            $r.Code | Should Be 1; $r.Out | Should Match 'R 3 to 2'; $r.Out | Should Match 'inside a comment'
        }
        It 'stops a commit with a whole file gone' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
            Remove-Item -LiteralPath (Join-Path $r 'tests\P.Tests\T.cs'); [void](Save-Commit $r)
            $o = Invoke-Guard $r $a; $o.Code | Should Be 1; $o.Out | Should Match 'takes 3 cases out of tests/P\.Tests/T\.cs'
        }
        It 'stops a test file moved where no test project builds it' {
            foreach ($to in 'docs/T.cs', 'tests/Old.Tests/T.cs') {
                $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent (Join-Path $r $to)) | Out-Null; [void](Invoke-G $r @('mv', 'tests/P.Tests/T.cs', $to)); [void](Save-Commit $r)
                $o = Invoke-Guard $r $a; $o.Code | Should Be 1; $o.Out | Should Match 'takes 3 cases out of'
            }
        }
        It 'stops a project that is no test project any more' {
            foreach ($to in '<Project />', '') {
                $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
                if ($to) { Write-Text $r 'tests/P.Tests/P.Tests.csproj' $to } else { Remove-Item -LiteralPath (Join-Path $r 'tests\P.Tests\P.Tests.csproj') }
                [void](Save-Commit $r); $o = Invoke-Guard $r $a; $o.Code | Should Be 1; $o.Out | Should Match 'takes 3 cases out of tests/P\.Tests/T\.cs'
            }
        }
        It 'counts each commit, so new tests in the next commit hide nothing' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))); [void](Save-Commit $r)
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'), (Get-Fact 'D'))); [void](Save-Commit $r)
            (Invoke-Guard $r $a).Code | Should Be 1
        }
        It 'counts the asserts and tests of the PowerShell, Go and Python test files' {
            $r = New-Repo
            Write-Text $r 'tests/X.ps1' "Assert (1) 'a'`nAssert (2) 'b'`n# Assert (3) 'c'`n"; Write-Text $r 'go/x_test.go' "func TestA(t *testing.T) {}`nfunc TestB(t *testing.T) {}`n"; Write-Text $r 'py/test_x.py' "check(1)`ncheck(2)`n"
            $a = Save-Commit $r
            Write-Text $r 'tests/X.ps1' "Assert (1) 'a'`n# Assert (2) 'b'`n# Assert (3) 'c'`n"; Write-Text $r 'go/x_test.go' "func TestA(t *testing.T) {}`n"; Write-Text $r 'py/test_x.py' "check(1)`n#check(2)`n"
            [void](Save-Commit $r); $o = Invoke-Guard $r $a
            $o.Code | Should Be 1; [regex]::Matches($o.Out, 'takes 1 case out of').Count | Should Be 3
        }
        It 'finds a test that moved between PowerShell, Go or Python files, and does not set one kind of file against another' {
            $r = New-Repo; Write-Text $r 'tests/X.ps1' "Assert (1) 'a'`nAssert (2) 'b'`nDescribe 'd' { It 'does' { 1 | Should Be 1 } }`n"; Write-Text $r 'go/a_test.go' "func TestA(t *testing.T) {}`nfunc TestB(t *testing.T) {}`n"; $a = Save-Commit $r
            Write-Text $r 'tests/X.ps1' "Assert (1) 'a'`n"; Write-Text $r 'tests/Y.ps1' "Describe 'd' { It 'does' {`n 1 | Should Be 1 } }`nAssert  (2) 'b'`n"; Write-Text $r 'go/a_test.go' "func TestA(t *testing.T) {}`n"; Write-Text $r 'go/b_test.go' "func TestB(t *testing.T) {}`n"; $b = Save-Commit $r
            $o = Invoke-Guard $r $a; $o.Out | Should Not Match 'Stopped'; $o.Code | Should Be 0
            Remove-Item -LiteralPath (Join-Path $r 'tests\X.ps1'); Write-Text $r 'py/test_x.py' "check(1)`n"; [void](Save-Commit $r); (Invoke-Guard $r $b).Code | Should Be 1
        }
        It 'passes tests drawn into one and taken apart again, renamed twice, or copied first and taken out next; not a new test in place of an old one that then goes' {
            $f = { param([string[]]$n) Get-Class @($n | ForEach-Object { Get-Fact $_ }) }
            foreach ($q in @(@('A', 'X'), @('A', 'B', 'C'), 0), @(@('A', 'B', 'D'), @('A', 'B', 'E'), 0), @(@('A', 'B', 'X'), @('A', 'B'), 1), @(@('A', 'B', 'C', 'X'), @('A', 'B', 'C'), 0)) {
                $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
                Write-Text $r 'tests/P.Tests/T.cs' (& $f $q[0]); [void](Save-Commit $r); Write-Text $r 'tests/P.Tests/T.cs' (& $f $q[1]); [void](Save-Commit $r)
                "$($q[0]) $((Invoke-Guard $r $a).Code)" | Should Be "$($q[0]) $($q[2])"
            }
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'C')) 'U'); [void](Save-Commit $r); Write-Text $r 'tests/P.Tests/T.cs' (& $f @('A', 'B')); [void](Save-Commit $r)
            (Invoke-Guard $r $a).Code | Should Be 0
        }
        It 'does not let a test that comes back hide another that went' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'B'), (Get-Fact 'C'))); [void](Save-Commit $r); Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))); [void](Save-Commit $r)
            $o = Invoke-Guard $r $a; $o.Code | Should Be 1; $o.Out | Should Match 'takes 1 case out of tests/P\.Tests/T\.cs \(C\)'
        }
        It 'fails when the commit it starts from is not there' { $r = New-Repo; [void](Save-Commit $r); (Invoke-Guard $r 'origin/main').Code | Should Be 1 }
    }

    Describe 'What is no loss' {
        It 'passes a new test in place of an old one, and lists the name that went' {
            $r = Test-Change $three (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'), (Get-Fact 'Renamed')))
            $r.Code | Should Be 0; $r.Out | Should Match 'no longer there: tests/P\.Tests/T\.cs C'
        }
        It 'passes rows that went where as many cases came in the same file, and lists them; not where fewer came' {
            $r = Test-Change (Get-Class @($rows)) (Get-Class @($rows.Replace('    [InlineData(2)]', ''), (Get-Fact 'New')))
            $r.Code | Should Be 0; $r.Out | Should Match 'fewer rows: tests/P\.Tests/T\.cs R, 3 to 2'
            (Test-Change (Get-Class @($rows)) (Get-Class @($rows.Replace("    [InlineData(2)]`n    [InlineData(3)]`n", ''), (Get-Fact 'New')))).Code | Should Be 1
        }
        $listed = "    [Theory]`n    [MemberData(nameof(All))]`n    public void R(int n) => Assert.True(n > 0);"
        It 'passes rows that became a data list, and lists them' { $r = Test-Change (Get-Class @($rows)) (Get-Class @($listed)); $r.Code | Should Be 0; $r.Out | Should Match 'R, 3 to 1 and a data list' }
        It 'passes tests that moved to another file, but not one lost on the way' {
            foreach ($lost in $false, $true) {
                $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'Z')) 'U'); $a = Save-Commit $r
                Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'))); Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'Z'), (Get-Fact 'B'), $(if (-not $lost) { Get-Fact 'C' })) 'U'); [void](Save-Commit $r)
                (Invoke-Guard $r $a).Code | Should Be ([int]$lost)
            }
        }
        It 'does not take a test that moved in for a new one in place of another' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'Z')) 'U'); $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))); Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'C')) 'U'); [void](Save-Commit $r)
            $o = Invoke-Guard $r $a; $o.Code | Should Be 1; $o.Out | Should Match 'takes 1 case out of tests/P\.Tests/U\.cs \(Z\)'
        }
        It 'passes a renamed file' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
            [void](Invoke-G $r @('mv', 'tests/P.Tests/T.cs', 'tests/P.Tests/Other.cs')); [void](Save-Commit $r); (Invoke-Guard $r $a).Code | Should Be 0
        }
        It 'passes a test that a later commit of the same push puts back' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'))); [void](Save-Commit $r); Write-Text $r 'tests/P.Tests/T.cs' $three; [void](Save-Commit $r)
            (Invoke-Guard $r $a).Code | Should Be 0
            # in another file
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'))); [void](Save-Commit $r); Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'B'), (Get-Fact 'C')) 'U'); [void](Save-Commit $r)
            (Invoke-Guard $r $a).Code | Should Be 0
        }
        It 'passes a merge that keeps both sides, and stops one that loses a test both had or one side added' {
            $a, $b, $c, $d, $e = 'A', 'B', 'C', 'D', 'E' | ForEach-Object { Get-Fact $_ }
            foreach ($q in @(@($e, $a, $b, $c, $d), 0), @(@($e, $a, $b, $d), 1), @(@($e, $a, $b, $c), 1), @(@($a, $b, $c, $d), 1)) {
                $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $from = Save-Commit $r
                [void](Invoke-G $r @('switch', '-q', '-c', 'side')); Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @($a, $b, $c, $d)); [void](Save-Commit $r)
                [void](Invoke-G $r @('switch', '-q', 'main')); Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @($e, $a, $b, $c)); [void](Save-Commit $r)
                [void](Invoke-G $r @('merge', '-q', '--no-commit', '-s', 'ours', 'side'))
                Write-Text $r 'tests/P.Tests/T.cs' (Get-Class $q[0]); [void](Save-Commit $r)
                (Invoke-Guard $r $from).Code | Should Be $q[1]
            }
        }
        It 'passes a merge with a side that took a test away and said so' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $from = Save-Commit $r
            [void](Invoke-G $r @('switch', '-q', '-c', 'side')); Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))); [void](Save-Commit $r "a`n`nTests-Removed: #12 T.cs -1 none: it was a double")
            [void](Invoke-G $r @('switch', '-q', 'main')); Write-Text $r 'a.txt' 'a'; [void](Save-Commit $r); [void](Invoke-G $r @('merge', '-q', '-m', 'merge', 'side'))
            (Invoke-Guard $r $from).Code | Should Be 0
        }
        # a merge of two sides that each changed the first files, with what the merge commit then holds ('' takes a file away); returns the guard's answer
        function Test-Merge([hashtable]$Start, [hashtable]$Side, [hashtable]$Main, [hashtable]$Merged, [string]$SideSays = 'a', [string]$MainSays = 'b') {
            $r = New-Repo
            $put = { param($Files) foreach ($f in $Files.Keys) { if ($Files[$f]) { Write-Text $r $f $Files[$f] } elseif (Test-Path -LiteralPath (Join-Path $r $f)) { Remove-Item -LiteralPath (Join-Path $r $f) } } }
            & $put $Start; $from = Save-Commit $r
            [void](Invoke-G $r @('switch', '-q', '-c', 'side')); & $put $Side; [void](Save-Commit $r $SideSays)
            [void](Invoke-G $r @('switch', '-q', 'main')); & $put $Main; [void](Save-Commit $r $MainSays)
            [void](Invoke-G $r @('merge', '-q', '--no-commit', '-s', 'ours', 'side')); & $put $Merged; [void](Save-Commit $r)
            Invoke-Guard $r $from
        }
        $t = 'tests/P.Tests/T.cs'; $u = 'tests/P.Tests/U.cs'; $x = 'tests/X.ps1'
        It 'passes a merge where one side moved the file and the other took a test away or renamed one' {
            $o = Test-Merge @{ $t = $three } @{ $t = ''; $u = $three } @{ $t = (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))) } @{ $t = ''; $u = (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))) } 'a' "b`n`nTests-Removed: #12 T.cs -1 none: it was a double"
            $o.Out | Should Not Match 'Stopped'; $o.Code | Should Be 0
            (Test-Merge @{ $t = $three } @{ $t = ''; $u = $three } @{ $t = $three.Replace(' C(', ' C2(') } @{ $t = ''; $u = $three.Replace(' C(', ' C2(') }).Code | Should Be 0
        }
        It 'passes a merge that words an assert anew when both sides had, and stops one that drops an assert' {
            foreach ($q in @("Assert (4) 'a'`nAssert (2) 'b'`n", 0), @("Assert (4) 'a'`n", 1)) { (Test-Merge @{ $x = "Assert (1) 'a'`nAssert (2) 'b'`n" } @{ $x = "Assert (3) 'a'`nAssert (2) 'b'`n" } @{ $x = "Assert (5) 'a'`nAssert (2) 'b'`n" } @{ $x = $q[0] }).Code | Should Be $q[1] }
        }
        It 'lists what a merge resolved by hand leaves out, and stops one whose own additions hide a loss' {
            $d = Get-Class @((Get-Fact 'D')) 'U'; $dv = Get-Class @((Get-Fact 'D')) 'V'; $v = 'tests/P.Tests/V.cs'; $two = Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))
            $o = Test-Merge @{ $t = $three } @{ $u = $d } @{ 'a.txt' = 'a' } @{ $u = $d; $t = $three.Replace(' C(', ' E(') }
            "$($o.Code) $($o.Out)" | Should Match '^0 [^~]*no longer there, or fewer, after the merge: C'
            $o = Test-Merge @{ $t = $three } @{ $u = $d } @{ $v = $dv } @{ }
            "$($o.Code) $($o.Out)" | Should Match '^0 [^~]*the merge has fewer than both come to: D'
            $o = Test-Merge @{ $t = $three } @{ $u = $d } @{ $v = $dv } @{ $u = $d; $t = $two }
            "$($o.Code) $($o.Out)" | Should Match '^1 [^~]*takes 1 case out of tests/P.Tests/T.cs .C.'
            $o = Test-Merge @{ $t = $three } @{ $u = $d } @{ 'a.txt' = 'a' } @{ $u = $d; $t = $three.Replace('C() { Assert.True(true); }', 'C() { }') }
            "$($o.Code) $($o.Out)" | Should Match '^0 [^~]*fewer asserts: tests/P.Tests/T.cs C, 1 to 0'
        }
        It 'lists what git loses in a merge of its own, tests switched off in one made by hand, and a namesake that goes' {
            $r = New-Repo; Write-Text $r $t $three; Write-Text $r 'tests/P.Tests/readme.md' 'r'; $a = Save-Commit $r; $d = Get-Class @((Get-Fact 'D')) 'U'
            [void](Invoke-G $r @('switch', '-q', '-c', 'side')); [void](Invoke-G $r @('mv', $t, 'tests/Q.Tests/T.cs')); [void](Invoke-G $r @('rm', '-q', 'tests/P.Tests/P.Tests.csproj')); [void](Save-Commit $r)
            [void](Invoke-G $r @('switch', '-q', 'main')); Write-Text $r $u $d; [void](Save-Commit $r); [void](Invoke-G $r @('merge', '-q', '-m', 'm', 'side'))
            $o = Invoke-Guard $r $a; "$($o.Code) $($o.Out)" | Should Match "^0 [^~]*after git's own merge: D"
            (Test-Merge @{ $t = $three } @{ $u = $d } @{ 'a.txt' = 'a' } @{ $u = $d; $t = "#if NEVER`n$three`n#endif`n" }).Out | Should Match 'puts part of a test file under another #if: tests/P.Tests/T.cs'
            (Test-Merge @{ $t = $three } @{ $u = $d } @{ 'a.txt' = 'a' } @{ $u = $d; 'tests/P.Tests/N.cs' = (Get-Class @((Get-Fact 'N')) 'N') }).Out | Should Not Match 'N.cs'
            $w = { param($n) (Get-Class @((Get-Fact $n), (Get-Fact 'B')) 'T1') + (Get-Class @((Get-Fact 'A'), (Get-Fact 'C')) 'T2') }
            $o = Test-Change (& $w 'A') (& $w 'X'); "$($o.Code) $($o.Out)" | Should Match '^0 [^~]*no longer there: tests/P.Tests/T.cs A'
            (Test-Change (& $w 'A') (& $w 'A').Replace('class T1', 'class T9')).Out | Should Not Match 'no longer|puts back'
        }
        It 'lists what it lets go: a loss another commit puts back, and only as many as there were' {
            $r = New-Repo; $y = 'tests/Y.ps1'
            Write-Text $r $x "Assert (1) 'a'`nAssert (3) 'x'`n"; $a = Save-Commit $r
            foreach ($q in @("Assert (1) 'a'`n", "# none`n")) { Write-Text $r $y $q; [void](Save-Commit $r) }
            $o = Invoke-Guard $r $a; "$($o.Code) $($o.Out)" | Should Match '^0 [^~]*takes out what an earlier commit here added: tests/Y.ps1 Assert .1. .a.'
            Write-Text $r $x "Assert (3) 'x'`n"; [void](Save-Commit $r); (Invoke-Guard $r $a).Code | Should Be 1
            Write-Text $r $y "Assert (1) 'a'`n"; [void](Save-Commit $r)
            $o = Invoke-Guard $r $a; "$($o.Code) $($o.Out)" | Should Match '^0 [^~]*takes out what another commit here puts back: tests/X?x?[^ ]*.ps1 Assert .1. .a.'
        }
        It 'takes a test of another kind of file for another test, and a line in a commit that only takes out what the push added' {
            $r = New-Repo; $g = 'p/a_test.go'; Write-Text $r $g "package p`nfunc TestP(t *testing.T) {}`nfunc TestB(t *testing.T) {}`n"; $a = Save-Commit $r
            Write-Text $r $u (Get-Class @((Get-Fact 'TestP')) 'U'); [void](Save-Commit $r); Write-Text $r $g "package p`nfunc TestB(t *testing.T) {}`n"; [void](Save-Commit $r)
            (Invoke-Guard $r $a).Code | Should Be 1
            $r = New-Repo; Write-Text $r $t $three; $a = Save-Commit $r
            Write-Text $r $t $three.Replace('public class T', "public class W { [Fact] public void X() { } }`npublic class T"); $b = Save-Commit $r; Write-Text $r $t $three; [void](Save-Commit $r "b`n`nTests-Removed: #12 T.cs -1 none: it was a double")
            foreach ($q in $a, $b) { (Invoke-Guard $r $q).Code | Should Be 0 }
        }
        It 'stops a merge that drops a test one side added, though another class has one of that name' {
            $v = Get-Class @((Get-Fact 'D')) 'V'
            (Test-Merge @{ $t = $three; $u = $v } @{ $t = (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'), (Get-Fact 'C'), (Get-Fact 'D'))) } @{ 'a.txt' = 'a' } @{ }).Code | Should Be 1
        }
        It 'lists what a moved test lost on the way' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'Z')) 'U'); $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))); Write-Text $r 'tests/P.Tests/U.cs' (Get-Class @((Get-Fact 'Z'), "    [ElevatedFact]`n    public void C() { }") 'U'); [void](Save-Commit $r)
            $o = Invoke-Guard $r $a; $o.Code | Should Be 0; $o.Out | Should Match 'fewer asserts: tests/P\.Tests/U\.cs C, 1 to 0'; $o.Out | Should Match 'may now skip itself: tests/P\.Tests/U\.cs C'
        }
        It 'says so when there is no commit to look at' { $r = New-Repo; [void](Save-Commit $r); $o = Invoke-Guard $r 'HEAD'; $o.Code | Should Be 0; $o.Out | Should Match '0 commit' }
    }

    Describe 'A loss that is meant' {
        $less = Get-Class @((Get-Fact 'A'))
        It 'passes with the issue, the file and the number, and shows it' {
            foreach ($l in 'Tests-Removed: sgc-labs/sgc-shared#12 T.cs -2', 'Tests-Removed: #12 tests/P.Tests/T.cs -2') {
                $r = Test-Change $three $less "a change`n`n$l none: they were doubles`n`nMore words"
                $r.Code | Should Be 0; $r.Out | Should Match "Taken away and said so:`n  [0-9a-f]{7} \S*#12: 2 cases fewer in tests/P\.Tests/T\.cs \(B; C\)\. None: they were doubles(`n|$)"
            }
        }
        It 'stops with another number, another file, no issue, or a line it cannot read' {
            foreach ($l in 'Tests-Removed: #12 T.cs -3', 'Tests-Removed: #12 T.cs -1', 'Tests-Removed: #12 U.cs -2', 'Tests-Removed: T.cs -2', 'Tests-Removed: #0 T.cs -2', 'Tests-Removed: #12 T.cs 2', 'tests-removed: #12 T.cs -2', 'Tests-Skipped: #12 T.cs -2') {
                (Test-Change $three $less "a change`n`n$l").Code | Should Be 1
                (Test-Change $three $less "a change`n`n$l none: they were doubles").Code | Should Be 1
            }
        }
        It 'stops a line that does not say what tests it now, or why nothing has to, and shows both ways' {
            $r = Test-Change $three $less "a change`n`nTests-Removed: #12 T.cs -2"
            $r.Code | Should Be 1
            $r.Out | Should Match "does not say what tests it now, or why nothing has to\. End it like one of these: Tests-Removed: #12 T\.cs -2 now: OtherTests\.cs, or Tests-Removed: #12 T\.cs -2 none: the button is gone"
            $r.Out | Should Not Match 'Put them back'
            foreach ($end in ' now:', ' none:', ' none: ', ' none: gone', ' none: - -', ' none: - gone -', ' none:they were doubles', ' Now: T.cs', ' now T.cs', ' because they were doubles', ' now: T.cs, ', ' now: , T.cs') {
                (Test-Change $three $less "a change`n`nTests-Removed: #12 T.cs -2$end").Code | Should Be 1
            }
            # and one with no line is told all of it
            (Test-Change $three $less).Out | Should Match 'Tests-Removed: owner/repository#123 T\.cs -2 now: OtherTests\.cs \(what tests it now\), or in its place none: and why nothing has to'
        }
        It 'takes a reason of any length, with the marks people write' {
            $why = "the owner's button is gone; 6 of them are in U.cs now, -4 none: tested what it said (twice), " + ('and more words ' * 30).Trim()
            $r = Test-Change $three $less "a change`n`nTests-Removed: #12 T.cs -2 none: $why"
            $r.Code | Should Be 0; $r.Out.Contains("(B; C). None: $why") | Should Be $true
        }
        It 'takes a PowerShell file for a test unless each It in it is skipped whatever happens: <It>' -TestCases @(
            @{ It = "It 'a' -Skip { }"; Code = 1 }; @{ It = "It 'a' { } -Skip"; Code = 1 }; @{ It = "It 'a' -TestCases @(@{ X = 1 }) -Pending { }"; Code = 1 }
            @{ It = "It 'a { b' -Skip { }"; Code = 1 }; @{ It = "It 'a' -Skip:`$true { }"; Code = 1 }
            @{ It = "It 'a' -Skip:(-not `$admin) { }"; Code = 0 }; @{ It = "It 'a' -Skip:`$false { }"; Code = 0 }; @{ It = "It 'says -Skip in its name' { }"; Code = 0 }
        ) {
            param($It, $Code)
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; Write-Text $r 'tests/Run.Tests.ps1' "Describe 'a' { $It }"; $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' $less; [void](Save-Commit $r "a`n`nTests-Removed: #12 T.cs -2 now: Run.Tests.ps1")
            (Invoke-Guard $r $a).Code | Should Be $Code
        }
        It 'keeps the words that start a reason out of the names of the tests that went' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; Write-Text $r 'tests/Run.Tests.ps1' "Assert (1) '(B). None: x'`nAssert (2) 'b'"; $a = Save-Commit $r
            Write-Text $r 'tests/Run.Tests.ps1' "Assert (2) 'b'"; [void](Save-Commit $r "a`n`nTests-Removed: #12 Run.Tests.ps1 -1 now: T.cs")
            $o = Invoke-Guard $r $a; $o.Code | Should Be 0; $o.Out | Should Match 'fewer in tests/Run\.Tests\.ps1 .*Now: tests/P\.Tests/T\.cs'; $o.Out | Should Not Match '\)\. None: '
        }
        It 'takes a short reason with a dash, a slash or an ampersand between its words' {
            foreach ($why in 'removed - duplicate', 'superseded & unused', 'removed / duplicate / gone') { (Test-Change $three $less "a change`n`nTests-Removed: #12 T.cs -2 none: $why").Code | Should Be 0 }
        }
        It 'answers at once to a very long line, and names the commit when the number is no count' {
            $sw = [Diagnostics.Stopwatch]::StartNew()
            foreach ($long in "gone$(' ' * 60000)now", ('a' * 60000)) { [void](Test-Change $three $less "a change`n`nTests-Removed: #12 T.cs -2 none: $long") }
            $sw.Elapsed.TotalSeconds | Should BeLessThan 30
            $r = Test-Change $three $less "a change`n`nTests-Removed: #12 T.cs -99999999999 none: they were doubles"; $r.Code | Should Be 1; $r.Out | Should Match '[0-9a-f]{7}: this line cannot be read'
        }
        It 'lets no mark in a reason become a line of its own' {
            $r = Test-Change $three $less "a change`n`nTests-Removed: #12 T.cs -2 none: gone now$([char]0x25D9)::error::x$([char]0x266A)y$([char]0x2028)z"
            $r.Code | Should Be 0; $r.Out | Should Match 'None: gone now\?::error::x\?y\?z'
        }
        It 'takes a file that holds a test in that same commit for what tests it now: <Why>' -TestCases @(
            @{ Why = 'by its name'; Now = 'U.cs'; Code = 0; Says = 'Now: tests/Q\.Tests/U\.cs' }
            @{ Why = 'by its path'; Now = 'tests/Q.Tests/U.cs'; Code = 0; Says = 'Now: tests/Q\.Tests/U\.cs' }
            @{ Why = 'two of them'; Now = 'U.cs, T.cs'; Code = 0; Says = 'Now: tests/Q\.Tests/U\.cs, tests/P\.Tests/T\.cs' }
            @{ Why = 'a PowerShell test'; Now = 'Run.Tests.ps1'; Code = 0; Says = 'Now: tests/Run\.Tests\.ps1' }
            @{ Why = 'a PowerShell file whose tests are all skipped'; Now = 'Off.Tests.ps1'; Code = 1; Says = 'holds no test that runs' }
            @{ Why = 'a PowerShell file with one that is not'; Now = 'Half.Tests.ps1'; Code = 0; Says = 'Now: tests/Half\.Tests\.ps1' }
            @{ Why = 'one that is not there'; Now = 'Gone.cs'; Code = 1; Says = 'says Gone\.cs tests it now, and that commit has no such file\. .*correct the line or take it out' }
            @{ Why = 'its name in other capitals'; Now = 'u.cs'; Code = 1; Says = 'has no such file' }
            @{ Why = 'the second of two is not there'; Now = 'U.cs, Gone.cs'; Code = 1; Says = 'says Gone\.cs tests it now' }
            @{ Why = 'one with no test in it'; Now = 'Empty.cs'; Code = 1; Says = 'says Empty\.cs tests it now, and it holds no test that runs' }
            @{ Why = 'one whose only test is skipped'; Now = 'Skipped.cs'; Code = 1; Says = 'holds no test that runs' }
            @{ Why = 'one with its test in a comment'; Now = 'Noted.cs'; Code = 1; Says = 'holds no test that runs' }
            @{ Why = 'one that is in no test project'; Now = 'Loose.cs'; Code = 1; Says = 'holds no test that runs' }
            @{ Why = 'one that is no test file'; Now = 'notes.md'; Code = 1; Says = 'holds no test that runs' }
            @{ Why = 'a name two files have'; Now = 'Same.cs'; Code = 1; Says = 'has 2 files of that name: write the path' }
            @{ Why = 'one of them by its path'; Now = 'tests/Q.Tests/Same.cs'; Code = 0; Says = 'Now: tests/Q\.Tests/Same\.cs' }
            @{ Why = 'one a later commit adds'; Now = 'Later.cs'; Code = 1; Says = 'has no such file' }
        ) {
            param($Why, $Now, $Code, $Says)
            $r = New-Repo; $z = Get-Class @((Get-Fact 'Z')) 'U'
            Write-Text $r 'tests/P.Tests/T.cs' $three
            foreach ($f in 'tests/Q.Tests/U.cs', 'tests/P.Tests/Same.cs', 'tests/Q.Tests/Same.cs', 'src/Loose.cs') { Write-Text $r $f $z }
            Write-Text $r 'tests/Q.Tests/Empty.cs' 'public class Empty { }'; Write-Text $r 'notes.md' '[Fact] public void A() { }'
            Write-Text $r 'tests/Q.Tests/Skipped.cs' (Get-Class @((Get-Fact 'S' 'Fact(Skip = "#12")')) 'S'); Write-Text $r 'tests/Q.Tests/Noted.cs' "public class N {`n/*`n$(Get-Fact 'N')`n*/`n}"
            Write-Text $r 'tests/Run.Tests.ps1' "Describe 'a' { It 'b' { 1 | Should Be 1 } }"
            Write-Text $r 'tests/Off.Tests.ps1' "Describe 'a' { It 'b' -Skip { 1 | Should Be 1 }; It 'c' -Pending { 2 | Should Be 2 } }"; Write-Text $r 'tests/Half.Tests.ps1' "Describe 'a' { It 'b' -Skip { 1 | Should Be 1 }; It 'c' { 2 | Should Be 2 } }"
            $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' $less; [void](Save-Commit $r "a change`n`nTests-Removed: #12 T.cs -2 now: $Now")
            Write-Text $r 'tests/Q.Tests/Later.cs' (Get-Class @((Get-Fact 'L')) 'L'); [void](Save-Commit $r)
            $o = Invoke-Guard $r $a
            $o.Out | Should Match $Says; $o.Code | Should Be $Code
        }
        It 'counts only in the commit that takes the tests away' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' $less; [void](Save-Commit $r); [void](Save-Commit $r 'Tests-Removed: #12 T.cs -2 none: they were doubles')
            (Invoke-Guard $r $a).Code | Should Be 1
        }
        It 'stops a line that says a loss there was not' { $r = Test-Change $three $three.Replace('true)', '1 > 0)') "a change`n`nTests-Removed: #12 T.cs -2 none: they were doubles"; $r.Code | Should Be 1; $r.Out | Should Match 'it did not' }
        It 'takes an indented line for an example' { (Test-Change $three $three.Replace('true)', '1 > 0)') "a`n`n    Tests-Removed: #12 T.cs -2").Code | Should Be 0 }
        It 'needs the path when two changed files have one name' {
            foreach ($l in @('T.cs', 1), @('tests/P.Tests/T.cs', 0)) {
                $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; Write-Text $r 'tests/Q.Tests/T.cs' $three; $a = Save-Commit $r
                Write-Text $r 'tests/P.Tests/T.cs' $less; Write-Text $r 'tests/Q.Tests/T.cs' ($three + "`n"); [void](Save-Commit $r "a`n`nTests-Removed: #12 $($l[0]) -2 none: they were doubles")
                (Invoke-Guard $r $a).Code | Should Be $l[1]
            }
        }
    }

    Describe 'Skips and warnings' {
        function Test-File([string]$Text) { $r = New-Repo; Write-Text $r 'src/A.cs' $Text; [void](Save-Commit $r); Invoke-Guard $r 'HEAD' }
        It 'stops a skip that names no issue in its own text' {
            foreach ($s in '"later"', '"see " + Why', 'Why', '"later" /* #12 */', '$"#12{x}"') { (Test-File (Get-Class @((Get-Fact 'A' "Fact(Skip = $s)")))).Code | Should Be 1 }
            (Test-File (Get-Class @((Get-Fact 'A' ('Fact(' + [char]92 + 'u0053kip = "#12")'))))).Code | Should Be 1   # Skip with its first letter written as a code
            (Test-File (Get-Class @((Get-Fact 'A' 'Fact(Timeout = 5, Skip = "waits for sgc-labs/sgc-shared#12")')))).Code | Should Be 0
        }
        It 'stops a warning switched off with no reason beside it' {
            foreach ($bad in "#pragma warning disable CS1`nclass A { }", "#pragma warning disable CS1 //`nclass A { }", '[SuppressMessage("a", "b")] class A { }', '[SuppressMessage("a", "b", Justification = "")] class A { }', '[SuppressMessage("a", "b", Justification = "<Pending>")] class A { }', "[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage(`"a`",`n `"b`")]") { (Test-File $bad).Code | Should Be 1 }
            foreach ($good in "// filled in by Windows`n#pragma warning disable CS1`n#pragma warning disable CS2`nclass A { }", "#pragma warning disable CS1 /* filled in by Windows */`nclass A { }", '[SuppressMessage("a", "b", Justification = Why.Public)] class A { }', "[SuppressMessage(`"a`", `"b`", Justification = `"'x' is public`")] class A { }", "#pragma warning disable CS1 // filled in by Windows`nclass A { }", "// filled in by Windows`n#pragma warning disable CS1`nclass A { }", '[SuppressMessage("a", "b", Justification = "a public name")] class A { }', "class A { string s = `"#pragma warning disable`"; }", "#pragma warning restore CS1`nclass A { }") { (Test-File $good).Code | Should Be 0 }
        }
        It 'lists a test that may skip itself, fewer asserts, and a file that says what is checked' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))); $a = Save-Commit $r
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A' 'ElevatedFact'), (Get-Fact 'B').Replace('Assert.True(true);', ''))); Write-Text $r 'tests/check-parts.json' '{}'; [void](Save-Commit $r)
            $o = Invoke-Guard $r $a; $o.Code | Should Be 0
            Write-Text $r 'go/x_test.go' "func TestA(t *testing.T) {`n`tt.Skip(1)`n}`n"; [void](Save-Commit $r); (Invoke-Guard $r $a).Out | Should Match 'a test may now skip itself: go/x_test\.go'
            foreach ($m in 'may now skip itself: tests/P\.Tests/T\.cs A \[ElevatedFact\]', 'fewer asserts: tests/P\.Tests/T\.cs B, 1 to 0', 'changes what is checked: tests/check-parts\.json') { $o.Out | Should Match $m }
        }
        It 'lists the scripts of the check that change with the library an app pins' {
            $r = New-Repo; Write-Text $r '.gitignore' 'nothing'; $lib = Join-Path $r 'lib/sgc-shared'; New-Item -ItemType Directory -Force -Path $lib | Out-Null
            [void](Invoke-G $lib @('init', '-q', '-b', 'main')); foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'guard-test'), @('commit.gpgsign', 'false'), @('core.autocrlf', 'false'), @('core.hooksPath', 'no-hooks'))) { [void](Invoke-G $lib @('config', $kv[0], $kv[1])) }
            Write-Text $lib 'tests/check.ps1' 'a'; Write-Text $lib 'src/A.cs' 'class A { }'; [void](Save-Commit $lib); $a = Save-Commit $r
            Write-Text $lib 'src/A.cs' 'class B { }'; [void](Save-Commit $lib); $b = Save-Commit $r; (Invoke-Guard $r $a).Out | Should Not Match 'changes what is checked'
            foreach ($f in 'tests/check.ps1', 'tools/Sync-AppFiles.ps1', 'tools/Sync-Shared.ps1', 'tools/Test-ReleaseGate.ps1', 'tests/Some.Tests.ps1', 'tests/Test-PushGate.ps1') { Write-Text $lib $f 'b' }; [void](Save-Commit $lib); $c = Save-Commit $r
            $o = Invoke-Guard $r $b; $o.Code | Should Be 0
            $o.Out | Should Match "changes what is checked: lib/sgc-shared/tests/check\.ps1 \($($c.Substring(0, 7))\); lib/sgc-shared/tools/Sync-AppFiles\.ps1 \($($c.Substring(0, 7))\); lib/sgc-shared/tools/Test-ReleaseGate\.ps1 \($($c.Substring(0, 7))\)(`n|$)"
            Rename-Item -LiteralPath (Join-Path $lib '.git') 'gone'   # a clone without the library
            $o = Invoke-Guard $r $b; $o.Code | Should Be 0; $o.Out | Should Match 'moves the shared library from [0-9a-f]{7} to [0-9a-f]{7}, and what that changes in the check could not be read here'
        }
    }

    Describe 'The real totals' {
        function Get-Line([int]$Total, [int]$Skipped = 0, [string]$Project = 'P.Tests') { "Passed! - Failed: 0, Passed: $($Total - $Skipped), Skipped: $Skipped, Total: $Total, Duration: 1 s - $Project.dll (net11.0)" }
        # a commit with a stamp of $Was, then one with other sources and $Is
        function Test-Totals([string]$Before, [string]$Was, [string]$After, [string]$Is, [string]$Message = 'a change') {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $Before; $a = Save-Commit $r; $st = Join-Path $r '.git\passed'; New-Item -ItemType Directory -Force -Path $st | Out-Null
            [IO.File]::WriteAllText((Join-Path $st $a), "commit: $a`ndotnet: $Was`n"); Write-Text $r 'tests/P.Tests/T.cs' $After; [void](Save-Commit $r $Message)
            Invoke-Guard $r '' @{ Counts = "dotnet: $Is"; Stamps = $st }
        }
        It 'passes totals that follow the sources, up, down or the same' {
            (Test-Totals $three (Get-Line 9) $three (Get-Line 9)).Code | Should Be 0
            (Test-Totals $three (Get-Line 9) (Get-Class @((Get-Fact 'A'))) (Get-Line 7)).Code | Should Be 0
            (Test-Totals (Get-Class @((Get-Fact 'A'))) (Get-Line 7) $three (Get-Line 30)).Code | Should Be 0
        }
        It 'stops a total that fell though the sources did not, and lists one that grew less than they did' {
            $r = Test-Totals $three (Get-Line 9) $three (Get-Line 7); $r.Code | Should Be 1; $r.Out | Should Match '2 fewer than the change in the sources says'
            $r = Test-Totals (Get-Class @((Get-Fact 'A'))) (Get-Line 7) $three (Get-Line 7); $r.Code | Should Be 0; $r.Out | Should Match 'To look at[^#]*2 fewer than'
        }
        It 'stops rows that became a shorter data list' {
            $list = "    [Theory]`n    [MemberData(nameof(All))]`n    public void R(int n) => Assert.True(n > 0);"
            (Test-Totals (Get-Class @($rows)) (Get-Line 9) (Get-Class @($list)) (Get-Line 9)).Code | Should Be 0
            (Test-Totals (Get-Class @($rows)) (Get-Line 9) (Get-Class @($list)) (Get-Line 7)).Code | Should Be 1
        }
        It 'passes a project given another name, and stops one that lost tests on the way' {
            foreach ($q in @(9, 0), @(8, 1)) {
                $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r; $st = Join-Path $r '.git\passed'; New-Item -ItemType Directory -Force -Path $st | Out-Null
                [IO.File]::WriteAllText((Join-Path $st $a), "dotnet: $(Get-Line 9)`n"); [void](Invoke-G $r @('mv', 'tests/P.Tests', 'tests/N.Tests')); [void](Invoke-G $r @('mv', 'tests/N.Tests/P.Tests.csproj', 'tests/N.Tests/N.Tests.csproj')); [void](Save-Commit $r)
                (Invoke-Guard $r '' @{ Counts = "dotnet: $(Get-Line $q[0] 0 'N.Tests')"; Stamps = $st }).Code | Should Be $q[1]
            }
        }
        It 'knows a project by the name of what it builds, and by its test project where a folder holds two' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/A.csproj' '<Project />'; Write-Text $r 'tests/P.Tests/P.Tests.csproj' '<Project><PropertyGroup><AssemblyName>Other.Tests</AssemblyName></PropertyGroup><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>'
            Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r; $st = Join-Path $r '.git\passed'; New-Item -ItemType Directory -Force -Path $st | Out-Null; [IO.File]::WriteAllText((Join-Path $st $a), "dotnet: $(Get-Line 9 0 'Other.Tests')`n")
            Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'))); [void](Save-Commit $r)
            (Invoke-Guard $r $a).Code | Should Be 1; (Invoke-Guard $r '' @{ Counts = "dotnet: $(Get-Line 8 0 'Other.Tests')"; Stamps = $st }).Code | Should Be 0
        }
        It 'stops a project that did not run' { (Test-Totals $three (Get-Line 9) $three (Get-Line 9 0 'Q.Tests')).Code | Should Be 1 }
        It 'adds up the parts of a split project' { (Test-Totals $three (Get-Line 9) $three "part 1 of 2: $(Get-Line 5) ; part 2 of 2: $(Get-Line 4)").Code | Should Be 0; (Test-Totals $three (Get-Line 9) $three "part 1 of 2: $(Get-Line 5) ; part 2 of 2: $(Get-Line 3)").Code | Should Be 1 }
        It 'compares with the newest stamp that has every project, when a shorter check left one out' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r; $st = Join-Path $r '.git\passed'; New-Item -ItemType Directory -Force -Path $st | Out-Null
            [IO.File]::WriteAllText((Join-Path $st $a), "dotnet: $(Get-Line 9) ; $(Get-Line 4 0 'Q.Tests')`n"); $b = Save-Commit $r; [IO.File]::WriteAllText((Join-Path $st $b), "dotnet: $(Get-Line 4 0 'Q.Tests')`n"); [void](Save-Commit $r)
            foreach ($q in @(9, 0), @(8, 1)) { (Invoke-Guard $r '' @{ Counts = "dotnet: $(Get-Line $q[0]) ; $(Get-Line 4 0 'Q.Tests')"; Stamps = $st }).Code | Should Be $q[1] }
        }
        It 'lists skips that the tests that may skip themselves account for' {
            $e = Get-Class @((Get-Fact 'A' 'ElevatedFact'), (Get-Fact 'B' 'ElevatedFact')); $r = Test-Totals $e (Get-Line 9) $e (Get-Line 9 2); $r.Code | Should Be 0; $r.Out | Should Match 'can account for them all'
            (Test-Totals $e (Get-Line 9) $e (Get-Line 9 3)).Code | Should Be 1
        }
        It 'stops skips that rose, and lets a new test that skips itself skip' {
            (Test-Totals $three (Get-Line 9 1) $three (Get-Line 9 2)).Code | Should Be 1
            (Test-Totals $three (Get-Line 9 1) (Get-Class @((Get-Fact 'A'), (Get-Fact 'B'), (Get-Fact 'C'), (Get-Fact 'D' 'ElevatedFact'))) (Get-Line 10 2)).Code | Should Be 0
        }
        It 'passes a difference said with the project and the exact number' {
            (Test-Totals $three (Get-Line 9) $three (Get-Line 7) "a`n`nTests-Removed: #12 P.Tests -2 none: the list is shorter").Code | Should Be 0
            (Test-Totals $three (Get-Line 9) $three (Get-Line 7) "a`n`nTests-Removed: #12 P.Tests -1 none: the list is shorter").Code | Should Be 1
            (Test-Totals $three (Get-Line 9) $three (Get-Line 9 1) "a`n`nTests-Skipped: #12 P.Tests +1").Code | Should Be 0
            foreach ($end in ' none: they need rights', ' now: T.cs') { (Test-Change $three $three "a`n`nTests-Skipped: #12 P.Tests +1$end").Out | Should Match 'this line cannot be read' }
        }
        It 'passes when no earlier commit has a stamp, and says so' { $r = New-Repo; [void](Save-Commit $r); $o = Invoke-Guard $r '' @{ Counts = "dotnet: $(Get-Line 9)"; Stamps = (Join-Path $r 'none') }; $o.Code | Should Be 0; $o.Out | Should Match 'were not compared' }
    }

    Describe 'The report' {
        It 'is added to a file as Markdown, with nothing in it that a log takes for a command' {
            $r = New-Repo; Write-Text $r 'tests/P.Tests/T.cs' $three; $a = Save-Commit $r; Write-Text $r 'tests/P.Tests/T.cs' (Get-Class @()); [void](Save-Commit $r "a`n`nTests-Removed: ##[error] <b> ``x``")
            $md = Join-Path $base 'summary.md'; $o = Invoke-Guard $r $a @{ Summary = $md }
            $o.Code | Should Be 1; $o.Out | Should Not Match '##\['
            $t = [IO.File]::ReadAllText($md); $t | Should Match '^### Stopped'; $t | Should Match '(?m)^- [0-9a-f]{7} takes 3 cases'; $t | Should Not Match '<b>.*(?<!\\)<b>'; $t | Should Match '\\<b\\>'
        }
    }
}
finally { if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue } }
