# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Where the pinned code checkers are, and whether they are the pinned ones. For Get-CodeCheckers.ps1 and Invoke-CodeCheckers.ps1.
$CheckerPins = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'Checkers.psd1')

function Get-CheckerFolder([string]$Folder, [string]$Name) { Join-Path $Folder "$Name-$($CheckerPins[$Name].Version)" }

function Get-CheckerProgram([string]$Folder, [string]$Name) { Join-Path (Get-CheckerFolder $Folder $Name) $CheckerPins[$Name].Program }

# why this checker cannot be used, or ''
function Get-CheckerProblem([string]$Folder, [string]$Name) {
    $version = $CheckerPins[$Name].Version
    $program = Get-CheckerProgram $Folder $Name
    if (-not (Test-Path -LiteralPath $program -PathType Leaf)) { return "$Name $version is not on this PC" }
    $hash = (Get-FileHash -LiteralPath $program).Hash
    if ($hash -ne $CheckerPins[$Name].ProgramHash) { return "$program is not the pinned $Name $version" }
    ''
}

# the C# projects of a solution, as it names them
function Get-SolutionProjects([string]$Solution) {
    Select-String -LiteralPath $Solution -Pattern '"([^"]+[.]csproj)"' | ForEach-Object { $_.Matches[0].Groups[1].Value }
}

# the folders in a repository that hold a Go module, '.' for its root
function Get-GoModules([string]$Repo) {
    $files = @(git -C $Repo -c core.quotepath=off ls-files -- 'go.mod' '**/go.mod')
    if ($LASTEXITCODE) { throw "git could not list the files of $Repo" }
    $files | ForEach-Object { if ($_ -eq 'go.mod') { '.' } else { $_ -replace '/go[.]mod$', '' } }
}

# adds the programs that the ones in $Own started to it; each is held open, so that its number is not given to another program
function Add-Children([hashtable]$Own) {
    foreach ($p in Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CreationDate) {
        $id = [int]$p.ProcessId
        $parent = $Own[[int]$p.ParentProcessId]
        # Windows keeps the number of a parent that has ended and gives it out again: an older program is no child of this one
        if (-not $parent -or $Own.ContainsKey($id) -or $p.CreationDate -lt $parent.StartTime) { continue }
        $child = Get-Process -Id $id -ErrorAction Ignore
        if ($child) { $null = $child.Handle; $Own[$id] = $child }
    }
}

# runs $Body with Go's settings for the checkers, and puts the old ones back
function Invoke-WithGo([string]$Folder, [string]$Proxy, [scriptblock]$Body) {
    $root = Join-Path (Get-CheckerFolder $Folder 'go') 'go'
    $settings = @{
        PATH = (Join-Path $root 'bin') + ';' + $env:PATH
        GOROOT = $root
        GOPATH = Join-Path $Folder 'go-path'
        GOCACHE = Join-Path $Folder 'go-cache'
        GOLANGCI_LINT_CACHE = Join-Path $Folder 'golangci-cache'
        GOENV = 'off'
        GOWORK = 'off'
        GOTOOLCHAIN = 'local'
        GOFLAGS = '-mod=readonly'
        GOPROXY = $Proxy
        GOSUMDB = 'sum.golang.org'
        GOOS = 'windows'
        GOARCH = 'amd64'
        CGO_ENABLED = '0'
    }
    $before = @{}
    foreach ($name in $settings.Keys) {
        $before[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $settings[$name])
    }
    try { & $Body }
    finally { foreach ($name in $before.Keys) { [Environment]::SetEnvironmentVariable($name, $before[$name]) } }
}
