# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# CodeCheckers.Tests.ps1 - Pester tests of tools\checkers and of the step of the check that runs them.
# The four real programs read a throwaway repository.
# Pester 3.4 to 4 (Windows PowerShell 5.1); tests\check.ps1 runs it.
$root = Split-Path -Parent $PSScriptRoot
$checkers = Join-Path $root 'tools\checkers'
$base = Join-Path ([IO.Path]::GetTempPath()) "sgc-code-checkers-$PID"
$repo = Join-Path $base 'a repo'
$dotnet = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'
. (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')

function Write-Text([string]$Path, [string]$Text) {
    $file = Join-Path $repo $Path
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $file))
    [IO.File]::WriteAllText($file, $Text)
}
function Invoke-Tool([string]$Program, [string[]]$Arguments) {
    $said = @(Invoke-Program $Program $Arguments)
    if ($LASTEXITCODE) { throw "$Program $($Arguments -join ' '): $($said -join ' ')" }
    $said
}
function Invoke-G([string[]]$Arguments) { Invoke-Tool 'git' (@('-C', $repo) + $Arguments) }
function Invoke-Checkers([string[]]$How) {
    $said = @(Invoke-Program 'pwsh' (@('-NoProfile', '-File', (Join-Path $checkers 'Invoke-CodeCheckers.ps1'), '-Repo', $repo) + $How))
    [pscustomobject]@{ Code = $LASTEXITCODE; Lines = $said; Text = $said -join "`n" }
}
function Build-Repo {
    $how = '-c', 'Release', '--nologo', '-v:quiet', '--disable-build-servers', '-p:UseSharedCompilation=false'
    [void](Invoke-Tool $dotnet (@('build', (Join-Path $repo 'Stand.sln')) + $how))
}
function Save-Commit([string]$Said) {
    [void](Invoke-G @('add', '-A'))
    [void](Invoke-G @('commit', '-q', '-m', $Said))
}

$window = @'
<UserControl x:Class="Stand.PlantedPart" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Grid>
    <Grid.RowDefinitions><RowDefinition/><RowDefinition/></Grid.RowDefinitions>
    <TextBlock Grid.Row="ROW"/>
  </Grid>
</UserControl>
'@
$workflow = "name: Planted`non: issues`npermissions: {}`njobs:`n  one:`n    runs-on: ubuntu-latest`n    steps:`n      - run: COMMAND`n"
$half = "namespace Stand;`npublic static class Planted`n{`n    public static double Half(int number) => number / DIVISOR;`n}`n"

$odd = "caf$([char]0xE9).PS1"
# the same four kinds of file twice: with a fault each, and right
function Write-Faults {
    Write-Text 'part/planted.go' "package part`n`nimport `"os`"`n`nfunc Planted() { os.Remove(`"a`") }`n"
    Write-Text '.github/workflows/planted.yml' $workflow.Replace('COMMAND', 'echo "${{ github.event.issue.title }}"')
    Write-Text 'planted.ps1' "param(`$Name)`nif (`$Name -eq `$null) { 'none' }`n"
    # an odd name, and no BOM: Windows PowerShell reads it wrong
    Write-Text $odd "param(`$Name)`nif (`$Name -eq `$null) { 'caf$([char]0xE9)' }`n"
    Write-Text 'Stand/Planted.cs' $half.Replace('DIVISOR', '2')
    Write-Text 'Stand/PlantedPart.xaml' $window.Replace('ROW', '5')
}
function Write-Right {
    Write-Text 'part/planted.go' "package part`n`nimport `"os`"`n`nfunc Planted() error { return os.Remove(`"a`") }`n"
    Write-Text '.github/workflows/planted.yml' $workflow.Replace('COMMAND', 'echo hello')
    Write-Text 'planted.ps1' "param(`$Name)`nif (`$null -eq `$Name) { 'none' }`n"
    Write-Text $odd "'cafe'`n"
    Write-Text 'Stand/Planted.cs' $half.Replace('DIVISOR', '2.0')
    Write-Text 'Stand/PlantedPart.xaml' $window.Replace('ROW', '1')
}

