# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Names the library's types that no app uses.

.DESCRIPTION
Run before an app's public release that takes a new version of the library (AGENTS.md, section 6). It only reads and prints; no
check runs it.
A source file counts as used when an app's src or tools names one of its types or extension methods, or when a used file of the
library does. It goes by names, so a type that shares its name with something else counts as used, and a type nobody names inside
a used file is not listed.

.PARAMETER Apps
The folder of every app that uses the library, each on the commit it will ship. One left out makes its parts look unused.

.PARAMETER Library
The library's folder. Default: the one this script is in.

.EXAMPLE
pwsh -NoProfile -File tools\Find-UnusedParts.ps1 ..\PuddleJumper ..\Chappaai ..\MALP ..\Window-of-Opportunity
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory, ValueFromRemainingArguments)][string[]]$Apps,
    [string]$Library
)
$ErrorActionPreference = 'Stop'

$read = '.cs', '.xaml', '.ps1', '.wxs', '.targets', '.props', '.csproj'
$typeLine = '(?m)^\s*(?:public|internal)\s+(?:(?:static|sealed|abstract|partial|readonly|unsafe|ref)\s+)*' +
    '(?:class|struct|enum|interface|record(?:\s+(?:class|struct))?|delegate\s+[\w<>\[\]?., ]+?)\s+(\w+)'
$extensionMethod = '(?m)^\s*(?:public|internal)\s+static\s+[^=;(]*?(\w+)(?:<[^>(]*>)?\(this\s'

function Get-Sources([string]$Root, [string[]]$Folders) {
    foreach ($folder in $Folders) {
        $at = Join-Path $Root $folder
        if (-not (Test-Path -LiteralPath $at -PathType Container)) { continue }
        Get-ChildItem -LiteralPath $at -Recurse -File |
            Where-Object { $read -contains $_.Extension -and $_.FullName.Substring($at.Length) -notmatch '\\(bin|obj)\\' }
    }
}

# the names in the files, without their comment lines
function Get-Names([IO.FileInfo[]]$Files) {
    $names = New-Object 'Collections.Generic.HashSet[string]'
    foreach ($file in $Files) {
        $text = [IO.File]::ReadAllText($file.FullName) -replace '(?m)^\s*(//|\*).*$', ''
        foreach ($m in [regex]::Matches($text, '[A-Za-z_]\w+')) { [void]$names.Add($m.Value) }
    }
    , $names
}

if (-not $Library) { $Library = Split-Path -Parent $PSScriptRoot }
$Library = (Resolve-Path -LiteralPath $Library).ProviderPath
foreach ($folder in @($Library) + $Apps) {
    if (-not (Test-Path -LiteralPath (Join-Path $folder 'src') -PathType Container)) { throw "There is no src folder in $folder." }
}
$Apps = @($Apps | ForEach-Object { (Resolve-Path -LiteralPath $_).ProviderPath })

# a window's markup and its code are one part
$parts = @(Get-Sources $Library 'src' | Group-Object { $_.FullName -replace '\.xaml\.cs$', '.xaml' } | ForEach-Object {
        $code = ($_.Group | Where-Object { $_.Extension -eq '.cs' } | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
        [pscustomobject]@{
            File = $_.Name.Substring($Library.Length + 1)
            Types = @([regex]::Matches($code, $typeLine) | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
            Methods = @([regex]::Matches($code, $extensionMethod) | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
            Names = Get-Names $_.Group
            Used = $false
        }
    })
$byApps = Get-Names @($Apps | ForEach-Object { Get-Sources $_ 'src', 'tools' })
$byTools = Get-Names @(Get-Sources $Library 'tools')
$byTests = Get-Names @(@($Library) + $Apps | ForEach-Object { Get-Sources $_ 'tests' })
$isNamed = { param($Part, $Names) @($Part.Types + $Part.Methods | Where-Object { $Names.Contains($_) }).Count -gt 0 }

# start with what the apps name, and with project files and styles, which declare no type; then what those name in turn
$next = @($parts | Where-Object { -not $_.Types.Count -or (& $isNamed $_ $byApps) })
while ($next.Count) {
    foreach ($part in $next) { $part.Used = $true }
    $next = @(foreach ($part in $parts) {
            if (-not $part.Used -and @($next | Where-Object { & $isNamed $part $_.Names }).Count) { $part }
        })
}

$unused = @($parts | Where-Object { -not $_.Used } | Sort-Object File)
foreach ($part in $unused) {
    $by = @()
    if (& $isNamed $part $byTools) { $by += "the library's tools" }
    if (& $isNamed $part $byTests) { $by += 'tests' }
    $who = if ($by.Count) { "only $($by -join ' and ') name it" } else { 'nobody names it' }
    "$($part.File): $($part.Types -join ', ') ($who)"
}
"$($unused.Count) of $(@($parts | Where-Object { $_.Types.Count }).Count) source files are used by none of the $($Apps.Count) apps."
