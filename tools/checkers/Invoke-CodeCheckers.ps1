# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Runs the four code checkers on what changed since -Base, with one PASS, FAIL or SKIP line for each. A step of tests\check.ps1.
.DESCRIPTION
golangci-lint (Go) and PSScriptAnalyzer (scripts) count only findings on changed lines or about a whole changed file.
zizmor (.github) and InspectCode (C# and windows) read everything when one of their files changed.
InspectCode needs the Release build made first.
A checker that is missing, is not the pinned one or stops part way is a FAIL. A changed file that it cannot read is named beside its answer.
The checkers run offline, and nothing in the repository is changed.
Ends with the number of FAIL lines.
.EXAMPLE
pwsh -NoProfile -File tools\checkers\Invoke-CodeCheckers.ps1 -Repo C:\code\app
#>
#Requires -Version 7
# the rule does not look into functions, and that is where all three are used
[Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSReviewUnusedParameter', 'Base')]
[Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSReviewUnusedParameter', 'Everything')]
[Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSReviewUnusedParameter', 'Folder')]
param(
    [Parameter(Mandatory)] [string]$Repo,
    [string]$Base = 'refs/remotes/origin/main',
    [switch]$Everything,   # every file and every line, not only what changed
    [string]$Folder = (Join-Path $HOME '.sgc-labs/checkers')
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CheckerTools.ps1')
$Repo = (Resolve-Path -LiteralPath $Repo).Path
$script:failed = 0

# no key or token in reach of a checker, and no usage reports
foreach ($name in 'GH_TOKEN', 'GITHUB_TOKEN', 'ZIZMOR_GITHUB_TOKEN', 'GEMINI_API_KEY', 'ANTHROPIC_API_KEY', 'OPENAI_API_KEY') {
    Remove-Item -LiteralPath "Env:$name" -ErrorAction Ignore
}
foreach ($name in 'POWERSHELL_TELEMETRY_OPTOUT', 'DOTNET_CLI_TELEMETRY_OPTOUT', 'MSBUILD_TELEMETRY_OPTOUT') {
    Set-Item -LiteralPath "Env:$name" '1'
}

# $Kinds are git's letters for --diff-filter: d leaves out the deleted files
function Get-LookedAt([string]$Kinds) {
    $files = @(
        if ($Everything) { git -C $Repo -c core.quotepath=off ls-files }
        else { git -C $Repo -c core.quotepath=off diff --name-only --no-renames "--diff-filter=$Kinds" --merge-base $Base }
    )
    if ($LASTEXITCODE) { throw "git could not say what changed since $Base in $Repo" }
    $files
}

function Get-GetCommand {
    "pwsh -NoProfile -File `"$(Join-Path $PSScriptRoot 'Get-CodeCheckers.ps1')`" -Repo `"$Repo`""
}

# $Run gives the findings as lines, and throws when the checker could not do its work
function Invoke-Checker([string]$Name, [string]$Reads, [string[]]$Files, [string[]]$Needs, [scriptblock]$Run) {
    if (-not $Files) { "SKIP  ${Name}: no change to read in $Reads"; return }
    try {
        foreach ($tool in @($Name) + $Needs) {
            $problem = Get-CheckerProblem $Folder $tool
            if ($problem) { throw "$problem. Get it with: $(Get-GetCommand)" }
        }
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $script:unread = @()
        $found = @(& $Run)
        $seconds = [math]::Ceiling($clock.Elapsed.TotalSeconds)
        $but = if ($script:unread) { ". Not read, as it is outside the build: $($script:unread -join ', ')" }
        if (-not $found) { "PASS  ${Name}: no findings, $seconds s$but"; return }
        $script:failed++
        "FAIL  ${Name}: $($found.Count) finding$(if ($found.Count -ne 1) { 's' })$but"
        $found | ForEach-Object { "      $_" }
    }
    catch {
        $script:failed++
        "FAIL  ${Name} could not run: $($_.Exception.Message)"
    }
}

function Get-SarifFindings([string]$Text, [string]$Under) {
    $runs = ($Text | ConvertFrom-Json).runs
    if (-not $runs) { throw 'it gave no report' }
    foreach ($result in $runs.results) {
        $place = $result.locations[0].physicalLocation
        "$Under$($place.artifactLocation.uri.Replace('\', '/')):$($place.region.startLine) $($result.ruleId): $($result.message.text)"
    }
}

# what a program printed; what it printed as errors comes up only when it failed
function Read-Program([string]$Program, [string[]]$How) {
    $errors = [IO.Path]::GetTempFileName()
    try {
        $said = @(& $Program @How 2>$errors)
        if ($LASTEXITCODE) { throw "it ended with code $LASTEXITCODE. $(Get-Content -LiteralPath $errors -Raw)" }
        $said
    }
    finally { Remove-Item -LiteralPath $errors }
}

function Find-InWorkflows {
    # strict: or a workflow that it cannot read is left out without a word
    $how = '--quiet', '--offline', '--no-progress', '--no-exit-codes', '--strict-collection', '--format', 'sarif'
    $how += '--config', "$PSScriptRoot/zizmor.yml", "$Repo/.github"
    Get-SarifFindings ((Read-Program (Get-CheckerProgram $Folder 'zizmor') $how) -join "`n") ''
}

function Find-InGo {
    $golangci = Get-CheckerProgram $Folder 'golangci-lint'
    $go = Get-CheckerProgram $Folder 'go'
    $how = @('--config', "$PSScriptRoot/golangci.yml", '--allow-parallel-runners', '--concurrency', '4', '--issues-exit-code', '0')
    $how += '--show-stats=false'
    if (-not $Everything) { $how += "--new-from-merge-base=$Base" }
    $script:unread = $goFiles
    foreach ($module in Get-GoModules $Repo) {
        $under = if ($module -eq '.') { '' } else { "$module/" }
        if (-not ($goFiles | Where-Object { $_.StartsWith($under, [StringComparison]::Ordinal) })) { continue }
        $report = Join-Path ([IO.Path]::GetTempPath()) "golangci-$([guid]::NewGuid().ToString('N')).sarif"
        Invoke-WithGo $Folder 'off' {
            Push-Location -LiteralPath (Join-Path $Repo $module)
            try {
                $null = & $go mod download 2>&1
                if ($LASTEXITCODE) { throw "the Go modules of $module are not on this PC. Get them with: $(Get-GetCommand)" }
                $each = 'GoFiles', 'TestGoFiles', 'XTestGoFiles' | ForEach-Object { "{{range .$_}}{{`$d}}/{{.}}|{{end}}" }
                $built = @(& $go list -e -f "{{`$d := .Dir}}$($each -join '')" ./...) -split '[|]' -ne '' |
                    ForEach-Object { [IO.Path]::GetRelativePath($Repo, $_).Replace('\', '/') }
                if ($LASTEXITCODE) { throw "go could not list the packages of $module" }
                $built += "${under}go.mod", "${under}go.sum"
                $script:unread = @($script:unread | Where-Object { $_ -notin $built })
                $said = @(& $golangci run @how "--output.sarif.path=$report" ./... 2>&1)
                if ($LASTEXITCODE) { throw "it ended with code $LASTEXITCODE in $module. $($said -join ' ')" }
                Get-SarifFindings (Get-Content -LiteralPath $report -Raw) $under
            }
            finally {
                Pop-Location
                Remove-Item -LiteralPath $report -ErrorAction Ignore
            }
        }
    }
}

function Find-InScripts {
    # a process of its own: the module stays loaded in the one that reads with it
    $module = Get-CheckerProgram $Folder 'PSScriptAnalyzer'
    $list = [IO.Path]::GetTempFileName()
    try {
        Set-Content -LiteralPath $list $scripts
        $how = @('-NoProfile', '-File', "$PSScriptRoot/Read-Scripts.ps1", '-Repo', $Repo, '-Module', $module, '-List', $list)
        if (-not $Everything) { $how += '-Base', $Base }
        $said = @(Read-Program (Get-Process -Id $PID).Path $how)
    }
    finally { Remove-Item -LiteralPath $list }
    if ($said[-1] -ne 'END') { throw "it stopped part way. $($said -join ' ')" }
    $said | Select-Object -SkipLast 1
}

function Find-InSolution {
    $solution = @(Get-ChildItem -LiteralPath $Repo -Filter *.sln -File)
    if ($solution.Count -ne 1) { throw "$Repo does not hold one solution" }
    # what the projects take: all in their folders, and single files from elsewhere
    $taken = @(foreach ($project in Get-SolutionProjects $solution[0].FullName) {
            $place = Split-Path $project
            # without a build it still answers, and misses what only the packages and the made code tell it
            $built = Join-Path $Repo $place 'obj/Release'
            if (-not (Test-Path -LiteralPath $built)) { throw "$project has no Release build. Make it first" }
            if ($place) { "$place/*" } else { '*' }
            foreach ($link in Select-String -LiteralPath (Join-Path $Repo $project) -Pattern 'Include="([.][^"]+[.](cs|xaml))"') {
                [IO.Path]::GetRelativePath($Repo, [IO.Path]::GetFullPath($link.Matches[0].Groups[1].Value, (Join-Path $Repo $place)))
            }
        }) -replace '\\', '/'
    $script:unread = @($here -match '[.](cs|xaml)$' | Where-Object { $file = $_; -not ($taken | Where-Object { $file -like $_ }) })
    & "$PSScriptRoot/Invoke-InspectCode.ps1" -Solution $solution[0].FullName -Program (Get-CheckerProgram $Folder 'InspectCode')
}

$before = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new()   # git writes names in UTF-8
    $here = @(Get-LookedAt 'd')
    # a deleted file is a change only to a checker that reads everything
    $all = @(Get-LookedAt)
    $goFiles = @($here -match '([.]go|(^|/)go[.](mod|sum))$')
    $scripts = @($here -match '[.]ps[md]?1$')
    $workflows = @($all -like '.github/*')
    # an app's step to another library commit shows as the library's folder
    $code = @($all -match '([.](cs|xaml|csproj|props|targets|sln|editorconfig)|^lib/sgc-shared)$')
    Invoke-Checker 'golangci-lint' 'Go code' $goFiles @('go') ${function:Find-InGo}
    Invoke-Checker 'zizmor' '.github' $workflows @() ${function:Find-InWorkflows}
    Invoke-Checker 'PSScriptAnalyzer' 'a script' $scripts @() ${function:Find-InScripts}
    Invoke-Checker 'InspectCode' 'C# or a window' $code @() ${function:Find-InSolution}
}
catch {
    $script:failed++
    "FAIL  the code checkers could not run: $($_.Exception.Message)"
}
finally { [Console]::OutputEncoding = $before }
exit $script:failed