try {
    [void][IO.Directory]::CreateDirectory($repo)
    [void](Invoke-G @('init', '-q', '-b', 'main'))
    $settings = @{ 'user.name' = 'Test'; 'user.email' = 'checkers-test'; 'commit.gpgsign' = 'false' }
    $settings += @{ 'core.autocrlf' = 'false'; 'core.hooksPath' = 'no-hooks' }
    foreach ($name in $settings.Keys) { [void](Invoke-G @('config', $name, $settings[$name])) }
    Write-Text '.gitignore' "bin/`nobj/`n"
    Write-Text 'part/go.mod' "module example.test/part`n`ngo 1.27`n"
    # faults that were there before: a change beside them does not bring them up
    Write-Text 'part/other.go' "//go:build !windows`n`npackage part`n"
    Write-Text 'loose/Loose.cs' "class Loose { }`n"
    Write-Text 'part/old.go' "package part`n`nimport `"os`"`n`nfunc Old() { os.Remove(`"b`") }`n"
    Write-Text 'old.ps1' "# it was here before the others`nparam(`$Name)`nif (`$Name -eq `$null) { 'none' }`n"
    $project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>SETTINGS</PropertyGroup></Project>'
    $windows = '<TargetFramework>net11.0-windows</TargetFramework><UseWPF>true</UseWPF>'
    $program = '<TargetFramework>net11.0</TargetFramework><OutputType>Exe</OutputType>'
    $link = '<ItemGroup><Compile Include="..\apart\Linked.cs" Link="Linked.cs" /></ItemGroup></Project>'
    Write-Text 'apart/Linked.cs' "namespace Caller;`npublic static class Linked { }`n"
    Write-Text 'Stand/Stand.csproj' $project.Replace('SETTINGS', $windows)
    Write-Text 'Caller/Caller.csproj' $project.Replace('SETTINGS', $program).Replace('</Project>', $link)
    Write-Text 'Caller/Program.cs' ("using var client = new System.Net.Http.HttpClient();`n" +
        "System.Console.WriteLine(await client.GetStringAsync(new System.Uri(`"http://checkers.invalid/`")));`n")
    [void](Invoke-Tool $dotnet @('new', 'sln', '--format', 'sln', '--name', 'Stand', '--output', $repo))
    $solution = Join-Path $repo 'Stand.sln'
    foreach ($p in 'Stand', 'Caller') { [void](Invoke-Tool $dotnet @('sln', $solution, 'add', (Join-Path $repo "$p\$p.csproj"))) }
    Save-Commit 'before'
    [void](Invoke-G @('update-ref', 'refs/remotes/origin/main', 'HEAD'))

    Describe 'The four code checkers on a repository' {
        It 'says SKIP for each when nothing changed' {
            $r = Invoke-Checkers
            $r.Code | Should Be 0
            @($r.Lines | Where-Object { $_ -match '^SKIP  .+: no change to ' }).Count | Should Be 4
        }
        Write-Faults
        [IO.File]::AppendAllText((Join-Path $repo 'part\old.go'), "`nfunc Beside() int { return 1 }`n")
        [void](Invoke-G @('mv', 'old.ps1', 'old2.ps1'))
        [IO.File]::AppendAllText((Join-Path $repo 'old2.ps1'), "'beside'`n")
        [IO.File]::AppendAllText((Join-Path $repo 'part\other.go'), "`nfunc Other() { }`n")
        [IO.File]::AppendAllText((Join-Path $repo 'loose\Loose.cs'), "class Other { }`n")
        [IO.File]::AppendAllText((Join-Path $repo 'apart\Linked.cs'), "public static class More { }`n")
        Save-Commit 'faults'
        It 'fails when a checker is missing, and names the command that gets it' {
            $r = Invoke-Checkers @('-Folder', (Join-Path $base 'nothing here'))
            $r.Code | Should Be 4
            $said = '^FAIL  .+ could not run: .+ is not on this PC\. Get it with: pwsh .+Get-CodeCheckers\.ps1'
            @($r.Lines | Where-Object { $_ -match $said }).Count | Should Be 4
        }
        It 'fails when a program is not the pinned one' {
            $other = Join-Path $base 'other'
            [void][IO.Directory]::CreateDirectory("$other\zizmor-1.33.1")
            [IO.File]::WriteAllText("$other\zizmor-1.33.1\zizmor.exe", 'another program')
            (Invoke-Checkers @('-Folder', $other)).Text | Should Match 'FAIL  zizmor could not run: .+ is not the pinned zizmor 1\.33\.1'
        }
        It 'fails when it cannot tell what changed' {
            $r = Invoke-Checkers @('-Base', 'origin/gone')
            $r.Code | Should Be 1
            $r.Text | Should Match 'FAIL  the code checkers could not run: git could not say what changed since origin/gone'
        }
        Build-Repo
        $faults = Invoke-Checkers
        foreach ($c in @(
                @('golangci-lint', 1, 'part/planted\.go:5 errcheck: '),
                @('zizmor', 1, 'planted\.yml:8 zizmor/template-injection: '),
                @('PSScriptAnalyzer', 3, 'planted\.ps1:2 PSPossibleIncorrectComparisonWithNull: '),
                @('PSScriptAnalyzer', 3, 'caf.+\.PS1:2 PSPossibleIncorrectComparisonWithNull: '),
                @('PSScriptAnalyzer', 3, 'caf.+\.PS1: PSUseBOMForUnicodeEncodedFile: '),
                @('InspectCode', 2, 'Stand/Planted\.cs:4 PossibleLossOfFraction: '),
                @('InspectCode', 2, 'Stand/PlantedPart\.xaml:5 Xaml\.IndexOutOfGridDefinition: '))) {
            It "finds the fault planted for $($c[0]): $($c[2])" {
                $faults.Text | Should Match "FAIL  $($c[0]): $($c[1]) finding"
                $faults.Text | Should Match $c[2]
            }
        }
        It 'says nothing of the faults that were there before' {
            $faults.Code | Should Be 4
            $faults.Text | Should Not Match 'old2?\.(go|ps1)'
        }
        It 'names a changed file that it did not read' {
            $faults.Text | Should Match 'golangci-lint: 1 finding[.] Not read, as it is outside the build: part/other[.]go'
            $faults.Text | Should Match 'InspectCode: 2 findings[.] Not read, as it is outside the build: loose/Loose[.]cs\n'
        }
        It 'fails on a workflow that it cannot read' {
            Write-Text '.github/workflows/planted.yml' $workflow.Replace('runs-on: ubuntu-latest', 'steps: none')
            $r = Invoke-Checkers
            $r.Text | Should Match 'FAIL  zizmor could not run: '
        }
        It 'is quiet once the faults are mended' {
            Write-Right
            Save-Commit 'right'
            Build-Repo
            $r = Invoke-Checkers
            $r.Text | Should Not Match 'FAIL'
            $r.Code | Should Be 0
            @($r.Lines | Where-Object { $_ -match '^PASS  .+: no findings, ' }).Count | Should Be 4
        }
        It 'reads the solution again when a C# file has gone' {
            [void](Invoke-G @('mv', 'Stand/Planted.cs', 'Stand/Planted.txt'))
            $r = Invoke-Checkers @('-Base', 'HEAD', '-Folder', (Join-Path $base 'nothing here'))
            $r.Code | Should Be 1
            $r.Text | Should Match 'FAIL  InspectCode could not run: '
            [void](Invoke-G @('reset', '-q', '--hard'))
        }
        It 'stops a program that calls out' {
            $program = Join-Path $repo 'Caller\bin\Release\net11.0\Caller.dll'
            $script = Join-Path $checkers 'Invoke-InspectCode.ps1'
            $said = @(Invoke-Program 'pwsh' @('-NoProfile', '-File', $script, '-Solution', $solution, '-Program', $program)) -join ' '
            $LASTEXITCODE | Should Not Be 0
            $said | Should Match 'it tried to call out'
        }
        It 'fails when a project cannot be read' {
            Write-Text 'Caller/Caller.csproj' '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            (Invoke-Checkers).Text | Should Match 'FAIL  InspectCode could not run: it did not read Caller[.]csproj'
        }
        It 'takes only a younger program for a child' {
            . (Join-Path $checkers 'CheckerTools.ps1')
            $parent = [int](Get-CimInstance Win32_Process -Filter "ProcessId=$PID").ParentProcessId
            foreach ($c in @(@([datetime]::MinValue, $true), @([datetime]::MaxValue, $false))) {
                $own = @{ $parent = [pscustomobject]@{ StartTime = $c[0] } }
                Add-Children $own
                $own.ContainsKey($PID) | Should Be $c[1]
            }
        }
        It 'fails when the solution was not built' {
            foreach ($d in 'Stand\bin', 'Stand\obj', 'Caller\bin', 'Caller\obj') {
                Remove-Item -LiteralPath (Join-Path $repo $d) -Recurse -Force
            }
            (Invoke-Checkers).Text | Should Match 'FAIL  InspectCode could not run: .+ has no Release build'
        }
    }

    Describe 'The code checkers as a step of the check' {
        $three = 'zizmor', 'PSScriptAnalyzer', 'InspectCode' | ForEach-Object { "PASS  ${_}: no findings, 1 s" }
        $all = @('SKIP  golangci-lint: no change to Go code') + $three
        It 'takes over the lines of the four' {
            $r = New-UnitResult
            Add-CheckerLines $r $all 0
            $r.Fails | Should Be 0
            $r.Lines.Count | Should Be 4
        }
        It 'fails when one of the four said nothing' {
            $r = New-UnitResult
            Add-CheckerLines $r $all[0..2] 0
            $r.Fails | Should Be 1
            $r.Lines[-1] | Should Match 'InspectCode said nothing'
        }
        It 'fails when the exit code and the lines do not agree' {
            $r = New-UnitResult
            Add-CheckerLines $r $all 1
            $r.Fails | Should Be 1
        }
        It 'counts each FAIL once and shows its findings' {
            $r = New-UnitResult
            Add-CheckerLines $r ($all[0..2] + 'FAIL  InspectCode: 1 finding', '      a.cs:1 PossibleLossOfFraction: text') 1
            $r.Fails | Should Be 1
            $r.Lines[-1] | Should Match 'a\.cs:1'
        }
        It 'reads Go code with the Go the library is built with' {
            $text = [IO.File]::ReadAllText((Join-Path $root 'src\Sgc.Launcher\build.ps1'))
            $pins = [IO.File]::ReadAllText((Join-Path $checkers 'Checkers.psd1'))
            foreach ($name in 'GoVersion', 'GoZipSha256') {
                $value = [regex]::Match($text, "\`$$name = '([^']+)'").Groups[1].Value
                $value | Should Not BeNullOrEmpty
                $pins.Contains("'$value'") | Should Be $true
            }
        }
    }
}
finally {
    for ($i = 0; $i -lt 40 -and (Test-Path -LiteralPath $base); $i++) {
        Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $base) { Start-Sleep -Milliseconds 250 }
    }
}
