# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Reads the scripts named in the file -List with PSScriptAnalyzer and runs none of them. For Invoke-CodeCheckers.ps1.
# With -Base only findings on lines changed since that commit, or about a whole file, are given.
# The last line is END: without it the reading stopped part way.
param([Parameter(Mandatory)] [string]$Repo, [Parameter(Mandatory)] [string]$Module, [Parameter(Mandatory)] [string]$List, [string]$Base)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new()   # what git writes and Invoke-CodeCheckers.ps1 reads
$names = Get-Content -LiteralPath $List
Import-Module $Module

# for each script the first and last line of each part that changed: @@ -12,2 +14,3 @@ is 14 to 16
function Get-ChangedParts {
    # one diff for all, or a renamed script would count as new; --text, or git gives no lines of a UTF-16 script
    $how = '--no-ext-diff', '--no-color', '--text', '--find-renames', '--unified=0', '--src-prefix=a/', '--dst-prefix=b/'
    $diff = @(git -C $Repo -c core.quotepath=off diff @how --merge-base $Base -- ':(icase)*.ps1' ':(icase)*.psm1' ':(icase)*.psd1')
    if ($LASTEXITCODE) { throw "git could not compare the scripts with $Base" }
    $parts = @{}
    $name = ''
    $top = $false   # in the lines above a file's first part: an added line can look like one of them
    foreach ($line in $diff) {
        if ($line.StartsWith('diff --git ')) { $top = $true }
        elseif ($top -and $line.StartsWith('+++ b/')) { $name = $line.Substring(6).TrimEnd("`t"); $parts[$name] = @() }
        elseif ($line -match '^@@ -[0-9,]+ [+]([0-9]+)(,([0-9]+))? @@') {
            $top = $false
            $count = if ($Matches[3]) { [int]$Matches[3] } else { 1 }
            $parts[$name] += @{ First = [int]$Matches[1]; Last = [int]$Matches[1] + $count - 1 }
        }
    }
    $parts
}

$parts = if ($Base) { Get-ChangedParts }
foreach ($name in $names) {
    $path = [WildcardPattern]::Escape((Join-Path $Repo $name))
    $found = @(Invoke-ScriptAnalyzer -Path $path -Settings "$PSScriptRoot/PSScriptAnalyzer.psd1")
    if ($Base) {
        # one without a line is about the whole file
        $found = @($found | Where-Object {
                $line = $_.Line
                -not $line -or ($parts[$name] | Where-Object { $line -ge $_.First -and $line -le $_.Last })
            })
    }
    foreach ($f in $found) { "${name}:$($f.Line) $($f.RuleName): $($f.Message)" }
}
'END'
