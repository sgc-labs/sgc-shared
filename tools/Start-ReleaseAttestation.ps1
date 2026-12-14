# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Puts the local pre-release gate's verdict on GitHub: runs tools/Test-ReleaseGate.ps1 on the commit and, only when it passes, starts the
Audit workflow, whose passing `audit` check on that commit is what GitHub's tag rule requires before a release tag or a published release.

.DESCRIPTION
The audit and installer-test records stay on this PC. This script is the one step that carries "the gate passed" to GitHub:

  1. the commit must be the tip of origin/main;
  2. tools/Test-ReleaseGate.ps1 -Stage Release must pass for it (the installers named with -Installer are checked by SHA-256 too);
  3. only then the commit is pushed to a branch named attest/<audited commit>-<verdict>, which starts the Audit workflow (a hand-started
     workflow_dispatch check was tried and the tag rule did not accept it; a push-started one is accepted), and the run is watched;
  4. the workflow re-checks what a repository can show (tools/Test-AuditAttestation.ps1): same commit, audited commit an ancestor, only
     version lines changed since. When it passes, the attest branch is deleted; the check stays on the commit.

Nothing here can be made to pass by editing a file: the audit evidence is read by the gate, and the branch name comes from the gate.
A person with push rights can still push such a branch by hand with other values; that is a visible act the rules forbid (AGENTS.md
section 7), the server script refuses what it can see is wrong, and the gate stays the authority on this PC.

