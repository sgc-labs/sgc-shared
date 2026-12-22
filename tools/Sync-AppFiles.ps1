# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Sync-AppFiles.ps1 - the few files an app keeps a copy of, though their masters are here: tools look for them in the app itself. Everything else an app
# uses from lib\sgc-shared, in place.
#   powershell -NoProfile -ExecutionPolicy Bypass -File lib\sgc-shared\tools\Sync-AppFiles.ps1 -Repo .            # check: exit 1, naming each file that is wrong
#   powershell -NoProfile -ExecutionPolicy Bypass -File lib\sgc-shared\tools\Sync-AppFiles.ps1 -Repo . -Update    # puts them right
# Compared byte for byte once line ends are made alike (Git may check a file out with either). The Build and the full check run it.
param([Parameter(Mandatory)][string]$Repo, [switch]$Update)
$ErrorActionPreference = 'Stop'
$lib = Split-Path -Parent $PSScriptRoot
$Repo = (Resolve-Path -LiteralPath $Repo).ProviderPath
# where the app has it = where its master is here
$files = [ordered]@{}
# read by editors, the .NET SDK, GitHub and Claude Code, each only in the app's own folder; and each repository carries its own licence
foreach ($f in '.editorconfig', 'global.json', 'LICENSE', '.github/workflows/audit.yml', '.claude/agents/strict-reviewer.md', '.claude/commands/quality-loop.md', '.claude/commands/release-gate.md') { $files[$f] = $f }
# small ones that refuse without the library, then run the library's
foreach ($f in '.githooks/pre-commit', '.githooks/pre-push', 'tests/check.ps1', 'tests/fast.ps1') { $files[$f] = "stubs/$f" }
# asks for administrator rights, so it is started from the app's own folder, where the app has it
foreach ($f in , 'tests/Run-ElevatedTests.ps1') { if (Test-Path -LiteralPath (Join-Path $Repo $f)) { $files[$f] = $f } }
# used in place now: a copy left behind would only go out of date
$gone = 'tools/Sync-Shared.ps1', 'tools/Test-PersonalData.ps1', 'tests/Sgc-CheckGate.ps1', 'tests/Sgc-CheckSteps.ps1', 'tests/Run-Hidden.ps1', 'tests/Run-InContainer.ps1', 'tests/Test-PushGate.ps1', 'tests/Test-AuditAttestation.ps1', 'docs/review-checklist.md', 'docs/elevated-helper.md'
$latin = [Text.Encoding]::GetEncoding(28591)
function Get-Normalised([string]$Path) { $latin.GetString([IO.File]::ReadAllBytes($Path)).Replace("`r`n", "`n") }
$bad = 0
foreach ($f in $files.Keys) {
    $mine = Join-Path $Repo $f; $theirs = Join-Path $lib $files[$f]
    if ((Test-Path -LiteralPath $mine -PathType Leaf) -and (Get-Normalised $mine) -ceq (Get-Normalised $theirs)) { continue }
    if ($Update) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $mine) | Out-Null
        Copy-Item -LiteralPath $theirs -Destination $mine -Force; Write-Host "Updated $f"
    } else { Write-Host "$f is not the library's." -ForegroundColor Red; $bad++ }
}
foreach ($f in $gone) {
    $mine = Join-Path $Repo $f
    if (-not (Test-Path -LiteralPath $mine)) { continue }
    if ($Update) { Remove-Item -LiteralPath $mine -Force; Write-Host "Removed $f, now used from lib\sgc-shared" } else { Write-Host "$f is used from lib\sgc-shared now: a copy goes out of date." -ForegroundColor Red; $bad++ }
}
if ($bad) { Write-Host 'Put it right with lib\sgc-shared\tools\Sync-AppFiles.ps1 -Repo . -Update, then commit.' -ForegroundColor Red; exit 1 }
Write-Host "Shared files: $($files.Count) match the library." -ForegroundColor Green
exit 0