Windows PowerShell 5.1 and PowerShell 7. Exit code: 0 the audit check passed on GitHub (or, with -NoWait, the workflow was started), 1 refused or failed.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Start-ReleaseAttestation.ps1 -Repo . -Installer dist/PuddleJumperSetup.exe
#>
param(
    [string]$Repo = '.',
    [string]$Commit = 'HEAD',
    [string[]]$Installer = @(),
    # the gh command and the workflow file: the tests use stand-ins
    [string]$Gh = 'gh',
    [string]$Workflow = 'audit.yml',
    [string]$Branch = 'main',
    [switch]$NoWait
)
$ErrorActionPreference = 'Stop'
$Installer = @($Installer | ForEach-Object { ([string]$_) -split ';' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

function Stop-Here([string]$Why) { Write-Host "Release attestation: REFUSED. $Why"; exit 1 }
# Windows PowerShell turns a program's redirected error stream into errors, which 'Stop' makes fatal, and git writes "remote:" lines there on a push that
# worked. So git, gh and the gate are judged by their exit codes alone; a program that did not run at all reads as failed.
function Invoke-Program([scriptblock]$Call) {
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = 1
    & $Call
}
function Invoke-Git([string[]]$GitArgs) {
    $out = @(Invoke-Program { & git -C $script:Root @GitArgs 2>$null } | ForEach-Object { [string]$_ })
    $script:GitCode = $LASTEXITCODE
    return , $out
}

$top = @(Invoke-Program { & git -C $Repo rev-parse --show-toplevel 2>$null })
if ($LASTEXITCODE -ne 0 -or $top.Count -eq 0) { Stop-Here "$Repo is not a git repository." }
$script:Root = ([string]$top[0]).Trim()
$resolved = Invoke-Git @('rev-parse', '--verify', '-q', "$Commit^{commit}")
if ($script:GitCode -ne 0 -or $resolved.Count -eq 0) { Stop-Here "$Commit is not a commit in $($script:Root)." }
$target = ([string]$resolved[0]).Trim()
$short = $target.Substring(0, 9)

# 1. the commit is the tip of origin/main as GitHub has it now
[void](Invoke-Git @('fetch', '--quiet', 'origin', $Branch))
if ($script:GitCode -ne 0) { Stop-Here "origin/$Branch could not be fetched, so it is not known whether $short is on GitHub." }
$tip = Invoke-Git @('rev-parse', '--verify', '-q', "refs/remotes/origin/$Branch^{commit}")
if ($script:GitCode -ne 0 -or $tip.Count -eq 0 -or ([string]$tip[0]).Trim() -ne $target) {
    Stop-Here "$short is not the tip of origin/$Branch. The Audit workflow runs on the tip of ${Branch}: push the commit (after tests/check.ps1 passes on it) and run this again from it."
}

# 2. the local gate
$gate = Join-Path $PSScriptRoot 'Test-ReleaseGate.ps1'
if (-not (Test-Path -LiteralPath $gate)) { Stop-Here "$gate is missing." }
$attFile = Join-Path ([IO.Path]::GetTempPath()) ("sgc-attestation-$PID-" + [guid]::NewGuid().ToString('N') + '.json')
try {
    $shell = (Get-Process -Id $PID).Path
    $gateArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $gate, '-Repo', $script:Root, '-Stage', 'Release', '-Commit', $target, '-AttestationFile', $attFile)
    if ($Installer.Count) { $gateArgs += @('-Installer', ($Installer -join ';')) }
    $gateOut = @(Invoke-Program { & $shell @gateArgs 2>&1 } | ForEach-Object { [string]$_ })
    $gateCode = $LASTEXITCODE
    $gateOut | ForEach-Object { Write-Host $_ }
    if ($gateCode -ne 0 -or -not (Test-Path -LiteralPath $attFile)) { Stop-Here "The release gate did not pass for $short (exit $gateCode), so GitHub is not told it did." }
    $att = Get-Content -LiteralPath $attFile -Raw | ConvertFrom-Json
} finally {
    Remove-Item -LiteralPath $attFile -Force -ErrorAction SilentlyContinue
}
if ([string]$att.commit -ne $target) { Stop-Here 'The gate named another commit than the one asked for.' }

# 3. start the workflow, and watch it
$attest = "attest/$($att.audited)-$($att.verdict)"
function Remove-AttestBranch {
    [void](Invoke-Git @('ls-remote', '--exit-code', '--heads', 'origin', "refs/heads/$attest"))
    if ($script:GitCode -eq 0) { [void](Invoke-Git @('push', '--quiet', 'origin', '--delete', $attest)) }
}
$started = [datetime]::UtcNow.AddMinutes(-1)
# a branch that already exists would not start the workflow again: the old one is removed first (a check already on the commit stays)
Remove-AttestBranch
[void](Invoke-Git @('ls-remote', '--exit-code', '--heads', 'origin', "refs/heads/$attest"))
if ($script:GitCode -eq 0) { Stop-Here "$attest already exists on origin and could not be removed, so pushing it again would start nothing." }
[void](Invoke-Git @('push', '--quiet', 'origin', "${target}:refs/heads/$attest"))
if ($script:GitCode -ne 0) { Stop-Here "git could not push $attest to origin (exit $($script:GitCode))." }
Write-Host "Release attestation: pushed $attest for $short (audited $(([string]$att.audited).Substring(0, 9)), $($att.verdict)); the $Workflow workflow checks it."
if ($NoWait) { exit 0 }

# from here the temporary branch goes, whatever happens; the run and its check stay on GitHub
$why = ''
$runId = $null
try {
    for ($i = 0; $i -lt 30 -and -not $runId; $i++) {
        if ($i) { Start-Sleep -Seconds 4 }
        $json = (Invoke-Program { & $Gh run list --workflow $Workflow --branch $attest --event push --limit 10 --json databaseId,headSha,createdAt 2>$null }) -join "`n"
        if ($LASTEXITCODE -ne 0 -or -not $json) { continue }
        foreach ($r in @($json | ConvertFrom-Json)) {
            if ([string]$r.headSha -eq $target -and [datetime]::Parse([string]$r.createdAt, [Globalization.CultureInfo]::InvariantCulture).ToUniversalTime() -ge $started) { $runId = $r.databaseId; break }
        }
    }
    if (-not $runId) { $why = "The $Workflow run for $short did not appear on GitHub in two minutes." }
    else {
        Invoke-Program { & $Gh run watch "$runId" --exit-status } | Out-Null
        if ($LASTEXITCODE -ne 0) { $why = "The $Workflow run $runId did not pass; see it on GitHub." }
    }
} finally {
    Remove-AttestBranch
}
if ($why) { Stop-Here $why }
Write-Host "Release attestation: the audit check passed on $short (run $runId). The release tag may now be made."
exit 0
