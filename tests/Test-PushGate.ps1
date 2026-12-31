# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Test-PushGate.ps1 - tests of the push gate: .githooks\pre-push against a throwaway repository with a local bare remote (never GitHub),
# and the stamp and lock helpers of tests\Sgc-CheckGate.ps1. Windows PowerShell 5.1:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Test-PushGate.ps1
# tests\check.ps1 runs it on every run. Exit code is the number of failures.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'Sgc-CheckGate.ps1')
$script:Pass = 0
$script:Fail = 0
# The cases stand in sections, each a plain if (Enter-Section '<name>') { ... } right under the try below, with its text not indented. tests\check.ps1 runs them in parts,
# side by side (tests\check-parts.json, Read-ScriptParts): SGC_PUSHGATE_SECTIONS then names the sections of this part, one a line, and without it all of them run.
# A section that uses what earlier ones made names them: they must be in its part. A section that ran a case says so once, which is what check.ps1 looks for
$script:Only = @([string]$env:SGC_PUSHGATE_SECTIONS -split "`n" | Where-Object { $_ }); Remove-Item Env:\SGC_PUSHGATE_SECTIONS -ErrorAction SilentlyContinue
$script:Entered = @(); $script:Unsaid = ''
function Enter-Section([string]$Name, [string[]]$After = @()) {
    if ($script:Only.Count -and $script:Only -cnotcontains $Name) { return $false }
    $script:Entered += $Name; $script:Unsaid = $Name
    Write-Host ''; Write-Host $Name
    foreach ($a in $After) { if ($script:Entered -cnotcontains $a) { Assert $false "'$Name' needs '$a' before it, in the same part"; return $false } }
    $true
}
# at the end of the file: a run of some sections says so, and a section it was asked for that is not in the file is a failure
function Complete-Sections {
    if (-not $script:Only.Count) { return }
    foreach ($o in $script:Only) { if ($script:Entered -cnotcontains $o) { Assert $false "SGC_PUSHGATE_SECTIONS asks for '$o', and this file has no such section" } }
    Write-Host ''; Write-Host "Only the $($script:Only.Count) section(s) that SGC_PUSHGATE_SECTIONS names ran, not the whole file"
}
function Assert([bool]$cond, [string]$name) {
    if ($script:Unsaid) { Write-Host "SECTION $($script:Unsaid)"; $script:Unsaid = '' }
    if ($cond) { $script:Pass++; Write-Host "  PASS  $name" } else { $script:Fail++; Write-Host "  FAIL  $name" -ForegroundColor Red }
}
$tmp = Join-Path $env:TEMP "chappaai-test-pushgate-$PID"
function Invoke-G([string]$dir, [string[]]$GitArgs) {
    $o = @(& git -C $dir @GitArgs 2>&1 | ForEach-Object { [string]$_ })
    $script:GitCode = $LASTEXITCODE
    return @($o)
}
function New-Commit([string]$work, [string]$file, [string]$message) {
    $p = Join-Path $work $file
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $p) | Out-Null
    [IO.File]::WriteAllText($p, "$message $(Get-Random)`n")
    [void](Invoke-G $work @('add', '-A'))
    [void](Invoke-G $work @('commit', '-q', '-m', $message))
    return @(Invoke-G $work @('rev-parse', 'HEAD'))[0].Trim()
}
function Invoke-Push([string]$work, [string]$refspec) { $o = Invoke-G $work @('push', 'origin', $refspec); return [pscustomobject]@{ Code = $script:GitCode; Out = ($o -join ' ') } }
# the pre-release gate's scripts: the library's own, or the library's copy an app pins
$gateSrc = @((Join-Path $root 'tools\Test-ReleaseGate.ps1'), (Join-Path $root 'lib\sgc-shared\tools\Test-ReleaseGate.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
$hookSrc = @((Join-Path $root 'tools\Test-ReleaseHook.ps1'), (Join-Path $root 'lib\sgc-shared\tools\Test-ReleaseHook.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
# the installer lifecycle record's module, and the stand-in evidence its tests make
$lifeModule = @((Join-Path $root 'tools\SgcLifecycle.psm1'), (Join-Path $root 'lib\sgc-shared\tools\SgcLifecycle.psm1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
$lifeSupport = @((Join-Path $root 'tests\LifecycleTestSupport.ps1'), (Join-Path $root 'lib\sgc-shared\tests\LifecycleTestSupport.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
Import-Module $lifeModule -Force
. $lifeSupport
$ps51 = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
# a version file of the stand-in repositories, at a version
$propsText = { param($v) "<Project>`n  <PropertyGroup>`n    <Company>Test</Company>`n    <VersionPrefix>$v</VersionPrefix>`n  </PropertyGroup>`n</Project>`n" }
$script:RecordSeq = 0
# a gate record as Invoke-AgyAudit.ps1 or an installer test writes it, each one newer than the last
function Save-GateRecord([string]$work, [string]$name, [hashtable]$r) {
    $script:RecordSeq++
    $dir = Join-Path $work 'docs\audit\reports'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $r.time = ([datetime]'2026-01-01').AddMinutes($script:RecordSeq).ToString('yyyy-MM-ddTHH:mm:ssZ')
    if (-not $r.ContainsKey('report')) { $r.report = Join-Path $dir "$name.md" }
    [IO.File]::WriteAllText((Join-Path $dir "$name.json"), ($r | ConvertTo-Json -Depth 5))
}
function Remove-GateRecord([string]$work, [string[]]$names) { foreach ($n in $names) { Remove-Item -LiteralPath (Join-Path $work "docs\audit\reports\$n.json") } }
# a release audit report as Invoke-AgyAudit.ps1 writes it (header, ---, agy's body), clean PASS unless a body is given; returns its SHA-256
function Save-GateReport([string]$work, [string]$name, [string]$commit, [string]$body = "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`nNo findings`n`n## MINOR`n`nNo findings`n") {
    $path = Join-Path $work "docs\audit\reports\$name.md"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
    [IO.File]::WriteAllText($path, "# Audit of gate, 1 Jan 2026 00:00`n`n- Tool: agy`n- Folders:`n- gate at commit $($commit.Substring(0, 9)) (committed files only), in the folder gate`n`n---`n" + $body)
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}
# an installer test record as tools/Invoke-InstallerLifecycle.ps1 writes it, from stand-in evidence of a run (-Break: see LifecycleTestSupport.ps1)
function Save-LifecycleRecord([string]$work, [string]$name, [string]$commit, [string]$installer, [hashtable]$break = @{}) {
    $script:RecordSeq++
    $finished = ([datetime]'2026-01-01').AddMinutes($script:RecordSeq).ToString('yyyy-MM-ddTHH:mm:ssZ')
    [void](New-LifecycleTestEvidence -ReportsDir (Join-Path $work 'docs\audit\reports') -Root $work -Commit $commit -InstallerPath $installer -Break $break -Stamp $name -Finished $finished)
}
function Get-RemoteTip([string]$remote, [string]$branch) { $o = @(Invoke-G $remote @('rev-parse', '--verify', '-q', "refs/heads/$branch")); if ($script:GitCode -eq 0) { $o[0].Trim() } else { '' } }
# whose repository, stand-in or folder later sections go on using
$onHook = , 'The pre-push hook, against a throwaway repository and a local bare remote'
$onDrift = , 'check.ps1 fails as GitHub''s Build would: a shared file that drifted, a Release-only warning, personal data'
$onRelease = , 'check.ps1 tests the Release build, as GitHub''s Build does'
$onStand = , 'check.ps1 on a stand-in repository with neither Chappa''ai nor Puddle Jumper'
$onRanges = , 'The personal-data check: address ranges no subscriber can hold'
$onGate = , 'The pre-release gate (tools\Test-ReleaseGate.ps1)'
$onFinished = , 'Clearing finished work after a push (tools\Remove-FinishedWork.ps1)'
try {
    if (Enter-Section 'The pre-push hook, against a throwaway repository and a local bare remote') {
    $remote = Join-Path $tmp 'remote.git'
    $work = Join-Path $tmp 'work'
    New-Item -ItemType Directory -Force -Path $remote, $work | Out-Null
    [void](Invoke-G $remote @('init', '-q', '--bare', '-b', 'main'))
    [void](Invoke-G $work @('init', '-q', '-b', 'main'))
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', '.git/hooks'), @('core.autocrlf', 'false'))) { [void](Invoke-G $work @('config', $kv[0], $kv[1])) }
    [void](Invoke-G $work @('remote', 'add', 'origin', $remote))
    New-Item -ItemType Directory -Force -Path (Join-Path $work '.git\hooks') | Out-Null
    Copy-Item -LiteralPath (Join-Path $root '.githooks\pre-push') -Destination (Join-Path $work '.git\hooks\pre-push')
    $hookBytes = [IO.File]::ReadAllBytes((Join-Path $root '.githooks\pre-push'))
    Assert (@($hookBytes | Where-Object { $_ -eq 13 }).Count -eq 0) 'the hook file has LF line endings (it is sh)'
    $stamps = Join-Path $work '.git\sgc-check\passed'
    $c1 = New-Commit $work 'src\a.cs' 'feat: first'

    $r = Invoke-Push $work 'main'
    Assert ($r.Code -ne 0 -and $r.Out -match [regex]::Escape($c1) -and $r.Out -match 'check\.ps1 -Ps -Publish') 'a push of main without a stamp is refused, naming the commit and the command'
    Assert ((Get-RemoteTip $remote 'main') -eq '') 'and the remote has nothing'
    New-Item -ItemType Directory -Force -Path $stamps | Out-Null
    Set-Content -LiteralPath (Join-Path $stamps $c1) -Value 'stamp'
    $r = Invoke-Push $work 'main'
    Assert ($r.Code -eq 0 -and (Get-RemoteTip $remote 'main') -eq $c1) 'with a stamp for the tip the push goes through'

    $c2 = New-Commit $work 'src\b.cs' 'fix: second'
    $r = Invoke-Push $work 'main'
    Assert ($r.Code -ne 0 -and $r.Out -match [regex]::Escape($c2)) 'a new tip without a stamp is refused (the old commit''s stamp does not cover it)'
    Set-Content -LiteralPath (Join-Path $stamps $c2) -Value 'stamp'
    [void](Invoke-Push $work 'main')

    $d1 = New-Commit $work 'docs\notes.md' 'docs: notes [skip ci]'
    $r = Invoke-Push $work 'main'
    Assert ($r.Code -eq 0 -and (Get-RemoteTip $remote 'main') -eq $d1) 'docs only with [skip ci] goes through without a stamp'
    $d2 = New-Commit $work 'design-inbox\idea.txt' 'docs: an idea [skip ci]'
    $r = Invoke-Push $work 'main'
    Assert ($r.Code -eq 0 -and (Get-RemoteTip $remote 'main') -eq $d2) 'design-inbox counts as docs'
    $d3 = New-Commit $work 'README.md' 'docs: readme'
    $r = Invoke-Push $work 'main'
    Assert ($r.Code -ne 0 -and $r.Out -match [regex]::Escape($d3)) 'docs only but without [skip ci] is refused'
    $x1 = New-Commit $work 'src\c.cs' 'fix: code, no stamp'
    $d4 = New-Commit $work 'docs\more.md' 'docs: more [skip ci]'
    $r = Invoke-Push $work 'main'
    Assert ($r.Code -ne 0 -and (Get-RemoteTip $remote 'main') -eq $d2) '[skip ci] on the tip does not cover an earlier commit in the range that changes code'
    [void](Invoke-G $work @('reset', '-q', '--hard', $d2))
    $m1 = New-Commit $work 'docs\mixed.md' 'docs: mixed [skip ci]'
    [IO.File]::WriteAllText((Join-Path $work 'src\d.cs'), "x`n")
    [void](Invoke-G $work @('add', '-A')); [void](Invoke-G $work @('commit', '-q', '--amend', '-m', 'docs: mixed [skip ci]'))
    $r = Invoke-Push $work 'main'
    Assert ($r.Code -ne 0) 'a commit of docs and code together, marked [skip ci], is refused'
    [void](Invoke-G $work @('reset', '-q', '--hard', $d2))

    $f1 = New-Commit $work 'src\e.cs' 'wip: unchecked'
    $r = Invoke-Push $work 'HEAD:refs/heads/feature'
    Assert ($r.Code -eq 0 -and (Get-RemoteTip $remote 'feature') -eq $f1) 'other branches are not gated'
    # what is pushed may be named with spaces or tabs: the hook must still see where it goes
    $odd = [ordered]@{ 'spaces' = 'main@{0 seconds ago}'; 'tabs' = "main@{0`tseconds`tago}"; 'words of its message' = 'HEAD^{/wip: unchecked}' }
    foreach ($k in $odd.Keys) {
        $r = Invoke-Push $work "$($odd[$k]):refs/heads/main"
        Assert ($r.Code -ne 0 -and $r.Out -match [regex]::Escape($f1) -and (Get-RemoteTip $remote 'main') -eq $d2) "main is refused without a stamp when what is pushed is named with $k ($($r.Out))"
    }
    Set-Content -LiteralPath (Join-Path $stamps $f1) -Value 'stamp'
    $r = Invoke-Push $work "$($odd['spaces']):refs/heads/main"
    Assert ($r.Code -eq 0 -and (Get-RemoteTip $remote 'main') -eq $f1) "and goes through with one ($($r.Out))"
    Remove-Item -LiteralPath (Join-Path $stamps $f1); [void](Invoke-G $remote @('update-ref', 'refs/heads/main', $d2)); [void](Invoke-G $work @('fetch', '-q', 'origin'))
    $r = Invoke-Push $work ':feature'
    Assert ($r.Code -eq 0 -and (Get-RemoteTip $remote 'feature') -eq '') 'deleting a branch is not gated'
    $r = Invoke-Push $work 'HEAD:refs/tags/v0'
    Assert ($r.Code -ne 0 -and $r.Out -match 'Test-ReleaseGate') 'a tag is refused while the pre-release gate script is missing'
    New-Item -ItemType Directory -Force -Path (Join-Path $work 'tools'), (Join-Path $work 'docs\audit') | Out-Null
    Copy-Item -LiteralPath $gateSrc -Destination (Join-Path $work 'tools\Test-ReleaseGate.ps1')
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $gateSrc) 'SgcAudit.psm1') -Destination (Join-Path $work 'tools\SgcAudit.psm1')   # the reader of the audit report, beside the gate as in every repository
    $gateConfig = Join-Path $work 'docs\audit\release-gate.json'
    [IO.File]::WriteAllText($gateConfig, '{ "versionFiles": ["Directory.Build.props"], "versionLine": "<Version(Prefix|Suffix)?>", "installer": false }')
    $r = Invoke-Push $work 'HEAD:refs/tags/v0'
    Assert ($r.Code -ne 0 -and $r.Out -match 'has no docs/audit/release-gate.json') "a tag on a commit without the gate's rules is refused, though they are in the work tree: $($r.Out)"
    [void](Invoke-G $work @('add', '--', 'docs/audit/release-gate.json')); [void](Invoke-G $work @('commit', '-q', '-m', 'docs: the gate rules [skip ci]'))
    $t1 = (Invoke-G $work @('rev-parse', 'HEAD')).Trim()
    $r = Invoke-Push $work 'HEAD:refs/tags/v0'
    Assert ($r.Code -ne 0 -and $r.Out -match 'No release audit covers') "a tag on a commit with no release audit is refused: $($r.Out)"
    foreach ($name in 'HEAD^{/the gate rules}', "main@{0`tseconds`tago}") {
        $r = Invoke-Push $work "${name}:refs/tags/v0"
        Assert ($r.Code -ne 0 -and $r.Out -match 'No release audit covers') "nor does naming the commit another way get a tag past the gate ($name $($r.Out))"
    }
    $tagHash = Save-GateReport $work 'tag-audit' $t1
    Save-GateRecord $work 'tag-audit' @{ kind = 'audit'; mode = 'baseline'; commit = $t1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $tagHash }
    $r = Invoke-Push $work 'HEAD:refs/tags/v0'
    Assert ($r.Code -eq 0 -and $r.Out -match 'Release gate: PASS') "a tag on a commit that passed the release audit goes through: $($r.Out)"
    $r = Invoke-Push $work ':refs/tags/v0'
    Assert ($r.Code -eq 0) 'deleting a tag is not gated'
    # the rules are not docs: a commit that changes only them needs the full check, whatever its message says
    [void](Invoke-G $work @('reset', '-q', '--hard', $d2))
    foreach ($left in @('tools', 'docs/audit')) { if (Test-Path -LiteralPath (Join-Path $work $left)) { Remove-Item -LiteralPath (Join-Path $work $left) -Recurse -Force } }   # the tests below need the tree as it was
    foreach ($rulesFile in @('release-gate.json', 'lifecycle.json')) {
        $c1 = New-Commit $work "docs\audit\$rulesFile" 'docs: other rules [skip ci]'
        $r = Invoke-Push $work 'main'
        Assert ($r.Code -ne 0 -and $r.Out -match [regex]::Escape($c1) -and (Get-RemoteTip $remote 'main') -eq $d2) "a change of docs/audit/$rulesFile marked [skip ci] is refused without a stamp"
        [void](Invoke-G $work @('reset', '-q', '--hard', $d2))
    }
    [void](Invoke-G $work @('reset', '-q', '--hard', $f1))
    $r = Invoke-Push $work 'HEAD:refs/heads/main'
    Assert ($r.Code -ne 0 -and (Get-RemoteTip $remote 'main') -eq $d2) 'HEAD:refs/heads/main is gated like main'
    $r = Invoke-G $work @('worktree', 'add', '-q', '-b', 'side', (Join-Path $tmp 'side'))
    Set-Content -LiteralPath (Join-Path $stamps $f1) -Value 'stamp made from the main worktree'
    $r = Invoke-Push (Join-Path $tmp 'side') 'HEAD:refs/heads/main'
    Assert ($script:GitCode -eq 0 -and (Get-RemoteTip $remote 'main') -eq $f1) 'a stamp is found from another worktree of the same repository (it is in the common git directory)'
    }

    if (Enter-Section 'The stamp (tests\Sgc-CheckGate.ps1)' $onHook) {
    $sw = { param($o) $h = @{ Ps = $true; Publish = $true; Pack = $false; EmulateAll = $false; Quick = $false; NoSmoke = $false; Repo = $work }; foreach ($k in $o.Keys) { $h[$k] = $o[$k] }; $h }
    $clean = [pscustomobject]@{ Head = 'a' * 40; Dirty = @() }
    $dirty = [pscustomobject]@{ Head = 'a' * 40; Dirty = @(' M src/x.cs') }
    $moved = [pscustomobject]@{ Head = 'b' * 40; Dirty = @() }
    $common = Join-Path $tmp 'common'
    $started = (Get-Date).AddMinutes(-9)
    $file = Save-PassStamp $common (& $sw @{}) 0 $clean $clean $started 'dotnet: 5 passed'
    Assert ($file -and (Test-Path -LiteralPath $file) -and (Split-Path -Leaf $file) -eq ('a' * 40)) 'a full pass on a clean tree writes <common>\sgc-check\passed\<commit id>'
    $text = Get-Content -LiteralPath $file -Raw
    Assert ($text -match 'switches: Ps Publish' -and $text -match 'started: ' -and $text -match 'finished: ' -and $text -match 'dotnet: 5 passed') 'it holds the switches, start and end time and the counts'
    Remove-Item -LiteralPath $file
    foreach ($case in @(
        @{ Name = 'a step failed'; Sw = @{}; Fail = 1; Start = $clean; End = $clean },
        @{ Name = 'without -Ps'; Sw = @{ Ps = $false }; Fail = 0; Start = $clean; End = $clean },
        @{ Name = 'without -Publish'; Sw = @{ Publish = $false }; Fail = 0; Start = $clean; End = $clean },
        @{ Name = 'with -Quick'; Sw = @{ Quick = $true }; Fail = 0; Start = $clean; End = $clean },
        @{ Name = 'with -NoSmoke'; Sw = @{ NoSmoke = $true }; Fail = 0; Start = $clean; End = $clean },
        @{ Name = 'the tree was dirty at the start'; Sw = @{}; Fail = 0; Start = $dirty; End = $clean },
        @{ Name = 'the tree was dirty at the end'; Sw = @{}; Fail = 0; Start = $clean; End = $dirty },
        @{ Name = 'HEAD changed during the run'; Sw = @{}; Fail = 0; Start = $clean; End = $moved })) {
        $script:StampRefusal = ''
        $f = Save-PassStamp $common (& $sw $case.Sw) $case.Fail $case.Start $case.End $started ''
        Assert (-not $f -and $script:StampRefusal -and -not (Test-Path -LiteralPath (Join-Path $common ('sgc-check\passed\' + ('a' * 40))))) "no stamp is written: $($case.Name) ($script:StampRefusal)"
    }
    # A repository with no PowerShell file needs no -Ps, one with no app no -Publish; one that has them still needs them
    foreach ($case in @(
        @{ Name = 'a repository with neither'; Sw = @{ Ps = $false; Publish = $false; NeedPs = $false; NeedPublish = $false } },
        @{ Name = 'the library (-Ps only)'; Sw = @{ Ps = $true; Publish = $false; NeedPs = $true; NeedPublish = $false } },
        @{ Name = 'a repository with an app and no PowerShell (-Publish only)'; Sw = @{ Ps = $false; Publish = $true; NeedPs = $false; NeedPublish = $true } })) {
        $script:StampRefusal = ''
        $f = Save-PassStamp $common (& $sw $case.Sw) 0 $clean $clean $started ''
        Assert ($f -and (Test-Path -LiteralPath $f)) "a stamp is written where a switch has nothing to run: $($case.Name) ($script:StampRefusal)"
        if ($f) { Remove-Item -LiteralPath $f }
    }
    foreach ($case in @(
        @{ Name = 'the library without -Ps'; Sw = @{ Ps = $false; Publish = $false; NeedPs = $true; NeedPublish = $false } },
        @{ Name = 'an app without -Ps'; Sw = @{ Ps = $false; Publish = $true; NeedPs = $true; NeedPublish = $true } },
        @{ Name = 'an app without -Publish'; Sw = @{ Ps = $true; Publish = $false; NeedPs = $true; NeedPublish = $true } })) {
        $script:StampRefusal = ''
        $f = Save-PassStamp $common (& $sw $case.Sw) 0 $clean $clean $started ''
        Assert (-not $f -and $script:StampRefusal -match '^not run with') "no stamp is written: $($case.Name) ($script:StampRefusal)"
    }    $file = Save-PassStamp $common (& $sw @{}) 0 $clean $clean $started ''
    $f = Save-PassStamp $common (& $sw @{}) 1 $clean $clean $started ''
    Assert (-not $f -and -not (Test-Path -LiteralPath $file)) 'a full run that fails on a commit takes back an earlier stamp of that commit'
    }

    # While a copy of the program is up the check starts none (sgc-labs/PuddleJumper#197): the helpers find it, and the line names it
    if (Enter-Section 'Copies already running (sgc-labs/PuddleJumper#197)') {
    $other = Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'ping.exe') -ArgumentList '-n', '30', '127.0.0.1' -PassThru -WindowStyle Hidden
    try {
        $found = @(Get-OtherCopiesRunning 'ping')
        Assert (@($found | Where-Object { $_.Id -eq $other.Id }).Count -eq 1) 'a copy running in this sign-in session is found by its process name'
        Assert (@(Get-OtherCopiesRunning 'ping' @($other.Id) | Where-Object { $_.Id -eq $other.Id }).Count -eq 0) 'the copy the run started itself is left out'
        Assert (@(Get-OtherCopiesRunning 'no-such-program-here').Count -eq 0) 'no copy is found when none is running'
        $note = Get-OpenCopiesText 'MALP.App' @($found | Where-Object { $_.Id -eq $other.Id })
        $right = $note -match "^MALP is open \(pid $($other.Id)\b.*\)\. Close it from its icon by the clock, then run the check again$"
        Assert $right "the line names the open copy and says what to do ($note)"
        $none = Get-OtherCopiesRunning 'no-such-program-here'
        Assert ((Get-OpenCopiesText 'MALP.App' $none) -eq '') 'and there is no such line when none is open'
    }
    finally { try { $other.Kill() } catch { } }
    }

    # Check.ps1 itself, on a stand-in repository with a one-test project and neither app: the steps for the apps it has not say SKIP, are not counted, and the exit code
    # is the number of real failures. It takes its own lock name (SGC_CHECK_LOCK_NAME) so it does not wait for the check that is running this test.
    if (Enter-Section 'check.ps1 on a stand-in repository with neither Chappa''ai nor Puddle Jumper') {
    $stand = Join-Path $tmp 'stand-in o''check'   # an apostrophe in the path of the checkout is only a letter
    New-Item -ItemType Directory -Force -Path (Join-Path $stand 'tests'), (Join-Path $stand 'T') | Out-Null
    foreach ($f in 'check.ps1', 'Sgc-CheckGate.ps1', 'Sgc-CheckSteps.ps1', 'Sgc-CheckApp.ps1', 'Run-Hidden.ps1') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination (Join-Path $stand "tests\$f") }
    # the test tools' versions follow a test project of this repository (the library's Sgc.Core.Tests, or an app's own), so a Dependabot bump reaches this stand-in too;
    # a repository with no such project gets the versions the library used when this was written
    $coreProj = ''
    foreach ($f in @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.csproj' -Recurse -ErrorAction SilentlyContinue)) { $t = Get-Content -Raw -LiteralPath $f.FullName; if ($t -match 'Include="xunit"') { $coreProj = $t; break } }
    $ver = { param($n, $default) $m = [regex]::Match($coreProj, 'Include="' + [regex]::Escape($n) + '"\s+Version="([^"]+)"'); if ($m.Success) { $m.Groups[1].Value } else { $default } }
    $projText = @(
        '<Project Sdk="Microsoft.NET.Sdk">',
        '  <PropertyGroup><TargetFramework>net11.0</TargetFramework><IsPackable>false</IsPackable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>',
        '  <ItemGroup>',
        ('    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="' + (& $ver 'Microsoft.NET.Test.Sdk' '18.12.0') + '" />'),
        ('    <PackageReference Include="xunit" Version="' + (& $ver 'xunit' '2.9.3') + '" />'),
        ('    <PackageReference Include="xunit.runner.visualstudio" Version="' + (& $ver 'xunit.runner.visualstudio' '4.0.2') + '" />'),
        '  </ItemGroup>',
        '  <ItemGroup><Using Include="Xunit" /></ItemGroup>',
        '</Project>')
    [IO.File]::WriteAllText((Join-Path $stand 'T\T.csproj'), (($projText -join "`n") + "`n"))
    $dotnetExe = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Microsoft\dotnet\dotnet.exe'   # the user-level SDK, as check.ps1 uses
    [void](& $dotnetExe new sln --format sln --name Stand --output $stand 2>&1)
    [void](& $dotnetExe sln (Join-Path $stand 'Stand.sln') add (Join-Path $stand 'T\T.csproj') 2>&1)
    [IO.File]::WriteAllText((Join-Path $stand 'T\OneTest.cs'), "public class OneTest { [Fact] public void Passes() => Assert.True(true); }`n")
    [IO.File]::WriteAllText((Join-Path $stand '.gitignore'), "bin/`nobj/`n")
    foreach ($f in 'Lifecycle', 'AuditSignOff') { [IO.File]::WriteAllText((Join-Path $stand "tests\$f.Tests.ps1"), "Describe 'stand-in' { It 'passes' { if (1 -ne 1) { throw 'no' } } }`n") }
    [void](Invoke-G $stand @('init', '-q', '-b', 'main'))
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.autocrlf', 'false'))) { [void](Invoke-G $stand @('config', $kv[0], $kv[1])) }
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'stand-in'))
    $standHead = @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim()
    # -Ps is needed where git tracks a PowerShell file: the stand-in tracks its check scripts; a folder with only an untracked one tracks none
    $needs = Get-RepoNeeds $stand
    Assert ($needs.NeedPs -and -not $needs.NeedPublish) 'a repository that tracks a PowerShell file needs -Ps, and one without an app no -Publish'
    $bare = Join-Path $tmp 'no-powershell'
    New-Item -ItemType Directory -Force -Path $bare | Out-Null
    [void](Invoke-G $bare @('init', '-q', '-b', 'main'))
    [IO.File]::WriteAllText((Join-Path $bare 'untracked.ps1'), "'only on disk'`n")
    Assert (-not (Get-RepoNeeds $bare).NeedPs) 'a repository whose only PowerShell file is untracked needs no -Ps'
    # each parse error is named by file and line; a file that parses gives none
    [IO.File]::WriteAllText((Join-Path $bare 'good.ps1'), "function Get-One { 1 }`n")
    [IO.File]::WriteAllText((Join-Path $bare 'broken.ps1'), "function Get-Two {`n    if (1 -eq 1 {`n")
    $parse = @(Get-PowerShellParseErrors $bare @((Join-Path $bare 'good.ps1'), (Join-Path $bare 'broken.ps1')))
    Assert ($parse.Count -ge 1 -and -not @($parse | Where-Object { $_ -notmatch '^broken\.ps1:\d+: ' }).Count) "a broken file gives errors that name it and its line, a good one none ($($parse -join ' | '))"
    $runCheck = {   # (the repository's two Pester steps are in it as files with one test each); its arguments are check.ps1's, -Visible -Ps -Publish when none are given
        param([string[]]$How = @('-Visible', '-Ps', '-Publish'))
        $env:SGC_CHECK_LOCK_NAME = 'Local\SgcLabsFullCheckTest-' + [guid]::NewGuid().ToString('N')
        # started from a folder that is not the repository: relative paths must still be the repository's
        $savedDir = [Environment]::CurrentDirectory
        [Environment]::CurrentDirectory = $tmp
        try { $o = @(& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $stand 'tests\check.ps1') @How 2>&1 | ForEach-Object { [string]$_ }); $code = $LASTEXITCODE }
        finally { Remove-Item Env:\SGC_CHECK_LOCK_NAME -ErrorAction SilentlyContinue; [Environment]::CurrentDirectory = $savedDir }
        [pscustomobject]@{ Code = $code; Out = $o }
    }
    $standStamp = Join-Path $stand ('.git\sgc-check\passed\' + $standHead)
    # started as on a German PC: dotnet would say 'Bestanden!' and the check, which reads its English words, would find no results
    $savedLang = $env:DOTNET_CLI_UI_LANGUAGE
    $env:DOTNET_CLI_UI_LANGUAGE = 'de-DE'
    try { $r = & $runCheck } finally { $env:DOTNET_CLI_UI_LANGUAGE = $savedLang }
    Assert ($r.Code -eq 0) "-Ps -Publish in a repository with neither app exits 0, though dotnet was set to German (it exited $($r.Code))"
    Assert (@($r.Out | Where-Object { $_ -match '^PASS  PowerShell files parse in Windows PowerShell 5\.1: [1-9]\d* files, 0 errors' }).Count -eq 1) '-Ps parses the PowerShell files git tracks'
    Assert (@($r.Out | Where-Object { $_ -match 'Test-Chappaai' }).Count -eq 0 -and @($r.Out | Where-Object { $_ -match '^SKIP  publish and pack: no app in this repository' }).Count -eq 1) 'the PowerShell app''s tests are not looked for where they are not, and publish and pack say SKIP'
    Assert (@($r.Out | Where-Object { $_ -match '^SKIP  the shared files: no tools\\Sync-Shared\.ps1' }).Count -eq 1 -and @($r.Out | Where-Object { $_ -match '^SKIP  the personal-data check: no tools\\Test-PersonalData\.ps1' }).Count -eq 1) 'and so do the shared-files and personal-data steps when their scripts are not there'
    Assert (@($r.Out | Where-Object { $_ -match '^SKIP  the code checkers: no tools\\checkers' }).Count -eq 1) 'and the code checkers'
    Assert (@($r.Out | Where-Object { $_ -match '^PASS  Release build with warnings as errors' }).Count -eq 1) 'the Release build with warnings as errors runs and passes'
    Assert (@($r.Out | Where-Object { $_ -match '^FAIL' }).Count -eq 0 -and @($r.Out | Where-Object { $_ -match '^PASS' }).Count -ge 1) 'and nothing says FAIL'
    foreach ($f in 'Lifecycle', 'AuditSignOff') { Assert (@($r.Out | Where-Object { $_ -match "^PASS  $f\.Tests\.ps1: 1 passed, 0 failed" }).Count -eq 1) "$f.Tests.ps1 runs from a checkout with an apostrophe in its path" }
    Assert (Test-Path -LiteralPath $standStamp) 'and the pass stamp is written'
    if ($r.Code -ne 0 -or -not (Test-Path -LiteralPath $standStamp)) { $r.Out | Select-Object -First 25 | ForEach-Object { Write-Host "      $_" } }
    # sgc-shared#249: a commit that changes only a page leaves the audit tests out, says so, and its stamp says so too; -All runs them
    [IO.File]::WriteAllText((Join-Path $stand 'README.md'), "a page`n")
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'a page'))
    $pageStamp = Join-Path $stand ('.git\sgc-check\passed\' + @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim())
    foreach ($all in $false, $true) {
        if ($all) { Remove-Item -LiteralPath $pageStamp -Force -ErrorAction SilentlyContinue }   # else the run would be a second one of this commit, which runs everything
        $r = & $runCheck $(if ($all) { '-Ps', '-Publish', '-All' } else { '-Visible', '-Ps', '-Publish' })   # -All through the run on a desktop of its own, as a person starts it
        $stampText = if (Test-Path -LiteralPath $pageStamp) { [IO.File]::ReadAllText($pageStamp) } else { '' }
        $said = @($r.Out | Where-Object { $_ -match '^SKIP  AuditSignOff\.Tests\.ps1: left out, nothing it covers has changed since ' }).Count
        $ran = @($r.Out | Where-Object { $_ -match '^PASS  AuditSignOff\.Tests\.ps1: 1 passed, 0 failed' }).Count
        $other = @($r.Out | Where-Object { $_ -match '^PASS  Lifecycle\.Tests\.ps1: 1 passed, 0 failed' }).Count
        if ($all) { Assert ($r.Code -eq 0 -and -not $said -and $ran -eq 1 -and $stampText -notmatch 'left out' -and $stampText -match '(?m)^AuditSignOff\.Tests\.ps1: 1 passed, 0 failed') "with -All every script test runs, and the stamp counts it (it exited $($r.Code))" }
        else { Assert ($r.Code -eq 0 -and $said -eq 1 -and -not $ran -and $other -eq 1 -and $stampText -match "(?m)^left out: AuditSignOff\.Tests\.ps1, nothing it covers changed since $standHead" -and $stampText -notmatch '(?m)^AuditSignOff') "a commit that changes only a page leaves the audit tests out, and the run and its stamp say so (it exited $($r.Code))" }
        if ($r.Code -ne 0) { $r.Out | Select-Object -First 25 | ForEach-Object { Write-Host "      $_" } }
    }
    # An app of its own, open meanwhile: no FAIL, but no stamp either and an exit code that is not a pass. One that is never started here
    # passes, and its stamp says that it was not started
    $why = 'it would read the relay of this PC'
    foreach ($name in 'Open.App', 'Chappaai.App') {
        New-Item -ItemType Directory -Force -Path (Join-Path $stand 'tools\OpenPack') | Out-Null
        [IO.File]::WriteAllText((Join-Path $stand 'tools\OpenPack\OpenPack.csproj'), '<Project />')
        $dir = Join-Path $stand "src\$name"
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework>' +
            '<OutputType>Exe</OutputType></PropertyGroup></Project>'
        [IO.File]::WriteAllText((Join-Path $dir "$name.csproj"), $project)
        [IO.File]::WriteAllText((Join-Path $dir 'Program.cs'), 'return 0;')
        $list = [ordered]@{
            app = $name; runtime = 'coreclr.dll'; layout = @("$name.exe"); helpers = @(); prebuilt = @()
            pack = 'tools/OpenPack'; setup = 'OpenSetup-*.exe'
        }
        if ($name -eq 'Chappaai.App') { $list.notStartedHere = $why } else { $list.dataFolder = 'SGC Check/Open' }
        [IO.File]::WriteAllText((Join-Path $stand 'tests\Sgc-CheckApp.json'), (ConvertTo-Json $list))
        [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', $name))
        $head = @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim()
        $stamp = Join-Path $stand ".git\sgc-check\passed\$head"
        $sleeper = Join-Path $tmp "sleeper\$name.exe"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $sleeper) | Out-Null
        $code = 'static class S { static void Main() { System.Threading.Thread.Sleep(1200000); } }'
        Add-Type -TypeDefinition $code.Replace(' S ', " S$($name.Length) ") -OutputAssembly $sleeper -OutputType WindowsApplication
        $built = Join-Path $dir 'bin\Release\net11.0-windows'
        New-Item -ItemType Directory -Force -Path $built | Out-Null
        Copy-Item -LiteralPath $sleeper -Destination $built
        [IO.File]::AppendAllText((Join-Path $stand '.git\info\exclude'), "`nbin/`nobj/`n.publish-check/`n")
        $open = [Diagnostics.Process]::Start($sleeper)
        try {
            $r = & $runCheck
            if ($name -eq 'Chappaai.App') { $short = & $runCheck '-Visible', '-NoSmoke' }
            else {
                $inView = & $runCheck '-Visible', '-Ps', '-Publish', '-Push'
                $asUsual = & $runCheck '-Ps', '-Publish', '-Push'   # on a desktop of its own, as a person starts it
            }
        }
        finally { if (-not $open.HasExited) { $open.Kill(); $null = $open.WaitForExit(10000) } }
        $fails = @($r.Out | Where-Object { $_ -match '^FAIL' })
        $last = [string](@($r.Out | Where-Object { $_ -match '^DONE  ' }) | Select-Object -First 1)
        if ($name -eq 'Open.App') {
            $words = "not run: Open is open \(pid $($open.Id)\b.*\)\. Close it from its icon by the clock, then run the check again$"
            $said = @($r.Out | Where-Object { $_ -match "^SKIP  smoke (published )?Open\.App.*: $words" })
            $note = @($r.Out | Where-Object { $_ -match '^NOTE  no pass stamp written: Open is open' })
            Assert ($said.Count -eq 2 -and -not $fails.Count) "an app that is open is not run, which is no FAIL ($($fails -join ' | '))"
            Assert ($r.Code -eq 1 -and $last -match '^DONE  not finished ') "and the run does not pass (it exited $($r.Code), $last)"
            Assert ($note.Count -eq 1 -and -not (Test-Path -LiteralPath $stamp)) 'nor write a stamp'
            foreach ($c in @(@($inView, "not pushed: Open is open \(pid $($open.Id)\b"), @($asUsual, 'not pushed: the check above did not pass$'))) {
                $said = @($c[0].Out | Where-Object { $_ -match '^FAIL|^PASS  pushed' })
                $right = $c[0].Code -ne 0 -and $said.Count -eq 1 -and $said[0] -match "^FAIL  $($c[1])"
                Assert $right "-Push does not push after it (it exited $($c[0].Code), $($said -join ' | '))"
            }
        }
        else {
            $said = @($r.Out | Where-Object { $_ -match "^SKIP  smoke (published )?Chappaai\.App: not started here: $why$" })
            $text = if (Test-Path -LiteralPath $stamp) { [IO.File]::ReadAllText($stamp) } else { '' }
            $right = $r.Code -eq 0 -and $said.Count -eq 2 -and $last -match '^DONE  pass '
            Assert $right "one that is never started here passes, open or not ($($r.Code), $($fails -join ' | '))"
            Assert ($text -match "(?m)^not started here: Chappaai\.App: $why") 'and its stamp says that it was not started'
            $said = @($short.Out | Where-Object { $_ -match "^SKIP  smoke Chappaai\.App: not started here: $why$" })
            Assert ($short.Code -eq 0 -and $said.Count -eq 1) "a run with -NoSmoke says so too (it exited $($short.Code))"
        }
        if ($fails.Count) { $r.Out | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
        [void](Invoke-G $stand @('reset', '-q', '--hard', 'HEAD~1'))
        # git took the folders with the commit's files, and leaves what was built in them
        foreach ($f in $dir, (Join-Path $stand 'tools')) { Remove-Item -LiteralPath $f -Recurse -Force -ErrorAction SilentlyContinue }
    }
    # sgc-shared#185: with the guard against weakened tests there, its step looks at the commits not on origin/main, and the number of tests that ran is compared
    # with the last stamp's (changed here to one test more than there was): one FAIL, and no stamp
    [void](Invoke-G $stand @('update-ref', 'refs/remotes/origin/main', 'HEAD'))
    [IO.File]::WriteAllText($pageStamp, [IO.File]::ReadAllText($pageStamp).Replace('Total: 1,', 'Total: 2,'))
    New-Item -ItemType Directory -Force -Path (Join-Path $stand 'tools') | Out-Null
    $guardDir = 'tools', 'lib\sgc-shared\tools' | ForEach-Object { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'Test-WeakenedTests.ps1') } | Select-Object -First 1
    foreach ($f in 'Test-WeakenedTests.ps1', 'SgcTestSource.cs') { Copy-Item -LiteralPath (Join-Path $guardDir $f) -Destination (Join-Path $stand "tools\$f") }
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'the guard'))
    $r = & $runCheck
    Assert (@($r.Out | Where-Object { $_ -match '^PASS  Weakened tests: none found \(1 commit' }).Count -eq 1) 'the guard against weakened tests looks at the commit not on origin/main yet'
    Assert ($r.Code -eq 1 -and @($r.Out | Where-Object { $_ -match '^FAIL  Stopped: tests or checks were made weaker \(real totals' }).Count -eq 1 -and @($r.Out | Where-Object { $_ -match '^\s+T ran 1 cases, 2 on ' }).Count -eq 1) "fewer tests than the last stamp says is the one FAIL (it exited $($r.Code))"
    Assert (-not (Test-Path -LiteralPath (Join-Path $stand ('.git\sgc-check\passed\' + @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim())))) 'and writes no stamp'
    if ($r.Code -ne 1) { $r.Out | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
    Remove-Item -LiteralPath (Join-Path $stand 'tools') -Recurse -Force
    [IO.File]::WriteAllText((Join-Path $stand 'T\OneTest.cs'), "public class OneTest { [Fact] public void Passes() => Assert.True(true); [Fact] public void Breaks() => Assert.True(false); }`n")
    [IO.File]::WriteAllText((Join-Path $stand 'tests\Broken.ps1'), "if (1 -eq 1 {`n")
    $signoffText = [IO.File]::ReadAllText((Join-Path $stand 'tests\AuditSignOff.Tests.ps1'))
    [IO.File]::WriteAllText((Join-Path $stand 'tests\AuditSignOff.Tests.ps1'), $signoffText.Replace('1 -ne 1', '1 -eq 1'))
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'a failing test'))
    $standHead2 = @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim()
    $r = & $runCheck
    $failLines = @($r.Out | Where-Object { $_ -match '^FAIL' }).Count
    Assert ($r.Code -ne 0 -and $failLines -ge 1 -and $r.Code -eq $failLines) "a real failure (a failing test) still exits with the number of FAIL lines, and SKIPs are not counted (it exited $($r.Code), $failLines FAIL lines)"
    Assert (@($r.Out | Where-Object { $_ -match '^SKIP' }).Count -eq 5 -and -not (Test-Path -LiteralPath (Join-Path $stand ('.git\sgc-check\passed\' + $standHead2)))) 'and it still says SKIP for the five steps, and writes no stamp for that commit'
    Assert (@($r.Out | Where-Object { $_ -match '^FAIL  PowerShell files parse in Windows PowerShell 5\.1: \d+ files, [1-9]\d* errors' }).Count -eq 1 -and @($r.Out | Where-Object { $_ -match '^\s+tests\\Broken\.ps1:1: ' }).Count -ge 1) 'a PowerShell file that does not parse is one FAIL line, naming the file and line'

    $marks = @(Get-ChildItem -LiteralPath (Join-Path $stand '.git\sgc-check\unproven') -File | ForEach-Object { $_.Name })
    Assert ($marks.Count -eq 1 -and $marks[0] -like 'AuditSignOff.Tests.ps1.*' -and @($r.Out | Where-Object { $_ -match '^FAIL  AuditSignOff\.Tests\.ps1: 0 passed, 1 failed' }).Count -eq 1) "the runs that passed left no mark, and the script test that failed left one, so it is not left out before it passes (sgc-shared#249: $($marks -join ', '))"
    [IO.File]::WriteAllText((Join-Path $stand 'tests\AuditSignOff.Tests.ps1'), $signoffText)
    # a repository that ships an installer and does not say what is started and packed fails, whatever switches it runs with
    New-Item -ItemType Directory -Force -Path (Join-Path $stand 'docs\audit') | Out-Null
    [IO.File]::WriteAllText((Join-Path $stand 'docs\audit\release-gate.json'), '{ "installer": true }')
    $r = & $runCheck '-Visible', '-Quick', '-NoSmoke'
    $said = @($r.Out | Where-Object { $_ -match '^FAIL  tests\\Sgc-CheckApp\.json says what is started and packed: it is missing' })
    Assert ($r.Code -ne 0 -and $said.Count -eq 1) "a missing list fails the check (it exited $($r.Code))"
    Remove-Item -LiteralPath (Join-Path $stand 'docs') -Recurse -Force
    }

    # sgc-shared#251: an app uses the library's files in place. Its hooks and its check are small stubs that refuse when the library is missing, edited or not at the
    # commit the app pins; the library's own hook refuses a stub that is not its own; and the check refuses a pin that is not on the library's main
    if (Enter-Section 'An app that uses the library in place (sgc-shared#251)' $onStand) {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $libRoot = if (Test-Path -LiteralPath (Join-Path $root 'stubs')) { $root } else { Join-Path $root 'lib\sgc-shared' }
        $settings = @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.autocrlf', 'false'))
        $in = Join-Path $tmp 'in place'   # a space in the path
        $sgc = Join-Path $in 'library'; $sgcRemote = Join-Path $in 'library.git'; $app = Join-Path $in 'app'; $appRemote = Join-Path $in 'app.git'; $shared = Join-Path $app 'lib\sgc-shared'
        foreach ($d in $sgc, $app) { New-Item -ItemType Directory -Force -Path $d | Out-Null; [void](Invoke-G $d @('init', '-q', '-b', 'main')); foreach ($kv in $settings) { [void](Invoke-G $d (@('config') + $kv)) } }
        foreach ($d in $sgcRemote, $appRemote) { New-Item -ItemType Directory -Force -Path $d | Out-Null; [void](Invoke-G $d @('init', '-q', '--bare', '-b', 'main')) }
        $put = { param([string]$dir, [string]$file, [string]$text) $f = Join-Path $dir $file; New-Item -ItemType Directory -Force -Path (Split-Path -Parent $f) | Out-Null; [IO.File]::WriteAllText($f, $text) }
        # the library: its real scripts, hooks and stubs
        foreach ($f in 'stubs', '.githooks', '.gitignore', 'tools\Sync-AppFiles.ps1', 'tools\Test-PersonalData.ps1', 'tools\Test-ReleaseGate.ps1', 'tests\check.ps1', 'tests\fast.ps1', 'tests\Sgc-CheckGate.ps1', 'tests\Sgc-CheckSteps.ps1', 'tests\Sgc-CheckApp.ps1', 'tests\Run-Hidden.ps1',
                '.editorconfig', 'LICENSE', '.github\workflows\audit.yml', '.claude\commands\release-gate.md') {
            $to = Join-Path $sgc $f; New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to) | Out-Null
            Copy-Item -LiteralPath (Join-Path $libRoot $f) -Destination $to -Recurse
        }
        & $put $sgc 'global.json' '{}'; & $put $sgc 'src\Sgc.Core\Sgc.Core.csproj' '<Project />'; & $put $sgc '.gitattributes' "* -text`n"
        [void](Invoke-G $sgc @('add', '-A')); [void](Invoke-G $sgc @('commit', '-q', '-m', 'the library')); [void](Invoke-G $sgc @('remote', 'add', 'origin', $sgcRemote)); [void](Invoke-G $sgc @('push', '-q', 'origin', 'main'))
        # the app: the stand-in's test project, the library as its submodule, and what the library's tool puts in it
        [void](Invoke-G $app @('-c', 'protocol.file.allow=always', 'submodule', 'add', '-q', $sgcRemote, 'lib/sgc-shared')); foreach ($kv in $settings) { [void](Invoke-G $shared (@('config') + $kv)) }
        & $put $app '.gitmodules' "[submodule `"lib/sgc-shared`"]`n`tpath = lib/sgc-shared`n`turl = ../library.git`n"   # relative, as in the apps
        $env:SGC_TEST_LIBRARY = $sgcRemote   # read only for a repository in the temporary folder
        & $put $app 'T\T.csproj' (($projText -join "`n") + "`n"); & $put $app 'T\OneTest.cs' "public class OneTest { [Fact] public void Passes() => Assert.True(true); }`n"; & $put $app '.gitignore' "bin/`nobj/`n"
        [void](& $dotnetExe new sln --format sln --name App --output $app 2>&1); [void](& $dotnetExe sln (Join-Path $app 'App.sln') add (Join-Path $app 'T\T.csproj') 2>&1)
        & $put $app 'tests\Sgc-CheckGate.ps1' '# a copy from before'
        $sync = { param([string[]]$How = @()) $o = @(& $powershellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $shared 'tools\Sync-AppFiles.ps1') -Repo $app @How 2>&1 | ForEach-Object { [string]$_ }); [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') } }
        $powershellExe = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
        $r = & $sync
        Assert ($r.Code -eq 1 -and $r.Out -match '\.githooks/pre-push is not the library''s' -and $r.Out -match 'tests/Sgc-CheckGate\.ps1 is used from lib\\sgc-shared now') "the library's tool names a file that is missing and a copy left behind ($($r.Out))"
        $r = & $sync @('-Update'); $r2 = & $sync
        Assert ($r.Code -eq 0 -and $r2.Code -eq 0 -and -not (Test-Path -LiteralPath (Join-Path $app 'tests\Sgc-CheckGate.ps1'))) "-Update puts both right ($($r2.Out))"
        [void](Invoke-G $app @('config', 'core.hooksPath', '.githooks')); [void](Invoke-G $app @('remote', 'add', 'origin', $appRemote))
        # the three ways in: a commit, a push of main, and the check. Each answer is @{ Code; Out }
        $n = 0
        $commit = { param([string]$dir = $app) $script:inPlaceCount++; [IO.File]::WriteAllText((Join-Path $dir 'notes.md'), "note $script:inPlaceCount`n"); [void](Invoke-G $dir @('add', 'notes.md')); $o = Invoke-G $dir @('commit', '-q', '-m', 'a note'); [pscustomobject]@{ Code = $script:GitCode; Out = ($o -join ' ') } }
        $push = { param([string]$ref = 'main') $o = Invoke-G $app @('push', 'origin', $ref); [pscustomobject]@{ Code = $script:GitCode; Out = ($o -join ' ') } }
        $run = { param([string]$script = 'check.ps1', [string[]]$How = @('-Ps', '-Publish')) $env:SGC_CHECK_LOCK_NAME = 'Local\SgcLabsFullCheckTest-' + [guid]::NewGuid().ToString('N'); try { $o = @(& $powershellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $app "tests\$script") @How 2>&1 | ForEach-Object { [string]$_ }); $code = $LASTEXITCODE } finally { Remove-Item Env:\SGC_CHECK_LOCK_NAME -ErrorAction SilentlyContinue }; [pscustomobject]@{ Code = $code; Out = ($o -join "`n") } }
        $script:inPlaceCount = 0
        $bash = @((Join-Path (Split-Path -Parent (Split-Path -Parent (Get-Command git).Source)) 'bin\bash.exe'), 'C:\Program Files\Git\bin\bash.exe') | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        [void](Invoke-G $app @('-c', 'advice.addEmbeddedRepo=false', 'add', '-A'))
        $o = Invoke-G $app @('commit', '-q', '-m', 'the app')
        Assert ($script:GitCode -eq 0 -and ($o -join ' ') -match 'Personal-data check') "a commit goes through the stub to the library's hook and its personal-data check ($($o -join ' '))"
        & $put $app 'leak.md' ('an address 8.8.' + "4.5`n"); [void](Invoke-G $app @('add', 'leak.md')); $o = Invoke-G $app @('commit', '-q', '-m', 'a leak')
        Assert ($script:GitCode -ne 0 -and ($o -join ' ') -match 'leak\.md:1: public IPv4') 'and that hook still refuses what it refused before'
        [void](Invoke-G $app @('rm', '-q', '-f', 'leak.md'))
        $r = & $push
        Assert ($r.Code -ne 0 -and $r.Out -match 'no passing full check on') "a push of main with no stamp is refused by the library's hook ($($r.Out))"
        # the check, in place: it passes, says which tests are the library's, and its stamp lets the push through
        $r = & $run
        Assert ($r.Code -eq 0 -and $r.Out -match '(?m)^PASS  the files kept from the library are the library''s' -and $r.Out -match '(?m)^PASS  the library''s commit this one pins is on the library''s main' -and $r.Out -match '(?m)^PASS  Passed! - Failed: 0, Passed: 1,' -and $r.Out -match '(?m)^SKIP  the library''s own script tests' -and $r.Out -match '(?m)^PASS  the personal-data check') "the app's check runs in place and passes (it exited $($r.Code))"
        if ($r.Code -ne 0) { $r.Out -split "`n" | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
        $r = & $push
        Assert ($r.Code -eq 0) "and the push goes through on its stamp ($($r.Out))"
        # what must refuse, and say what to do: each one tried as a commit, a push of main and the check
        $good = @(Invoke-G $app @('rev-parse', 'HEAD'))[0].Trim()
        $at = @(Invoke-G $shared @('rev-parse', 'HEAD'))[0].Trim()
        $away = Join-Path $in 'library-away'
        $copyOf = { param([string]$from) New-Item -ItemType Directory -Force -Path $shared | Out-Null; Get-ChildItem -LiteralPath $from -Force | Where-Object { $_.Name -ne '.git' } | Copy-Item -Destination $shared -Recurse -Force }
        # a new commit with a stamp, on the same library: only the state of the library can stop its push
        $next = @(Invoke-G $app @('commit-tree', "$good^{tree}", '-p', $good, '-m', 'next'))[0].Trim(); & $put $app ".git\sgc-check\passed\$next" 'x'
        $wrong = [ordered]@{
            'a clone without its submodule' = @{ Do = { Move-Item -LiteralPath $shared -Destination $away; New-Item -ItemType Directory -Force -Path $shared | Out-Null }; Undo = { Remove-Item -LiteralPath $shared -Recurse -Force; Move-Item -LiteralPath $away -Destination $shared }; Says = 'git submodule update --init' }
            'the library as a plain folder' = @{ Do = { Move-Item -LiteralPath $shared -Destination $away; & $copyOf $away }; Undo = { Remove-Item -LiteralPath $shared -Recurse -Force; Move-Item -LiteralPath $away -Destination $shared }; Says = 'git submodule update --init' }
            'the library at another commit' = @{ Do = { & $put $shared 'README.md' 'newer'; [void](Invoke-G $shared @('add', '-A')); [void](Invoke-G $shared @('commit', '-q', '-m', 'newer')) }; Undo = { [void](Invoke-G $shared @('reset', '-q', '--hard', $at)) }; Says = 'git submodule update' }
            'a file of the library edited'  = @{ Do = { [IO.File]::AppendAllText((Join-Path $shared 'tests\check.ps1'), "# edited`n") }; Undo = { [void](Invoke-G $shared @('checkout', '-q', '--', '.')) }; Says = 'has edits.*status' }
            'an edit git was told to hide'  = @{ Do = { [void](Invoke-G $shared @('update-index', '--assume-unchanged', 'tests/check.ps1')); [IO.File]::AppendAllText((Join-Path $shared 'tests\check.ps1'), "# hidden`n") }; Undo = { [void](Invoke-G $shared @('update-index', '--no-assume-unchanged', 'tests/check.ps1')); [void](Invoke-G $shared @('checkout', '-q', '--', '.')) }; Says = 'has edits.*status|told not to look for edits in tests/check' }
            'a new file in the library, with git set not to show new files' = @{ Do = { [void](Invoke-G $shared @('config', 'status.showUntrackedFiles', 'no')); & $put $shared 'stubs\new.ps1' '# new' }; Undo = { [void](Invoke-G $shared @('config', '--unset', 'status.showUntrackedFiles')); Remove-Item -LiteralPath (Join-Path $shared 'stubs\new.ps1') }; Says = 'has edits.*status' }
        }
        $wrong['a library whose files are read from elsewhere'] = @{ Do = { [void](Invoke-G $in @('clone', '-q', $sgcRemote, (Join-Path $in 'clean'))); $script:inPlaceWas = @(Invoke-G $shared @('config', '--get', 'core.worktree'))[0]; [void](Invoke-G $shared @('config', 'core.worktree', (Join-Path $in 'clean').Replace('\', '/'))) }; Undo = { [void](& git "--git-dir=$(Join-Path $app '.git\modules\lib\sgc-shared')" config core.worktree $script:inPlaceWas) }; Says = 'git submodule update --init' }
        foreach ($k in $wrong.Keys) {
            & $wrong[$k].Do
            try {
                $c = & $commit; [void](Invoke-G $app @('reset', '-q', $good)); $p = & $push "${next}:refs/heads/main"; $f = & $run
                $all = @(@('a commit', $c), @('a push', $p), @('the check', $f))
                foreach ($x in $all) { Assert ($x[1].Code -ne 0 -and $x[1].Out -match $wrong[$k].Says) "$k`: $($x[0]) is refused, and says what to do ($((($x[1].Out -split "`n") | Select-Object -First 1)))" }
                Assert ((Get-LibraryProblem $app) -match $wrong[$k].Says) "$k`: a check started without the stub refuses it too"
                if ($k -in 'the library at another commit', 'a file of the library edited') { $f = & $run 'fast.ps1' @('-Test', 'NoSuchClass'); Assert ($f.Out -match ('(?m)^NOTE  the full check would refuse the shared library: .*' + $wrong[$k].Says)) "$k`: the quick run says so, and goes on ($((($f.Out -split "`n") | Select-Object -Last 1)))" }
                if ($k -eq 'a clone without its submodule') { $f = & $run 'fast.ps1' @(); Assert ($f.Code -eq 1 -and $f.Out -match $wrong[$k].Says) "$k`: the quick run is refused too" }
            }
            finally { & $wrong[$k].Undo }
        }
        $p = & $push "${next}:refs/heads/main"
        Assert ($p.Code -eq 0) "with the library put right the same push goes through ($($p.Out))"
        $good = $next; [void](Invoke-G $app @('reset', '-q', $good))
        Assert ((Get-LibraryProblem $app) -eq '') "and a check started without the stub finds nothing wrong ($(Get-LibraryProblem $app))"
        $r = & $run 'fast.ps1' @()
        Assert ($r.Code -eq 0 -and $r.Out -match '(?m)^PASS  the files kept from the library' -and $r.Out -match '(?m)^DONE  pass \| 1 tests' -and $r.Out -notmatch '(?m)^NOTE  the full check would refuse') "the quick run runs in place ($(($r.Out -split "`n")[-1]))"
        # the folder typed in another letter case, and reached through a junction: the same library
        $other = Join-Path $in 'other way'; [void](& cmd.exe /c mklink /J "$other" "$app" 2>&1)
        foreach ($way in (Join-Path $in 'APP'), $other) {
            $c = & $commit $way; $sh = & $bash -c ("cd '" + $way.Replace('\', '/') + "' && echo x >> notes.md && git add notes.md && git commit -q -m again 2>&1"); $code = $LASTEXITCODE
            Assert ($c.Code -eq 0 -and $code -eq 0 -and (Get-LibraryProblem $way) -eq '') "a commit from $(Split-Path -Leaf $way), in Git Bash too, is not refused ($($c.Out) $sh $(Get-LibraryProblem $way))"
        }
        [IO.Directory]::Delete($other)
        [void](Invoke-G $app @('reset', '-q', '--hard', $good))
        # a name with a space, which would hide where the push goes; and -Repo from a library this app does not carry
        $o = & $commit; $p = & $push 'main@{0 seconds ago}:refs/heads/main'
        Assert ($o.Code -eq 0 -and $p.Code -ne 0 -and $p.Out -match 'a name with no space') "a push of main under a name with a space is refused ($($p.Out))"
        $p = & $push "main@{0`tseconds`tago}:refs/heads/main"
        Assert ($p.Code -ne 0 -and $p.Out -match 'a name with no space or tab') "and with a tab ($($p.Out))"
        [void](Invoke-G $app @('reset', '-q', '--hard', $good))
        foreach ($s in 'check.ps1', 'fast.ps1') {
            $o = @(& $powershellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $sgc "tests\$s") -Repo $app 2>&1 | ForEach-Object { [string]$_ }); $code = $LASTEXITCODE
            Assert ($code -eq 1 -and $o.Count -eq 1 -and $o[0] -match '^FAIL  -Repo .* does not run this copy of the library') "$s of another checkout of the library does not check this app ($o)"
        }
        # the push itself is what is judged, not the folder: another commit of the app that pins an older library
        & $put $shared 'README.md' 'newer'; [void](Invoke-G $shared @('add', '-A')); [void](Invoke-G $shared @('commit', '-q', '-m', 'newer'))
        [void](Invoke-G $app @('add', 'lib/sgc-shared')); $c = & $commit
        Assert ($c.Code -eq 0) "a commit that takes the newer library goes through ($($c.Out))"
        & $put $app '.git\sgc-check\passed\x' 'x'
        $newHead = @(Invoke-G $app @('rev-parse', 'HEAD'))[0].Trim(); & $put $app ".git\sgc-check\passed\$newHead" 'x'
        $older = @(Invoke-G $app @('commit-tree', "$good^{tree}", '-p', $newHead, '-m', 'back to the older library'))[0].Trim(); & $put $app ".git\sgc-check\passed\$older" 'x'
        $p = & $push "${older}:refs/heads/main"
        Assert ($p.Code -ne 0 -and $p.Out -match 'git submodule update') "a push whose commit pins another library than the one here is refused, though it has a stamp ($($p.Out))"
        [void](Invoke-G $app @('tag', 'v-older', $older))
        $p = & $push 'refs/tags/v-older'
        Assert ($p.Code -ne 0 -and $p.Out -match 'git submodule update') "nor may a tag go that pins another library than the one here ($($p.Out))"
        $p = & $push "${older}:refs/heads/side"
        Assert ($p.Code -eq 0) "another branch is not gated, as before ($($p.Out))"
        # a pin the library's main does not have: the check refuses it
        $why = Get-PinProblem $app
        Assert ($why -match 'Push it to the library first') "a pin that is not on the library's main is refused, and says what to do ($why)"
        $r = & $run
        Assert ($r.Code -ne 0 -and $r.Out -match '(?m)^FAIL  the library''s commit this one pins is on the library''s main: .*Push it to the library first') "by the check too, which then writes no stamp (it exited $($r.Code))"
        # what this clone calls origin does not count: a folder on this PC that has the commit, or an origin/main moved by hand
        $elsewhere = Join-Path $in 'elsewhere.git'; [void](Invoke-G $in @('clone', '-q', '--bare', $shared, $elsewhere)); [void](Invoke-G $elsewhere @('update-ref', 'refs/heads/main', 'HEAD'))
        [void](Invoke-G $shared @('remote', 'set-url', 'origin', $elsewhere)); [void](Invoke-G $shared @('update-ref', 'refs/remotes/origin/main', 'HEAD'))
        Assert ((Get-PinProblem $app) -match 'Push it to the library first' -and -not $script:PinUnasked) 'also when what the clone calls origin has it'
        [void](Invoke-G $shared @('remote', 'set-url', 'origin', $sgcRemote))
        [void](Invoke-G $shared @('config', "url.$($elsewhere.Replace('\', '/')).insteadOf", $sgcRemote))
        $why = Get-PinProblem $app
        [void](Invoke-G $shared @('config', '--unset', "url.$($elsewhere.Replace('\', '/')).insteadOf"))
        Assert ($why -match 'settings send' -and -not $script:PinUnasked) "nor may a setting of git send the question elsewhere ($why)"
        $env:SGC_TEST_LIBRARY = 'https://example.invalid/library.git'
        $asked = Get-PinProblem $app 'C:\no\such\library.git'
        Assert ($asked -match 'no.such.library') "an address of the tests outside the temporary folder is not used ($asked)"
        & $put $shared 'Directory.Build.targets' '<Project />'
        Assert ((Get-LibraryProblem $app) -match 'git ignores and a build.*Directory\.Build\.targets') 'a file the ignore rules hide, and a build would use, is found'
        Remove-Item -LiteralPath (Join-Path $shared 'Directory.Build.targets')
        $env:SGC_TEST_LIBRARY = Join-Path $in 'no-such.git'
        $why = Get-PinProblem $app
        $env:SGC_TEST_LIBRARY = $sgcRemote
        Assert ($why -match 'could not be fetched' -and -not $script:PinUnasked) "a library that is not there is a FAIL, not a missing network ($why)"
        $env:SGC_TEST_LIBRARY = 'http://127.0.0.1:1/library.git'   # nothing answers there
        $why = Get-PinProblem $app
        Assert ($why -match 'could not be fetched' -and $script:PinUnasked) "one that cannot be reached is no pass either ($why)"
        $head = @(Invoke-G $app @('rev-parse', 'HEAD'))[0].Trim(); Remove-Item -LiteralPath (Join-Path $app ".git\sgc-check\passed\$head") -ErrorAction SilentlyContinue
        $r = & $run
        $env:SGC_TEST_LIBRARY = $sgcRemote
        Assert ($r.Code -eq 0 -and $r.Out -match "(?m)^SKIP  the library's commit this one pins .*could not be fetched.*no pass stamp" -and $r.Out -match '(?m)^PASS  Passed!' -and $r.Out -match '(?m)^NOTE  no pass stamp written: the library.s main could not be fetched' -and -not (Test-Path -LiteralPath (Join-Path $app ".git\sgc-check\passed\$head"))) "with no network the check still runs, says so and writes no stamp (it exited $($r.Code))"
        $p = & $push
        Assert ($p.Code -ne 0 -and $p.Out -match 'no passing full check on') "so the push is refused ($($p.Out))"
        [void](Invoke-G $shared @('push', '-q', $sgcRemote, 'HEAD:main'))
        Assert ((Get-PinProblem $app) -eq '') 'and once it is there it is taken, though this clone had not fetched it'
        # a new worktree has no library yet
        $tree = Join-Path $in 'tree'
        [void](Invoke-G $app @('worktree', 'add', '-q', '-b', 'side-work', $tree, 'HEAD'))
        $c = & $commit $tree
        Assert ($c.Code -ne 0 -and $c.Out -match 'git submodule update --init') "a commit in a new worktree without its library is refused, and says what to do ($($c.Out))"
        [void](Invoke-G $tree @('-c', 'protocol.file.allow=always', 'submodule', 'update', '-q', '--init'))
        $c = & $commit $tree
        Assert ($c.Code -eq 0) "and goes through once it has it ($($c.Out))"
        [void](Invoke-G (Join-Path $tree 'lib\sgc-shared') @('checkout', '-q', $at))
        $c = & $commit $tree
        Assert ($c.Code -ne 0 -and $c.Out -match 'git submodule update') "a worktree's own library is the one asked, not the main folder's ($($c.Out))"
        # a stub that is not the library's any more
        foreach ($hook in 'pre-commit', 'pre-push') {
            $file = Join-Path $app ".githooks\$hook"; $was = [IO.File]::ReadAllText($file)
            [IO.File]::WriteAllText($file, $was + "# changed`n")
            $x = if ($hook -eq 'pre-commit') { & $commit } else { & $push }
            [IO.File]::WriteAllText($file, $was)
            Assert ($x.Code -ne 0 -and $x.Out -match 'is not the shared library''s\. Run: .*Sync-AppFiles\.ps1') "a changed $hook stub is refused by the library's hook, and says what to do ($($x.Out))"
        }
        # the app cannot talk the check out of it by carrying a list of copies of its own
        & $put $app 'tools\Sync-Shared.ps1' "exit 0`n"
        $r = & $sync
        Assert ($r.Code -eq 1 -and $r.Out -match 'tools/Sync-Shared\.ps1 is used from' -and (Test-InPlace $app (Join-Path $shared 'tests')) -and -not (Test-InPlace $app (Join-Path $app 'tests'))) 'a list of copies left in the app is refused, and whether the check runs in place is told by where it is'
        Remove-Item -LiteralPath (Join-Path $app 'tools\Sync-Shared.ps1')
        # a personal-data script left behind in the app is not the one the hook runs
        & $put $app 'tools\Test-PersonalData.ps1' "exit 0`n"; & $put $app 'leak.md' ('an address 8.8.' + "4.5`n"); [void](Invoke-G $app @('add', 'leak.md'))
        $o = Invoke-G $app @('commit', '-q', '-m', 'a leak')
        Assert ($script:GitCode -ne 0 -and ($o -join ' ') -match 'leak\.md:1: public IPv4') 'a personal-data script left behind in the app does not stand in for the library''s'
        # an app half way: its own copies run, but not everything that compares and tests them is there
        $half = Join-Path $in 'half'; New-Item -ItemType Directory -Force -Path (Join-Path $half 'lib\sgc-shared') | Out-Null
        & $put $half 'tests\Test-PushGate.ps1' 'x'
        $why = @(Get-CopiesProblem $half)
        Assert ($why.Count -eq 2 -and $why[0] -match 'Sync-Shared\.ps1 is missing' -and $why[1] -match 'Test-AuditAttestation\.ps1 is missing' -and -not @(Get-CopiesProblem $sgc).Count) "an app with copies but without what compares and tests them is told so ($($why -join ' | '))"
        Remove-Item Env:\SGC_TEST_LIBRARY -ErrorAction SilentlyContinue
    }
    }

    # The Build's checks that need no network fail here too. A shared copy that is not the library's (a stand-in Sync-Shared.ps1 that says so), a
    # warning only a Release build gives (an unused variable under #if !DEBUG) and a tracked file with personal data each make one FAIL line. The failed build
    # runs no test, as the Build runs none.
    if (Enter-Section 'check.ps1 fails as GitHub''s Build would: a shared file that drifted, a Release-only warning, personal data' $onStand) {
    [IO.File]::WriteAllText((Join-Path $stand 'T\OneTest.cs'), "public class OneTest { [Fact] public void Passes() => Assert.True(true); }`n")
    Remove-Item -LiteralPath (Join-Path $stand 'tests\Broken.ps1') -Force   # run 2's file that does not parse, so these runs count only their own failures
    [IO.File]::WriteAllText((Join-Path $stand 'T\ReleaseOnly.cs'), "public static class ReleaseOnly { public static void M() {`n#if !DEBUG`n int unused;`n#endif`n } }`n")
    New-Item -ItemType Directory -Force -Path (Join-Path $stand 'tools') | Out-Null
    [IO.File]::WriteAllText((Join-Path $stand 'tools\Sync-Shared.ps1'), "'tools\stand-in.ps1 is not the library''s copy'`nexit 1`n")
    # a stand-in personal-data check like the real one: it lists the repository's tracked files itself, and says what it found with Write-Host
    # only; one tracked file holds its marker
    $pdStandIn = @(
        'param([switch]$Tracked, [string]$Repo = '''', [switch]$GenericOnly)',
        '$ErrorActionPreference = ''Stop''',
        'if (-not $Tracked -or -not $Repo) { throw ''not asked for the tracked files of a repository'' }',
        '$found = @(& git -C $Repo ls-files | Where-Object { [IO.File]::ReadAllText((Join-Path $Repo $_)).Contains(''STAND-IN-PRIVATE'') })',
        'foreach ($f in $found) { Write-Host "private word in $f" }',
        'exit $found.Count')
    [IO.File]::WriteAllText((Join-Path $stand 'tools\Test-PersonalData.ps1'), (($pdStandIn -join "`n") + "`n"))
    [IO.File]::WriteAllText((Join-Path $stand 'T\notes.txt'), "STAND-IN-PRIVATE`n")
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'a drifted copy and a Release-only warning'))
    $standHead3 = @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim()
    $r = & $runCheck
    $failLines = @($r.Out | Where-Object { $_ -match '^FAIL' })
    Assert (@($failLines | Where-Object { $_ -match '^FAIL  the shared files are the library''s copies \(tools\\Sync-Shared\.ps1\): .*stand-in\.ps1 is not the library''s copy' }).Count -eq 1) 'a shared copy that is not the library''s fails, and says which'
    Assert (@($failLines | Where-Object { $_ -match '^FAIL  Release build with warnings as errors, as GitHub''s Build: .*CS0168.*; the tests were not run$' }).Count -eq 1) 'a warning only a Release build gives fails, names the warning and says the tests were not run'
    Assert (@($failLines | Where-Object { $_ -match '^FAIL  the personal-data check''s generic rules on every tracked file, as the Build runs them: private word in T/notes\.txt' }).Count -eq 1) 'a tracked file with personal data fails, read from the repository though the check started elsewhere, and the line says which file'
    Assert ($r.Code -eq 3 -and $failLines.Count -eq 3 -and @($r.Out | Where-Object { $_ -match '^(PASS|FAIL)  (Passed|Failed)!' }).Count -eq 0) "no test ran on the failed build, and the run exits with those three failures (it exited $($r.Code), $($failLines.Count) FAIL lines)"
    Assert (-not (Test-Path -LiteralPath (Join-Path $stand ('.git\sgc-check\passed\' + $standHead3)))) 'and writes no stamp for that commit'
    if ($r.Code -ne 3) { $r.Out | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
    }

    # The tests run on the Release build, as the Build runs them, so a test that fails only there (under #if !DEBUG) fails here too
    if (Enter-Section 'check.ps1 tests the Release build, as GitHub''s Build does' ($onStand + $onDrift)) {
    Remove-Item -LiteralPath (Join-Path $stand 'tools') -Recurse -Force   # the stand-ins of run 3: the personal-data one holds its own marker
    Remove-Item -LiteralPath (Join-Path $stand 'T\ReleaseOnly.cs'), (Join-Path $stand 'T\notes.txt') -Force
    [IO.File]::WriteAllText((Join-Path $stand 'T\OneTest.cs'), "public class OneTest { [Fact] public void Passes() => Assert.True(true); [Fact] public void SameInEveryBuild() {`n#if !DEBUG`n Assert.Fail(`"only a Release build gets here`");`n#endif`n } }`n")
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'a test that fails only in Release'))
    $standHead4 = @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim()
    $r = & $runCheck
    $failLines = @($r.Out | Where-Object { $_ -match '^FAIL' })
    Assert (@($r.Out | Where-Object { $_ -match '^PASS  Release build with warnings as errors' }).Count -eq 1 -and @($failLines | Where-Object { $_ -match '^FAIL  Failed! - Failed: 1, Passed: 1,' }).Count -eq 1) 'the Release build is made and its tests run: the test that fails only there fails'
    Assert (@($r.Out | Where-Object { $_ -match '^\s+Failed OneTest\.SameInEveryBuild ' }).Count -eq 1) 'and its name is printed under the summary'
    Assert ($r.Code -eq 1 -and $failLines.Count -eq 1 -and -not (Test-Path -LiteralPath (Join-Path $stand ('.git\sgc-check\passed\' + $standHead4)))) "and that is the one failure, with no stamp (it exited $($r.Code), $($failLines.Count) FAIL lines)"
    if ($r.Code -ne 1) { $r.Out | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
    }

    # sgc-shared#190: a step's result as check.ps1 reads it. A step that left no result, or no END (it crashed or was ended part way), said nothing, ran past the time
    # limit, or exited with a code that is not its number of FAIL lines is a FAIL of its own, never a quiet pass
    if (Enter-Section 'A step''s result as check.ps1 reads it (sgc-shared#190)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $u = New-CheckUnit 'pd' (Join-Path $tmp 'unit-logs')
        New-Item -ItemType Directory -Force -Path $u.Dir | Out-Null
        $resultFile = Join-Path $u.Dir 'result.txt'
        $u.Exit = 0
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 1 -and $r.Lines[-1] -eq 'FAIL  the step pd left no result (it ended with exit code 0)') 'a step that left no result is a FAIL, though it exited 0'
        [IO.File]::WriteAllLines($resultFile, [string[]]@('PASS  something'))
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 1 -and $r.Lines[-1] -match '^FAIL  the step pd left no result') 'and so is one whose result has no END (it was ended part way)'
        [IO.File]::WriteAllLines($resultFile, [string[]]@('PASS  something', 'END'))
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 0 -and $r.Lines.Count -eq 1 -and $r.Lines[0] -eq 'PASS  something') 'a whole result is read as it was written'
        $u.Exit = 2
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 1 -and $r.Lines[-1] -eq 'FAIL  the step pd ended with exit code 2, but said 0 FAIL line(s)') 'an exit code that is not the step''s number of FAIL lines is a FAIL'
        $u.Exit = 0
        [IO.File]::WriteAllLines($resultFile, [string[]]@('END'))
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 1 -and $r.Lines[-1] -match '^FAIL  the step pd said nothing') 'a step that said no PASS, FAIL or SKIP line is a FAIL'
        [IO.File]::WriteAllLines($resultFile, [string[]]@('PASS  something', 'END'))
        $u.TimedOut = $true
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 1 -and $r.Lines.Count -eq 1 -and $r.Lines[0] -eq 'FAIL  the step pd was stopped: it ran past the time limit') 'a step stopped after the time limit is a FAIL, whatever it wrote'
        $u.TimedOut = $false; $u.Exit = 125
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 1 -and $r.Lines.Count -eq 1 -and $r.Lines[0] -eq 'FAIL  the step pd did not end when it was ended') 'a step that would not end is a FAIL, whatever it wrote'
        $u.Exit = 0; $u.OutputOpen = $true
        $r = Read-CheckUnit $u
        Assert ($r.Fails -eq 1 -and $r.Lines.Count -eq 1 -and $r.Lines[0] -match '^FAIL  the step pd ended, but a program it started still held its output') 'a step whose output a program it started still held is a FAIL, whatever it wrote'
    }
    }

    # sgc-shared#190: the lanes end a step that runs past the time limit, with everything it started, and that is a FAIL; the check goes on to its end
    if (Enter-Section 'A step past the time limit is ended (sgc-shared#190)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $slow = Join-Path $tmp 'slow-step'
        New-Item -ItemType Directory -Force -Path $slow | Out-Null
        $slowScript = Join-Path $slow 'check.ps1'
        [IO.File]::WriteAllText($slowScript, "Start-Sleep -Seconds 300`r`n")
        $u = New-CheckUnit 'pd' (Join-Path $slow 'logs')
        $watch = [Diagnostics.Stopwatch]::StartNew()
        Invoke-CheckLanes @(, [System.Collections.ArrayList]@($u)) $slow $slowScript $false @() 3
        $r = Read-CheckUnit $u
        Assert ($u.TimedOut -and $watch.Elapsed.TotalSeconds -lt 60 -and $r.Fails -eq 1 -and $r.Lines[0] -eq 'FAIL  the step pd was stopped: it ran past the time limit') "a step past the time limit is ended and is a FAIL ($([int]$watch.Elapsed.TotalSeconds) s; it said: $($r.Lines -join ' | '))"
    }
    }

    # sgc-shared#278: reading what a silent program prints holds a thread for as long as it runs, and the pool adds threads slowly once its least number is in use. A
    # step that ends while many are held must still have its output read at once, not be called one whose output a program it started still held
    if (Enter-Section 'A step''s output is read at once beside many silent programs (sgc-shared#278)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $many = Join-Path $tmp 'many-silent'
        New-Item -ItemType Directory -Force -Path $many | Out-Null
        $manyScript = Join-Path $many 'check.ps1'
        [IO.File]::WriteAllText($manyScript, "'said at once'`r`n")
        # 80 pipes nothing is written to, read as a step's output is: what 40 silent programs hold, without starting any
        $pipes = @(foreach ($i in 1..80) { New-Object IO.Pipes.AnonymousPipeServerStream([IO.Pipes.PipeDirection]::In) })
        $ends = @(foreach ($p in $pipes) { New-Object IO.Pipes.AnonymousPipeClientStream([IO.Pipes.PipeDirection]::Out, $p.ClientSafePipeHandle) })
        try {
            $held = @(foreach ($p in $pipes) { (New-Object IO.StreamReader($p)).ReadToEndAsync() })
            $u = New-CheckUnit 'pd' (Join-Path $many 'logs')
            $watch = [Diagnostics.Stopwatch]::StartNew()
            Invoke-CheckLanes @(, [System.Collections.ArrayList]@($u)) $many $manyScript $false @() 120
            $late = $watch.Elapsed.TotalSeconds - $u.Seconds
            $console = [IO.File]::ReadAllText((Join-Path $u.Dir 'console.log'))
            Assert (-not $u.OutputOpen -and $console.Trim() -eq 'said at once' -and $late -lt 10 -and -not @($held | Where-Object { $_.IsCompleted }).Count) "the step's output was read at once while 80 other reads waited ($([math]::Round($late, 1)) s after it ended)"
        }
        finally { foreach ($e in $ends) { $e.Dispose() }; foreach ($p in $pipes) { $p.Dispose() } }
    }
    }

    # sgc-shared#190: a step with an After list starts only once those steps have ended (the small-screen step runs the same test assemblies as the test steps,
    # which write the same files); a step that waits on steps no lane runs, or that cannot be started, ends as a FAIL that says so, and the lanes go on
    if (Enter-Section 'A step waits for the steps it runs after (sgc-shared#190)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $ord = Join-Path $tmp 'order-step'
        New-Item -ItemType Directory -Force -Path $ord | Out-Null
        $ordScript = Join-Path $ord 'check.ps1'
        [IO.File]::WriteAllText($ordScript, "param([switch]`$Visible, [string]`$Step, [string]`$StepDir)`r`nif (`$Step -eq 'pd') { Start-Sleep -Seconds 4 }`r`n[IO.File]::AppendAllText((Join-Path `$PSScriptRoot 'order.txt'), `"`$Step`r`n`")`r`n")
        $first = New-CheckUnit 'pd' (Join-Path $ord 'logs')
        $after = New-CheckUnit 'small' (Join-Path $ord 'logs')
        $after.After = @($first)
        # the waiting lane comes first, so the step it waits on ends later in the same pass of the lanes: it must still start, not end as never started
        Invoke-CheckLanes @([System.Collections.ArrayList]@($after), [System.Collections.ArrayList]@($first)) $ord $ordScript $false @() 120
        $order = @(Get-Content -LiteralPath (Join-Path $ord 'order.txt') -ErrorAction SilentlyContinue)
        Assert (($order -join ',') -eq 'pd,small' -and $after.Started -ge $first.Started.AddSeconds($first.Seconds - 1)) "the step started only once the step it runs after had ended (order: $($order -join ', '))"
        $orphan = New-CheckUnit 'small' (Join-Path $ord 'logs2')
        $orphan.After = @(New-CheckUnit 'pd' (Join-Path $ord 'logs2'))
        $watch = [Diagnostics.Stopwatch]::StartNew()
        Invoke-CheckLanes @(, [System.Collections.ArrayList]@($orphan)) $ord $ordScript $false @() 120
        $r = Read-CheckUnit $orphan
        Assert ($orphan.Exit -eq 126 -and $watch.Elapsed.TotalSeconds -lt 30 -and $r.Fails -eq 1 -and $r.Lines[0] -eq 'FAIL  the step small never started: the steps it runs after never ended') "a step waiting on steps no lane runs ends at once as a FAIL ($($r.Lines -join ' | '))"
        $bad = New-CheckUnit 'pd' (Join-Path $ord 'logs3')
        $next = New-CheckUnit 'small' (Join-Path $ord 'logs3')
        Invoke-CheckLanes @(, [System.Collections.ArrayList]@($bad, $next)) (Join-Path $ord 'no-such-folder') $ordScript $false @() 120
        $r = Read-CheckUnit $bad
        Assert ($bad.Exit -eq 127 -and $next.Exit -eq 127 -and $r.Fails -eq 1 -and $r.Lines[0] -match '^FAIL  the step pd could not be started: \S') "a step that cannot be started is a FAIL that says why, and its lane goes on ($($r.Lines -join ' | '))"
    }
    }

    # sgc-shared#190: a PowerShell test script that printed no count of passed and failed tests is a FAIL, though it exited 0
    if (Enter-Section 'A test script that prints no count is a FAIL (sgc-shared#190)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $quiet = Join-Path $tmp 'quiet-repo'
        New-Item -ItemType Directory -Force -Path (Join-Path $quiet 'tests') | Out-Null
        [IO.File]::WriteAllText((Join-Path $quiet 'tests\Test-PushGate.ps1'), "Write-Host 'starting'`r`nexit 0`r`n")
        $n = Invoke-CheckUnit 'pushgate' (Join-Path $quiet 'unit') $quiet '' '' $false $false
        $said = @(Get-Content -LiteralPath (Join-Path $quiet 'unit\result.txt') | Where-Object { $_ -match '^FAIL  ' })
        Assert ($n -eq 1 -and $said.Count -eq 1 -and $said[0] -match 'printed no count of passed and failed tests: starting') "a test script with no count is a FAIL ($($said -join ' | '))"
        [IO.File]::WriteAllText((Join-Path $quiet 'tests\Test-PushGate.ps1'), "Write-Host '3 passed, 0 failed'`r`nexit 0`r`n")
        $n = Invoke-CheckUnit 'pushgate' (Join-Path $quiet 'unit2') $quiet '' '' $false $false
        Assert ($n -eq 0) 'and one that printed its count and exited 0 passes'
        # a count of none passed is no pass
        [IO.File]::WriteAllText((Join-Path $quiet 'tests\Test-PushGate.ps1'), "Write-Host '0 passed, 0 failed'`r`nexit 0`r`n")
        $n = Invoke-CheckUnit 'pushgate' (Join-Path $quiet 'unit3') $quiet '' '' $false $false
        Assert ($n -eq 1) 'a test script that ran no test is a FAIL, though it printed a count and exited 0'
        # sgc-shared#255: the review tools' own tests, held to the same, and no Python is a FAIL that says so. The stand-in Python prints the "test file" it is given
        $claude = Join-Path $quiet 'tools\claude'; New-Item -ItemType Directory -Force -Path $claude | Out-Null
        $tools = Join-Path $claude 'ClaudeTools.ps1'; $fakePy = Join-Path $quiet 'python.cmd'
        [IO.File]::WriteAllText($fakePy, "@echo off`r`nif not `"%~1`"==`"-I`" echo not started alone`r`ntype `"%~2`"`r`nif exist `"%~2.fails`" exit /b 1`r`nexit /b 0`r`n")
        $isThere = "Set-StrictMode -Version Latest`r`nfunction Get-SgcClaudePython { Write-Host 'Setting up'; '$($fakePy -replace "'", "''")' }`r`n"
        $claudeRuns = 0
        # the step with these "test files" (a text each); what it said, its FAIL count first
        $claudeStep = {
            param([string]$ToolsText, [hashtable]$Files, [string]$Fails)
            Get-ChildItem -LiteralPath $claude -File | Remove-Item -Force
            if ($ToolsText) { [IO.File]::WriteAllText($tools, $ToolsText) }
            foreach ($f in $Files.Keys) { [IO.File]::WriteAllText((Join-Path $claude $f), $Files[$f] + "`r`n") }
            if ($Fails) { [IO.File]::WriteAllText((Join-Path $claude "$Fails.fails"), '') }
            $script:claudeRuns++
            $n = Invoke-CheckUnit 'claude' (Join-Path $quiet "claude$script:claudeRuns") $quiet '' '' $false $false
            @("$n") + @(Get-Content -LiteralPath (Join-Path $quiet "claude$script:claudeRuns\result.txt")) -join "`n"
        }
        $good = @{ 'test_review.py' = '7 passed, 0 failed'; 'test_cachediag.py' = '2 passed, 0 failed' }
        $o = & $claudeStep $isThere $good
        Assert ($o -match '^0\n' -and $o -match '(?m)^PASS  tools\\claude\\test_review\.py: 7 passed, 0 failed$' -and $o -match '(?m)^PASS  tools\\claude\\test_cachediag\.py: 2 passed, 0 failed$') "the review tools' tests that pass are two PASS lines ($o)"
        $o = & $claudeStep "function Get-SgcClaudePython { throw 'Python 3.11 or later is needed. None was found.' }" $good
        Assert ($o -match '^1\n' -and $o -match '(?m)^FAIL  the tests of tools\\claude did not run: Python 3\.11 or later is needed\. None was found\.$' -and $o -notmatch 'PASS|SKIP') "no Python is a FAIL that says so, never a step left out ($o)"
        $o = & $claudeStep "function Get-SgcClaudePython { 'C:\no such folder\python.exe' }" $good
        Assert ($o -match '^1\n' -and $o -match '(?m)^FAIL  the tests of tools\\claude did not run: no Python' -and $o -notmatch 'PASS|SKIP') "and so is a Python that is not where it should be ($o)"
        $o = & $claudeStep '' $good
        Assert ($o -match '^1\n' -and $o -match 'ClaudeTools\.ps1 is not there' -and $o -notmatch 'PASS|SKIP') "and so is a missing ClaudeTools.ps1 ($o)"
        $o = & $claudeStep $isThere @{ 'test_review.py' = "FAIL  a key is sent: 1, wanted 0`r`n6 passed, 1 failed"; 'test_cachediag.py' = '2 passed, 0 failed' } 'test_review.py'
        Assert ($o -match '^1\n' -and $o -match '(?m)^FAIL  tools\\claude\\test_review\.py: 6 passed, 1 failed$' -and $o -match '(?m)^\s+FAIL  a key is sent') "a failing test is a FAIL that names it ($o)"
        $log = Get-Content -LiteralPath (Join-Path $quiet "claude$script:claudeRuns\output.log") -Raw
        Assert ($log -match '6 passed, 1 failed' -and $log -match '2 passed, 0 failed') 'and the log keeps what each file said'
        foreach ($bad in @('', 'Traceback: it stopped', '0 passed, 0 failed', "7 passed, 0 failed`r`nand then it stopped")) {
            $o = & $claudeStep $isThere @{ 'test_review.py' = $bad; 'test_cachediag.py' = '2 passed, 0 failed' }
            Assert ($o -match '^1\n' -and $o -match '(?m)^FAIL  tools\\claude\\test_review\.py: ') "a run that exits 0 with '$bad' at its end is a FAIL ($o)"
        }
        $o = & $claudeStep $isThere $good 'test_cachediag.py'
        Assert ($o -match '^1\n' -and $o -match '(?m)^FAIL  tools\\claude\\test_cachediag\.py: ') "a good count with a bad exit code is a FAIL ($o)"
        $o = & $claudeStep $isThere @{ 'test_review.py' = '7 passed, 0 failed'; 'test_more.py' = '1 passed, 0 failed' }
        Assert ($o -match '^1\n' -and $o -match '(?m)^FAIL  tools\\claude\\test_cachediag\.py is not there$' -and $o -match '(?m)^PASS  tools\\claude\\test_more\.py: 1 passed') "a test file that went is a FAIL, and a new one is run ($o)"
        if (Test-Path -LiteralPath (Join-Path $PSScriptRoot '..\tools\claude')) {   # the library: an app carries this file and not that folder
            $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'check.ps1'))
            Assert ($text -match "(?m)^if \(Test-Path -LiteralPath \(Join-Path \`$repo 'tools\\claude'\)\) \{ \`$u = New-Step 'claude'") 'the full check runs the review tools'' tests'
            Assert ([IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\.github\workflows\check-trial.yml')) -match "\+ 'attest', 'lifecycle', 'guard', 'claude'") 'and so does the trial on GitHub'
        }
    }
    }

    # sgc-shared#190: dotnet test's own exit code and its words for an aborted run count, not only the summary line: a stand-in for dotnet (a script that prints
    # what dotnet test prints) runs one test project of a stand-in solution
    if (Enter-Section 'dotnet test''s exit code and an aborted run are FAILs (sgc-shared#190)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $d = Join-Path $tmp 'dotnet-exit'
        New-Item -ItemType Directory -Force -Path (Join-Path $d 'T') | Out-Null
        [IO.File]::WriteAllText((Join-Path $d 'T\T.csproj'), "<Project Sdk=`"Microsoft.NET.Sdk`"><ItemGroup><PackageReference Include=`"Microsoft.NET.Test.Sdk`" Version=`"1.0.0`" /></ItemGroup></Project>`r`n")
        $sln = Join-Path $d 'S.sln'
        [IO.File]::WriteAllText($sln, "Project(`"{9A19103F-16F7-4668-BE54-9A1E7A4F7556}`") = `"T`", `"T\T.csproj`", `"{11111111-1111-1111-1111-111111111111}`"`r`nEndProject`r`n")
        $passed = "Write-Output '  Passed!  - Failed:     0, Passed:     1, Skipped:     0, Total:     1, Duration: 5 ms - T.dll (net11.0)'"
        $cases = @(
            @{ Name = 'exit1'; Body = "$passed`r`nexit 1`r`n"; Fails = 1; Says = 'dotnet test exited 1, though it said no test failed'; What = 'a run that said it passed and exited 1 is a FAIL that says so' },
            @{ Name = 'aborted'; Body = "Write-Output 'The active test run was aborted. Reason: Unable to communicate with test host process.'`r`nexit 0`r`n"; Fails = 2; Says = 'a test run was aborted'; What = 'a run aborted in dotnet''s newer words is a FAIL, though it exited 0' },
            @{ Name = 'clean'; Body = "$passed`r`nexit 0`r`n"; Fails = 0; Says = ''; What = 'a run that passed and exited 0 passes' })
        foreach ($c in $cases) {
            $fake = Join-Path $d "dotnet-$($c.Name).ps1"
            [IO.File]::WriteAllText($fake, $c.Body)
            $unit = Join-Path $d "unit-$($c.Name)"
            $n = Invoke-CheckUnit 'test:T' $unit $d $fake $sln $false $false
            $said = @(Get-Content -LiteralPath (Join-Path $unit 'result.txt') | Where-Object { $_ -match '^FAIL  ' })
            Assert ($n -eq $c.Fails -and $said.Count -eq $c.Fails -and (-not $c.Says -or @($said | Where-Object { $_.Contains($c.Says) }).Count -eq 1)) "$($c.What) ($($said -join ' | '))"
        }
        # the two steps that run the whole solution: 'no test matches' from one project says nothing about another, and passes only when every project said it and
        # dotnet exited 0
        New-Item -ItemType Directory -Force -Path (Join-Path $d 'U') | Out-Null
        Copy-Item -LiteralPath (Join-Path $d 'T\T.csproj') -Destination (Join-Path $d 'U\U.csproj')
        $two = Join-Path $d 'Two.sln'
        [IO.File]::WriteAllText($two, [IO.File]::ReadAllText($sln) + "Project(`"{9A19103F-16F7-4668-BE54-9A1E7A4F7556}`") = `"U`", `"U\U.csproj`", `"{22222222-2222-2222-2222-222222222222}`"`r`nEndProject`r`n")
        $noMatch = "Write-Output 'No test matches the given testcase filter ``x`` in C:\a b\T.dll'"
        $noMatchU = "Write-Output 'No test matches the given testcase filter ``x`` in C:\a b\U.dll'"
        $cases = @(
            @{ Name = 'none1'; Body = "$noMatch`r`nexit 1`r`n"; Fails = 1; What = 'one project with no such test and exit code 1 is a FAIL' },
            @{ Name = 'none2'; Body = "$noMatch`r`n$noMatchU`r`nexit 1`r`n"; Fails = 1; What = 'no such test in either project, but exit code 1, is a FAIL' },
            @{ Name = 'silent'; Body = "$noMatch`r`nexit 0`r`n"; Fails = 1; What = 'a project that said nothing is a FAIL, though the other had no such test and the exit code is 0' },
            @{ Name = 'twice'; Body = "$noMatch`r`n$noMatch`r`nexit 0`r`n"; Fails = 1; What = 'so is one that said nothing while the other said it twice' },
            @{ Name = 'half'; Body = "$passed`r`nexit 0`r`n"; Fails = 1; What = 'and one that said nothing while the other passed' },
            @{ Name = 'skipped'; Body = "Write-Output '  Skipped! - Failed:     0, Passed:     0, Skipped:     1, Total:     1, Duration: 5 ms - T.dll (net11.0)'`r`n$noMatchU`r`nexit 0`r`n"; Fails = 1; What = 'a test that is there and was skipped is a FAIL, not no such test' },
            @{ Name = 'beside'; Body = "$passed`r`nWrite-Output '  Skipped! - Failed:     0, Passed:     0, Skipped:     1, Total:     1, Duration: 5 ms - U.dll (net11.0)'`r`nexit 0`r`n"; Fails = 0; DebugFails = 1; What = 'a project whose tests were all skipped, beside one that passed, is named, and is a FAIL for the Debug build' },
            @{ Name = 'both'; Body = "$passed`r`n$noMatchU`r`nexit 0`r`n"; Fails = 0; What = 'one project passed and the other has no such test: passes' },
            @{ Name = 'neither'; Body = "$noMatch`r`n$noMatchU`r`nexit 0`r`n"; Fails = 0; What = 'no such test in either project, and exit code 0, passes' })
        foreach ($c in $cases) {
            $fake = Join-Path $d "dotnet-$($c.Name).ps1"
            [IO.File]::WriteAllText($fake, $c.Body)
            foreach ($step in 'small', 'debug') {
                $unit = Join-Path $d "unit-$step-$($c.Name)"
                $n = Invoke-CheckUnit $step $unit $d $fake $two $false $false
                $lines = @(Get-Content -LiteralPath (Join-Path $unit 'result.txt'))
                $said = @($lines | Where-Object { $_ -match '^(PASS|FAIL)  ' })
                $fails = if ($step -eq 'debug' -and $c.DebugFails) { $c.DebugFails } else { $c.Fails }
                Assert ($n -eq $fails -and @($said | Where-Object { $_ -match '^FAIL' }).Count -eq $fails -and $said.Count -ge 1 -and ($c.Name -ne 'beside' -or @($lines | Where-Object { $_ -match 'skipped: Skipped! .* U\.dll' }).Count -eq 1)) "the step $step`: $($c.What) ($($said -join ' | '))"
            }
        }
        $n = Invoke-CheckUnit 'fast:T' (Join-Path $d 'unit-fast') $d (Join-Path $d 'dotnet-none1.ps1') $sln $false $false
        Assert ($n -eq 1) 'a plain run that says no test matches and exits 1 is a FAIL'
    }
    }

    # sgc-shared#200: a program a step starts and Windows will not start (it is not there, or Defender took it) is one FAIL line that names it and says why. The
    # exit code of whatever ran before it, a 0 here, is never read as its own
    if (Enter-Section 'A program that cannot be started is a FAIL (sgc-shared#200)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        . (Join-Path $PSScriptRoot 'Sgc-CheckApp.ps1')
        $d = Join-Path $tmp 'not-started'
        New-Item -ItemType Directory -Force -Path (Join-Path $d 'T') | Out-Null
        $gone = Join-Path $d 'Gone.exe'
        $cmd = Join-Path ([Environment]::SystemDirectory) 'cmd.exe'
        function Say([bool]$ok, [string]$text) { ('{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $text) }
        $one = { param($said, [string]$start) $said.Count -eq 1 -and ([string]$said[0]).StartsWith("FAIL  $start") -and $said[0] -match 'Gone\.exe could not be started: \S' }
        $said = @(Test-AppStaysUp 'Stand.App' $gone @() 'coreclr.dll' '')
        Assert (& $one $said 'smoke Stand.App: ') "the smoke run ($($said -join ' | '))"
        $said = @(Test-SecondCopyExits 'Stand.App' $gone @() $d)
        Assert (& $one $said 'smoke Stand.App: a second copy: ') "the second copy ($($said -join ' | '))"
        $said = @(Test-AppStaysUp 'published Stand.App --tray' $gone @('--tray') 'coreclr.dll' $d)
        Assert (& $one $said 'smoke published Stand.App --tray: ') "the published app ($($said -join ' | '))"
        $savedRoot = $env:DOTNET_ROOT
        $env:DOTNET_ROOT = 'as it was'
        try { $said = @(Test-PublishedHelperRefuses $gone (Join-Path $d 'no-dotnet-here')); $after = $env:DOTNET_ROOT } finally { $env:DOTNET_ROOT = $savedRoot }
        Assert ((& $one $said 'published Gone.exe with a made-up DOTNET_ROOT: ') -and $after -eq 'as it was') "the published helper, and DOTNET_ROOT is put back ($($said -join ' | '))"
        # the other ways: a file that is there and is no program, and one this account may not run (what Defender takes is refused in the same call, with its own words)
        $junk = Join-Path $d 'Junk.exe'
        [IO.File]::WriteAllText($junk, 'not a program')
        $barred = Join-Path $d 'Barred.exe'
        Copy-Item -LiteralPath $cmd -Destination $barred
        $me = [Security.Principal.WindowsIdentity]::GetCurrent().User
        $acl = Get-Acl -LiteralPath $barred
        $deny = New-Object Security.AccessControl.FileSystemAccessRule($me, 'ExecuteFile', 'Deny')
        $acl.AddAccessRule($deny)
        [IO.File]::SetAccessControl($barred, $acl)
        foreach ($f in $junk, $barred) {
            $leaf = Split-Path -Leaf $f
            $said = @(Test-PublishedHelperRefuses $f (Join-Path $d 'no-dotnet-here'))
            Assert ($said.Count -eq 1 -and $said[0] -match "^FAIL  published $([regex]::Escape($leaf)) with a made-up DOTNET_ROOT: $([regex]::Escape($leaf)) could not be started: \S") "a program that is there and will not start: $leaf ($($said -join ' | '))"
            & $cmd /c exit 0
            $out = @(Invoke-Program $f @('build'))
            Assert ($LASTEXITCODE -eq 127 -and $out.Count -eq 1 -and $out[0] -match "^$([regex]::Escape($leaf)) could not be started: \S" -and $out[0] -notmatch 'char:') "and as a build's program it ends with 127 (exit code $LASTEXITCODE`: $($out -join ' | '))"
        }
        # a helper that does start is still judged by its exit code (these stand-ins take the arguments the step gives and exit)
        foreach ($code in 2, 3) {
            $bat = Join-Path $d "helper$code.cmd"
            [IO.File]::WriteAllText($bat, "@exit $code`r`n")
            $said = @(Test-PublishedHelperRefuses $bat (Join-Path $d 'no-dotnet-here'))
            Assert ($said.Count -eq 1 -and $said[0] -eq "$(if ($code -eq 2) { 'PASS' } else { 'FAIL' })  published helper$code.cmd with a made-up DOTNET_ROOT: exit code $code (2 is right: the helper refused)") "a helper that exits $code is judged by that ($($said -join ' | '))"
        }
        & $cmd /c exit 0
        $out = @(Invoke-Program $gone @('build'))
        Assert ($LASTEXITCODE -eq 127 -and $out.Count -eq 1 -and $out[0] -match '^Gone\.exe could not be started: \S') "a build, publish or pack whose program cannot start ends with 127 and says why, though the program before it ended with 0 (exit code $LASTEXITCODE`: $($out -join ' | '))"
        $out = @(Invoke-Program $cmd @('/c', 'echo one two& exit 5'))
        Assert ($LASTEXITCODE -eq 5 -and ($out -join '|') -eq 'one two') "a program that starts gives its own output and exit code (exit code $LASTEXITCODE`: $($out -join ' | '))"
        # every step that runs dotnet says so too
        [IO.File]::WriteAllText((Join-Path $d 'T\T.csproj'), "<Project Sdk=`"Microsoft.NET.Sdk`"><ItemGroup><PackageReference Include=`"Microsoft.NET.Test.Sdk`" Version=`"1.0.0`" /></ItemGroup></Project>`r`n")
        $sln = Join-Path $d 'S.sln'
        [IO.File]::WriteAllText($sln, "Project(`"{9A19103F-16F7-4668-BE54-9A1E7A4F7556}`") = `"T`", `"T\T.csproj`", `"{11111111-1111-1111-1111-111111111111}`"`r`nEndProject`r`n")
        foreach ($step in 'test:T', 'fast:T', 'class:T:X', 'listing:T', 'small', 'debug') {
            $unit = Join-Path $d ('unit-' + ($step -replace ':', '-'))
            & $cmd /c exit 0
            $n = Invoke-CheckUnit $step $unit $d $gone $sln $false $false
            $lines = @(Get-Content -LiteralPath (Join-Path $unit 'result.txt'))
            Assert ($n -ge 1 -and @($lines | Where-Object { $_ -match '^FAIL  ' }).Count -eq $n -and -not @($lines | Where-Object { $_ -match '^PASS  ' }).Count -and @($lines | Where-Object { $_ -match '^\s+Gone\.exe could not be started: \S' }).Count -eq 1) "the step $step ($(@($lines | Select-Object -First 2) -join ' | '))"
        }
        # git too: a list it could not give is not an empty list
        New-Item -ItemType Directory -Force -Path (Join-Path $d 'tools') | Out-Null
        $pdReal = @((Join-Path $root 'tools\Test-PersonalData.ps1'), (Join-Path $root 'lib\sgc-shared\tools\Test-PersonalData.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        Copy-Item -LiteralPath $pdReal -Destination (Join-Path $d 'tools\Test-PersonalData.ps1')
        & git -C $d init -q 2>&1 | Out-Null
        & git -C $d add T tools 2>&1 | Out-Null
        $savedPath = $env:PATH
        foreach ($how in 'git runs', 'git cannot be started') {
            if ($how -ne 'git runs') { $env:PATH = $d }
            try {
                $n = Invoke-CheckUnit 'pd' (Join-Path $d 'unit-pd') $d '' $sln $false $false
                $not = @(Get-NotCommitted $d $sln)
                $unpicked = @(Get-UnpickedTestProjects $d $sln)
                $needPs = (Get-RepoNeeds (Join-Path $d 'T')).NeedPs   # a folder with no PowerShell file
            }
            finally { $env:PATH = $savedPath }
            $said = @(Get-Content -LiteralPath (Join-Path $d 'unit-pd\result.txt') | Select-Object -First 1)
            if ($how -eq 'git runs') { Assert ($n -eq 0 -and $said[0] -match '^PASS  ' -and -not $not.Count) "with git, the personal-data step and the committed-whole step pass ($said$not)" }
            if ($how -eq 'git runs') { Assert (-not $unpicked.Count -and -not $needPs) 'and no test project is missed, and -Ps is not needed where there is no PowerShell file' }
            else { Assert ($unpicked.Count -eq 1 -and $unpicked[0] -match 'exit code 127' -and $needPs) "so is the search for missed test projects, and -Ps is then needed ($unpicked)" }
            if ($how -ne 'git runs') { Assert ($n -eq 1 -and $said[0] -match '^FAIL  the personal-data check.*: it stopped: ' -and $not.Count -eq 1 -and $not[0] -match '^T \(git could not list its files: exit code 127\)$') "when git cannot be started, both are FAILs ($said | $not)" }
        }
        [IO.File]::WriteAllText((Join-Path $d 'T\New.cs'), '// not added')
        Assert ((@(Get-NotCommitted $d $sln) -join ', ') -eq 'T\New.cs') 'and a file of a project that git does not have is named'
        # a folder git may not open: it says so and exits 0
        $shut = Join-Path $d 'T\Shut'
        New-Item -ItemType Directory -Force -Path $shut | Out-Null
        $acl = [IO.Directory]::GetAccessControl($shut)
        $denyList = New-Object Security.AccessControl.FileSystemAccessRule($me, 'ListDirectory', 'Deny')
        $acl.AddAccessRule($denyList); [IO.Directory]::SetAccessControl($shut, $acl)
        try { $not = @(Get-NotCommitted $d $sln) } finally { [void]$acl.RemoveAccessRule($denyList); [IO.Directory]::SetAccessControl($shut, $acl) }
        Assert ($not.Count -eq 1 -and $not[0] -match '^T \(git could not list its files: exit code 128, \S.*Shut') "a folder git cannot open makes its project a FAIL that says which ($not)"
        # the scripts that count their own cases: an error out of a case is a failure, never a count of the cases before it
        foreach ($f in 'Test-PushGate.ps1', 'Test-AuditAttestation.ps1') {
            $ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $f), [ref]$null, [ref]$null)
            $outer = @($ast.EndBlock.Statements | Where-Object { $_ -is [System.Management.Automation.Language.TryStatementAst] })
            Assert ($outer.Count -eq 1 -and $outer[0].CatchClauses.Count -eq 1 -and $outer[0].CatchClauses[0].Body.Extent.Text -match 'Assert \$false "the tests stopped') "$f`: a run that stops part way is a failure"
        }
        # no step starts dotnet or Windows PowerShell any other way: Start-Process, and the call operator on them, stand only in the two functions above, in Push-Main
        # (after the check) and in the one line that starts the whole check on its own desktop, which has a catch of its own. (The steps themselves are started by
        # Start-CheckUnit, whose failure is tested below.)
        foreach ($f in 'check.ps1', 'fast.ps1', 'Sgc-CheckSteps.ps1', 'Sgc-CheckApp.ps1') {
            $ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $f), [ref]$null, [ref]$null)
            $loose = @($ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.CommandAst] }, $true) | Where-Object {
                $first = $_.CommandElements[0].Extent.Text
                ($first -eq 'Start-Process') -or ($_.InvocationOperator -eq 'Ampersand' -and $first -match '^\$(dotnet|windowsPs|powershell|exe|helper)$|Get-WindowsPowerShell|powershell\.exe')
            } | Where-Object {
                $in = $_.Parent
                while ($in -and $in -isnot [System.Management.Automation.Language.FunctionDefinitionAst]) { $in = $in.Parent }
                -not ($in -and $in.Name -in 'Invoke-Program', 'Start-Program', 'Push-Main') -and $_.Extent.Text -notmatch 'Run-Hidden\.ps1'
            } | ForEach-Object { "line $($_.Extent.StartLineNumber)" })
            Assert (-not $loose.Count) "$f starts its programs through Invoke-Program and Start-Program$(if ($loose.Count) { ': not at ' + ($loose -join ', ') })"
        }
    }
    }

    # What an app's tests\Sgc-CheckApp.json names is started, published and packed: with stand-ins for the app, its helper, dotnet
    # and the pack tool
    if (Enter-Section 'The app the check starts and packs') {
    # a name of this run's own, so that what a broken check makes in the person's folders is ours to remove at the end
    $ours = 'SgcCheck-' + [guid]::NewGuid().ToString('N')
    $strays = 'LocalApplicationData', 'ApplicationData' | ForEach-Object { Join-Path ([Environment]::GetFolderPath($_)) $ours }
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        . (Join-Path $PSScriptRoot 'Sgc-CheckApp.ps1')
        function Say([bool]$ok, [string]$text) { ('{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $text) }
        function Skip([string]$text) { 'SKIP  ' + $text }
        $d = Join-Path $tmp 'an app'   # a space in the path
        $list = Join-Path $d 'tests\Sgc-CheckApp.json'
        $gate = Join-Path $d 'docs\audit\release-gate.json'
        foreach ($f in 'tests', 'docs\audit', 'src\Stand.Core', 'tools\StandPack', 'tools\Empty') {
            New-Item -ItemType Directory -Force -Path (Join-Path $d $f) | Out-Null
        }
        [void](Invoke-G $d @('init', '-q', '-b', 'main'))
        [IO.File]::WriteAllText((Join-Path $d 'tools\StandPack\StandPack.csproj'), '<Project />')
        $names = [ordered]@{
            app = 'Stand.App'
            runtime = 'beside.dll'
            layout = @('Stand.App.exe', 'Stand.Helper.exe', 'LICENSE')
            helpers = @('Stand.Helper.exe')
            prebuilt = @()
            pack = 'tools/StandPack'
            setup = 'StandSetup-*.exe'
            dataFolder = "$ours/$ours"
        }
        $write = { param($Change = @{}, [string[]]$Without = @())
            $new = [ordered]@{}
            foreach ($k in $names.Keys) { if ($Without -notcontains $k) { $new[$k] = $names[$k] } }
            foreach ($k in $Change.Keys) { $new[$k] = $Change[$k] }
            [IO.File]::WriteAllText($list, (ConvertTo-Json $new))
        }

        # the lines a step said, one pattern each and no other line
        $saidIs = { param([string[]]$Want, [string]$Text, [object[]]$Lines = $said)
            $off = @(for ($i = 0; $i -lt $Want.Count; $i++) { if ([string]$Lines[$i] -cnotmatch $Want[$i]) { $i } })
            Assert ($Lines.Count -eq $Want.Count -and -not $off.Count) "$Text ($($Lines -join ' | '))"
        }
        $needsPublish = { (Get-RepoNeeds $d).NeedPublish }

        # a repository that ships an installer cannot leave the list out
        $read = Read-CheckApp $d
        $right = -not $read.App -and -not $read.Problem -and -not (& $needsPublish)
        Assert $right 'a repository with no app needs no list, and no -Publish'
        New-Item -ItemType Directory -Force -Path (Join-Path $d 'src\Stand.App') | Out-Null
        [IO.File]::WriteAllText((Join-Path $d 'src\Stand.App\Stand.App.csproj'), '<Project />')
        $right = (Read-CheckApp $d).Problem -match '^it is missing' -and (& $needsPublish)
        Assert $right 'one with an app does, also where the gate''s rules are gone'
        [IO.File]::WriteAllText($gate, '{ "installer": false }')
        Assert (-not (Read-CheckApp $d).Problem -and -not (& $needsPublish)) 'nor does one that says it ships no installer'
        foreach ($text in '{ "installer": true }', '{ "installer": "false" }', '{ }', '{ installer') {
            [IO.File]::WriteAllText($gate, $text)
            $read = Read-CheckApp $d
            $right = -not $read.App -and $read.Problem -match '^it is missing' -and (& $needsPublish)
            Assert $right "with the gate's rules $text a missing list is a problem, and -Publish is needed for a stamp"
        }
        & $write
        $read = Read-CheckApp $d
        $right = $read.App.app -eq 'Stand.App' -and -not $read.Problem -and (& $needsPublish)
        Assert $right "a whole list is read ($($read.Problem))"
        foreach ($c in @(
                @{ What = 'a name left out'; Without = 'helpers'; Says = 'does not name helpers' },
                @{ What = 'a name misspelt'; Change = @{ helper = @() }; Says = 'does not know: helper' },
                @{ What = 'a list where one name belongs'; Change = @{ app = @('Stand.App') }; Says = 'app must be one name' },
                @{ What = 'one name where a list belongs'; Change = @{ helpers = 'Stand.Helper.exe' }; Says = 'helpers must be a list' },
                @{ What = 'an empty name'; Change = @{ runtime = '' }; Says = 'runtime holds a name' },
                @{ What = 'a path out of the repository'; Change = @{ pack = '../StandPack' }; Says = 'pack holds a name' },
                @{ What = 'a full path'; Change = @{ prebuilt = @('C:/a/b.exe') }; Says = 'prebuilt holds a name' },
                @{ What = 'a wildcard in the layout'; Change = @{ layout = @('*') }; Says = 'layout holds a name' },
                @{ What = 'any setup at all'; Change = @{ setup = '*.exe' }; Says = 'setup holds a name' },
                @{ What = 'a layout without the app'; Change = @{ layout = @('Stand.Helper.exe') }; Says = 'leaves out Stand\.App\.exe' },
                @{ What = 'a layout without the helper'; Change = @{ layout = @('Stand.App.exe') }; Says = 'leaves out Stand\.Helper' },
                @{ What = 'the app named as its own helper'; Change = @{ helpers = @('Stand.App.exe') }; Says = 'names the app itself' },
                @{ What = 'a name that ends in a dot'; Says = 'layout holds a name'
                    Change = @{ layout = @('Stand.App.exe', 'Stand.App.exe.'); helpers = @('Stand.App.exe.') } },
                @{ What = 'no folder for its files'; Without = 'dataFolder'; Says = 'dataFolder must name' },
                @{ What = 'a data folder elsewhere'; Change = @{ dataFolder = '../Stand' }; Says = 'dataFolder must name' },
                @{ What = 'a data folder with a drive'; Change = @{ dataFolder = 'C:/Stand' }; Says = 'dataFolder must name' },
                @{ What = 'an empty data folder'; Change = @{ dataFolder = '' }; Says = 'dataFolder must name' },
                @{ What = 'a data folder for Puddle Jumper'; Says = 'dataFolder is not for PuddleJumper\.App'
                    Change = @{ app = 'PuddleJumper.App'; layout = @('PuddleJumper.App.exe', 'Stand.Helper.exe') } },
                @{ What = 'an app that is not there'; Says = 'no project src\\Other\.App'
                    Change = @{ app = 'Other.App'; layout = @('Other.App.exe', 'Stand.Helper.exe') } },
                @{ What = 'a pack tool that is not there'; Change = @{ pack = 'tools/OtherPack' }; Says = 'no pack project in tools/OtherPack' },
                @{ What = 'a folder without a pack tool'; Change = @{ pack = 'tools/Empty' }; Says = 'no pack project in tools/Empty' })) {
            & $write $(if ($c.Change) { $c.Change } else { @{} }) @($c.Without)
            $read = Read-CheckApp $d
            $right = -not $read.App -and $read.Problem -match $c.Says -and (& $needsPublish)
            Assert $right "$($c.What) is a problem ($($read.Problem))"
        }
        foreach ($text in '', '[]', '"Stand.App"', '{ app') {
            [IO.File]::WriteAllText($list, $text)
            Assert ((Read-CheckApp $d).Problem -eq 'it does not read as JSON') "a list that reads '$text' is a problem"
        }
        & $write
        $app = (Read-CheckApp $d).App

        # an app that is never started here: Chappa'ai alone, and never without a reason
        $why = 'it would read the relay of this PC'
        & $write @{ notStartedHere = $why }
        $read = Read-CheckApp $d
        Assert (-not $read.App -and $read.Problem -match 'only for Chappaai\.App') "any other app is started ($($read.Problem))"
        New-Item -ItemType Directory -Force -Path (Join-Path $d 'src\Chappaai.App') | Out-Null
        [IO.File]::WriteAllText((Join-Path $d 'src\Chappaai.App\Chappaai.App.csproj'), '<Project />')
        $relay = @{ app = 'Chappaai.App'; layout = @('Chappaai.App.exe', 'Stand.Helper.exe', 'LICENSE') }
        & $write $relay 'dataFolder'
        Assert ((Read-CheckApp $d).Problem -match 'must give the reason') 'Chappaai.App cannot leave it out, or it would be started'
        foreach ($reason in '', '   ', 'no', "two lines`nof a long reason", $true, @($why)) {
            & $write ($relay + @{ notStartedHere = $reason }) 'dataFolder'
            $read = Read-CheckApp $d
            Assert (-not $read.App -and $read.Problem -match 'must give the reason') "'$reason' is no reason ($($read.Problem))"
        }
        & $write ($relay + @{ notStartedHere = $why }) 'dataFolder'
        $never = (Read-CheckApp $d).App
        Assert ($never.notStartedHere -eq $why -and (Get-RepoNeeds $d).NeedPublish) 'Chappaai.App may give one, and still needs -Publish'

        # The stand-in program has no window and no console. mode.txt beside it: stay, end (at once, with 3) or two (a second copy
        # stays too). As a helper it ends with the number in helper.txt, or with 9 when the check starts it in another way than it
        # has to. It notes the data folder it was given, and makes the one folder.txt names under the Local AppData that Windows
        # gives it, or roaming.txt under the Roaming one
        $source = @'
using System; using System.IO; using System.Runtime.InteropServices; using System.Threading;
static class StandIn {
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
    static int Main(string[] args) {
        string here = AppDomain.CurrentDomain.BaseDirectory;
        string line = string.Join(" ", args);
        string root = Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? "";
        if (line.StartsWith("--pipe")) {
            if (line != "--pipe check --op check" || !root.EndsWith("no-dotnet-here")) { return 9; }
            return int.Parse(File.ReadAllText(Path.Combine(here, "helper.txt")));
        }
        string mode = File.ReadAllText(Path.Combine(here, "mode.txt"));
        string data = Environment.GetEnvironmentVariable("APPDATA");
        File.AppendAllText(Path.Combine(here, "started.txt"), data + "|" + line + "\n");
        MakeFolder(Path.Combine(here, "folder.txt"), Environment.SpecialFolder.LocalApplicationData);
        MakeFolder(Path.Combine(here, "roaming.txt"), Environment.SpecialFolder.ApplicationData);
        string trace = Path.Combine(here, "trace.txt");
        if (File.Exists(trace)) { File.WriteAllText(File.ReadAllText(trace), line + "|" + root); }
        LoadLibrary(Path.Combine(here, "beside.dll"));
        LoadLibrary(Path.Combine(here, "coreclr.dll"));
        if (mode == "end") { return 3; }
        bool first;
        using (new Mutex(true, "Local\\SgcCheckStandIn", out first)) {
            if (first || mode == "two") { Thread.Sleep(60000); }
        }
        return 0;
    }
    static void MakeFolder(string named, Environment.SpecialFolder under) {
        if (File.Exists(named)) { Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(under), File.ReadAllText(named))); }
    }
}
'@
        $made = Join-Path $d 'made'
        New-Item -ItemType Directory -Force -Path $made | Out-Null
        $exe = Join-Path $made 'Stand.App.exe'
        Add-Type -TypeDefinition $source -OutputAssembly $exe -OutputType WindowsApplication
        Copy-Item -LiteralPath $exe -Destination (Join-Path $made 'Stand.Helper.exe')
        Copy-Item -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'version.dll') -Destination (Join-Path $made 'beside.dll')
        $mode = { param([string]$How)
            [IO.File]::WriteAllText((Join-Path $made 'mode.txt'), $How)
            Remove-Item -LiteralPath (Join-Path $made 'started.txt') -Force -ErrorAction SilentlyContinue
        }
        $startedLines = {
            $f = Join-Path $made 'started.txt'
            if (Test-Path -LiteralPath $f) { [IO.File]::ReadAllLines($f) }
        }
        [IO.File]::WriteAllText((Join-Path $made 'helper.txt'), '2')
        [IO.File]::WriteAllText((Join-Path $made 'LICENSE'), 'words')
        $realData = $env:APPDATA
        $up = { @(Get-Process -Name 'Stand.App' -ErrorAction SilentlyContinue).Count }

        & $mode 'stay'
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '')
        & $saidIs '^PASS  smoke Stand\.App: still running after 6 s$', '^PASS  smoke Stand\.App: a second copy exits by itself$' `
            'an app that stays up passes, and so does its second copy'
        $data = @(& $startedLines | ForEach-Object { ($_ -split '\|')[0] } | Select-Object -Unique)
        $own = $data.Count -eq 1 -and $data[0] -and $data[0] -ne $realData -and $env:APPDATA -eq $realData
        Assert ($own -and -not (Test-Path -LiteralPath $data[0])) "both had one data folder of their own, gone again ($data)"
        Assert ((& $up) -eq 0) 'and none of them is left running'
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'coreclr.dll' '')
        & $saidIs '^FAIL  .*\.NET did not start in it' 'an app in which .NET did not start fails'
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' $made)
        & $saidIs '^FAIL  .*not on the \.NET beside it' 'a published app on this PC''s own .NET fails'
        & $mode 'end'
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '')
        & $saidIs '^FAIL  .*it ended within 6 s \(exit code 0x3\)' 'an app that ends at once fails'
        & $mode 'two'
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '')
        & $saidIs '^PASS', '^FAIL  .*a second copy exits by itself' 'a second copy that stays up fails'
        Assert ((& $up) -eq 0) 'and is ended'
        # the person's own copy: nothing is started beside it
        $script:NotRun = ''
        & $mode 'stay'
        $theirs = [Diagnostics.Process]::Start($exe)
        try {
            $wait = [Diagnostics.Stopwatch]::StartNew()
            while (-not @(& $startedLines).Count -and $wait.Elapsed.TotalSeconds -lt 20) { Start-Sleep -Milliseconds 100 }
            $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '')
            $words = "Stand is open \(pid $($theirs.Id)\b.*\)\. Close it from its icon by the clock, then run the check again$"
            & $saidIs "^SKIP  smoke Stand\.App: not run: $words" 'while a copy is open the step says it was not run, and what to do'
            Assert ($script:NotRun -match "^$words") 'and the check is told, so it writes no stamp'
            Assert (@(& $startedLines).Count -eq 1 -and -not $theirs.HasExited) 'no other was started, and that one is still up'
        }
        finally { Stop-AppCopy $theirs }

        # An app whose files are where Windows says runs with folders of its own, or not at all. Started by hand this test is on the
        # person's desktop, whose taskbar would stop every case but the one that asks for it
        $folder = "$ours/$ours"
        $readPlace = ${function:Read-StartPlace}
        # the real question, before the cases below take the taskbar out of its answer. Where there is no taskbar, as on the check's
        # own desktop, a window of that kind is put there for a moment
        Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class StandInTaskbar {
    const string Kind = "Shell_TrayWnd";
    delegate IntPtr Procedure(IntPtr window, uint message, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WindowClass {
        public uint style; public Procedure procedure; public int extra, windowExtra;
        public IntPtr instance, icon, cursor, background; public string menu, name;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string kind, IntPtr title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WindowClass c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint extended, string kind, string title,
        uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr extra);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
    static readonly Procedure s_procedure = DefWindowProcW;
    static IntPtr s_window;
    public static bool IsThere() { return FindWindowW(Kind, IntPtr.Zero) != IntPtr.Zero; }
    public static void Make() {
        WindowClass c = new WindowClass { procedure = s_procedure, instance = GetModuleHandleW(null), name = Kind };
        RegisterClassW(ref c);
        s_window = CreateWindowExW(0, Kind, "", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, c.instance, IntPtr.Zero);
    }
    public static void Remove() { DestroyWindow(s_window); }
}
'@
        $asked = Join-Path $d 'asked'
        New-Item -ItemType Directory -Force -Path "$asked\AppData\Local", "$asked\AppData\Roaming" | Out-Null
        $bar = [StandInTaskbar]::IsThere()
        $place = & $readPlace $asked
        Assert ($place.Local -eq "$asked\AppData\Local" -and $place.Roaming -eq "$asked\AppData\Roaming") 'Windows names the moved folders'
        Assert ($place.Taskbar -eq $bar) "and says whether the taskbar is on this desktop ($bar)"
        if (-not $bar) {
            [StandInTaskbar]::Make()
            try { $there = [StandInTaskbar]::IsThere(); $seen = (& $readPlace $asked).Taskbar } finally { [StandInTaskbar]::Remove() }
            Assert ($there -and $seen) 'a taskbar on the desktop is seen'
        }
        function Read-StartPlace([string]$Data) {
            $place = & $readPlace $Data
            if ($place) { $place.Taskbar = $false }
            $place
        }
        $persons = Join-Path $d 'person'
        New-Item -ItemType Directory -Force -Path (Join-Path $persons 'Local') | Out-Null
        [IO.File]::WriteAllText((Join-Path $persons 'Local\kept.txt'), 'theirs')
        function Get-PersonFolders { Join-Path $persons 'Local'; Join-Path $persons 'Roaming' }
        $profile0 = $env:USERPROFILE
        $noStray = { param([string]$Text) Assert (-not @($strays | Where-Object { Test-Path -LiteralPath $_ }).Count) $Text }
        [IO.File]::WriteAllText((Join-Path $made 'folder.txt'), $folder)
        $stays = '^PASS  smoke Stand\.App: still running after 6 s$', '^PASS  smoke Stand\.App: a second copy exits by itself$'
        $kept = '^PASS  smoke Stand\.App: it kept its files in the check''s folder$'
        $asWere = '^PASS  smoke Stand\.App: the person''s own files are as they were$'
        & $mode 'stay'
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '' $folder)
        & $saidIs ($stays + $kept + $asWere) 'an app that keeps its files in the check''s folder passes'
        & $noStray 'and made nothing in the person''s'
        Assert ($env:USERPROFILE -eq $profile0 -and $env:APPDATA -eq $realData) 'the check itself keeps the person''s folders'
        Remove-Item -LiteralPath (Join-Path $made 'folder.txt')
        [IO.File]::WriteAllText((Join-Path $made 'roaming.txt'), $ours)
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '' $folder)
        & $saidIs ($stays + $kept + $asWere) 'so does one that keeps them in the Roaming folder'
        & $noStray 'and made nothing in the person''s'
        Remove-Item -LiteralPath (Join-Path $made 'roaming.txt')
        $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '' $folder)
        & $saidIs ($stays + '^FAIL  .*: it did not keep its files' + $asWere) 'one whose folder is not there afterwards fails'
        [IO.File]::WriteAllText((Join-Path $made 'folder.txt'), $folder)
        foreach ($f in 'Local\new.txt', 'Local\kept.txt') {
            [IO.File]::WriteAllText((Join-Path $made 'trace.txt'), (Join-Path $persons $f))
            $said = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '' $folder)
            & $saidIs ($stays + $kept + '^FAIL  .*: the person''s own files changed while it ran$') "one that writes the person's $f fails"
        }
        Remove-Item -LiteralPath (Join-Path $made 'trace.txt')
        # what Windows says decides, not what was set
        $notRun = { param([string]$Why, [string]$Text)
            & $mode 'stay'
            $script:NotRun = ''
            & $saidIs "^SKIP  smoke Stand\.App: not run: $Why" $Text @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '' $folder)
            Assert ($script:NotRun -match "^$Why") 'and the check is told, so it writes no stamp'
            Assert (-not @(& $startedLines).Count) 'and nothing was started'
        }
        $theirs = 'Windows would give Stand the person''s own folders$'
        foreach ($c in @(
                @('no answer from Windows', 'Windows did not say', { $null }),
                @('the person''s Local AppData', $theirs, { @{ Local = $strays[0]; Roaming = "$Data\AppData\Roaming"; Taskbar = $false } }),
                @('the person''s Roaming AppData', $theirs, { @{ Local = "$Data\AppData\Local"; Roaming = $realData; Taskbar = $false } }),
                @('the person''s desktop', 'Stand would show on the person''s desktop',
                    { @{ Local = "$Data\AppData\Local"; Roaming = "$Data\AppData\Roaming"; Taskbar = $true } }))) {
            & {
                $answer = $c[2]
                function Read-StartPlace([string]$Data) { . $answer }
                & $notRun $c[1] "$($c[0]): not started"
            }
        }
        & {
            function Start-AppCopy([string]$Exe, [string[]]$Arguments) {
                $how = New-Object Diagnostics.ProcessStartInfo $Exe, ($Arguments -join ' ')
                $how.UseShellExecute = $false
                $how.CreateNoWindow = $true
                @{ Process = [Diagnostics.Process]::Start($how); Error = '' }
            }
            & $notRun $theirs 'a start that does not move the folders is found by asking Windows'
        }
        & $noStray 'and the person''s folder was never made'
        # the person opens the app while Windows is being asked. Their copy is another file, which makes no folder
        $other = Join-Path $d 'theirs'
        New-Item -ItemType Directory -Force -Path $other | Out-Null
        foreach ($f in 'Stand.App.exe', 'mode.txt') { Copy-Item -LiteralPath (Join-Path $made $f) -Destination $other }
        & {
            $opened = New-Object Collections.ArrayList
            function Read-StartPlace([string]$Data) {
                [void]$opened.Add([Diagnostics.Process]::Start((Join-Path $other 'Stand.App.exe')))
                @{ Local = "$Data\AppData\Local"; Roaming = "$Data\AppData\Roaming"; Taskbar = $false }
            }
            try { & $notRun 'Stand is open \(pid ' 'a copy opened meanwhile is seen' }
            finally { foreach ($p in $opened) { Stop-AppCopy $p } }
        }
        $paths = @((Get-KeptFolders) -split '\|' | Where-Object { [IO.Path]::IsPathRooted($_) })
        Assert ($paths.Count -eq 2) 'Windows'' record of the person''s folders is read, both paths'
        # it changes at every look: said whether or not the app was started
        & {
            $looks = New-Object Collections.ArrayList
            function Get-KeptFolders { [void]$looks.Add(1); "$($looks.Count)" }
            $changed = '^FAIL  smoke Stand\.App: the person''s folders changed in the registry'
            & $mode 'stay'
            $lines = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '' $folder)
            & $saidIs ($stays + $kept + $asWere + $changed) 'a changed record is a FAIL after a start' $lines
            function Read-StartPlace([string]$Data) { }
            $lines = @(Test-AppStaysUp 'Stand.App' $exe @() 'clr.dll' '' $folder)
            & $saidIs '^SKIP  smoke Stand\.App: not run: ', $changed 'and where only Windows was asked' $lines
        }
        $script:NotRun = ''

        # publish and pack: a stand-in dotnet hands over what was made above, or does what how.txt says
        $dotnet = Join-Path $d 'dotnet.ps1'
        $how = Join-Path $d 'how.txt'
        [IO.File]::WriteAllText($dotnet, @'
$how = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'how.txt'))
$after = { param([string]$Name) $line[[array]::IndexOf($line, $Name) + 1] }
$line = @($args | ForEach-Object { [string]$_ })
if ($line[0] -eq 'publish') {
    if ($how -eq 'no publish') { 'App.cs(1,1): error CS1002: ; expected'; exit 1 }
    $to = & $after '-o'
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to) | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'made') -Destination $to -Recurse
    exit 0
}
$to = & $after '--out'
New-Item -ItemType Directory -Force -Path $to | Out-Null
if ($how -eq 'no pack') { 'Problem: the MSI installs elsewhere'; exit 2 }
[IO.File]::WriteAllText((Join-Path $to $(if ($how -eq 'other name') { 'Setup.exe' } else { 'StandSetup-1.2.3.exe' })), 'a setup')
if ($how -eq 'two files') { [IO.File]::WriteAllText((Join-Path $to 'Stand.msi'), 'a package') }
if ($how -ne 'silent') { 'The release is as the design needs.' }
exit 0
'@)
        & $mode 'stay'
        [IO.File]::WriteAllText($how, '')
        $said = @(Test-PublishedApp $app $d $dotnet)
        & $saidIs @('^PASS  publish: made', '^PASS  publish layout: the 3 files', '^PASS  publish size: ',
            '^PASS  smoke published Stand\.App --tray: still running after 6 s, on the \.NET beside it',
            '^PASS  smoke published Stand\.App --tray: it kept its files',
            '^PASS  smoke published Stand\.App --tray: the person''s own files are',
            '^PASS  published Stand\.Helper\.exe .*exit code 2 ') 'a published app that is right passes every step'
        # the app the solution built gets folders of its own too, and the .NET the solution was built with
        $said = @(Test-BuiltApp $app $d $dotnet)
        & $saidIs '^FAIL  smoke Stand\.App: no exe at ' 'an app that was not built is a FAIL'
        $bin = Join-Path $d 'src\Stand.App\bin\Release\net11.0-windows'
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $bin) | Out-Null
        Copy-Item -LiteralPath $made -Destination $bin -Recurse
        Copy-Item -LiteralPath (Join-Path $made 'beside.dll') -Destination (Join-Path $bin 'coreclr.dll')
        $trace = Join-Path $d 'traces.txt'
        [IO.File]::WriteAllText((Join-Path $bin 'trace.txt'), $trace)
        $rootBefore = $env:DOTNET_ROOT
        $said = @(Test-BuiltApp $app $d $dotnet)
        Assert ($env:DOTNET_ROOT -eq $rootBefore) 'the built app leaves DOTNET_ROOT as it was'
        & $saidIs ($stays + $kept + $asWere) 'the built app keeps its files in the check''s folder'
        & $noStray 'and made nothing in the person''s'
        Assert ([IO.File]::ReadAllText($trace) -eq "|$d") 'and it was started plainly, on the .NET of the build'
        Remove-Item -LiteralPath $trace
        # one that is never started here is published, looked at and its helper run; the program itself is not touched
        Copy-Item -LiteralPath $exe -Destination (Join-Path $made 'Chappaai.App.exe')
        & $mode 'stay'
        [IO.File]::WriteAllText((Join-Path $made 'trace.txt'), $trace)
        $said = @(Test-BuiltApp $never $d $dotnet) + @(Test-PublishedApp $never $d $dotnet)
        & $saidIs @("^SKIP  smoke Chappaai\.App: not started here: $why$", '^PASS  publish: made', '^PASS  publish layout: the 3 files',
            '^PASS  publish size: ', "^SKIP  smoke published Chappaai\.App: not started here: $why$",
            '^PASS  published Stand\.Helper\.exe .*exit code 2 ') 'an app that is never started here says so twice, and never as passed'
        Assert (-not (Test-Path -LiteralPath $trace)) 'and was not started'
        & $mode 'stay'
        $null = @(Test-PublishedApp $app $d $dotnet)
        Assert ([IO.File]::ReadAllText($trace) -clike '--tray|*') 'where one that is started leaves its trace, and starts in the tray'
        Remove-Item -LiteralPath (Join-Path $made 'trace.txt'), (Join-Path $made 'Chappaai.App.exe')
        # two faults at once: each is a FAIL of its own
        [IO.File]::WriteAllText((Join-Path $made 'helper.txt'), '3')
        Rename-Item -LiteralPath (Join-Path $made 'LICENSE') -NewName 'LICENCE'
        $said = @(Test-PublishedApp $app $d $dotnet | Where-Object { $_ -match '^FAIL' })
        & $saidIs 'publish layout: missing LICENSE$', 'Stand\.Helper\.exe .*exit code 3 ' `
            'a file that is missing and a helper that did not refuse'
        [IO.File]::WriteAllText((Join-Path $made 'helper.txt'), '2')
        Rename-Item -LiteralPath (Join-Path $made 'LICENCE') -NewName 'LICENSE'
        [IO.File]::WriteAllText($how, 'no publish')
        foreach ($step in 'Test-PublishedApp', 'Test-PackedApp') {
            $said = @(& $step $app $d $dotnet)
            & $saidIs '^FAIL  publish.*error CS1002' "$step`: a publish that fails is one FAIL that says why"
        }
        [IO.File]::WriteAllText($how, '')
        $said = @(Test-PackedApp $app $d $dotnet)
        & $saidIs @('^PASS  publish for the installer: made', '^PASS  pack and read back: The release is as',
            '^PASS  installer: StandSetup-1\.2\.3\.exe') 'a setup that is right passes'
        foreach ($c in @(
                @('no pack', 'the MSI installs elsewhere'),
                @('silent', 'pack and read back: it ended with exit code 0'),
                @('two files', '2 files in the release folder'),
                @('other name', 'no StandSetup-\*\.exe'))) {
            [IO.File]::WriteAllText($how, $c[0])
            $said = @(Test-PackedApp $app $d $dotnet | Where-Object { $_ -match '^FAIL' })
            & $saidIs $c[1] "a pack with '$($c[0])' is one FAIL"
        }
        $left = @('.publish-check', '.pack-check' | Where-Object { Test-Path -LiteralPath (Join-Path $d $_) })
        Assert (-not $left.Count) 'nothing the steps made is left'

        # a prebuilt program is built once, where its build script is, and one nobody can build is a FAIL
        $ps = Get-WindowsPowerShell
        $lib = Join-Path $d 'lib\sgc-shared\src\Tool'
        New-Item -ItemType Directory -Force -Path $lib | Out-Null
        [IO.File]::WriteAllText((Join-Path $lib 'build.ps1'), "[IO.File]::WriteAllText((Join-Path `$PSScriptRoot 'tool.exe'), 'made')")
        $app.prebuilt = @('src/Tool/tool.exe')
        $said = @(Initialize-Prebuilt $app $d $ps)
        $again = @(Initialize-Prebuilt $app $d $ps)
        & $saidIs '^PASS  built src/Tool/tool\.exe' 'a prebuilt program that is missing is built'
        Assert (-not $again.Count) 'and only once'
        $app.prebuilt = @('src/Tool/other.exe', 'src/None/none.exe')
        $said = @(Initialize-Prebuilt $app $d $ps)
        & $saidIs '^FAIL  built src/Tool/other', '^FAIL  built src/None/none' 'one its script does not make, and one with no script'
        # the app's own script goes before the library's, and one that ends in an error is a FAIL whatever it made
        $own = Join-Path $d 'src\Tool'
        New-Item -ItemType Directory -Force -Path $own | Out-Null
        $endsWith1 = "[IO.File]::WriteAllText((Join-Path `$PSScriptRoot 'own.exe'), 'made'); exit 1"
        [IO.File]::WriteAllText((Join-Path $own 'build.ps1'), $endsWith1)
        $app.prebuilt = @('src/Tool/own.exe')
        $said = @(Initialize-Prebuilt $app $d $ps)
        & $saidIs '^FAIL  built src/Tool/own' 'one whose script ends in an error'
        Assert (Test-Path -LiteralPath (Join-Path $own 'own.exe')) 'though it was made, by the app''s own script'
    }
    }

    # sgc-shared#249: a script test is left out only when every file changed since it last ran and passed is one it does not cover. Whatever is not known runs it
    if (Enter-Section 'A script test nothing has touched is left out (sgc-shared#249)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $git = { param([string]$dir) [void](Invoke-G $dir (@('-c', 'user.name=Test', '-c', 'user.email=gate-test', '-c', 'commit.gpgsign=false', '-c', 'core.hooksPath=.git/no-hooks', '-c', 'core.autocrlf=false', '-c', 'advice.addEmbeddedRepo=false') + $args)) }
        $put = { param([string]$dir, [string]$file, [string]$text) $f = Join-Path $dir $file; New-Item -ItemType Directory -Force -Path (Split-Path -Parent $f) | Out-Null; [IO.File]::WriteAllText($f, $text) }
        $counts = "PowerShell files: 9 parsed, 0 errors`nTest-PushGate.ps1: 500 passed, 0 failed`nTest-AuditAttestation.ps1: Test-AuditAttestation.ps1: 100 passed, 0 failed`nAuditSignOff.Tests.ps1: 300 passed, 0 failed`nLifecycle.Tests.ps1: 140 passed, 0 failed`nOther.Tests.ps1: 5 passed, 0 failed`ntools: $(Get-ToolVersions)"
        $stampOf = { param([string]$dir, [string]$commit, [string]$said = $counts, [datetime]$when = (Get-Date)) & $put $dir ".git\sgc-check\passed\$commit" "commit: $commit`nswitches: Ps Publish`nstarted: $($when.ToString('s'))`nfinished: $($when.ToString('s'))`nworktree: x`ndotnet: none`n$said`n" }
        $headOf = { param([string]$dir) @(Invoke-G $dir @('rev-parse', 'HEAD'))[0].Trim() }
        $app = Join-Path $tmp 'leave-app'; $shared = Join-Path $app 'lib\sgc-shared'
        $sgc = Join-Path $tmp 'leave-lib'
        foreach ($d in $app, $shared, $sgc) { New-Item -ItemType Directory -Force -Path $d | Out-Null; & $git $d init -q -b main }
        & $put $shared 'src\Sgc.Core\Sgc.Core.csproj' '<Project />'; & $git $shared add -A; & $git $shared commit -q -m library
        & $put $app 'tools\Sync-Shared.ps1' "`$files = @(`n    '.githooks/pre-push',`n    'tests/Test-PushGate.ps1',`n    'tests/Test-AuditAttestation.ps1',`n    'tests/Other.Tests.ps1',`n    'docs/review-checklist.md'`n)`n"
        foreach ($f in 'src\App\Main.cs', 'src\App\App.csproj', 'tests\App.Tests\MainTests.cs', 'tests\Test-PushGate.ps1', 'tests\Test-AuditAttestation.ps1', 'tests\check.ps1', 'docs\page.md', 'docs\review-checklist.md', 'docs\audit\release-gate.json', '.githooks\pre-push', 'README.md', 'global.json') { & $put $app $f 'one' }
        foreach ($f in 'src\Sgc.Core\A.cs', 'tests\Sgc.Core.Tests\ATests.cs', 'tests\AuditSignOff.Tests.ps1', 'tests\Test-PushGate.ps1', 'tests\check.ps1', 'tools\Invoke-AgyAudit.ps1', 'docs\audit\agy-audit-prompt.md', 'docs\page.md', 'AGENTS.md', 'README.md') { & $put $sgc $f 'one' }
        foreach ($d in $app, $sgc) { & $git $d add -A; & $git $d commit -q -m one; & $stampOf $d (& $headOf $d) }
        $base = @{ $app = (& $headOf $app); $sgc = (& $headOf $sgc) }
        # one commit on the stamped one, the question, then back
        $ask = {
            param([string]$dir, [string]$test, [scriptblock]$change)
            & $change
            & $git $dir add -A; & $git $dir commit -q --allow-empty -m change
            $r = Find-LeaveOut $dir (Join-Path $dir '.git') $test
            & $git $dir reset -q --hard $base[$dir]; & $git $dir clean -qfd
            $r
        }
        foreach ($test in 'Test-PushGate.ps1', 'Test-AuditAttestation.ps1') {
            $r = & $ask $app $test { foreach ($f in 'src\App\Main.cs', 'src\App\New.cs', 'tests\App.Tests\MainTests.cs', 'docs\page.md', 'README.md') { & $put $app $f 'two' } }
            Assert ($r -eq $base[$app]) "an app leaves out $test when only its own code, tests and pages changed ($script:RunBecause)"
        }
        foreach ($f in 'tests\Test-PushGate.ps1', 'tests\check.ps1', '.githooks\pre-push', 'docs\review-checklist.md', 'docs\audit\release-gate.json', 'src\App\App.csproj', 'global.json', 'tools\New.ps1', 'tests\App.Tests\run.ps1', '.github\workflows\build.yml', '.gitattributes', 'src\App\.gitattributes') {
            $r = & $ask $app 'Test-PushGate.ps1' { & $put $app $f 'two'; & $put $app 'src\App\Main.cs' 'two' }
            Assert (-not $r -and $script:RunBecause -match [regex]::Escape($f.Replace('\', '/'))) "an app runs it when $f changed ($script:RunBecause)"
        }
        $r = & $ask $app 'Test-PushGate.ps1' { & $put $shared 'src\Sgc.Core\B.cs' 'new'; & $git $shared add -A; & $git $shared commit -q -m newer }
        & $git $shared reset -q --hard HEAD~1
        Assert (-not $r -and $script:RunBecause -match 'lib/sgc-shared') "an app runs it when the library's pin moved ($script:RunBecause)"
        & $git $app commit -q --allow-empty -m next
        & $put $shared 'src\Sgc.Core\Sgc.Core.csproj' 'edited, not committed'
        $r = Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1'
        & $git $shared checkout -q -- .
        Assert (-not $r -and $script:RunBecause -match 'lib/sgc-shared') "and when the library has an edit that is not committed ($script:RunBecause)"
        & $put $app 'tools\untracked.ps1' 'new'
        $r = Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1'
        Remove-Item -LiteralPath (Join-Path $app 'tools\untracked.ps1')
        Assert (-not $r -and $script:RunBecause -match 'tools/untracked\.ps1') "and when there is a new script git does not have yet ($script:RunBecause)"
        & $git $app reset -q --hard $base[$app]
        $r = & $ask $app 'Test-PushGate.ps1' { Remove-Item -LiteralPath (Join-Path $app 'src\App\Main.cs') }
        Assert (-not $r -and $script:RunBecause -match 'D\s+src/App/Main\.cs') "and when a file was deleted ($script:RunBecause)"
        # the earlier pass: one that itself left the test out is not one, an old one is not enough, a commit's own is not used
        $r = Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1'
        Assert (-not $r) "a second run of a commit that passed runs everything ($script:RunBecause)"
        & $put $app 'src\App\Main.cs' 'two'; & $git $app commit -q -a -m two
        $two = & $headOf $app
        & $stampOf $app $two "PowerShell files: 9 parsed, 0 errors`nleft out: Test-PushGate.ps1, nothing it covers changed since $($base[$app])"
        & $put $app 'src\App\Main.cs' 'three'; & $git $app commit -q -a -m three
        $r = Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1'
        Assert ($r -eq $base[$app]) "a run that left it out is passed over for the one that ran it ($r $script:RunBecause)"
        $common = Join-Path $app '.git'
        & $stampOf $app $two
        $r = Find-LeaveOut $app $common 'Test-PushGate.ps1'
        Assert ($r -eq $two) "the newest pass is the one compared with ($script:RunBecause)"
        & $stampOf $app (& $headOf $app)
        $r = Find-LeaveOut $app $common 'Test-PushGate.ps1'
        Remove-Item -LiteralPath (Join-Path $common ('sgc-check\passed\' + (& $headOf $app)))
        Assert (-not $r -and $script:RunBecause -match 'passed already') "a second run of a commit that passed runs everything, though an earlier one passed too ($script:RunBecause)"
        $mark = Start-TestMark $common 'Test-PushGate.ps1'
        $r = Find-LeaveOut $app $common 'Test-PushGate.ps1'
        $r2 = Find-LeaveOut $app $common 'Test-AuditAttestation.ps1'
        Assert (-not $r -and $script:RunBecause -eq '' -and $r2 -eq $two) "a run that did not pass, on whatever commit, brings the test back, and only that test ($r $r2)"
        & $git $app commit -q --amend -m 'three, amended'
        Assert (-not (Find-LeaveOut $app $common 'Test-PushGate.ps1')) "also when the commit was amended since ($script:RunBecause)"
        & $stampOf $app $two $counts (Get-Date).AddSeconds(2)
        Assert ((Find-LeaveOut $app $common 'Test-PushGate.ps1') -eq $two) "until a pass that was started after it ($script:RunBecause)"
        [IO.File]::SetLastWriteTime($mark, (Get-Date).AddDays(-9))
        $mark = Start-TestMark $common 'Test-PushGate.ps1'
        Assert (@(Get-ChildItem -LiteralPath (Split-Path -Parent $mark) -File).Count -eq 1) 'a mark over eight days old is cleared'
        Remove-Item -LiteralPath $mark
        $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'check.ps1'))
        Assert ($text.IndexOf('Start-TestMark $common') -gt 0 -and $text.IndexOf('Start-TestMark $common') -lt $text.IndexOf('{ Invoke-CheckLanes ')) 'check.ps1 leaves the marks before it runs the steps, so a run that is ended part way is not forgotten'
        Remove-Item -LiteralPath (Join-Path $common "sgc-check\passed\$two")
        foreach ($case in @(@('failed', ($counts -replace '500 passed, 0 failed', '499 passed, 1 failed'), (Get-Date)), @('counted no case', ($counts -replace '500 passed', '0 passed'), (Get-Date)), @('was with another git', ($counts -replace 'git version', 'git version 1.0 or'), (Get-Date)), @('does not say its versions', ($counts -replace '(?m)^tools: .*$', ''), (Get-Date)), @('is eight days old', $counts, (Get-Date).AddDays(-8)))) {
            & $stampOf $app $base[$app] $case[1] $case[2]
            $r = Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1'
            Assert (-not $r) "a pass that $($case[0]) is no reason to leave it out ($script:RunBecause)"
        }
        & $stampOf $app $base[$app]
        [IO.File]::WriteAllText((Join-Path $app 'tools\Sync-Shared.ps1'), '# no list here')
        $r = Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1'
        & $git $app checkout -q -- .
        Assert (-not $r -and $script:RunBecause -match 'list of shared files') "nor is a list of shared files that cannot be read ($script:RunBecause)"
        $savedPath = $env:PATH
        $env:PATH = $tmp
        try { $r = Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1' } finally { $env:PATH = $savedPath }
        Assert (-not $r -and $script:RunBecause -match 'git could not list') "nor is a git that cannot be started ($script:RunBecause)"
        Assert ((Find-LeaveOut $app (Join-Path $app '.git') 'Test-PushGate.ps1') -eq $base[$app]) 'and with all of that put back it is left out again'
        # the library: only its audit tests
        $r = & $ask $sgc 'AuditSignOff.Tests.ps1' { foreach ($f in 'src\Sgc.Core\A.cs', 'tests\Sgc.Core.Tests\ATests.cs', 'tests\Test-PushGate.ps1', 'docs\page.md', 'README.md') { & $put $sgc $f 'two' } }
        Assert ($r -eq $base[$sgc]) "the library leaves out its audit tests when nothing they cover changed ($script:RunBecause)"
        foreach ($f in 'tools\Invoke-AgyAudit.ps1', 'tests\AuditSignOff.Tests.ps1', 'docs\audit\agy-audit-prompt.md', 'AGENTS.md', 'DESIGN_SYSTEM.md', 'tests\check.ps1') {
            $r = & $ask $sgc 'AuditSignOff.Tests.ps1' { & $put $sgc $f 'two' }
            Assert (-not $r -and $script:RunBecause -match [regex]::Escape($f.Replace('\', '/'))) "the library runs them when $f changed ($script:RunBecause)"
        }
        foreach ($test in 'Test-PushGate.ps1', 'Test-AuditAttestation.ps1', 'Lifecycle.Tests.ps1') { Assert (-not (& $ask $sgc $test { & $put $sgc 'README.md' 'two' })) "the library always runs $test" }
        Assert (-not (& $ask $app 'Other.Tests.ps1' { & $put $app 'README.md' 'two' })) 'an app always runs any other script test'
    }
    }

    # sgc-shared#254: a Pester file in groups. Every Describe is in exactly one, read from the file itself, and a group that did not run just its own is a FAIL
    if (Enter-Section 'A Pester file run in groups (sgc-shared#254)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $d = Join-Path $tmp 'groups'; New-Item -ItemType Directory -Force -Path (Join-Path $d 'tests') | Out-Null
        $file = Join-Path $d 'tests\AuditSignOff.Tests.ps1'; $config = Join-Path $d 'tests\check-parts.json'
        $text = "Describe 'one' { It 'a' { 1 | Should Be 1 }; It 'b' { 1 | Should Be 1 } }`nDescribe 'two [x] *' { It 'c' { 1 | Should Be 1 } }`nDescribe 'two' { It 'd' { 1 | Should Be 1 } }`nDescribe 'three' { It 'e' { 1 | Should Be 1 } }`n"
        [IO.File]::WriteAllText($file, $text)
        $ask = { param([string]$json) [IO.File]::WriteAllText($config, $json); Read-ScriptParts $d 'AuditSignOff.Tests.ps1' }
        Assert ($null -eq (& $ask '{ "projects": {} }')) 'a file nobody splits runs whole'
        $r = & $ask '{ "scripts": { "AuditSignOff.Tests.ps1": [["two [x] *"], ["one"]] } }'
        Assert (-not $r.Problem -and $r.Groups.Count -eq 3 -and ($r.Groups[2] -join ',') -eq 'two,three') "what no group lists is a group of its own ($($r.Groups[2] -join ', '))"
        $lines = @(foreach ($k in 1..3) { $unit = Join-Path $d "unit$k"; $n = Invoke-CheckUnit "signoff:$k" $unit $d '' '' $false $false; "$n " + (@(Get-Content -LiteralPath (Join-Path $unit 'result.txt') | Where-Object { $_ -match '^(PASS|FAIL)' }) -join ' | ') })
        Assert ($lines[0] -match '^0 PASS  AuditSignOff\.Tests\.ps1 part 1 of 3: 1 passed, 0 failed$' -and $lines[1] -match 'part 2 of 3: 2 passed, 0 failed$' -and $lines[2] -match 'part 3 of 3: 2 passed, 0 failed$') "each group runs its own Describes and no other, a name with signs in it too ($($lines -join '; '))"
        foreach ($c in @(@('[["gone"]]', 'no such Describe'), @('[["one"], ["one"]]', 'listed twice'), @('[[], ["one"]]', 'empty group'))) {
            $r = & $ask ('{ "scripts": { "AuditSignOff.Tests.ps1": ' + $c[0] + ' } }')
            $n = Invoke-CheckUnit 'signoff:1' (Join-Path $d 'unit-bad') $d '' '' $false $false
            Assert ($r.Problem -match $c[1] -and $n -eq 1) "a wrong list is a FAIL ($($r.Problem))"
        }
        # the weakened tests' file is split the same way, its Describes inside a block of its own
        [IO.File]::WriteAllText((Join-Path $d 'tests\WeakenedTests.Tests.ps1'), "& {`n$text}`n"); [IO.File]::WriteAllText($config, '{ "scripts": { "WeakenedTests.Tests.ps1": [["one"]] } }')
        $lines = @(foreach ($k in 1..2) { $unit = Join-Path $d "unit-guard$k"; $n = Invoke-CheckUnit "guard:$k" $unit $d '' '' $false $false; "$n " + (@(Get-Content -LiteralPath (Join-Path $unit 'result.txt') | Where-Object { $_ -match '^(PASS|FAIL)' }) -join ' | ') })
        Assert ($lines[0] -match '^0 PASS  WeakenedTests\.Tests\.ps1 part 1 of 2: 2 passed, 0 failed$' -and $lines[1] -match '^0 PASS .* part 2 of 2: 3 passed, 0 failed$') "the weakened tests' file runs in groups too ($($lines -join '; '))"
        $good = '{ "scripts": { "AuditSignOff.Tests.ps1": [["one"]] } }'
        foreach ($c in @(@("Describe 'one' { It 'f' { } }`n", 'two Describes are named'), @("`$n = 'four'; Describe `$n { It 'g' { } }`n", 'has no plain name'), @("Pester\Describe 'five' { It 'h' { } }`n", 'line 5 names Describe in a way'), @("Set-Alias Group Describe`nGroup 'six' { It 'i' { } }`n", 'line 5 names Describe in a way'))) {
            [IO.File]::WriteAllText($file, $text + $c[0])
            $r = & $ask $good
            Assert ($r.Problem -match $c[1]) "a Describe the groups cannot tell apart is a FAIL ($($r.Problem))"
        }
        Assert ((@('signoff:2', 'signoff', 'pushgate', 'attest', 'small', 'test:signoff' | ForEach-Object { Get-MarkedTest $_ }) -join ',') -eq 'AuditSignOff.Tests.ps1,AuditSignOff.Tests.ps1,Test-PushGate.ps1,Test-AuditAttestation.ps1,,') 'each group leaves a mark of its own file, and a step that is always run leaves none'
        $two = @(1..2 | ForEach-Object { Start-TestMark (Join-Path $d 'common') 'AuditSignOff.Tests.ps1' })
        Assert (@($two | Select-Object -Unique | Where-Object { Test-Path -LiteralPath $_ }).Count -eq 2) 'two marks made at once are two files, so one group that passed does not take another''s away'
        [IO.File]::WriteAllText($file, $text + "Describe 'empty' { }`n"); [void](& $ask $good)
        $n = Invoke-CheckUnit 'signoff:2' (Join-Path $d 'unit-empty') $d '' '' $false $false
        Assert ($n -eq 1 -and (Get-Content -LiteralPath (Join-Path $d 'unit-empty\result.txt') -Raw) -match "'empty' ran no case") 'and so is one that ran no case'
    }
    }

    if (Enter-Section 'This file run in parts (sgc-shared#265)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $d = Join-Path $tmp 'sections'; New-Item -ItemType Directory -Force -Path (Join-Path $d 'tests') | Out-Null
        $file = Join-Path $d 'tests\Test-PushGate.ps1'; $config = Join-Path $d 'tests\check-parts.json'
        # this file's own top, up to its first helper, on a few sections; what a program started by it would be told is said too
        $own = [IO.File]::ReadAllText($PSCommandPath); $from = $own.IndexOf('$script:Pass = 0'); $top = $own.Substring($from, $own.IndexOf('$tmp = Join-Path') - $from)
        $write = { param([string]$body) [IO.File]::WriteAllText($file, "$top`nWrite-Host `"TOLD[`$env:SGC_PUSHGATE_SECTIONS]`"`ntry {`n$body`n}`ncatch { Assert `$false 'stopped' }`nComplete-Sections`nWrite-Host `"`$(`$script:Pass) passed, `$(`$script:Fail) failed`"`nexit `$script:Fail`n") }
        $body = "if (Enter-Section 'one') { Assert `$true 'a'; Assert `$true 'b' }`nif (Enter-Section 'it''s [x] *') { Assert `$true 'c' }`nif (Enter-Section 'after one' 'one') { Assert `$true 'd' }`nif (Enter-Section 'four') { Assert `$true 'e' }"
        $list = { param([string]$groups) [IO.File]::WriteAllText($config, '{ "scripts": { "Test-PushGate.ps1": ' + $groups + ' } }') }
        $run = { param([string]$unit) $u = Join-Path $d ([guid]::NewGuid().ToString('N')); $n = Invoke-CheckUnit $unit $u $d '' '' $false $false; [pscustomobject]@{ Fails = $n; Said = (@(Get-Content -LiteralPath (Join-Path $u 'result.txt') | Where-Object { $_ -match '^(PASS|FAIL)' }) -join ' | '); Out = [IO.File]::ReadAllText((Join-Path $u 'output.log')) } }
        & $write $body; & $list '[["it''s [x] *"], ["one", "after one"]]'
        $r = @(1..3 | ForEach-Object { & $run "pushgate:$_" })
        Assert (($r.Said -join ';') -eq 'PASS  Test-PushGate.ps1 part 1 of 3: 1 passed, 0 failed;PASS  Test-PushGate.ps1 part 2 of 3: 3 passed, 0 failed;PASS  Test-PushGate.ps1 part 3 of 3: 1 passed, 0 failed') "each part runs its own sections and no other, and what no part lists is one of its own ($($r.Said -join '; '))"
        Assert ($r[0].Out -match 'TOLD\[\]') 'a program started by a part is not told which part it is'
        $r = & $run 'pushgate'
        Assert ($r.Fails -eq 0 -and $r.Said -eq 'PASS  Test-PushGate.ps1: 5 passed, 0 failed') "without a part all of them run ($($r.Said))"
        & $list '[["after one"]]'; $r = & $run 'pushgate:1'
        Assert ($r.Fails -ge 1 -and $r.Out -match "'after one' needs 'one' before it") 'a section without the one it needs in its part is a FAIL'
        & $write "$body`nif (Enter-Section 'empty') { }"; & $list '[["four"]]'; $r = & $run 'pushgate:2'
        Assert ($r.Fails -eq 1 -and $r.Said -match "4 passed, 0 failed .*'empty' ran no case") 'a section that ran no case is a FAIL'
        & $write "$body`nif (Enter-Section 'stops') { throw 'no' }"; $r = & $run 'pushgate:2'
        Assert ($r.Fails -ge 1 -and $r.Said -match '4 passed, 1 failed') "and so is one an error ended ($($r.Said))"
        & $write "$body`nif (Enter-Section 'early') { Assert `$true 'says 5 passed, 0 failed'; exit 0 }"; $r = & $run 'pushgate:2'
        Assert ($r.Fails -ge 1 -and $r.Said -match 'printed no count') "a part that ends early is a FAIL, whatever its cases say ($($r.Said))"
        $env:SGC_PUSHGATE_SECTIONS = 'gone'; $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File $file 2>&1 | ForEach-Object { [string]$_ }); $c = $LASTEXITCODE; Remove-Item Env:\SGC_PUSHGATE_SECTIONS
        Assert ($c -eq 1 -and ($o -join ' ') -match "asks for 'gone'.*Only the 1 section") "a run by hand told of a section that is not there fails, and says it was not the whole file ($($o -join ' '))"
        [IO.File]::WriteAllText($file, "function Assert { }`nfunction Assert-Two { Assert }`ntry { if (Enter-Section 'one') { Assert } }`ncatch { Assert }`nAssert"); $r = & $run 'pushgate:1'
        Assert ($r.Fails -eq 1 -and $r.Said -match 'line 5 stands outside every section') "a case after the sections is a FAIL, and the one that says an error ended them is not ($($r.Said))"
        foreach ($c in @(@('Assert $true ''loose''', 'stands outside every section'), @("if (`$true) { if (Enter-Section 'inner') { Assert `$true 'f' } }", 'stands outside every section'), @("if (Enter-Section 'outer') { if (Enter-Section 'inner') { Assert `$true 'f' } }", 'stands inside another'),
                @("if (Enter-Section 'g') { Assert `$true 'g' } else { Assert `$true 'h' }", 'stands outside every section'), @("if (Enter-Section 'one') { Assert `$true 'i' }", 'two Enter-Sections are named'), @("`$n = 'j'; if (Enter-Section `$n) { Assert `$true 'j' }", 'has no plain name'))) {
            & $write "$body`n$($c[0])"; $r = & $run 'pushgate:1'
            Assert ($r.Fails -eq 1 -and $r.Said -match $c[1]) "a case the parts could miss or run twice is a FAIL ($($r.Said))"
        }
        $lib = Read-ScriptParts $root 'Test-PushGate.ps1'
        Assert (-not $lib -or -not $lib.Problem) "this file's own list is in order ($($lib.Problem))"
        Assert ((Get-MarkedTest 'pushgate:2') -eq 'Test-PushGate.ps1') 'each part leaves a mark of this file'
    }
    }

    # sgc-shared#192: tests\fast.ps1 stands aside for a full check of this worktree, and only for one that is running
    if (Enter-Section 'A full check of this worktree that is running (sgc-shared#192)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $file = Join-Path $tmp 'holder.txt'
        $now = (Get-Date).ToString('s')
        $cases = @(
            @{ Text = "C:\some\repo`npid $PID`nsince $now`n"; Is = $true; What = 'this worktree and a PowerShell that was running then' },
            @{ Text = "C:\some\repo`npid $PID`nsince 2020-01-01T00:00:00`n"; Is = $false; What = 'a PowerShell started long after the file was written has only its number' },
            @{ Text = "C:\some\repo`npid 4`nsince $now`n"; Is = $false; What = 'another program''s process number' },
            @{ Text = "C:\some\repo`npid 99999999999999999999`nsince $now`n"; Is = $false; What = 'a number that is no process number' },
            @{ Text = "C:\other`npid $PID`nsince $now`n"; Is = $false; What = 'another worktree' },
            @{ Text = "C:\some\repo\`npid $PID`n"; Is = $true; What = 'no time in the file: taken as running' },
            @{ Text = ''; Is = $false; What = 'an empty file' })
        foreach ($c in $cases) {
            [IO.File]::WriteAllText($file, $c.Text)
            $is = Test-CheckRunsHere $file 'C:\some\repo'
            Assert ($is -eq $c.Is) "$($c.What): $(if ($c.Is) { 'it is running' } else { 'it is not' })"
        }
        Assert (-not (Test-CheckRunsHere (Join-Path $tmp 'no-holder.txt') 'C:\some\repo') -and -not (Test-CheckRunsHere '' 'C:\some\repo')) 'no holder file: none is running'
    }
    }

    # sgc-shared#190: the test projects the check runs. A project file names one in either quote and any case; one that names a test framework but cannot be
    # told a test project, or a Directory.Build.props that names one, is a FAIL of its own (dotnet test on the solution would run it), never left out quietly
    if (Enter-Section 'The test projects the check runs (sgc-shared#190)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $d = Join-Path $tmp 'projects'
        $sln = Join-Path $d 'S.sln'
        $make = {
            param([string]$name, [string]$text)
            New-Item -ItemType Directory -Force -Path (Join-Path $d $name) | Out-Null
            [IO.File]::WriteAllText((Join-Path $d "$name\$name.csproj"), "<Project Sdk=`"Microsoft.NET.Sdk`">$text</Project>")
            "Project(`"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}`") = `"$name`", `"$name\$name.csproj`", `"{00000000-0000-0000-0000-000000000000}`""
        }
        $lines = @(
            (& $make 'Quoted' "<ItemGroup><PackageReference Include='microsoft.net.test.sdk' Version='1' /></ItemGroup>"),
            (& $make 'Marked' '<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>'),
            (& $make 'Support' '<PropertyGroup><IsTestProject>false</IsTestProject></PropertyGroup><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /><PackageReference Include="xunit" /></ItemGroup>'),
            (& $make 'Hidden' '<ItemGroup><PackageReference Include="xunit" Version="1" /></ItemGroup>'),
            (& $make 'Plain' '<ItemGroup><PackageReference Include="Other" /></ItemGroup>'))
        [IO.File]::WriteAllLines($sln, [string[]]$lines)
        $picked = @(Get-TestProjects $d $sln | ForEach-Object { $_.Name }) -join ', '
        Assert ($picked -eq 'Quoted, Marked') "a project file names a test project in either quote and any case, or with IsTestProject (it found: $picked)"
        & git -C $d init -q 2>&1 | Out-Null
        $left = @(Get-UnpickedTestProjects $d $sln) -join ', '
        Assert ($left -eq 'Hidden') "a project that names a test framework but cannot be told a test project is found (it found: $left)"
        [IO.File]::WriteAllText((Join-Path $d 'Directory.Build.props'), '<Project><PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup></Project>')
        & git -C $d add Directory.Build.props 2>&1 | Out-Null
        $left = @(Get-UnpickedTestProjects $d $sln) -join ', '
        Assert ($left -eq 'Hidden, Directory.Build.props') "and so is a Directory.Build.props that names one (it found: $left)"
    }
    }

    # sgc-shared#191: the parts guard. Every test method of a project split into parts ran in exactly one part; a listed name that matches no test, a part that
    # ran nothing or left no results, a test in two parts or in none, and an empty listing are each a FAIL, never a quiet pass
    if (Enter-Section 'The parts guard (sgc-shared#191)') {
    & {
        . (Join-Path $PSScriptRoot 'Sgc-CheckSteps.ps1')
        $g = Join-Path $tmp 'parts-guard'
        New-Item -ItemType Directory -Force -Path $g | Out-Null
        $listing = Join-Path $g 'listing.txt'
        [IO.File]::WriteAllLines($listing, [string[]]@('Build started', 'The following Tests are available:', '    T.A.One', '    T.A.Two', '    T.B.Three'))
        $trx = {
            param([string]$name, [string[]]$tests)
            $f = Join-Path $g "$name.trx"
            $defs = (@($tests) | ForEach-Object { $c = $_ -replace '\.[^.]+$', ''; $m = $_ -replace '^.*\.', ''; "<UnitTest name=`"$m`"><TestMethod className=`"$c`" name=`"$m`" /></UnitTest>" }) -join ''
            [IO.File]::WriteAllText($f, "<?xml version=`"1.0`" encoding=`"utf-8`"?><TestRun xmlns=`"http://microsoft.com/schemas/VisualStudio/TeamTest/2010`"><TestDefinitions>$defs</TestDefinitions></TestRun>")
            $f
        }
        $config = { param([string[]]$first) $list = New-Object System.Collections.ArrayList; [void]$list.Add($first); @{ Parts = $list; EveryPart = [string[]]@() } }
        $one = & $config @('A')
        $c = Test-PartCoverage 'T' $one $listing @((& $trx 'good1' @('T.A.One', 'T.A.Two')), (& $trx 'good2' @('T.B.Three')))
        Assert ($c.Ok -and $c.Text -eq 'T in 2 parts: every one of its 3 test methods ran in exactly one part') "a good split passes and says so (it said: $($c.Text))"
        $c = Test-PartCoverage 'T' (& $config @('A', 'Gone')) $listing @((& $trx 'gone1' @('T.A.One', 'T.A.Two')), (& $trx 'gone2' @('T.B.Three')))
        Assert (-not $c.Ok -and $c.Text -match 'listed in tests\\check-parts\.json but no such test: Gone$') "a listed name that matches no test is a FAIL (it said: $($c.Text))"
        $c = Test-PartCoverage 'T' $one $listing @((& $trx 'empty1' @('T.A.One', 'T.A.Two')), (& $trx 'empty2' @()))
        Assert (-not $c.Ok -and $c.Text -match 'part 2 ran nothing') "a part that ran nothing is a FAIL (it said: $($c.Text))"
        $c = Test-PartCoverage 'T' $one $listing @((& $trx 'twice1' @('T.A.One', 'T.A.Two')), (& $trx 'twice2' @('T.A.One', 'T.B.Three')))
        Assert (-not $c.Ok -and $c.Text -match '1 in more than one part: T\.A\.One$') "a test that ran in two parts is a FAIL (it said: $($c.Text))"
        $c = Test-PartCoverage 'T' $one $listing @((& $trx 'none1' @('T.A.One')), (& $trx 'none2' @('T.B.Three')))
        Assert (-not $c.Ok -and $c.Text -match '1 in no part: T\.A\.Two$') "a test that ran in no part is a FAIL (it said: $($c.Text))"
        $c = Test-PartCoverage 'T' $one $listing @((& $trx 'lost1' @('T.A.One', 'T.A.Two')), (Join-Path $g 'missing.trx'))
        Assert ($c -and -not $c.Ok -and $c.Text -eq 'T in 2 parts: part 2 left no results.trx') "a part that left no results is a FAIL (it said: $($c.Text))"
        [IO.File]::WriteAllText((Join-Path $g 'cut2.trx'), '<?xml version="1.0"?><TestRun><TestDefinitions><UnitTest name="T.B.Three">')
        $c = Test-PartCoverage 'T' $one $listing @((& $trx 'cut1' @('T.A.One', 'T.A.Two')), (Join-Path $g 'cut2.trx'))
        Assert (-not $c.Ok -and $c.Text -match 'part 2 ran nothing' -and $c.Text -match '1 in no part: T\.B\.Three$') "a part whose results file was cut short is a FAIL (it said: $($c.Text))"
        $c = Test-PartCoverage 'T' $one (Join-Path $g 'no-listing.txt') @((& $trx 'list1' @('T.A.One')), (& $trx 'list2' @('T.B.Three')))
        Assert (-not $c.Ok -and $c.Text -match 'the listing of its tests is empty') "an empty listing is a FAIL (it said: $($c.Text))"
        $named = Join-Path $g 'named.txt'
        [IO.File]::WriteAllLines($named, [string[]]@('The following Tests are available:', '    T.A.One', '    T.A.Two', '    T.B.Three', '    A test with a name of its own'))
        $c = Test-PartCoverage 'T' $one $named @((& $trx 'named1' @('T.A.One', 'T.A.Two')), (& $trx 'named2' @('T.B.Three')))
        Assert (-not $c.Ok -and $c.Text -match '1 in no part: A test with a name of its own$') "a listed test of another shape is not dropped: one no part ran is a FAIL (it said: $($c.Text))"
        $twoBad = Join-Path $g 'two-bad'
        New-Item -ItemType Directory -Force -Path (Join-Path $twoBad 'tests') | Out-Null
        [IO.File]::WriteAllText((Join-Path $twoBad 'tests\check-parts.json'), '{"projects": {"Bad name": {"parts": [["A"]]}, "Empty": {"parts": []}}}')
        $p = Read-CheckParts $twoBad
        Assert ($p.Problem -match 'Bad name has a name' -and $p.Problem -match 'Empty needs at least one listed part' -and -not $p.Projects.Count) "every problem of tests\check-parts.json is said, not only the last (it said: $($p.Problem))"
    }
    }

    # sgc-shared#190, #191: side by side (-Inner, each step on a desktop of its own) and one at a time (-Serial) print the same lines in the same order. A project that
    # tests\check-parts.json splits runs in its parts, and the parts guard finds each of its test methods in exactly one; the exit code is the number of FAIL
    # lines; and the small-screen setting and 100% scaling reach the small-screen step and no other (each test that looks writes what it saw to a file of its own)
    if (Enter-Section 'check.ps1 side by side and one at a time, with a project in parts (sgc-shared#190, #191)' ($onStand + $onRelease)) {
    $probe = Join-Path $tmp 'screen-probe'
    $partsTest = @'
namespace T {
    public class OneTest { [Fact] public void Passes() => Assert.True(true); }
    public class Two { [Fact] public void A() => Assert.True(true); [Fact] public void B() => Assert.True(false); }
    public class Screen {
        static void Say(string what) => System.IO.File.WriteAllText(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("SGC_STAND_PROBE"), what + "-" + System.Guid.NewGuid().ToString("N")), (System.Environment.GetEnvironmentVariable("SGC_EMULATE_SMALL_SCREEN") ?? "none") + "/" + (System.Environment.GetEnvironmentVariable("__COMPAT_LAYER")?.ToUpperInvariant() ?? "none"));   // Windows writes it back in its own capitals
        [Fact, Trait("Screen", "Size")] public void Sized() => Say("sized");
        [Fact] public void Plain() => Say("plain");
    }
}
'@
    [IO.File]::WriteAllText((Join-Path $stand 'T\OneTest.cs'), ($partsTest -replace "`r", ''))
    [IO.File]::WriteAllText((Join-Path $stand 'tests\check-parts.json'), "{ `"projects`": { `"T`": { `"parts`": [ [ `"Two`" ] ], `"everyPart`": [] } }, `"scripts`": { `"AuditSignOff.Tests.ps1`": [ [ `"second`" ] ] } }`n")
    [IO.File]::WriteAllText((Join-Path $stand 'tests\AuditSignOff.Tests.ps1'), $signoffText + "Describe 'second' { It 'passes' { 1 | Should Be 1 }; It 'hashes a file' { (Get-FileHash -LiteralPath (Join-Path `$PSHOME 'powershell.exe')).Hash.Length | Should Be 64 } }`n")
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'a project in two parts'))
    # and with PowerShell 7's module folders first in the list, as a check started through another program from PowerShell 7 gets them: a stand-in for its
    # Utility module, which names Get-FileHash as the real one does and can be loaded only by PowerShell 7
    $coreFirst = Join-Path $tmp 'core-first'
    New-Item -ItemType Directory -Force -Path (Join-Path $coreFirst 'Microsoft.PowerShell.Utility') | Out-Null
    [IO.File]::WriteAllText((Join-Path $coreFirst 'Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1'), "@{ GUID = '1da87e53-152b-403e-98dc-74d7b4d63d59'; ModuleVersion = '7.0'; CompatiblePSEditions = @('Core'); PowerShellVersion = '3.0'; CmdletsToExport = @('Get-FileHash') }")
    $modulesAsTheyWere = $env:PSModulePath
    $said = @{}
    foreach ($how in 'side by side', 'one at a time') {
        if (Test-Path -LiteralPath $probe) { Remove-Item -LiteralPath $probe -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $probe | Out-Null
        $env:SGC_STAND_PROBE = $probe
        $env:PSModulePath = "$coreFirst;$modulesAsTheyWere"
        try { $r = & $runCheck (@('-Visible', '-Inner') + @(if ($how -eq 'one at a time') { '-Serial' })) } finally { $env:PSModulePath = $modulesAsTheyWere; Remove-Item Env:\SGC_STAND_PROBE -ErrorAction SilentlyContinue }
        $failLines = @($r.Out | Where-Object { $_ -match '^FAIL' })
        Assert ($r.Code -eq 1 -and $failLines.Count -eq 1 -and $failLines[0] -match '^FAIL  T part 1 of 2: Failed! - Failed: 1, Passed: 1,') "$how`: the failing test in part 1 is the one FAIL line, and the exit code is 1 (it exited $($r.Code), $($failLines.Count) FAIL lines)"
        Assert (@($r.Out | Where-Object { $_ -match '^\s+Failed T\.Two\.B ' }).Count -eq 1) "$how`: and its name is printed under it"
        Assert (@($r.Out | Where-Object { $_ -match '^PASS  T in 2 parts: every one of its 5 test methods ran in exactly one part$' }).Count -eq 1) "$how`: the parts guard finds each of the 5 test methods in exactly one part"
        Assert (@($r.Out | Where-Object { $_ -match "^TIME  .*\d+ steps $how " }).Count -eq 1) "$how`: the steps ran $how"
        Assert (@($r.Out | Where-Object { $_ -match '^PASS  AuditSignOff\.Tests\.ps1 part [12] of 2: [12] passed, 0 failed$' }).Count -eq 2 -and @($r.Out | Where-Object { $_ -match '^PASS  AuditSignOff\.Tests\.ps1: 3 passed, 0 failed, in 2 parts' }).Count -eq 1) "$how`: the audit tests run in groups, and are counted as one file"
        Assert (@($r.Out | Where-Object { $_ -match '^PASS  AuditSignOff\.Tests\.ps1 part \d of 2: 2 passed, 0 failed$' }).Count -eq 1) "$how`: with PowerShell 7's module folders first, a test of the check still loads Pester and hashes a file"
        $seen = (@(Get-ChildItem -LiteralPath $probe -File | ForEach-Object { ($_.Name -replace '-.*$', '') + ' ' + [IO.File]::ReadAllText($_.FullName).Trim() }) | Sort-Object) -join ', '
        Assert ($seen -eq 'plain none/none, sized 1/DPIUNAWARE, sized none/none') "$how`: the small-screen setting and 100% scaling reach the small-screen step and no other (the tests saw: $seen)"
        $said[$how] = @($r.Out | Where-Object { $_ -match '^(PASS|FAIL|SKIP)  |^\s+\S' -and $_ -notmatch '^\s+full output: ' } | ForEach-Object { $_ -replace 'Duration: [^-]*- ', '' -replace '\s*\[[^\]]*\]\s*$', '' })
        if ($r.Code -ne 1) { $r.Out | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
    }
    $diff = if ($said['side by side'].Count -and $said['one at a time'].Count) { @(Compare-Object $said['side by side'] $said['one at a time'] -SyncWindow 0) } else { @() }
    Assert ($said['side by side'].Count -gt 0 -and $said['one at a time'].Count -gt 0 -and -not $diff.Count) ('side by side and one at a time print the same lines in the same order' + $(if ($diff.Count) { ': ' + ((@($diff | Select-Object -First 3) | ForEach-Object { $_.SideIndicator + ' ' + $_.InputObject }) -join ' | ') }))
    if (Test-Path -LiteralPath $probe) { Remove-Item -LiteralPath $probe -Recurse -Force }
    }

    # sgc-shared#192: tests\fast.ps1 on the stand-in. The plain run runs the tests with no Tier mark, counts the ones it left to the full check, and writes no
    # stamp; a full check of this worktree that holds the lock (its holder file names this worktree and a running PowerShell) stops it, a holder file whose
    # process number is now another program's does not; -Test runs one class whatever its marks; a class no project has, -Project with no -Test and a build that
    # fails are FAILs, and a run with a FAIL gives no count of what it left
    if (Enter-Section 'tests\fast.ps1 on the stand-in (sgc-shared#192)' ($onHook + $onStand + 'check.ps1 side by side and one at a time, with a project in parts (sgc-shared#190, #191)')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'fast.ps1') -Destination (Join-Path $stand 'tests\fast.ps1')
    $tiersTest = @'
namespace T {
    public class OneTest {
        [Fact] public void Passes() {
            var seen = System.Environment.GetEnvironmentVariable("SGC_STAND_MODULES");
            if (seen != null) { System.IO.File.WriteAllText(seen, System.Environment.GetEnvironmentVariable("PSModulePath")); }
            Assert.True(true);
        }
    }
    [Trait("Tier", "Window")]
    public class Shown { [Fact] public void Opens() => Assert.True(true); }
    public class Slowly { [Fact, Trait("Tier", "Slow")] public void Waits() => Assert.True(true); }
}
'@
    [IO.File]::WriteAllText((Join-Path $stand 'T\OneTest.cs'), ($tiersTest -replace "`r", ''))
    Remove-Item -LiteralPath (Join-Path $stand 'tests\check-parts.json') -Force
    [void](Invoke-G $stand @('add', '-A')); [void](Invoke-G $stand @('commit', '-q', '-m', 'tests with tier marks'))
    $standHead5 = @(Invoke-G $stand @('rev-parse', 'HEAD'))[0].Trim()
    $runFast = {
        param([string[]]$How = @())
        $o = @(& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File (Join-Path $stand 'tests\fast.ps1') -Visible @How 2>&1 | ForEach-Object { [string]$_ })
        [pscustomobject]@{ Code = $LASTEXITCODE; Out = $o; Done = [string](@($o | Where-Object { $_ -match '^DONE  ' }) + @('') | Select-Object -First 1) }
    }
    $holderFile = Join-Path $stand '.git\sgc-check\lock-holder.txt'
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $holderFile) | Out-Null
    try {
        [IO.File]::WriteAllText($holderFile, "$stand`npid 4`nsince $((Get-Date).ToString('s'))`n")   # 4 is Windows' own System process, never a PowerShell
        # with another program's module folders first in the list, as in the check's section above: the tests, and what they start, get Windows PowerShell's own first
        $modulesSeen = Join-Path $tmp 'modules-seen.txt'; $modulesAsTheyWere = $env:PSModulePath; $env:SGC_STAND_MODULES = $modulesSeen
        $env:PSModulePath = "$(Join-Path $tmp 'core-first');$modulesAsTheyWere"
        try { $r = & $runFast } finally { $env:PSModulePath = $modulesAsTheyWere; Remove-Item Env:\SGC_STAND_MODULES -ErrorAction SilentlyContinue }
        $list = @(if (Test-Path -LiteralPath $modulesSeen) { [IO.File]::ReadAllText($modulesSeen) -split ';' })
        Assert ($list.Count -gt 2 -and $list[0] -eq (Join-Path $PSHOME 'Modules') -and $list -contains (Join-Path $tmp 'core-first')) "the quick run's tests get Windows PowerShell's own module folder first and keep the others (they saw: $($list -join ';'))"
        Assert ($r.Code -eq 0 -and -not @($r.Out | Where-Object { $_ -match '^FAIL' }).Count -and $r.Done -match '^DONE  pass \| 1 tests \| 0 failed \| 2 test methods left to the full check \|') "the plain run passes, runs the one test with no mark and counts the two it left (it exited $($r.Code): $($r.Done))"
        Assert (-not (Test-Path -LiteralPath (Join-Path $stand ('.git\sgc-check\passed\' + $standHead5)))) 'and writes no stamp for that commit'
        if ($r.Code -ne 0) { $r.Out | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
        [IO.File]::WriteAllText($holderFile, "$stand`npid $PID`nsince $((Get-Date).ToString('s'))`n")   # this test's own Windows PowerShell
        $r = & $runFast
        Assert ($r.Code -eq 1 -and @($r.Out | Where-Object { $_ -match '^FAIL  a full check is running in this worktree' }).Count -eq 1) "a full check of this worktree that holds the lock stops it (it exited $($r.Code))"
        # its tests run under a check.ps1 that sets the folders again, so its own process is looked at too: a stopped run is enough, the folders are set before it
        $ownProcess = Join-Path $tmp 'own-process.ps1'
        [IO.File]::WriteAllText($ownProcess, "param([string]`$Fast)`r`n`$o = @(& `$Fast -Visible 6>&1)`r`n`"code `$LASTEXITCODE`"`r`n`"first `$((`$env:PSModulePath -split ';')[0])`"`r`n`"hash `$((Get-FileHash -LiteralPath `$Fast).Hash.Length)`"`r`n")
        $env:PSModulePath = "$(Join-Path $tmp 'core-first');$modulesAsTheyWere"
        try { $o = @(& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File $ownProcess -Fast (Join-Path $stand 'tests\fast.ps1') 2>&1 | ForEach-Object { [string]$_ }) } finally { $env:PSModulePath = $modulesAsTheyWere }
        Assert (($o -join '|') -eq "code 1|first $(Join-Path $PSHOME 'Modules')|hash 64") "the quick run's own process has that folder first and can hash a file (it said: $($o -join '|'))"
    }
    finally { Remove-Item -LiteralPath $holderFile -Force -ErrorAction SilentlyContinue }
    $r = & $runFast @('-Test', 'Shown')
    Assert ($r.Code -eq 0 -and @($r.Out | Where-Object { $_ -match '^PASS  Passed! - Failed: 0, Passed: 1, Skipped: 0, Total: 1,' }).Count -eq 1 -and $r.Done -match '^DONE  pass \| 1 tests \| 0 failed \|') "-Test runs the class it names, though it is marked Tier=Window (it exited $($r.Code): $($r.Done))"
    if ($r.Code -ne 0) { $r.Out | Select-Object -First 30 | ForEach-Object { Write-Host "      $_" } }
    $r = & $runFast @('-Test', 'Nope')
    Assert ($r.Code -eq 1 -and @($r.Out | Where-Object { $_ -match '^FAIL  no test project has a class named Nope' }).Count -eq 1) "-Test with a class no project has is a FAIL (it exited $($r.Code))"
    $r = & $runFast @('-Project', 'T')
    Assert ($r.Code -eq 1 -and @($r.Out | Where-Object { $_ -match '^FAIL  -Project says which test project' }).Count -eq 1) "-Project with no -Test is a FAIL, not a quiet plain run (it exited $($r.Code))"
    [IO.File]::WriteAllText((Join-Path $stand 'T\Broken.cs'), "public class Broken { int x = ; }`n")
    try {
        $r = & $runFast
        Assert ($r.Code -eq 1 -and @($r.Out | Where-Object { $_ -match '^FAIL  Release build with warnings as errors: .*error CS' }).Count -eq 1 -and $r.Done -match '^DONE  fail \|' -and $r.Done -notmatch 'left to the full check') "a build that fails is a FAIL, and the run gives no count of what it left (it exited $($r.Code): $($r.Done))"
    }
    finally { Remove-Item -LiteralPath (Join-Path $stand 'T\Broken.cs') -Force -ErrorAction SilentlyContinue }


    $t0 = Get-TreeState $work
    Assert ($t0.Head -eq @(Invoke-G $work @('rev-parse', 'HEAD'))[0].Trim() -and $t0.Dirty.Count -eq 0) 'Get-TreeState: a clean tree has no changes'
    [IO.File]::WriteAllText((Join-Path $work 'untracked.txt'), 'x')
    Assert ((Get-TreeState $work).Dirty.Count -eq 1) 'Get-TreeState: an untracked file that is not ignored counts'
    [IO.File]::WriteAllText((Join-Path $work '.git\info\exclude'), "untracked.txt`n")
    Assert ((Get-TreeState $work).Dirty.Count -eq 0) 'Get-TreeState: an ignored file does not'
    [IO.File]::WriteAllText((Join-Path $work 'src\a.cs'), "changed`n")
    Assert ((Get-TreeState $work).Dirty.Count -eq 1) 'Get-TreeState: an uncommitted change counts'
    [void](Invoke-G $work @('checkout', '-q', '--', 'src\a.cs'))
    Assert ((Get-CheckCommon (Join-Path $tmp 'side')) -eq (Join-Path $work '.git')) 'Get-CheckCommon: a worktree finds the main repository''s .git'
    }

    if (Enter-Section 'The machine-wide lock' ($onHook + 'The stamp (tests\Sgc-CheckGate.ps1)')) {
    $name = 'Local\SgcLabsFullCheckTest-' + [guid]::NewGuid().ToString('N')
    $ready = Join-Path $tmp 'holder-ready'
    $gateFile = @((Join-Path $root 'tests\Sgc-CheckGate.ps1'), (Join-Path $root 'lib\sgc-shared\tests\Sgc-CheckGate.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    # it makes the lock as a check does: one made without naming its owner belongs to Administrators when an administrator makes it
    $child = Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -WindowStyle Hidden -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command',
        ". '$gateFile'; `$m = New-CheckMutex '$name'; [void]`$m.WaitOne(); New-Item -ItemType File -Path '$ready' | Out-Null; Start-Sleep -Seconds 12")
    $until = (Get-Date).AddSeconds(20)
    while (-not (Test-Path -LiteralPath $ready) -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 100 }
    $holder = Join-Path $common 'sgc-check\lock-holder.txt'
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $holder) | Out-Null
    Set-Content -LiteralPath $holder -Value 'C:\some\other\worktree'
    $said = New-Object System.Collections.ArrayList
    $t = Get-Date
    $got = Enter-CheckLock $common $work $name 3 { param($x) [void]$said.Add($x) }
    Assert ((Test-Path -LiteralPath $ready) -and -not $got -and ((Get-Date) - $t).TotalSeconds -ge 2.5) 'a second run waits, then gives up after the timeout'
    Assert ($said.Count -eq 1 -and $said[0] -match [regex]::Escape('C:\some\other\worktree')) 'it says once which worktree holds the lock'
    $child.WaitForExit(30000) | Out-Null
    $got = Enter-CheckLock $common $work $name 5 { param($x) }
    Assert ($got -and ((Get-Content -LiteralPath $holder -TotalCount 1) -eq $work)) 'once the holder has ended (even if it died holding it) the lock is taken and the holder file names this worktree'
    Exit-CheckLock $got $common
    Assert (-not (Test-Path -LiteralPath $holder)) 'releasing removes the holder file'
    # only this account can open the mutex, in either PowerShell; one that another owner made first is refused at once, not waited for
    $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $aclScript = Join-Path $tmp 'lock-acl.ps1'
    [IO.File]::WriteAllText($aclScript, ". '$gateFile'`r`n`$m = New-CheckMutex '$name-acl'`r`n`$s = if (`$PSVersionTable.PSEdition -eq 'Core') { [System.Threading.ThreadingAclExtensions]::GetAccessControl(`$m) } else { `$m.GetAccessControl() }`r`n`$again = New-CheckMutex '$name-acl'`r`n`$s.GetSecurityDescriptorSddlForm('Owner,Access')`r`n`$again.Dispose(); `$m.Dispose()`r`n")
    $shells = @(Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') + @(Get-Command pwsh.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1 | ForEach-Object { $_.Source })
    foreach ($sh in $shells) {
        $sddl = (@(& $sh -NoProfile -ExecutionPolicy Bypass -File $aclScript 2>&1 | ForEach-Object { [string]$_ }) -join ' ').Trim()
        # both written by Windows, which has short names for some accounts (LA for its built-in administrator, GitHub's account)
        $want, $have = foreach ($s in "O:$($me)D:P(A;;0x1f0001;;;$me)", $sddl) { try { (New-Object System.Security.AccessControl.RawSecurityDescriptor $s).GetSddlForm('All') } catch { "not a descriptor: $s" } }
        Assert ($have -ceq $want) "$(Split-Path -Leaf $sh): the lock is owned by this account and nobody else may open it: $sddl"
    }
    # one this account owns is taken, though it was not made as New-CheckMutex makes it
    $plain = New-Object System.Security.AccessControl.MutexSecurity; $plain.SetSecurityDescriptorSddlForm("O:$($me)D:(A;;0x1f0001;;;$me)")
    $isNew = $false; $other = New-Object System.Threading.Mutex($false, "$name-plain", [ref]$isNew, $plain)
    try { $why = try { (New-CheckMutex "$name-plain").Dispose(); '' } catch { $_.Exception.Message } } finally { $other.Dispose() }
    Assert ($isNew -and $why -eq '') "a mutex this account made another way is taken: $why"
    # one this account may open but another owns: made by this account, asked for as if by another
    $mine = New-CheckMutex "$name-own"
    try { $why = try { (New-CheckMutex "$name-own" ([Security.Principal.SecurityIdentifier]'S-1-5-21-1-2-3-1001')).Dispose(); '' } catch { $_.Exception.Message } } finally { $mine.Dispose() }
    Assert ($why -match "^another account \($([regex]::Escape($me))\) made ") "a mutex whose owner is another account is refused: $why"
    $real = ${function:New-CheckMutex}
    try {
        ${function:New-CheckMutex} = { param($n) throw "another account (S-1-5-21-1-2-3-1001) made $n first" }
        $t = Get-Date
        $got = $null; $said = ''
        try { $got = Enter-CheckLock $common $work $name 30 { param($x) } } catch { $said = $_.Exception.Message }
        Assert (-not $got -and ((Get-Date) - $t).TotalSeconds -lt 5 -and $said -match 'the check did not run: another account' -and -not (Test-Path -LiteralPath $holder)) "a lock another account made first is refused at once and said: $said"
    } finally { ${function:New-CheckMutex} = $real }
    # one made so that this account has no right to take it
    $made = New-Object System.Threading.Mutex($false, "$name-shut", [ref]$false, $(
            $a = New-Object System.Security.AccessControl.MutexSecurity; $a.SetSecurityDescriptorSddlForm("D:P(A;;GR;;;$me)"); $a))
    try {
        $got = $null; $said = ''
        try { $got = Enter-CheckLock $common $work "$name-shut" 30 { param($x) } } catch { $said = $_.Exception.Message }
        Assert (-not $got -and $said -match 'cannot be used, so the check did not run') "a lock this account has no right to take ends the check with the reason: $said"
    } finally { $made.Dispose() }
    }

    if (Enter-Section 'The container test run mounts this PC''s folders read-only (tests\Run-InContainer.ps1)') {
    $boxSrc = @((Join-Path $root 'tests\Run-InContainer.ps1'), (Join-Path $root 'lib\sgc-shared\tests\Run-InContainer.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    # the script itself is run, with a docker that only writes down what it is asked, on a stand-in repository and profile
    $box = Join-Path $tmp 'box'
    New-Item -ItemType Directory -Force -Path (Join-Path $box 'repo\tests\T.Tests'), (Join-Path $box 'home\sgc-labs\.work\ctest\dotnet'), (Join-Path $box 'home\sgc-labs\.work\ctest\packages') | Out-Null
    [IO.File]::WriteAllText((Join-Path $box 'home\sgc-labs\.work\ctest\dotnet\dotnet.exe'), 'not a program')
    Copy-Item -LiteralPath $boxSrc -Destination (Join-Path $box 'repo\tests\Run-InContainer.ps1')
    [IO.File]::WriteAllText((Join-Path $box 'repo\tests\Some.ps1'), "'x'`r`n")
    foreach ($how in "-Project T.Tests -Filter ''", '-Script tests\Some.ps1') {
        $asked = @(& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -Command "`$env:USERPROFILE = '$box\home'; function docker { foreach (`$a in `$args) { [string]`$a }; `$global:LASTEXITCODE = 0 }; & '$box\repo\tests\Run-InContainer.ps1' $how" 2>&1 | ForEach-Object { [string]$_ })
        $mounts = @(for ($i = 0; $i -lt $asked.Count - 1; $i++) { if ($asked[$i] -in '-v', '--volume', '--mount') { $asked[$i + 1] } })
        $writable = @($mounts | Where-Object { $_ -notmatch ':ro$' })
        Assert ($asked[0] -eq 'run' -and @($mounts | Where-Object { $_ -eq "$box\repo:$box\repo:ro" }).Count -eq 1 -and $writable.Count -eq 0 -and @($asked | Where-Object { $_ -match '^--(volume|mount)=' }).Count -eq 0) "$how mounts the checkout, and nothing writable: $($mounts -join ', ')"
        if ($how -like '-Project*') { Assert (($asked -join ' ') -match 'vstest \S+T\.Tests\.dll /ResultsDirectory:C:\\TestResults ') 'the test results go to the container''s own folder' }
    }
    }

    if (Enter-Section 'The administrator-only test run takes only the SDK in Program Files (tests\Run-ElevatedTests.ps1)') {
    $elevSrc = @((Join-Path $root 'tests\Run-ElevatedTests.ps1'), (Join-Path $root 'lib\sgc-shared\tests\Run-ElevatedTests.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    $elevText = [IO.File]::ReadAllText($elevSrc)
    $elevAst = [Management.Automation.Language.Parser]::ParseFile($elevSrc, [ref]$null, [ref]$null)
    $elevFns = @{}
    foreach ($f in $elevAst.FindAll({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] }, $false)) { $elevFns[$f.Name] = $f }
    $elevNames = 'Get-ElevatedDotnet', 'Test-Sdk', 'Get-SdkPathsProblem', 'Get-PinnedSdk', 'Get-ElevatedTests', 'Get-ElevatedRefusal', 'Set-ElevatedEnvironment'
    Assert (@($elevNames | Where-Object { -not $elevFns.ContainsKey($_) }).Count -eq 0) "the runner has its checks as functions ($($elevNames -join ', '))"
    foreach ($n in $elevNames) { if ($elevFns.ContainsKey($n)) { . ([scriptblock]::Create($elevFns[$n].Extent.Text)) } }
    $elevParams = @($elevAst.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath })
    Assert ($elevParams.Count -eq 1 -and $elevParams[0] -eq 'Elevated') "no SDK path is taken from the command line, so none is handed to the elevated copy: $($elevParams -join ', ')"
    Assert ($elevText -notmatch 'probes\\dotnet-sdk|Get-Command dotnet|env:DOTNET_ROOT|DotnetPath') 'no copy in probes, the profile, DOTNET_ROOT or the PATH is looked for'
    Assert ($elevText -match 'Approving the administrator prompt trusts this checkout') 'the header says that approving the prompt trusts the checkout'
    $notElev = $elevText.IndexOf('if (-not $Elevated) {')
    $askFirst = $elevText.IndexOf('$refusal = Get-ElevatedRefusal (Get-ElevatedDotnet) $repo', $notElev)
    $stopFirst = $elevText.IndexOf('if ($refusal) { Write-Output "Not run: $refusal"; exit 1 }', $notElev)
    $prompt = $elevText.IndexOf('Start-Process', $notElev)
    Assert ($notElev -ge 0 -and $askFirst -gt $notElev -and $stopFirst -gt $askFirst -and $prompt -gt $stopFirst) 'a run that cannot work stops before the administrator prompt'
    $elevSide = $elevText.IndexOf('$dotnet = Get-ElevatedDotnet', $prompt)
    $elevAgain = $elevText.IndexOf('$refusal = Get-ElevatedRefusal $dotnet $repo', $elevSide)
    $elevEnv = $elevText.IndexOf('Set-ElevatedEnvironment $start $dotnet', $elevAgain)
    $elevStart = $elevText.IndexOf('[Diagnostics.Process]::Start($start)', $elevEnv)
    Assert ($elevSide -gt $prompt -and $elevAgain -gt $elevSide -and $elevEnv -gt $elevAgain -and $elevStart -gt $elevEnv) 'the elevated copy checks again for itself and sets the fixed environment before dotnet starts'

    # Program Files as Windows has it, whatever this account's variables say
    $pfReg = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion' -Name ProgramFilesDir).ProgramFilesDir
    $fakeDn = Join-Path $tmp 'fake-dotnet'
    New-Item -ItemType Directory -Force -Path (Join-Path $fakeDn 'sdk\11.0.101') | Out-Null
    [IO.File]::WriteAllText((Join-Path $fakeDn 'dotnet.exe'), 'not a program')
    New-Item -ItemType Directory -Force -Path (Join-Path $tmp 'elev-repo\probes\dotnet-sdk\sdk\11.0.101') | Out-Null
    [IO.File]::WriteAllText((Join-Path $tmp 'elev-repo\probes\dotnet-sdk\dotnet.exe'), 'not a program')
    $planted = @{ ProgramFiles = $fakeDn; ProgramW6432 = $fakeDn; DOTNET_ROOT = $fakeDn; DOTNET_ROOT_X64 = $fakeDn; DOTNET_HOST_PATH = (Join-Path $fakeDn 'dotnet.exe')
        DOTNET_MSBUILD_SDK_RESOLVER_SDKS_DIR = (Join-Path $fakeDn 'sdk\11.0.101\Sdks'); DOTNET_MSBUILD_SDK_RESOLVER_CLI_DIR = $fakeDn; MSBuildSDKsPath = $fakeDn; MSBuildExtensionsPath = $fakeDn
        DOTNET_STARTUP_HOOKS = (Join-Path $fakeDn 'hook.dll'); DOTNET_ADDITIONAL_DEPS = $fakeDn; DOTNET_SHARED_STORE = $fakeDn; CORECLR_ENABLE_PROFILING = '1'; CORECLR_PROFILER_PATH = (Join-Path $fakeDn 'p.dll')
        CustomBeforeMicrosoftCommonTargets = (Join-Path $fakeDn 'x.targets'); NUGET_PACKAGES = $fakeDn; PATH = "$fakeDn;$env:PATH"; TEMP = $fakeDn; USERPROFILE = $fakeDn }
    $envWas = @{}
    foreach ($k in $planted.Keys) { $envWas[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, $planted[$k]) }
    try {
        $dn = Get-ElevatedDotnet
        $si = New-Object Diagnostics.ProcessStartInfo
        Set-ElevatedEnvironment $si $dn
    }
    finally { foreach ($k in $envWas.Keys) { [Environment]::SetEnvironmentVariable($k, $envWas[$k]) } }
    Assert ($dn -eq (Join-Path $pfReg 'dotnet\dotnet.exe')) "the dotnet is Program Files' by its known folder, not ProgramFiles, DOTNET_ROOT, the PATH or probes: $dn"
    $siKeys = @($si.EnvironmentVariables.Keys | ForEach-Object { [string]$_ })
    $leaked = @($planted.Keys | Where-Object { $_ -notin 'ProgramFiles', 'ProgramW6432', 'PATH', 'TEMP', 'USERPROFILE' -and $si.EnvironmentVariables.ContainsKey($_) })
    Assert ($leaked.Count -eq 0) "no variable that redirects the host, the SDK, MSBuild or loads code reaches dotnet: $($leaked -join ', ')"
    $allowed = 'computername', 'username', 'userdomain', 'userdnsdomain', 'os', 'pathext', 'number_of_processors', 'processor_architecture', 'processor_identifier', 'processor_level', 'processor_revision', 'sessionname',
        'dotnet_cli_telemetry_optout', 'systemroot', 'windir', 'systemdrive', 'comspec', 'programfiles', 'programfiles(x86)', 'programw6432', 'commonprogramfiles', 'commonprogramfiles(x86)', 'commonprogramw6432',
        'programdata', 'allusersprofile', 'userprofile', 'appdata', 'localappdata', 'temp', 'tmp', 'path', 'dotnet_cli_ui_language', 'dotnet_nologo'
    $extra = @($siKeys | Where-Object { $allowed -notcontains $_.ToLowerInvariant() })
    Assert ($extra.Count -eq 0) "dotnet gets only the fixed list of variables: $($extra -join ', ')"
    $siPath = @(([string]$si.EnvironmentVariables['PATH']).Split(';'))
    Assert ($si.EnvironmentVariables['ProgramFiles'] -eq $pfReg -and $si.EnvironmentVariables['ProgramW6432'] -eq $pfReg -and $siPath.Count -eq 5 -and $siPath[4] -eq (Join-Path $pfReg 'dotnet') -and @($siPath | Where-Object { $_.StartsWith($tmp) }).Count -eq 0) "Program Files and the PATH are Windows' own and the SDK's folder: $($si.EnvironmentVariables['PATH'])"
    Assert (-not ([string]$si.EnvironmentVariables['TEMP']).StartsWith($tmp) -and -not ([string]$si.EnvironmentVariables['USERPROFILE']).StartsWith($tmp) -and $si.EnvironmentVariables['SystemRoot'] -and $si.EnvironmentVariables['COMPUTERNAME'] -and $si.EnvironmentVariables['DOTNET_CLI_UI_LANGUAGE'] -eq 'en-US') 'the folders the tests need come from Windows, and the output stays in English'

    # global.json: the first one found from the repository up decides; sdk.paths may hold only "$host$"
    $gjTop = Join-Path $tmp 'gj'
    $gjRepo = Join-Path $gjTop 'repo'
    New-Item -ItemType Directory -Force -Path $gjRepo | Out-Null
    $gjSay = { param($top, $repoJson) Remove-Item -LiteralPath (Join-Path $gjTop 'global.json'), (Join-Path $gjRepo 'global.json') -Force -ErrorAction SilentlyContinue
        if ($null -ne $top) { [IO.File]::WriteAllText((Join-Path $gjTop 'global.json'), $top) }
        if ($null -ne $repoJson) { [IO.File]::WriteAllText((Join-Path $gjRepo 'global.json'), $repoJson) }
        return (Get-SdkPathsProblem $gjRepo) }
    Assert ((& $gjSay $null $null) -eq '') 'no global.json: nothing to refuse'
    Assert ((& $gjSay $null '{"sdk":{"version":"11.0.101","rollForward":"disable"}}') -eq '') 'a global.json that only pins the version passes'
    Assert ((& $gjSay $null '{"sdk":{"paths":["$host$"]}}') -eq '') 'sdk.paths with only "$host$" passes'
    Assert ((& $gjSay $null '{"sdk":{"paths":[]}}') -eq '') 'an empty sdk.paths passes'
    Assert ((& $gjSay $null '{"sdk":{"paths":[".dotnet","$host$"]}}') -match '\.dotnet') 'sdk.paths naming a folder of the checkout is refused'
    Assert ((& $gjSay $null '{"sdk":{"paths":["$HOST$"]}}') -ne '') 'a "$host$" in another case is not the host''s token and is refused'
    Assert ((& $gjSay $null '{"sdk":{"paths":"probes"}}') -ne '') 'sdk.paths given as one string is refused too'
    Assert ((& $gjSay '{"sdk":{"paths":["C:/elsewhere"]}}' $null) -match 'elsewhere') 'a global.json above the repository is found and refused'
    Assert ((& $gjSay '{"sdk":{"paths":["C:/elsewhere"]}}' '{"sdk":{"version":"11.0.101"}}') -eq '') 'only the first global.json found counts, as for the host'
    foreach ($twice in '{"sdk":{"paths":["C:/elsewhere"]},"sdk":{}}', '{"sdk":{"paths":["C:/elsewhere"],"paths":["$host$"]}}', '{"sdk":{"\u0070aths":["C:/elsewhere"],"paths":["$host$"]}}') {
        Assert ((& $gjSay $null $twice) -match 'more than once') "a global.json that says it twice, of which the host takes the first, is refused: $twice"
    }
    Assert ((& $gjSay $null '{"sdk":{"paths":["C:\\users\\elsewhere"]}}') -match 'sends dotnet to an SDK outside') 'a folder name with a backslash before a u is read as it is'
    Assert ((& $gjSay $null '{ "sdk": ') -match 'cannot be read') 'a global.json that cannot be read is refused'
    [void](& $gjSay $null $null)

    # before the prompt and again once elevated: no SDK in Program Files, or a redirecting global.json, stops the run
    Assert ((Get-ElevatedRefusal (Join-Path $tmp 'none\dotnet.exe') $gjRepo) -match 'No \.NET SDK is installed in Program Files') 'no dotnet there: refused'
    New-Item -ItemType Directory -Force -Path (Join-Path $tmp 'runtime-only') | Out-Null
    [IO.File]::WriteAllText((Join-Path $tmp 'runtime-only\dotnet.exe'), 'not a program')
    Assert ((Get-ElevatedRefusal (Join-Path $tmp 'runtime-only\dotnet.exe') $gjRepo) -match 'No \.NET SDK') 'a dotnet with only the runtime: refused'
    Assert ((Get-ElevatedRefusal (Join-Path $fakeDn 'dotnet.exe') $gjRepo) -match 'has none of the tests') 'a repository with none of the tests: refused'
    $gjDll = Join-Path $gjRepo 'tests\Sgc.Core.Tests\bin\Release\net11.0-windows\Sgc.Core.Tests.dll'
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $gjDll) | Out-Null
    Assert ((Get-ElevatedRefusal (Join-Path $fakeDn 'dotnet.exe') $gjRepo) -match 'Sgc\.Core\.Tests\.dll is not there: build') 'tests that are not built: refused'
    [IO.File]::WriteAllText($gjDll, 'not a program')
    Assert ((Get-ElevatedRefusal (Join-Path $fakeDn 'dotnet.exe') $gjRepo) -eq '') 'a dotnet with an SDK, no redirecting global.json and built tests: run'
    [IO.File]::WriteAllText((Join-Path $gjRepo 'global.json'), '{"sdk":{"version":"11.0.101","rollForward":"disable"}}')
    Assert ((Get-ElevatedRefusal (Join-Path $fakeDn 'dotnet.exe') $gjRepo) -eq '') 'the pinned SDK is there: run'
    [IO.File]::WriteAllText((Join-Path $gjRepo 'global.json'), '{"sdk":{"version":"11.0.102","rollForward":"disable"}}')
    Assert ((Get-ElevatedRefusal (Join-Path $fakeDn 'dotnet.exe') $gjRepo) -match 'not the one global\.json names \(11\.0\.102\)') 'another version than the pinned one: refused before the prompt'
    Assert ($elevText -match "Arguments = 'vstest " -and $elevText -notmatch '"test"') 'the built tests are run as they are, so no project file is read with administrator rights'
    [IO.File]::WriteAllText((Join-Path $gjRepo 'global.json'), '{"sdk":{"paths":["probes/dotnet-sdk"]}}')
    Assert ((Get-ElevatedRefusal (Join-Path $fakeDn 'dotnet.exe') $gjRepo) -match 'probes/dotnet-sdk') 'with an SDK but a redirecting global.json: refused'
    }

    if (Enter-Section 'Clearing finished work after a push (tools\Remove-FinishedWork.ps1)') {
    $cleaner = @((Join-Path $root 'tools\Remove-FinishedWork.ps1'), (Join-Path $root 'lib\sgc-shared\tools\Remove-FinishedWork.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    $fwRemote = Join-Path $tmp 'fw-remote.git'
    $fw = Join-Path $tmp 'fw'
    New-Item -ItemType Directory -Force -Path $fwRemote, $fw | Out-Null
    [void](Invoke-G $fwRemote @('init', '-q', '--bare', '-b', 'main'))
    [void](Invoke-G $fw @('init', '-q', '-b', 'main'))
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', '.git/hooks'), @('core.autocrlf', 'false'))) { [void](Invoke-G $fw @('config', $kv[0], $kv[1])) }
    [void](Invoke-G $fw @('remote', 'add', 'origin', $fwRemote))
    [void](New-Commit $fw 'a.txt' 'first')
    $wt = @{}
    foreach ($n in 'done', 'busy', 'open') {
        $wt[$n] = Join-Path $tmp "fw-wt-$n"
        [void](Invoke-G $fw @('worktree', 'add', '-q', '-b', $n, $wt[$n], 'main'))
        foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'))) { [void](Invoke-G $wt[$n] @('config', $kv[0], $kv[1])) }
        [void](New-Commit $wt[$n] "$n.txt" "work on $n")
    }
    [IO.File]::WriteAllText((Join-Path $wt['busy'] 'notes.txt'), 'not committed')
    [void](Invoke-G $fw @('branch', 'picked', 'main'))
    [void](Invoke-G $fw @('checkout', '-q', 'picked'))
    $pickedSha = New-Commit $fw 'picked.txt' 'picked work'
    [void](Invoke-G $fw @('checkout', '-q', 'main'))
    [void](Invoke-G $fw @('branch', 'unmerged', 'main'))
    [void](Invoke-G $fw @('checkout', '-q', 'unmerged'))
    [void](New-Commit $fw 'unmerged.txt' 'unmerged work')
    [void](Invoke-G $fw @('checkout', '-q', 'main'))
    [void](Invoke-G $fw @('merge', '-q', '--ff-only', 'done'))
    [void](Invoke-G $fw @('merge', '-q', '--no-edit', 'busy'))
    [void](Invoke-G $fw @('cherry-pick', $pickedSha))
    [void](Invoke-G $fw @('push', '-q', 'origin', 'main'))
    [void](Invoke-G $fw @('fetch', '-q', 'origin'))
    $branches = { @(Invoke-G $fw @('for-each-ref', '--format=%(refname:short)', 'refs/heads/')) }
    $powershell = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'

    $said = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $cleaner -Repo $fw -IdleMinutes 0 -WhatIf 2>&1 | ForEach-Object { [string]$_ })
    Assert ((Test-Path -LiteralPath $wt['done']) -and (& $branches) -contains 'picked' -and ($said -join ' ') -match 'would remove 1 worktree\(s\) and 2 branch\(es\)') "-WhatIf only says what it would remove: $($said[0])"
    $said = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $cleaner -Repo $fw -IdleMinutes 120 2>&1 | ForEach-Object { [string]$_ })
    Assert ((Test-Path -LiteralPath $wt['done']) -and ($said -join ' ') -match 'fw-wt-done \(used in the last 120 minutes\)') 'a finished worktree used in the last two hours is kept (a session may still be in it)'
    $said = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $cleaner -Repo $fw -IdleMinutes 0 2>&1 | ForEach-Object { [string]$_ })
    $left = & $branches
    Assert (-not (Test-Path -LiteralPath $wt['done']) -and $left -notcontains 'done') 'a clean, idle worktree whose work is all in main is removed, and its branch deleted'
    Assert ((Test-Path -LiteralPath (Join-Path $wt['busy'] 'notes.txt')) -and $left -contains 'busy' -and ($said -join ' ') -match 'fw-wt-busy \(has uncommitted or untracked files\)') 'a worktree with an untracked file is kept, with its branch'
    Assert ((Test-Path -LiteralPath $wt['open']) -and $left -contains 'open' -and ($said -join ' ') -match 'fw-wt-open \(has work not in main\)') 'a worktree with a commit not in main is kept, with its branch'
    Assert ($left -notcontains 'picked') 'a branch whose change was cherry-picked into main is deleted'
    Assert ($left -contains 'unmerged' -and ($said -join ' ') -match 'kept branches with work not in main: unmerged') 'a branch with work not in main is kept and named'
    Assert ($left -contains 'main' -and (Test-Path -LiteralPath (Join-Path $fw 'a.txt'))) 'main and the main worktree are never touched'

    # a worktree with a submodule, as every app worktree has lib\sgc-shared: git removes it only with --force, and the submodule's own git folder goes with it
    $subRemote = Join-Path $tmp 'fw-sub.git'
    $subWork = Join-Path $tmp 'fw-subwork'
    New-Item -ItemType Directory -Force -Path $subRemote, $subWork | Out-Null
    $setUser = { param($d) foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'))) { [void](Invoke-G $d @('config', $kv[0], $kv[1])) } }
    [void](Invoke-G $subRemote @('init', '-q', '--bare', '-b', 'main'))
    [void](Invoke-G $subWork @('init', '-q', '-b', 'main'))
    & $setUser $subWork
    [void](Invoke-G $subWork @('remote', 'add', 'origin', $subRemote))
    [void](New-Commit $subWork 'lib.txt' 'library')
    [void](Invoke-G $subWork @('push', '-q', 'origin', 'main'))
    $allowFile = @('-c', 'protocol.file.allow=always')
    [void](Invoke-G $fw ($allowFile + @('submodule', 'add', '-q', $subRemote, 'lib/sub')))
    [void](Invoke-G $fw @('commit', '-q', '-m', 'add the library'))
    foreach ($n in 'subdone', 'subahead') {
        $wt[$n] = Join-Path $tmp "fw-wt-$n"
        [void](Invoke-G $fw @('worktree', 'add', '-q', '-b', $n, $wt[$n], 'main'))
        [void](Invoke-G $wt[$n] ($allowFile + @('submodule', 'update', '-q', '--init')))
        & $setUser $wt[$n]
        & $setUser (Join-Path $wt[$n] 'lib\sub')
        [void](New-Commit $wt[$n] "$n.txt" "work on $n")
        [void](Invoke-G $fw @('merge', '-q', '--no-edit', $n))
    }
    # library work committed in one worktree's copy and never pushed, then that copy put back on the recorded commit, so the worktree itself looks clean
    $sub = Join-Path $wt['subahead'] 'lib\sub'
    $recorded = @(Invoke-G $sub @('rev-parse', 'HEAD'))[0].Trim()
    [void](Invoke-G $sub @('checkout', '-q', '-b', 'local-only'))
    [void](New-Commit $sub 'local.txt' 'library work not pushed')
    [void](Invoke-G $sub @('checkout', '-q', $recorded))
    [void](Invoke-G $fw @('push', '-q', 'origin', 'main'))
    [void](Invoke-G $fw @('fetch', '-q', 'origin'))
    $said = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $cleaner -Repo $fw -IdleMinutes 0 2>&1 | ForEach-Object { [string]$_ })
    Assert (-not (Test-Path -LiteralPath $wt['subdone']) -and (& $branches) -notcontains 'subdone') 'a finished worktree with a submodule is removed (git needs --force for those)'
    Assert ((Test-Path -LiteralPath $wt['subahead']) -and ($said -join ' ') -match 'fw-wt-subahead \(its copy of lib/sub has commits that are not pushed\)') 'a worktree whose submodule copy has a commit no remote has is kept'

    # the commit hook's personal-data check with a library bump staged: the pin is not a file (git show ':lib/sub' fails), so it is left to the library's own check
    [void](New-Commit $subWork 'lib2.txt' 'library, next')
    [void](Invoke-G $subWork @('push', '-q', 'origin', 'main'))
    [void](Invoke-G (Join-Path $fw 'lib\sub') @('pull', '-q', 'origin', 'main'))
    [IO.File]::WriteAllText((Join-Path $fw 'notes.txt'), "a plain file staged with the bump`n")
    [void](Invoke-G $fw @('add', 'lib/sub', 'notes.txt'))
    $pdCheck = @((Join-Path $root 'tools\Test-PersonalData.ps1'), (Join-Path $root 'lib\sgc-shared\tools\Test-PersonalData.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    Push-Location -LiteralPath $fw
    try { $said = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $pdCheck -Staged -GenericOnly 2>&1 | ForEach-Object { [string]$_ }); $pdCode = $LASTEXITCODE } finally { Pop-Location }
    Assert ($pdCode -eq 0 -and ($said -join ' ') -match '1 file\(s\) clean') "a staged submodule bump passes the personal-data check, and the files staged with it are still checked"
    # what it finds is named by file, line and rule; the match itself would be printed in GitHub's public log
    $found = '8.8.' + '4.5'
    [IO.File]::WriteAllText((Join-Path $fw 'found.txt'), "first line`nan address $found here`n")
    [void](Invoke-G $fw @('add', 'found.txt'))
    Push-Location -LiteralPath $fw
    try { $said = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $pdCheck -Staged -GenericOnly 2>&1 | ForEach-Object { [string]$_ }); $pdCode = $LASTEXITCODE } finally { Pop-Location }
    Assert ($pdCode -eq 1 -and ($said -join ' ') -match 'found\.txt:2: public IPv4') 'the personal-data check names the file, the line and the rule of what it found'
    Assert (-not ($said -join ' ').Contains($found)) 'and never prints the match itself'

    # the private list (sgc-labs/sgc-shared#125): on a PC without it the generic rules still run, the check says the list was not found, and a
    # hit still stops it; -RequirePrivate keeps the hard stop; with the list there, it is read. APPDATA points at a folder of the test's own.
    $pdHome = Join-Path $tmp 'pd-appdata'
    New-Item -ItemType Directory -Force -Path $pdHome | Out-Null
    $pdClean = Join-Path $tmp 'pd-clean.txt'; [IO.File]::WriteAllText($pdClean, "nothing personal here`n")
    $pdHit = Join-Path $tmp 'pd-hit.txt'; [IO.File]::WriteAllText($pdHit, "an address $found here`n")
    $pdName = Join-Path $tmp 'pd-name.txt'; [IO.File]::WriteAllText($pdName, "a name qzkxw here`n")
    function Invoke-Pd([string[]]$PdArgs) {
        $saved = $env:APPDATA; $env:APPDATA = $pdHome
        try { $o = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $pdCheck @PdArgs 2>&1 | ForEach-Object { [string]$_ }); $c = $LASTEXITCODE } finally { $env:APPDATA = $saved }
        [pscustomobject]@{ Code = $c; Out = ($o -join ' ') }
    }
    $r = Invoke-Pd @('-Path', $pdClean)
    Assert ($r.Code -eq 0 -and $r.Out -match 'private list was not found' -and $r.Out -match 'Generic rules only') "without the private list, a clean file passes on the generic rules, and the check says the list was not found: $($r.Out)"
    Assert (-not $r.Out.Contains($pdHome) -and $r.Out.Contains('%APPDATA%')) 'and it names the list''s place as %APPDATA%, never the user''s own folder'
    $r = Invoke-Pd @('-Path', $pdHit)
    Assert ($r.Code -eq 1 -and $r.Out -match 'pd-hit\.txt:1: public IPv4' -and $r.Out -match 'private list was not found') "without the private list, a generic hit still stops it: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdClean, '-RequirePrivate')
    Assert ($r.Code -eq 1 -and $r.Out -match 'is missing, so the check fails') "with -RequirePrivate, a missing private list fails the check: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdClean, '-GenericOnly', '-RequirePrivate')
    Assert ($r.Code -eq 1 -and $r.Out -match 'cannot be used together') "-GenericOnly with -RequirePrivate fails the check: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdClean, '-GenericOnly')
    Assert ($r.Code -eq 0 -and $r.Out -notmatch 'not found') "-GenericOnly (GitHub's Build) passes a clean file and does not ask for the list: $($r.Out)"
    New-Item -ItemType Directory -Force -Path (Join-Path $pdHome 'Chappaai') | Out-Null
    [IO.File]::WriteAllText((Join-Path $pdHome 'Chappaai\private-patterns.txt'), "# a test pattern`nqzkxw`n")
    $r = Invoke-Pd @('-Path', $pdName)
    Assert ($r.Code -eq 1 -and $r.Out -match 'pd-name\.txt:1: matches a private identifier' -and $r.Out -notmatch 'not found') "with the private list there, a private identifier stops it: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdName, '-RequirePrivate')
    Assert ($r.Code -eq 1 -and $r.Out -match 'matches a private identifier') "and with -RequirePrivate too: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdClean, '-RequirePrivate')
    Assert ($r.Code -eq 0 -and $r.Out -match '1 file\(s\) clean\.' -and $r.Out -notmatch 'Generic rules only') "with the private list there, a clean file passes on both lists: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdHit)
    Assert ($r.Code -eq 1 -and $r.Out -match 'public IPv4') "and the generic rules still run beside it: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdName, '-GenericOnly')
    Assert ($r.Code -eq 0) "-GenericOnly leaves the private list out: $($r.Out)"
    }

    # address ranges no subscriber can hold (sgc-labs/sgc-shared#252): the first and last address of each passes, and the two addresses one step
    # outside each still stop the check, every one of them. The outside ones are put together here, so this file holds no such address itself.
    if (Enter-Section 'The personal-data check: address ranges no subscriber can hold' $onFinished) {
    function Get-Ip([int[]]$Parts) { $Parts -join '.' }
    $reserved = @(
        @{ Name = '192.0.0.0/24, IETF protocol assignments';    First = @(192, 0, 0, 0);     Last = @(192, 0, 0, 255);      Below = @(191, 255, 255, 255); Above = @(192, 0, 1, 0) },
        @{ Name = '192.0.2.0/24, documentation';                First = @(192, 0, 2, 0);     Last = @(192, 0, 2, 255);      Below = @(192, 0, 1, 255);     Above = @(192, 0, 3, 0) },
        @{ Name = '192.31.196.0/24, AS112-v4';                  First = @(192, 31, 196, 0);  Last = @(192, 31, 196, 255);   Below = @(192, 31, 195, 255);  Above = @(192, 31, 197, 0) },
        @{ Name = '192.52.193.0/24, AMT';                       First = @(192, 52, 193, 0);  Last = @(192, 52, 193, 255);   Below = @(192, 52, 192, 255);  Above = @(192, 52, 194, 0) },
        @{ Name = '192.175.48.0/24, direct delegation AS112';   First = @(192, 175, 48, 0);  Last = @(192, 175, 48, 255);   Below = @(192, 175, 47, 255);  Above = @(192, 175, 49, 0) },
        @{ Name = '198.18.0.0/15, benchmarking';                First = @(198, 18, 0, 0);    Last = @(198, 19, 255, 255);   Below = @(198, 17, 255, 255);  Above = @(198, 20, 0, 0) },
        @{ Name = '198.51.100.0/24, documentation';             First = @(198, 51, 100, 0);  Last = @(198, 51, 100, 255);   Below = @(198, 51, 99, 255);   Above = @(198, 51, 101, 0) },
        @{ Name = '203.0.113.0/24, documentation';              First = @(203, 0, 113, 0);   Last = @(203, 0, 113, 255);    Below = @(203, 0, 112, 255);   Above = @(203, 0, 114, 0) }
    )
    $pdRange = Join-Path $tmp 'pd-range.txt'
    foreach ($q in $reserved) {
        [IO.File]::WriteAllText($pdRange, "first $(Get-Ip $q.First)`nlast $(Get-Ip $q.Last)`n")
        $r = Invoke-Pd @('-Path', $pdRange, '-GenericOnly')
        Assert ($r.Code -eq 0 -and $r.Out -match '1 file\(s\) clean') "$($q.Name): both ends of the range pass: $($r.Out)"
        [IO.File]::WriteAllText($pdRange, "below $(Get-Ip $q.Below)`nabove $(Get-Ip $q.Above)`n")
        $r = Invoke-Pd @('-Path', $pdRange, '-GenericOnly')
        Assert ($r.Code -eq 1 -and $r.Out -match 'pd-range\.txt:1: public IPv4' -and $r.Out -match 'pd-range\.txt:2: public IPv4') "$($q.Name): the address below it and the one above it are both still refused: $($r.Out)"
    }
    # a longer number that begins like a range: 198.180 is not in 198.18.0.0/15, nor 192.0.20 in 192.0.2.0/24
    [IO.File]::WriteAllText($pdRange, "$(Get-Ip @(198, 180, 0, 1))`n$(Get-Ip @(192, 0, 20, 1))`n")
    $r = Invoke-Pd @('-Path', $pdRange, '-GenericOnly')
    Assert ($r.Code -eq 1 -and $r.Out -match 'pd-range\.txt:1: public IPv4' -and $r.Out -match 'pd-range\.txt:2: public IPv4') "a longer number that begins like an allowed range is still refused: $($r.Out)"
    # the old 6to4 relay range: its entry in the registry has ended, so it is not in the list
    [IO.File]::WriteAllText($pdRange, "old relay $(Get-Ip @(192, 88, 99, 1))`n")
    $r = Invoke-Pd @('-Path', $pdRange, '-GenericOnly')
    Assert ($r.Code -eq 1 -and $r.Out -match 'pd-range\.txt:1: public IPv4') "an address in the old 6to4 relay range is still refused: $($r.Out)"
    }

    # public IPv6 addresses (sgc-labs/sgc-shared#261), the same way: the first and last address of every allowed range passes, the ones a step outside are
    # refused. The refused ones are put together here from their parts, so this file holds no such address itself.
    if (Enter-Section 'The personal-data check: public IPv6 addresses' ($onFinished + $onRanges)) {
    function Get-Ip6([string[]]$Parts) { $Parts -join ':' }
    function Get-Pd6([string[]]$Lines, [string]$Name = 'pd-range6.txt') {
        $f = Join-Path $tmp $Name
        [IO.File]::WriteAllText($f, (($Lines -join "`n") + "`n"))
        $r = Invoke-Pd @('-Path', $f, '-GenericOnly')
        $r | Add-Member Hit @([regex]::Matches($r.Out, ':(\d+): public IPv6') | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
        $r
    }
    $f7 = @('ffff') * 7; $f6 = @('ffff') * 6; $f5 = @('ffff') * 5
    $ranges6 = @(
        @{ Name = '2001:2::/48, benchmarking';               First = '2001:2::';       Last = (@('2001', '2', '0') + $f5);        Below = (@('2001', '1') + $f6);           Above = @('2001', '2', '1', '', '') },
        @{ Name = '2001:3::/32, AMT';                        First = '2001:3::';       Last = (@('2001', '3') + $f6);             Below = (@('2001', '2') + $f6);           Above = @('2001', '4', '', '1') },
        @{ Name = '2001:4:112::/48, AS112-v6';               First = '2001:4:112::';   Last = (@('2001', '4', '112') + $f5);      Below = (@('2001', '4', '111') + $f5);    Above = @('2001', '4', '113', '', '') },
        @{ Name = '2001:20::/28, ORCHIDv2';                  First = '2001:20::';      Last = (@('2001', '2f') + $f6);            Below = (@('2001', '1f') + $f6);          Above = @('2001', '30', '', '1') },
        @{ Name = '2001:db8::/32, documentation';            First = '2001:db8::';     Last = (@('2001', 'db8') + $f6);           Below = (@('2001', 'db7') + $f6);         Above = @('2001', 'db9', '', '1') },
        @{ Name = '2620:4f:8000::/48, AS112';                First = '2620:4f:8000::'; Last = (@('2620', '4f', '8000') + $f5);    Below = (@('2620', '4f', '7fff') + $f5);  Above = @('2620', '4f', '8001', '', '') },
        @{ Name = '3fff::/20, documentation';                First = '3fff::1';        Last = (@('3fff', 'fff') + $f6);           Below = (@('3ffe') + $f7);                Above = @('3fff', '1000', '', '') }
    )
    foreach ($q in $ranges6) {
        $r = Get-Pd6 @("first $($q.First)", "last $(Get-Ip6 $q.Last)")
        Assert ($r.Code -eq 0 -and $r.Out -match '1 file\(s\) clean') "$($q.Name): both ends of the range pass: $($r.Out)"
        $r = Get-Pd6 @("below $(Get-Ip6 $q.Below)", "above $(Get-Ip6 $q.Above)")
        Assert ($r.Code -eq 1 -and "$($r.Hit)" -eq '1 2') "$($q.Name): the address below it and the one above it are both refused: $($r.Out)"
    }
    # 2000::/3 is all that is handed out: below it and above it nothing is anybody's, and its own first and last addresses are refused
    $r = Get-Pd6 @((Get-Ip6 (@('1fff') + $f7)), '4000::1', '::1', '::', 'fe80::1ff:fe23:4567:890a%12', 'fd12:3456:789a:1::1', 'fc00::1', 'ff02::fb', '100::1', '2002::', '2001::/32', '2000::/3', 'x[2000::2]')
    Assert ($r.Code -eq 0) "loopback, link-local, private, multicast, what is outside 2000::/3 and 2000::/16 (none of it handed out) pass, and so does the bare start of a range: $($r.Out)"
    $r = Get-Pd6 @((Get-Ip6 @('2001', '', '1')), (Get-Ip6 @('3ffe', '', '1')), (Get-Ip6 @('2001', '0', '53aa', '64c', '', '1')), (Get-Ip6 @('2002', 'c000', '204', '', '1')), (Get-Ip6 @('2a02', 'c7f', '1', '2', '3', '4', '5', '6')))
    Assert ("$($r.Hit)" -eq '1 2 3 4 5') "the ends of 2000::/3, Teredo and 6to4 addresses (they carry a person's IPv4 address) and one written in full are refused: $($r.Out)"
    # however it is written: capitals, brackets and a port, a prefix, a zone, in quotes, at the end of a sentence, after a word and a colon, after a \n in source
    $a6 = Get-Ip6 @('2a02', 'c7f', '1234', '', '1')
    $r = Get-Pd6 @($a6.ToUpperInvariant(), "[$a6]:443", "$a6/64", "$a6%eth0", """$a6"",", "It is $a6.", "addr:$a6", "add:$a6", "feed:$a6", "from ${a6}: refused", "a line\n$a6")
    Assert ("$($r.Hit)" -eq '1 2 3 4 5 6 7 8 9 10 11') "an address is refused however it is written: $($r.Out)"
    # and after a line number, a port or a time, before a port with no brackets (netstat writes a colon, tcpdump a dot), beside a _, and in a link
    $w6 = Get-Ip6 @('2a02', 'c7f', '1', '2', '3', '4', '5', '6')
    $r = Get-Pd6 @("app.log:12:$a6", "443:$a6", "14:05:09:$a6", "${w6}:443", "$a6.443", "12:${w6}:50123", "ip_$a6", "${a6}_eth0", "x=%5B$a6%5D")
    Assert ("$($r.Hit)" -eq '1 2 3 4 5 6 7 8 9') "an address with a number before it, or a port after it, is refused: $($r.Out)"
    $r = Get-Pd6 @('app.log:12:fd12:3456:789a::1', '14:05:09:2001:db8::1', 'fd00:1:2:3:4:5:6:7:443', '2001:db8:1:2:3:4:5:6.443', 'fe80::1.443', '12:34:56:78')
    Assert ($r.Code -eq 0) "a private or documentation address written so passes: $($r.Out)"
    Assert ($r.Out -notmatch [regex]::Escape($a6)) "and the address itself is never printed: $($r.Out)"
    # what only looks like one
    $r = Get-Pd6 @('12:34:56', '2026-12-22T14:05:09.123', '00:1A:2B:3C:4D:5E', '2a:02:c7:12:34:56:78:9a:bc:de:f0:11:22:33:44:55', 'std::vector<int> a; Foo::Bar();', 'abc::def', 'sha256:2a02c7f1234deadbeef', '1.2.3:4:5', 'a::b::c', '[Net.IPAddress]::Parse', '2:3', 'dead:beef', '::add::', 'fd00:3456:789a::1', 'fe80:0:0:0:2a02:c7f:1:1')
    Assert ($r.Code -eq 0) "times, MAC addresses, fingerprints, hashes, versions and C++ names are not addresses: $($r.Out)"
    # an IPv4 address inside an IPv6 one is judged as that address
    $r = Get-Pd6 @('::ffff:192.168.1.1', '64:ff9b::192.0.2.1', '::ffff:7f00:1')
    Assert ($r.Code -eq 0) "a private or documentation IPv4 address inside an IPv6 one passes: $($r.Out)"
    $r = Get-Pd6 @((Get-Ip6 @('', '', 'ffff', (Get-Ip @(81, 2, 69, 142)))), (Get-Ip6 @('64', 'ff9b', '', '5102', '458e')))
    Assert ($r.Code -eq 1 -and "$($r.Hit)" -eq '1 2') "a public IPv4 address inside an IPv6 one is refused: $($r.Out)"
    # the resolvers the app offers, and only they
    $r = Get-Pd6 @('2606:4700:4700::1111', '2606:4700:4700::1001', '2001:4860:4860::8888', '2001:4860:4860:0:0:0:0:8844', '2620:fe::fe', '2620:fe::9')
    Assert ($r.Code -eq 0) "the public resolvers of Cloudflare, Google and Quad9 pass: $($r.Out)"
    $r = Get-Pd6 @((Get-Ip6 @('2606', '4700', '4700', '', '1112')), (Get-Ip6 @('2620', 'fe', '', 'a')))
    Assert ("$($r.Hit)" -eq '1 2') "the addresses beside them are refused: $($r.Out)"
    # Tor's country table: its own rows only, in a file of that name only
    $row = "$(Get-Ip6 @('2a02', 'c7f', '', '')),$(Get-Ip6 (@('2a02', 'c7f') + $f6)),GB"
    $r = Get-Pd6 @('# comment', $row) 'geoip6'
    Assert ($r.Code -eq 0) "the rows of Tor's geoip6 table pass: $($r.Out)"
    $r = Get-Pd6 @($row, "# seen from $a6") 'geoip6'
    Assert ("$($r.Hit)" -eq '2') "anything else in that file is still read: $($r.Out)"
    $r = Get-Pd6 @($row) 'geoip6.txt'
    Assert ("$($r.Hit)" -eq '1') "and such a row in another file is refused: $($r.Out)"
    }

    # every tracked file (sgc-labs/sgc-shared#153): git quotes and escapes a name with letters outside ASCII in its plain list, so Test-Path never found
    # such a file and it was left out of the check without a word. -Tracked reads the list NUL-separated, checks the whole repository from any of its
    # folders, leaves a submodule pin to its own repository, and stops when a tracked file is not in the working folder.
    if (Enter-Section 'The personal-data check on every tracked file (-Tracked), names outside ASCII included' $onFinished) {
    $pt = Join-Path $tmp 'pd-tracked'
    New-Item -ItemType Directory -Force -Path $pt | Out-Null
    [void](Invoke-G $pt @('init', '-q', '-b', 'main'))
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.autocrlf', 'false'))) { [void](Invoke-G $pt @('config', $kv[0], $kv[1])) }
    $accDir = 'caf' + [char]0xE9 + ' folder'                      # "cafe folder" with an accented e, and a space
    $accName = 'notes-' + [char]0xFC + [char]0xF1 + '.txt'           # "notes-un.txt" with u-umlaut and n-tilde
    New-Item -ItemType Directory -Force -Path (Join-Path $pt $accDir) | Out-Null
    [IO.File]::WriteAllText((Join-Path $pt 'plain.txt'), "nothing personal here`n")
    [IO.File]::WriteAllText((Join-Path $pt $accName), "nothing personal here either`n")
    [IO.File]::WriteAllText((Join-Path (Join-Path $pt $accDir) 'inner.txt'), "still nothing`n")
    [void](Invoke-G $pt @('add', '-A'))
    # a submodule pin with no folder behind it, as an app's lib/sgc-shared is before its submodule is fetched
    [void](Invoke-G $pt @('update-index', '--add', '--cacheinfo', '160000,3d6ead9b252b109c7c5fe51230f8d663f55616ef,lib/pin'))
    [void](Invoke-G $pt @('commit', '-q', '-m', 'files with names outside ASCII'))
    $plainList = @(& git -C $pt -c core.quotepath=true ls-files | ForEach-Object { [string]$_ } | Where-Object { Test-Path -LiteralPath (Join-Path $pt $_) -PathType Leaf -ErrorAction SilentlyContinue })
    Assert ($plainList.Count -eq 1 -and $plainList[0] -eq 'plain.txt') "git's plain list, as the check read it before, loses both files with names outside ASCII (it found: $($plainList -join ', '))"
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 0 -and $r.Out -match '3 file\(s\) clean\.') "-Tracked reads all three tracked files and leaves the submodule pin to its own repository: $($r.Out)"
    [IO.File]::WriteAllText((Join-Path $pt $accName), "first line`nan address $found here`n")
    [void](Invoke-G $pt @('commit', '-q', '-a', '-m', 'a hit in the file with the accented name'))
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 1 -and $r.Out -match 'notes-.{1,8}\.txt:2: public IPv4' -and -not $r.Out.Contains($found)) "a hit in a file whose name is outside ASCII stops it, named by file, line and rule, without the match: $($r.Out)"
    Push-Location -LiteralPath (Join-Path $pt $accDir)
    try { $r = Invoke-Pd @('-Tracked', '-GenericOnly') } finally { Pop-Location }
    Assert ($r.Code -eq 1 -and $r.Out -match 'notes-.{1,8}\.txt:2: public IPv4') "started in a folder of the repository with no -Repo, it still checks the whole repository: $($r.Out)"
    [IO.File]::WriteAllText((Join-Path $pt $accName), "nothing personal here either`n")
    [void](Invoke-G $pt @('commit', '-q', '-a', '-m', 'clean again'))
    Remove-Item -LiteralPath (Join-Path (Join-Path $pt $accDir) 'inner.txt') -Force
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 1 -and $r.Out -match 'not in the working folder' -and $r.Out -match 'inner\.txt') "a tracked file missing from the working folder stops it, and is named: $($r.Out)"
    [void](Invoke-G $pt @('checkout', '--', '.'))
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 0) "and with the file back it passes again: $($r.Out)"
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt, '-Path', $pdClean)
    Assert ($r.Code -eq 1 -and $r.Out -match 'only one of -Staged, -Tracked and -Path') "-Tracked with -Path is refused, so neither list is silently dropped: $($r.Out)"
    Push-Location -LiteralPath $pt
    try { $r = Invoke-Pd @('-Tracked', '-Staged', '-GenericOnly') } finally { Pop-Location }
    Assert ($r.Code -eq 1 -and $r.Out -match 'only one of') "-Tracked with -Staged is refused: $($r.Out)"
    $r = Invoke-Pd @('-Path', $pdClean, '-Repo', $pt, '-GenericOnly')
    Assert ($r.Code -eq 1 -and $r.Out -match '-Repo goes only with -Tracked') "-Repo without -Tracked is refused: $($r.Out)"
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pdHome)
    Assert ($r.Code -eq 1 -and $r.Out -match 'could not read') "a folder outside any repository stops it: $($r.Out)"
    New-Item -ItemType Directory -Force -Path (Join-Path $tmp 'pd-none') | Out-Null
    [void](Invoke-G (Join-Path $tmp 'pd-none') @('init', '-q'))
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', (Join-Path $tmp 'pd-none'))
    Assert ($r.Code -eq 1 -and $r.Out -match 'listed no tracked file') "a repository with no tracked file stops it: $($r.Out)"
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', (Join-Path $tmp 'no-such-folder'))
    Assert ($r.Code -eq 1 -and $r.Out -match 'was not found') "a folder that is not there stops it: $($r.Out)"
    # a relative -Repo is taken from where PowerShell is, not from the process's folder, which Set-Location leaves behind
    [IO.File]::WriteAllText((Join-Path $pt $accName), "first line`nan address $found here`n")
    [void](Invoke-G $pt @('commit', '-q', '-a', '-m', 'the hit again'))
    $r = & { $o = @(& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -Command "Set-Location -LiteralPath '$tmp'; & '$pdCheck' -Tracked -GenericOnly -Repo pd-tracked; exit `$LASTEXITCODE" 2>&1 | ForEach-Object { [string]$_ }); [pscustomobject]@{ Code = $LASTEXITCODE; Out = $o -join ' ' } }
    Assert ($r.Code -eq 1 -and $r.Out -match 'notes-.{1,8}\.txt:2: public IPv4') "a relative -Repo after Set-Location finds the repository: $($r.Out)"
    # what git holds is what is shared: a hit cleaned up only in the working folder still stops it
    [IO.File]::WriteAllText((Join-Path $pt $accName), "nothing personal here either`n")
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 1 -and $r.Out -match 'notes-.{1,8}\.txt:2: public IPv4') "the index is read, not the working copy: $($r.Out)"
    [void](Invoke-G $pt @('commit', '-q', '-a', '-m', 'clean in git too'))
    # and an edit not staged yet stops it too
    [IO.File]::WriteAllText((Join-Path $pt 'plain.txt'), "an address $found here`n")
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 1 -and $r.Out -match 'plain\.txt:1: public IPv4') "an edit not staged is read as well: $($r.Out)"
    [void](Invoke-G $pt @('checkout', '--', 'plain.txt'))
    # nor is a file git was only told of (add -N), whose copy in the index is empty
    [IO.File]::WriteAllText((Join-Path $pt 'told.txt'), "an address $found here`n")
    [void](Invoke-G $pt @('add', '-N', 'told.txt'))
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 1 -and $r.Out -match 'told\.txt:1: public IPv4') "a file added with -N is read too: $($r.Out)"
    [void](Invoke-G $pt @('rm', '-q', '-f', '--', 'told.txt'))
    # a console set to UTF-8 (Windows PowerShell then starts what it writes to git with a byte-order mark)
    $r = & { $o = @(& cmd /c "chcp 65001 >nul & powershell -NoProfile -ExecutionPolicy Bypass -File `"$pdCheck`" -Tracked -GenericOnly -Repo `"$pt`" & call exit %^errorlevel%" 2>&1 | ForEach-Object { [string]$_ }); [pscustomobject]@{ Code = $LASTEXITCODE; Out = $o -join ' ' } }
    Assert ($r.Code -eq 0 -and $r.Out -match 'file\(s\) clean') "it reads git's answers in a UTF-8 console: $($r.Out)"
    # a name is content too, and one that hits is not printed; a picture's @2x size and a package's @1.2.3 version are not addresses
    foreach ($n in ('logo' + '@2x.png'), ('logo' + '@1.5x.dark.png'), ('react' + '@18.2.0.patch')) { [IO.File]::WriteAllText((Join-Path $pt $n), 'picture') }
    [void](Invoke-G $pt @('add', '-A')); [void](Invoke-G $pt @('commit', '-q', '-m', 'a picture'))
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 0) "a picture named for its size passes: $($r.Out)"
    [IO.File]::WriteAllText((Join-Path $pt ('mail someone' + '@example.com.txt')), "nothing`n"); [void](Invoke-G $pt @('add', '-A'))
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 1 -and $r.Out -match 'the name: e-mail address' -and $r.Out -notmatch 'someone') "a file named after an address is stopped: $($r.Out)"
    [void](Invoke-G $pt @('rm', '-q', '-f', '--', ('mail someone' + '@example.com.txt')))
    # nor does a size or a version before the domain, or an address after the @, hide one
    foreach ($n in ('log root' + "@$found.txt"), ('someone' + '@2x.example.com.txt'), ('someone' + '@1.2.3.example.com.txt')) {
        [IO.File]::WriteAllText((Join-Path $pt $n), "nothing`n"); [void](Invoke-G $pt @('add', '-A'))
        $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
        Assert ($r.Code -eq 1 -and $r.Out -match 'the name: ' -and -not $r.Out.Contains($n)) "a name that only looks like a size or a version is stopped: $($r.Out)"
        [void](Invoke-G $pt @('rm', '-q', '-f', '--', $n))
    }
    [IO.File]::WriteAllText((Join-Path $pt "relay $found log.txt"), "nothing`n")
    [void](Invoke-G $pt @('add', '-A'))
    foreach ($how in @('-Tracked', '-Staged')) {
        Push-Location -LiteralPath $pt
        try { $r = Invoke-Pd @($how, '-GenericOnly') } finally { Pop-Location }
        # in git's own order; of the staged ones it is the first
        $at = if ($how -eq '-Staged') { 1 } else { 1 + [Array]::IndexOf([string[]]@(& git -C $pt -c core.quotepath=true ls-files), "relay $found log.txt") }
        Assert ($r.Code -eq 1 -and $at -gt 0 -and $r.Out -match "file $at of git's list \(its name is not shown\): the name: public IPv4" -and -not $r.Out.Contains($found)) "$how stops a file whose name holds an address, without showing it: $($r.Out)"
    }
    Remove-Item -LiteralPath (Join-Path $pt "relay $found log.txt") -Force
    $r = Invoke-Pd @('-Tracked', '-GenericOnly', '-Repo', $pt)
    Assert ($r.Code -eq 1 -and $r.Out -match 'not in the working folder' -and $r.Out -match 'name is not shown' -and -not $r.Out.Contains($found)) "nor is it shown when the file is missing: $($r.Out)"
    [void](Invoke-G $pt @('rm', '-q', '-f', '--', "relay $found log.txt"))
    # the full check's own step (Invoke-CheckUnit 'pd'), with the real check in the repository it looks at: names outside ASCII, with a space and with a
    # quote are read, a hit in either fails the step, and a tracked file that is not there stops it
    $quoted = "it's a name.txt"
    New-Item -ItemType Directory -Force -Path (Join-Path $pt 'tools') | Out-Null
    Copy-Item -LiteralPath $pdCheck -Destination (Join-Path $pt 'tools\Test-PersonalData.ps1')
    [IO.File]::WriteAllText((Join-Path $pt $quoted), "nothing`n")
    $stepRun = Join-Path $tmp 'pd-step.ps1'
    $steps = @((Join-Path $root 'tests\Sgc-CheckSteps.ps1'), (Join-Path $root 'lib\sgc-shared\tests\Sgc-CheckSteps.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    [IO.File]::WriteAllText($stepRun, "`$ErrorActionPreference = 'Stop'`r`n. '$steps'`r`n[void](Invoke-CheckUnit 'pd' '$(Join-Path $tmp 'pd-step')' '$pt' '' '' `$false `$false)`r`nGet-Content -LiteralPath '$(Join-Path $tmp 'pd-step\result.txt')'`r`n")
    $pdStep = { [void](Invoke-G $pt @('add', '-A')); if ($args[0]) { Remove-Item -LiteralPath (Join-Path $pt $args[0]) -Force }
        @(& (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') -NoProfile -ExecutionPolicy Bypass -File $stepRun 2>&1 | ForEach-Object { [string]$_ }) -join ' ' }
    $o = & $pdStep
    Assert ($o -match 'PASS' -and $o -notmatch 'FAIL') "the full check's step passes on clean files with such names: $o"
    foreach ($n in $accName, $quoted) {
        [IO.File]::WriteAllText((Join-Path $pt $n), "an address $found here`n")
        $o = & $pdStep
        Assert ($o -match 'FAIL' -and $o -match ':1: public IPv4' -and -not $o.Contains($found)) "a hit in a file named with $(if ($n -eq $quoted) { 'a space and a quote' } else { 'letters outside ASCII' }) fails the step: $o"
        [IO.File]::WriteAllText((Join-Path $pt $n), "nothing`n")
    }
    $o = & $pdStep $quoted
    Assert ($o -match 'FAIL' -and $o -match 'not in the working folder') "a tracked file missing from the working folder fails the step: $o"
    $buildYml = Join-Path $root '.github\workflows\build.yml'
    if (Test-Path -LiteralPath $buildYml) {
        $yml = [IO.File]::ReadAllText($buildYml)
        Assert ($yml -match 'Test-PersonalData\.ps1 -GenericOnly -Tracked' -and $yml -notmatch 'git ls-files \|') 'GitHub''s Build lists the tracked files with -Tracked, not with git''s plain list'
    }
    }

    if (Enter-Section 'Open issues put on the roadmap board after a push (tools\Add-IssuesToBoard.ps1), with a stand-in gh' $onFinished) {
    $boardScript = @((Join-Path $root 'tools\Add-IssuesToBoard.ps1'), (Join-Path $root 'lib\sgc-shared\tools\Add-IssuesToBoard.ps1')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    $ghDir = Join-Path $tmp 'stand-in-gh'
    $bd = Join-Path $tmp 'bd'
    New-Item -ItemType Directory -Force -Path $ghDir, $bd | Out-Null
    $issues = 'https://github.com/sgc-labs/stand-in/issues/'
    # issues 1 and 2 are open, only 1 is on the board; STANDIN_FAIL makes reading the board fail; each item-add is written to added.txt
    [IO.File]::WriteAllText((Join-Path $ghDir 'gh.cmd'), (@(
        '@echo off',
        "if `"%1`"==`"issue`" (echo ${issues}1& echo ${issues}2& exit /b 0)",
        'if "%1"=="project" if "%2"=="item-list" (if defined STANDIN_FAIL exit /b 1)',
        "if `"%1`"==`"project`" if `"%2`"==`"item-list`" (echo ${issues}1& exit /b 0)",
        'if "%1"=="project" if "%2"=="item-add" (echo %*>>"%~dp0added.txt"& exit /b 0)',
        'exit /b 1') -join "`r`n") + "`r`n")
    [void](Invoke-G $bd @('init', '-q', '-b', 'main'))
    [void](Invoke-G $bd @('remote', 'add', 'origin', 'https://github.com/sgc-labs/stand-in.git'))
    $added = Join-Path $ghDir 'added.txt'
    $pathBefore = $env:PATH
    $env:PATH = $ghDir + ';' + $env:PATH
    try {
        function Invoke-Board([string]$dir, [string[]]$more) {
            $o = @(& $powershell -NoProfile -ExecutionPolicy Bypass -File $boardScript -Repo $dir @more 2>&1 | ForEach-Object { [string]$_ })
            $script:BoardCode = $LASTEXITCODE
            return ($o -join ' ')
        }
        $said = Invoke-Board $bd @('-WhatIf')
        Assert ($said -match 'not on the roadmap board: #2 ' -and -not (Test-Path -LiteralPath $added)) "-WhatIf names the open issue missing from the board and adds nothing: $said"
        $said = Invoke-Board $bd @()
        $calls = @(if (Test-Path -LiteralPath $added) { Get-Content -LiteralPath $added })
        Assert ($said -match 'added to the roadmap board: #2 ' -and $calls.Count -eq 1 -and $calls[0] -match ([regex]::Escape("item-add 1 --owner sgc-labs --url ${issues}2"))) "the missing issue, and only it, is added to board 1: $said"
        $env:STANDIN_FAIL = '1'
        $said = Invoke-Board $bd @()
        Assert ($script:BoardCode -eq 0 -and $said -match 'was not updated: could not read the roadmap board') "a board that cannot be read is said, and the script still exits 0 so it never fails a push: $said"
        Remove-Item Env:\STANDIN_FAIL
        $said = Invoke-Board $fw @()
        Assert ($script:BoardCode -eq 0 -and $said -match 'was not updated: .*not on GitHub') "a repository whose origin is not on GitHub is said, exit 0: $said"
    } finally {
        $env:PATH = $pathBefore
        Remove-Item Env:\STANDIN_FAIL -ErrorAction SilentlyContinue
    }
    }

    if (Enter-Section 'The pre-release gate (tools\Test-ReleaseGate.ps1)') {
    $g = Join-Path $tmp 'gate'
    New-Item -ItemType Directory -Force -Path (Join-Path $g 'docs\audit') | Out-Null
    [void](Invoke-G $g @('init', '-q', '-b', 'main'))
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('tag.gpgsign', 'false'), @('core.hooksPath', '.git/no-hooks'), @('core.autocrlf', 'false'))) { [void](Invoke-G $g @('config', $kv[0], $kv[1])) }
    $props = Join-Path $g 'Directory.Build.props'
    [IO.File]::WriteAllText($props, (& $propsText '0.9.0'))
    [IO.File]::WriteAllText((Join-Path $g 'docs\audit\release-gate.json'), '{ "versionFiles": ["Directory.Build.props"], "versionLine": "<Version(Prefix|Suffix)?>", "installer": true }')
    [IO.File]::WriteAllText((Join-Path $g '.gitignore'), "/docs/audit/reports/`n/*.msi`n")
    [IO.File]::WriteAllText((Join-Path $g 'docs\audit\lifecycle.json'), (New-LifecycleTestConfigText -Vms @('VM11', 'VM10')))
    [void](Invoke-G $g @('add', '-A')); [void](Invoke-G $g @('commit', '-q', '-m', 'feat: the app'))
    $g1 = @(Invoke-G $g @('rev-parse', 'HEAD'))[0].Trim()
    function Invoke-ReleaseGate([string[]]$a) {
        $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File $gateSrc -Repo $g @a 2>&1 | ForEach-Object { [string]$_ })
        [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') }
    }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') 'with no release audit the gate refuses'
    # a FAIL report as Invoke-AgyAudit.ps1 writes it: the runner's header, then agy's verdict and findings by severity
    $failReport = Join-Path $g 'docs\audit\reports\a-fail.md'
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $failReport) | Out-Null
    [IO.File]::WriteAllText($failReport, "# Audit of gate, 1 Jan 2026 00:00`n`n- Tool: agy`n- Folders:`n- gate at commit $($g1.Substring(0, 9)) (committed files only), in the folder gate`n`n---`n``FAIL```n`n## BLOCKER`n`n### 1. The window clips`n- **Category:** Visual Craft`n`n## MAJOR`n`n### 2. The wording is wrong`n- **Category:** Wording`n`n## MINOR`n`nNo findings`n")
    $failHash = (Get-FileHash -LiteralPath $failReport -Algorithm SHA256).Hash.ToLowerInvariant()
    Save-GateRecord $g 'a-fail' @{ kind = 'audit'; mode = 'baseline'; repo = 'gate'; commit = $g1; release = $true; clean = $true; verdict = 'FAIL'; reportSha256 = $failHash }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'says FAIL') 'an audit that says FAIL refuses'
    $failApproval = Join-Path $g 'docs\audit\reports\a-fail.approved.md'
    [IO.File]::WriteAllText($failApproval, "The Product Owner signed off the disputed finding.`n")
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'BLOCKER 1 \(The window clips\)' -and $r.Out -match 'MAJOR 2 \(The wording is wrong\)' -and $r.Out -match "Report SHA-256: $failHash" -and $r.Out -match 'Signed off: MAJOR <number>') "a sign-off in words alone covers no finding: it refuses, lists the findings not signed off and shows the form: $($r.Out)"
    [IO.File]::WriteAllText($failApproval, "The Product Owner accepts the wording.`n`nReport SHA-256: $failHash`nSigned off: MAJOR 2`n")
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'Not signed off: BLOCKER 1 \(The window clips\)\.' -and $r.Out -notmatch 'Not signed off:[^.]*MAJOR 2') "a sign-off that names some findings covers only those: $($r.Out)"
    [IO.File]::WriteAllText($failApproval, "The Product Owner accepts both.`n`nReport SHA-256: $failHash`nSigned off: BLOCKER 1`nSigned off: MAJOR 2`n")
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 0 -and $r.Out -match 'signed off' -and $r.Out -match 'BLOCKER 1, MAJOR 2') "with the Product Owner's sign-off naming every BLOCKER and MAJOR it passes, and says so: $($r.Out)"
    $att = Join-Path $tmp 'gate-att.json'
    $r = Invoke-ReleaseGate @('-Stage', 'Bump', '-AttestationFile', $att)
    Assert ($r.Code -eq 0 -and (Get-Content -LiteralPath $att -Raw) -match '"verdict":"SIGNED-OFF"') 'a signed-off audit is attested as SIGNED-OFF'
    [IO.File]::AppendAllText($failReport, "`nedited`n")
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'changed since its record') "a report edited after its record was written refuses: $($r.Out)"
    Remove-GateRecord $g 'a-fail'   # each case alone: an earlier audit of the same commit stands against a newer one (below)
    Save-GateRecord $g 'b-minor' @{ kind = 'audit'; mode = 'baseline'; commit = $g1; release = $true; clean = $true; verdict = 'PASS WITH MINOR FIXES' }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'PASS WITH MINOR FIXES') 'the newest audit decides: PASS WITH MINOR FIXES without a sign-off refuses'
    Remove-GateRecord $g 'b-minor'
    Save-GateRecord $g 'c-dirty' @{ kind = 'audit'; mode = 'baseline'; commit = $g1; release = $true; clean = $false; verdict = 'PASS' }
    Save-GateRecord $g 'c-plain' @{ kind = 'audit'; mode = 'baseline'; commit = $g1; release = $false; clean = $true; verdict = 'PASS' }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1) 'an audit of a dirty tree, or one that was not a release audit, does not count'
    Remove-GateRecord $g 'c-dirty', 'c-plain'
    # a PASS is read too: one that lists a BLOCKER or MAJOR needs the same sign-off, naming it
    $majorHash = Save-GateReport $g 'd-major' $g1 "PASS`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n### 1. The dialog clips`n- **Category:** Visual Craft`n`n## MINOR`n`nNo findings`n"
    Save-GateRecord $g 'd-major' @{ kind = 'audit'; mode = 'baseline'; repo = 'gate'; commit = $g1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $majorHash }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'says PASS' -and $r.Out -match 'Not signed off: MAJOR 1 \(The dialog clips\)') "a PASS that lists a MAJOR refuses without a sign-off naming it: $($r.Out)"
    [IO.File]::WriteAllText((Join-Path $g 'docs\audit\reports\d-major.approved.md'), "The Product Owner accepts the clipping for now.`n`nReport SHA-256: $majorHash`nSigned off: MAJOR 1`n")
    $r = Invoke-ReleaseGate @('-Stage', 'Bump', '-AttestationFile', $att)
    Assert ($r.Code -eq 0 -and $r.Out -match 'd-major\.md says PASS, signed off' -and (Get-Content -LiteralPath $att -Raw) -match '"verdict":"SIGNED-OFF"') "a PASS whose MAJOR is signed off by name passes, and is attested as SIGNED-OFF, not PASS: $($r.Out)"
    [void](Save-GateReport $g 'd-nohash' $g1)
    Save-GateRecord $g 'd-nohash' @{ kind = 'audit'; mode = 'baseline'; repo = 'gate'; commit = $g1; release = $true; clean = $true; verdict = 'PASS' }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'cannot be taken as a pass' -and $r.Out -match 'no reportSha256') "a clean PASS whose record has no reportSha256 refuses: $($r.Out)"
    Remove-GateRecord $g 'd-nohash', 'd-major'
    $openHash = Save-GateReport $g 'd-open' $g1 "PASS`n`n## BLOCKER`n`nNo findings`n`n``````text`n## MAJOR`n### 1. Hidden`n"
    Save-GateRecord $g 'd-open' @{ kind = 'audit'; mode = 'baseline'; repo = 'gate'; commit = $g1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $openHash }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'cannot be read with certainty' -and $r.Out -match 'ends inside a code block') "a PASS whose report cannot be read with certainty refuses: $($r.Out)"
    $passHash = Save-GateReport $g 'd-pass' $g1
    Save-GateRecord $g 'd-pass' @{ kind = 'audit'; mode = 'baseline'; repo = 'gate'; commit = $g1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $passHash }
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'does not stand alone' -and $r.Out -match 'd-open\.md, cannot be read with certainty' -and $r.Out -match 'at a later commit') "a clean PASS does not stand while another audit of the same commit cannot be read: $($r.Out)"
    $r = Invoke-ReleaseGate @('-Stage', 'Build')
    Assert ($r.Code -eq 0) "and the notes of a release already out can still be edited: $($r.Out)"
    Remove-GateRecord $g 'd-open'
    $r = Invoke-ReleaseGate @('-Stage', 'Bump', '-AttestationFile', $att)
    Assert ($r.Code -eq 0 -and $r.Out -match 'd-pass\.md says PASS and lists no BLOCKER or MAJOR' -and (Get-Content -LiteralPath $att -Raw) -match '"verdict":"PASS"') "a newer clean PASS passes the bump stage with no sign-off, and is attested as PASS: $($r.Out)"
    [IO.File]::AppendAllText((Join-Path $g 'docs\audit\reports\d-pass.md'), "`n## MAJOR`n`n### 1. Added later`n")
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'changed since its record') "a clean PASS report edited after its record was written refuses: $($r.Out)"
    [IO.File]::WriteAllText((Join-Path $g 'docs\audit\reports\d-pass.md'), ([IO.File]::ReadAllText((Join-Path $g 'docs\audit\reports\d-pass.md')) -replace "`n## MAJOR`n`n### 1\. Added later`n$", ''))
    $r = Invoke-ReleaseGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 0) "and passes again once the report is as recorded: $($r.Out)"

    # the bump itself, and the commit hook that watches for one (run as git runs it: from the top of the work tree)
    function Invoke-StagedGate { Push-Location -LiteralPath $g; try { Invoke-ReleaseGate @('-StagedBump') } finally { Pop-Location } }
    [IO.File]::WriteAllText((Join-Path $g 'notes.txt'), "not a version`n"); [void](Invoke-G $g @('add', 'notes.txt'))
    $r = Invoke-StagedGate
    Assert ($r.Code -eq 0 -and $r.Out -notmatch 'Release gate') 'a staged change with no version line passes the commit hook at once'
    [void](Invoke-G $g @('reset', '-q')); Remove-Item -LiteralPath (Join-Path $g 'notes.txt')
    [IO.File]::WriteAllText($props, (& $propsText '0.9.1')); [void](Invoke-G $g @('add', 'Directory.Build.props'))
    $r = Invoke-StagedGate
    Assert ($r.Code -eq 0 -and $r.Out -match 'PASS') "a staged version bump on an audited HEAD passes: $($r.Out)"
    [void](Invoke-G $g @('commit', '-q', '-m', 'chore: 0.9.1'))
    $g2 = @(Invoke-G $g @('rev-parse', 'HEAD'))[0].Trim()
    $r = Invoke-ReleaseGate @('-Stage', 'Bump', '-Commit', $g2)
    Assert ($r.Code -eq 0) 'the audit of the commit before a version-only bump covers the bump commit'
    $r = Invoke-ReleaseGate @('-Stage', 'Release', '-Commit', $g2)
    Assert ($r.Code -eq 1 -and $r.Out -match 'No installer test record') 'a release of an app with an installer needs the installer test record'
    $msi = Join-Path $g 'app.msi'; [IO.File]::WriteAllText($msi, 'the tested installer')
    $other = Join-Path $g 'other.msi'; [IO.File]::WriteAllText($other, 'an installer nobody tested')
    $sha = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash
    Save-LifecycleRecord $g 'e-life' $g2 $msi
    $r = Invoke-ReleaseGate @('-Stage', 'Release', '-Commit', $g2, '-Installer', $msi)
    Assert ($r.Code -eq 0 -and $r.Out -match 'exact files') "with the installer test passed, the tested installer may be released: $($r.Out)"
    $r = Invoke-ReleaseGate @('-Stage', 'Release', '-Commit', $g2, '-Installer', "$msi;$other")
    Assert ($r.Code -eq 1 -and $r.Out -match 'other\.msi is not the installer that was tested') 'an installer that was not tested is refused'
    # PowerShell 7's module folders inherited through git's hook: a stand-in for its Utility module, first in the list, which
    # like the real one names these cmdlets and can be loaded only by PowerShell 7
    $coreOnly = Join-Path $tmp 'core-modules\Microsoft.PowerShell.Utility'
    New-Item -ItemType Directory -Force -Path $coreOnly | Out-Null
    [IO.File]::WriteAllText((Join-Path $coreOnly 'Microsoft.PowerShell.Utility.psd1'), "@{ GUID = '1da87e53-152b-403e-98dc-74d7b4d63d59'; ModuleVersion = '7.0'; CompatiblePSEditions = @('Core'); PowerShellVersion = '3.0'; CmdletsToExport = @('ConvertFrom-Json', 'ConvertTo-Json', 'Get-FileHash') }")
    $modulesBefore = $env:PSModulePath
    try {
        $env:PSModulePath = "$(Join-Path $tmp 'core-modules');$modulesBefore"
        $r = Invoke-ReleaseGate @('-Stage', 'Release', '-Commit', $g2, '-Installer', $msi)
        Assert ($r.Code -eq 0 -and $r.Out -match 'exact files') "with PowerShell 7's module folders first, the gate still hashes and passes the tested installer: $($r.Out)"
        $r = Invoke-ReleaseGate @('-Stage', 'Release', '-Commit', $g2, '-Installer', $other)
        Assert ($r.Code -eq 1 -and $r.Out -match 'other\.msi is not the installer that was tested') "and still refuses one that was not tested, for that reason: $($r.Out)"
    } finally { $env:PSModulePath = $modulesBefore }
    Save-GateRecord $g 'e-hand' @{ kind = 'lifecycle'; tool = 'Invoke-InstallerLifecycle'; commit = $g2; verdict = 'PASS'; install = 'pass'; repair = 'pass'; upgrade = 'pass'; uninstall = 'pass'; evidence = 'e-life-lifecycle'; installers = @(@{ name = 'app.msi'; sha256 = $sha }) }
    $r = Invoke-ReleaseGate @('-Stage', 'Release', '-Commit', $g2, '-Installer', $msi)
    Assert ($r.Code -eq 1 -and $r.Out -match 'is not what tools/Invoke-InstallerLifecycle.ps1 wrote') "a record written by hand is refused, even one that names real evidence: $($r.Out)"
    Save-LifecycleRecord $g 'f-life' $g2 $msi @{ '06-remove-window' = 'leftover' }
    $r = Invoke-ReleaseGate @('-Stage', 'Release', '-Commit', $g2)
    Assert ($r.Code -eq 1 -and $r.Out -match 'uninstall fail') 'the newest installer test decides: a failed uninstall refuses'
    [void](Invoke-G $g @('tag', 'v0.9.1', $g2))
    [IO.File]::WriteAllText((Join-Path $g 'code.cs'), "// a real change`n"); [void](Invoke-G $g @('add', 'code.cs')); [void](Invoke-G $g @('commit', '-q', '-m', 'feat: more'))
    $g3 = @(Invoke-G $g @('rev-parse', 'HEAD'))[0].Trim()
    $r = Invoke-ReleaseGate @('-Stage', 'Bump', '-Commit', $g3)
    Assert ($r.Code -eq 1) 'a commit with a change beyond version lines is not covered by the earlier audit'
    [IO.File]::WriteAllText($props, (& $propsText '0.9.2')); [void](Invoke-G $g @('add', 'Directory.Build.props'))
    $r = Invoke-StagedGate
    Assert ($r.Code -eq 1 -and $r.Out -match 'REFUSED') 'a staged version bump on a commit that was not audited is refused'
    [void](Invoke-G $g @('reset', '-q')); [void](Invoke-G $g @('checkout', '-q', '--', 'Directory.Build.props'))
    }

    if (Enter-Section 'The pre-release gate: the rules are the commit''s own') {
    # the rules are the commit's own, the version line is the whole line, and what cannot be read is no version line
    $v = Join-Path $tmp 'rules'
    New-Item -ItemType Directory -Force -Path (Join-Path $v 'docs\audit') | Out-Null
    [void](Invoke-G $v @('init', '-q', '-b', 'main'))
    foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', '.git/no-hooks'), @('core.autocrlf', 'false'))) { [void](Invoke-G $v @('config', $kv[0], $kv[1])) }
    $vProps = Join-Path $v 'Directory.Build.props'; $vRules = Join-Path $v 'docs\audit\release-gate.json'
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent (Split-Path -Parent $gateSrc)) 'docs\audit\release-gate.json') -Destination $vRules   # this library's own rules
    [IO.File]::WriteAllText($vProps, (& $propsText '0.9.0')); [IO.File]::WriteAllText((Join-Path $v '.gitignore'), "/docs/audit/reports/`n"); [IO.File]::WriteAllText((Join-Path $v 'code.cs'), "// code`n")
    [void](Invoke-G $v @('add', '-A')); [void](Invoke-G $v @('commit', '-q', '-m', 'feat: the app'))
    $v1 = @(Invoke-G $v @('rev-parse', 'HEAD'))[0].Trim()
    $vHash = Save-GateReport $v 'audit' $v1
    Save-GateRecord $v 'audit' @{ kind = 'audit'; mode = 'baseline'; commit = $v1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $vHash }
    function Invoke-RulesGate([string[]]$a) {
        $o = @(& $ps51 -NoProfile -ExecutionPolicy Bypass -File $gateSrc -Repo $v @a 2>&1 | ForEach-Object { [string]$_ })
        [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') }
    }
    # one commit on the audited one, put to the gate, then undone
    function Test-CommitOnAudited([scriptblock]$Change) {
        & $Change
        [void](Invoke-G $v @('add', '-A')); [void](Invoke-G $v @('commit', '-q', '-m', 'chore: a change'))
        $r = Invoke-RulesGate @('-Stage', 'Bump')
        [void](Invoke-G $v @('reset', '-q', '--hard', $v1))
        return $r
    }
    $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1-beta.2')) }
    Assert ($r.Code -eq 0) "a bump of the version line alone is covered by the audit before it: $($r.Out)"
    $extra = [ordered]@{
        'another element on the version line' = (& $propsText '0.9.1</VersionPrefix><Company>Other</Company><VersionPrefix>0.9.1')
        'an element before it on the line'    = (& $propsText '0.9.1').Replace('    <VersionPrefix>', '    <NoWarn>all</NoWarn><VersionPrefix>')
        'a comment after it on the line'      = (& $propsText '0.9.1').Replace('</VersionPrefix>', '</VersionPrefix><!-- x -->')
        'a property function as the version'  = (& $propsText '$([System.IO.File]::ReadAllText(a))')
        'a line hidden by a lone return'      = (& $propsText '0.9.1').Replace('</VersionPrefix>', "</VersionPrefix>`r<Company>Other</Company>")
        'a return, then a backslash'          = (& $propsText '0.9.1').Replace('</VersionPrefix>', "</VersionPrefix>`r\ <Company>Other</Company>")
        'a return, then a hunk mark'          = (& $propsText '0.9.1').Replace('</VersionPrefix>', "</VersionPrefix>`r@@ <Company>Other</Company>")
        'a return, then a diff header'        = (& $propsText '0.9.1').Replace('</VersionPrefix>', "</VersionPrefix>`rdiff --git <Company>Other</Company>")
        'another line of the file'            = (& $propsText '0.9.1').Replace('>Test<', '>Other<')
    }
    foreach ($k in $extra.Keys) {
        $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, $extra[$k]) }
        Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "a bump with more than the version line is not covered: $k"
        [IO.File]::WriteAllText($vProps, $extra[$k]); [void](Invoke-G $v @('add', '-A'))
        Remove-Item -LiteralPath (Join-Path $v 'docs\audit\reports\audit.json')
        $r = Invoke-RulesGate @('-StagedBump')
        Save-GateRecord $v 'audit' @{ kind = 'audit'; mode = 'baseline'; commit = $v1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $vHash }
        [void](Invoke-G $v @('reset', '-q', '--hard', $v1))
        Assert ($r.Code -eq 1 -and $r.Out -match 'REFUSED') "and the commit hook still sees it as a bump: $k"
    }
    # a version file git's output names in letters this PC reads otherwise: it cannot be opened by that name, so it is not covered
    $odd = 'Versi' + [char]0xF3 + 'n.props'; $oddConfig = Join-Path $v 'docs\audit\release-gate.json'
    $c = [IO.File]::ReadAllText($oddConfig) | ConvertFrom-Json; $c.versionFiles = @($c.versionFiles) + $odd
    [IO.File]::WriteAllText($oddConfig, ($c | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
    [IO.File]::WriteAllText((Join-Path $v $odd), (& $propsText '0.9.0'))
    [void](Invoke-G $v @('add', '-A')); [void](Invoke-G $v @('commit', '-q', '-m', 'chore: another version file'))
    $vOdd = [string](@(Invoke-G $v @('rev-parse', 'HEAD'))[0]).Trim()
    Save-GateRecord $v 'odd' @{ kind = 'audit'; mode = 'baseline'; commit = $vOdd; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $vHash }
    [IO.File]::WriteAllText((Join-Path $v $odd), (& $propsText '0.9.1').Replace('</VersionPrefix>', "</VersionPrefix>`r\ <Company>Other</Company>"))
    [void](Invoke-G $v @('add', '-A')); [void](Invoke-G $v @('commit', '-q', '-m', 'chore: a hidden change'))
    # the console's own code page, as on a PC nobody has set to UTF-8, and then the one it had
    $page = [regex]::Match([string](& cmd /c chcp), '[0-9]+').Value
    [void](& cmd /c 'chcp 850')
    try { $r = Invoke-RulesGate @('-Stage', 'Bump') } finally { if ($page) { [void](& cmd /c "chcp $page") } }
    Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "a hidden line in a version file with an accent in its name is not covered: $($r.Out)"
    [void](Invoke-G $v @('reset', '-q', '--hard', $v1)); Remove-GateRecord $v 'odd'
    $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1') + [char]0) }
    Assert ($r.Code -eq 1) 'a version file that git takes for binary is not covered'
    $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1').Replace('>Test<', '>Other<')); [IO.File]::WriteAllText((Join-Path $v '.git\info\attributes'), "*.props -diff`n") }
    Assert ($r.Code -eq 1) 'nor is one an attribute hides from the diff'
    [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1').Replace('>Test<', '>Other<')); [void](Invoke-G $v @('add', '-A'))
    Remove-Item -LiteralPath (Join-Path $v 'docs\audit\reports\audit.json')
    $r = Invoke-RulesGate @('-StagedBump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'REFUSED') "and the commit hook takes a hidden change of a version file for a bump: $($r.Out)"
    Remove-Item -LiteralPath (Join-Path $v '.git\info\attributes'); [void](Invoke-G $v @('reset', '-q', '--hard', $v1))
    Save-GateRecord $v 'audit' @{ kind = 'audit'; mode = 'baseline'; commit = $v1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $vHash }
    # the user's own git settings do not change what is read, and a diff git cannot make is not an empty one
    foreach ($setting in @('diff.noprefix', 'diff.mnemonicPrefix')) {
        [void](Invoke-G $v @('config', $setting, 'true'))
        $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1')) }
        Assert ($r.Code -eq 0) "with $setting, a version-only bump is still covered: $($r.Out)"
        $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1').Replace('>Test<', '>Other<')) }
        Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "with $setting, a bump with more is still not covered: $($r.Out)"
        Remove-Item -LiteralPath (Join-Path $v 'docs\audit\reports\audit.json')
        [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1')); [void](Invoke-G $v @('add', '-A'))
        $r = Invoke-RulesGate @('-StagedBump')
        [void](Invoke-G $v @('config', '--unset', $setting)); [void](Invoke-G $v @('reset', '-q', '--hard', $v1))
        Save-GateRecord $v 'audit' @{ kind = 'audit'; mode = 'baseline'; commit = $v1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $vHash }
        Assert ($r.Code -eq 1 -and $r.Out -match 'REFUSED') "with $setting, the commit hook still sees a bump: $($r.Out)"
    }
    # a submodule moved or added is a change, though the settings tell git to leave submodules out of a diff
    [void](Invoke-G $v @('config', 'diff.ignoreSubmodules', 'all'))
    $r = Test-CommitOnAudited { New-Item -ItemType Directory -Force -Path (Join-Path $v 'lib\s') | Out-Null; [void](Invoke-G $v @('update-index', '--add', '--cacheinfo', "160000,$v1,lib/s")) }
    [void](Invoke-G $v @('config', '--unset', 'diff.ignoreSubmodules'))
    Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "a change of a submodule is not covered, whatever git's settings leave out: $($r.Out)"
    $vIndex = Join-Path $v '.git\index'; $indexBytes = [IO.File]::ReadAllBytes($vIndex)
    [IO.File]::WriteAllText($vIndex, 'not an index')
    $r = Invoke-RulesGate @('-StagedBump')
    [IO.File]::WriteAllBytes($vIndex, $indexBytes)
    Assert ($r.Code -eq 2 -and $r.Out -match 'could not show the change') "a staged change git cannot show is an error, not a pass: $($r.Out)"
    # a loose versionLine lets nothing but a version through
    $strictRules = [IO.File]::ReadAllText($vRules); $strictHead = $v1
    [IO.File]::WriteAllText($vRules, '{ "versionFiles": ["Directory.Build.props", "VERSION"], "versionLine": "<Version(Prefix|Suffix)?>|[0-9]", "installer": false }')
    [IO.File]::WriteAllText((Join-Path $v 'VERSION'), "0.9.0`n")
    [void](Invoke-G $v @('add', '-A')); [void](Invoke-G $v @('commit', '-q', '-m', 'chore: loose rules'))
    $v1 = @(Invoke-G $v @('rev-parse', 'HEAD'))[0].Trim(); $vHash = Save-GateReport $v 'audit' $v1
    Save-GateRecord $v 'audit' @{ kind = 'audit'; mode = 'baseline'; commit = $v1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $vHash }
    $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1-beta.2+a1')); [IO.File]::WriteAllText((Join-Path $v 'VERSION'), "v0.9.1-beta.2`n") }
    Assert ($r.Code -eq 0) "with a loose versionLine, a bump of the version alone is covered: $($r.Out)"
    $more = [ordered]@{
        'another element on the line'         = '0.9.1</VersionPrefix><Company>Other</Company><VersionPrefix>0.9.1'
        'an element after it'                 = '0.9.1</VersionPrefix><Company>Other</Company><!--'
        'a property function as the version'  = '$([System.IO.File]::ReadAllText(a))'
        'another property as the version'     = '$(Other)'
        'an attribute on the element'         = '0.9.1</VersionPrefix><VersionPrefix Condition="true">0.9.2'
        'one element closed by another'       = '0.9.1</VersionSuffix>'
        'a space inside the version'          = '0.9.1 -beta'
    }
    foreach ($k in $more.Keys) {
        $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vProps, (& $propsText $more[$k])) }
        Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "with a loose versionLine, more than the version is not covered: $k"
    }
    foreach ($bare in '0.9.1 & del x', 'x = 0.9.1', '9', '0.9.1; run()') {
        $r = Test-CommitOnAudited { [IO.File]::WriteAllText((Join-Path $v 'VERSION'), "$bare`n") }
        Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "nor is a bare line that is not only a version: $bare"
    }
    $v1 = $strictHead; [void](Invoke-G $v @('reset', '-q', '--hard', $v1)); $vHash = Save-GateReport $v 'audit' $v1
    Assert ([IO.File]::ReadAllText($vRules) -ceq $strictRules) 'and the strict rules are back for the tests below'
    Save-GateRecord $v 'audit' @{ kind = 'audit'; mode = 'baseline'; commit = $v1; release = $true; clean = $true; verdict = 'PASS'; reportSha256 = $vHash }
    $same = foreach ($f in 'Test-ReleaseGate.ps1', 'Test-AuditAttestation.ps1') { [regex]::Match([IO.File]::ReadAllText((Join-Path (Split-Path -Parent $gateSrc) $f)), '(?m)^\$(?:script:)?onlyVersion = (.+?)\r?$', 'IgnoreCase').Groups[1].Value }
    Assert ($same[0] -and $same[0] -ceq $same[1]) 'the gate and the tag check hold one rule for a line that is only a version'
    # an edit of the rules in the work tree changes nothing; a committed one is not covered by the audit before it
    $wide = '{ "versionFiles": ["Directory.Build.props", "code.cs", "docs/audit/release-gate.json"], "versionLine": ".", "installer": false }'
    [IO.File]::WriteAllText((Join-Path $v 'code.cs'), "// other code`n"); [void](Invoke-G $v @('commit', '-q', '-a', '-m', 'feat: other code'))
    [IO.File]::WriteAllText($vRules, $wide)
    $r = Invoke-RulesGate @('-Stage', 'Bump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "rules widened in the work tree only change nothing: $($r.Out)"
    [void](Invoke-G $v @('reset', '-q', '--hard', $v1))
    $r = Test-CommitOnAudited { [IO.File]::WriteAllText($vRules, $wide) }
    Assert ($r.Code -eq 1 -and $r.Out -match 'No release audit covers') "a commit that changes the rules is not covered, though they name themselves a version file: $($r.Out)"
    Remove-Item -LiteralPath $vRules
    [IO.File]::WriteAllText($vProps, (& $propsText '0.9.1')); [void](Invoke-G $v @('add', 'Directory.Build.props'))
    Remove-Item -LiteralPath (Join-Path $v 'docs\audit\reports\audit.json')
    $r = Invoke-RulesGate @('-StagedBump')
    Assert ($r.Code -eq 1 -and $r.Out -match 'REFUSED') "deleting the rules from the work tree does not switch the commit hook's check off: $($r.Out)"
    }

    if (Enter-Section 'The pre-release gate: the commit hook, run by git') {
    # the commit hook itself, run by git: it puts every commit of a repository with release rules to the gate, so nothing git
    # shows as binary, no encoding and no file missing from the work tree lets a bump past it
    $preCommit = Join-Path $root '.githooks\pre-commit'
    if (Test-Path -LiteralPath $preCommit) {
        $pc = Join-Path $tmp 'precommit'
        New-Item -ItemType Directory -Force -Path (Join-Path $pc 'docs\audit'), (Join-Path $pc 'tools') | Out-Null
        [void](Invoke-G $pc @('init', '-q', '-b', 'main'))
        foreach ($kv in @(@('user.name', 'Test'), @('user.email', 'gate-test'), @('commit.gpgsign', 'false'), @('core.hooksPath', '.git/hooks'), @('core.autocrlf', 'false'))) { [void](Invoke-G $pc @('config', $kv[0], $kv[1])) }
        New-Item -ItemType Directory -Force -Path (Join-Path $pc '.git\hooks') | Out-Null
        Copy-Item -LiteralPath $preCommit -Destination (Join-Path $pc '.git\hooks\pre-commit')
        foreach ($t in @('Test-ReleaseGate.ps1', 'SgcAudit.psm1', 'SgcLifecycle.psm1', 'Test-PersonalData.ps1')) { Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $gateSrc) $t) -Destination (Join-Path $pc "tools\$t") }
        $pcProps = Join-Path $pc 'Directory.Build.props'; $pcWide = Join-Path $pc 'Version.props'; $pcRules = Join-Path $pc 'docs\audit\release-gate.json'
        [IO.File]::WriteAllText($pcRules, '{ "versionFiles": ["Directory.Build.props", "Version.props", "VERSION", "Multi.props"], "versionLine": "^\\s*(<Version(Prefix|Suffix)?>[^<]*</Version(Prefix|Suffix)?>|[0-9]+\\.[0-9]+\\.[0-9]+)\\s*$", "installer": false }')
        $pcMulti = Join-Path $pc 'Multi.props'
        $multiText = { param($v) "<Project>`n  <PropertyGroup>`n    <Version>`n      $v-beta.1`n    </Version>`n  </PropertyGroup>`n</Project>`n" }   # a version element over three lines
        [IO.File]::WriteAllText($pcMulti, (& $multiText '0.9.0'))
        $bom = New-Object Text.UTF8Encoding $true
        [IO.File]::WriteAllText((Join-Path $pc 'VERSION'), "0.9.0`n", $bom)   # a byte order mark before the number
        [IO.File]::WriteAllText($pcProps, (& $propsText '0.9.0'))
        [IO.File]::WriteAllText($pcWide, (& $propsText '0.9.0'), [Text.Encoding]::Unicode)   # UTF-16, as some editors save it
        [IO.File]::WriteAllText((Join-Path $pc 'notes.md'), "notes`n"); [IO.File]::WriteAllText((Join-Path $pc '.gitignore'), "/docs/audit/reports/`n")
        [void](Invoke-G $pc @('add', '-A')); $o = Invoke-G $pc @('commit', '-q', '-m', 'feat: the app')
        $pc1 = @(Invoke-G $pc @('rev-parse', 'HEAD'))[0].Trim()
        Assert ($script:GitCode -eq 0 -and $pc1 -match '^[0-9a-f]{40}$') "the first commit of a repository goes through the commit hook: $($o -join ' ')"
        $attributes = Join-Path $pc '.git\info\attributes'
        # one commit through the hook; $true when git made it. The repository is put back as it was after.
        function Test-HookCommit([scriptblock]$Change) {
            & $Change
            $o = Invoke-G $pc @('commit', '-q', '-m', 'chore: a change')
            $made = (@(Invoke-G $pc @('rev-parse', 'HEAD'))[0].Trim() -ne $pc1)
            [void](Invoke-G $pc @('reset', '-q', '--hard', $pc1))
            Remove-Item -LiteralPath $attributes -ErrorAction SilentlyContinue
            $script:HookOut = $o -join ' '
            return $made
        }
        Assert (Test-HookCommit { [IO.File]::WriteAllText((Join-Path $pc 'notes.md'), "more notes`n"); [void](Invoke-G $pc @('add', '-A')) }) "an ordinary commit goes through: $script:HookOut"
        # on a PC without the private list (sgc-labs/sgc-shared#125) a commit goes through on the generic rules and says so, and a hit is still
        # refused; where git's setting sgc.requirePrivatePatterns is set to anything but false, a missing list refuses every commit. The PC's own
        # git settings are left out (GIT_CONFIG_GLOBAL, GIT_CONFIG_NOSYSTEM), so a maintainer who set it for themselves does not change the answer.
        $pcSaved = $env:APPDATA, $env:GIT_CONFIG_GLOBAL, $env:GIT_CONFIG_NOSYSTEM
        $env:APPDATA = Join-Path $tmp 'pd-none'; New-Item -ItemType Directory -Force -Path $env:APPDATA | Out-Null
        $env:GIT_CONFIG_GLOBAL = Join-Path $tmp 'pd-none\gitconfig'; [IO.File]::WriteAllText($env:GIT_CONFIG_GLOBAL, ''); $env:GIT_CONFIG_NOSYSTEM = '1'
        try {
            $notes = { [IO.File]::WriteAllText((Join-Path $pc 'notes.md'), "more notes`n"); [void](Invoke-G $pc @('add', '-A')) }
            Assert ((Test-HookCommit $notes) -and $script:HookOut -match 'private list was not found') "without the private list, a commit goes through on the generic rules and says so: $script:HookOut"
            $leak = '8.8.' + '4.5'
            Assert ((-not (Test-HookCommit { [IO.File]::WriteAllText((Join-Path $pc 'notes.md'), "an address $leak`n"); [void](Invoke-G $pc @('add', '-A')) })) -and $script:HookOut -match 'notes\.md:1: public IPv4') "without the private list, a generic hit is still refused: $script:HookOut"
            foreach ($v in @('true', 'yes', 'maybe')) {
                [void](Invoke-G $pc @('config', 'sgc.requirePrivatePatterns', $v))
                Assert ((-not (Test-HookCommit $notes)) -and $script:HookOut -match 'is missing, so the check fails') "with sgc.requirePrivatePatterns=$v, a missing private list refuses the commit: $script:HookOut"
            }
            [void](Invoke-G $pc @('config', 'sgc.requirePrivatePatterns', 'false'))
            Assert ((Test-HookCommit $notes) -and $script:HookOut -match 'private list was not found') "with sgc.requirePrivatePatterns=false, it is as if unset: $script:HookOut"
        }
        finally {
            [void](Invoke-G $pc @('config', '--unset', 'sgc.requirePrivatePatterns'))
            $env:APPDATA, $env:GIT_CONFIG_GLOBAL, $env:GIT_CONFIG_NOSYSTEM = $pcSaved
        }
        Assert (-not (Test-HookCommit { [IO.File]::WriteAllText($pcProps, (& $propsText '0.9.1')); [void](Invoke-G $pc @('add', '-A')) })) "a bump of a commit that was not audited is refused: $script:HookOut"
        $hidden = [ordered]@{
            'a version file git is told not to diff'  = { New-Item -ItemType Directory -Force -Path (Split-Path -Parent $attributes) | Out-Null; [IO.File]::WriteAllText($attributes, "*.props -diff`n"); [IO.File]::WriteAllText($pcProps, (& $propsText '0.9.1')); [void](Invoke-G $pc @('add', '-A')) }
            'a version file in UTF-16'                 = { [IO.File]::WriteAllText($pcWide, (& $propsText '0.9.1'), [Text.Encoding]::Unicode); [void](Invoke-G $pc @('add', '-A')) }
            'the rules gone from the work tree'        = { Remove-Item -LiteralPath $pcRules; [IO.File]::WriteAllText($pcProps, (& $propsText '0.9.1')); [void](Invoke-G $pc @('add', 'Directory.Build.props')) }
            'the rules removed in the same commit'     = { [void](Invoke-G $pc @('rm', '-q', 'docs/audit/release-gate.json')); [IO.File]::WriteAllText($pcProps, (& $propsText '0.9.1')); [void](Invoke-G $pc @('add', 'Directory.Build.props')) }
            'a version line without the word version, after a byte order mark' = { [IO.File]::WriteAllText((Join-Path $pc 'VERSION'), "0.9.1`n", $bom); [void](Invoke-G $pc @('add', '-A')) }
            'a UTF-16 version file git is told is text' = { New-Item -ItemType Directory -Force -Path (Split-Path -Parent $attributes) | Out-Null; [IO.File]::WriteAllText($attributes, "*.props diff`n"); [IO.File]::WriteAllText($pcWide, (& $propsText '0.9.1'), [Text.Encoding]::Unicode); [void](Invoke-G $pc @('add', '-A')) }
            'the rules removed on their own'           = { [void](Invoke-G $pc @('rm', '-q', 'docs/audit/release-gate.json')) }
            'a version file dropped from the rules'    = { [IO.File]::WriteAllText($pcRules, '{ "versionFiles": ["Directory.Build.props", "Version.props", "VERSION"], "versionLine": "^\\s*(<Version(Prefix|Suffix)?>[^<]*</Version(Prefix|Suffix)?>|[0-9]+\\.[0-9]+\\.[0-9]+)\\s*$", "installer": false }'); [void](Invoke-G $pc @('add', '-A')) }
            'versionLine changed in the rules'         = { [IO.File]::WriteAllText($pcRules, '{ "versionFiles": ["Directory.Build.props", "Version.props", "VERSION", "Multi.props"], "versionLine": "^x$", "installer": false }'); [void](Invoke-G $pc @('add', '-A')) }
            'a version element over several lines'     = { [IO.File]::WriteAllText($pcMulti, (& $multiText '0.9.1')); [void](Invoke-G $pc @('add', '-A')) }
        }
        foreach ($k in $hidden.Keys) { Assert ((-not (Test-HookCommit $hidden[$k])) -and $script:HookOut -match 'Release gate: REFUSED') "the commit hook still refuses a bump: $k $script:HookOut" }
        Assert ((-not (Test-HookCommit { [IO.File]::WriteAllText($pcRules, '{ "versionFiles": [] }'); [void](Invoke-G $pc @('add', '-A')) })) -and $script:HookOut -match 'names no versionFiles') "a commit that breaks the rules is refused: $script:HookOut"
        Assert ((-not (Test-HookCommit { [IO.File]::WriteAllText($pcRules, '{ "versionFiles": ["VERSION"], "versionLine": "[" }'); [void](Invoke-G $pc @('add', '-A')) })) -and $script:HookOut -match 'not a valid pattern') "a commit whose versionLine is not a pattern is refused: $script:HookOut"
        Assert (Test-HookCommit { [IO.File]::WriteAllText($pcMulti, "<Project>`n  <PropertyGroup>`n    <Version>`n      0.9.0-beta.1`n    </Version>`n    <Nullable>enable</Nullable>`n  </PropertyGroup>`n</Project>`n"); [void](Invoke-G $pc @('add', '-A')) }) "an edit beside a version element over several lines goes through: $script:HookOut"
        # rules broken in HEAD (made without the hook): the commit that mends them goes through, and is read by its own rules
        [IO.File]::WriteAllText($pcRules, '{ not json'); [void](Invoke-G $pc @('add', '-A')); [void](Invoke-G $pc @('-c', 'core.hooksPath=no-hooks', 'commit', '-q', '-m', 'chore: broken rules'))
        $pcBroken = @(Invoke-G $pc @('rev-parse', 'HEAD'))[0].Trim()
        [void](Invoke-G $pc @('checkout', '-q', $pc1, '--', 'docs/audit/release-gate.json'))
        [IO.File]::WriteAllText($pcProps, (& $propsText '0.9.1')); [void](Invoke-G $pc @('add', 'Directory.Build.props'))
        $o = Invoke-G $pc @('commit', '-q', '-m', 'fix: mend the rules and bump')
        Assert (@(Invoke-G $pc @('rev-parse', 'HEAD'))[0].Trim() -eq $pcBroken -and ($o -join ' ') -match 'Release gate: REFUSED') "the commit that mends broken rules may not bump a version too: $($o -join ' ')"
        [void](Invoke-G $pc @('checkout', '-q', $pcBroken, '--', 'Directory.Build.props'))
        $o = Invoke-G $pc @('commit', '-q', '-m', 'fix: mend the rules')
        Assert ($pcBroken -ne $pc1 -and @(Invoke-G $pc @('rev-parse', 'HEAD'))[0].Trim() -ne $pcBroken) "with broken rules in HEAD, the commit that mends them goes through: $($o -join ' ')"
        [void](Invoke-G $pc @('reset', '-q', '--hard', $pc1))
        Assert ((-not (Test-HookCommit { Remove-Item -LiteralPath (Join-Path $pc 'tools\Test-ReleaseGate.ps1'); [IO.File]::WriteAllText((Join-Path $pc 'notes.md'), "more notes`n"); [void](Invoke-G $pc @('add', 'notes.md')) })) -and $script:HookOut -match 'is missing') "with the gate script missing, a repository with release rules commits nothing: $script:HookOut"
    } else {
        Assert $false 'the commit hook .githooks\pre-commit is there to be tested'
    }
    }

    if (Enter-Section 'The Claude Code hook of the pre-release gate (tools\Test-ReleaseHook.ps1)' $onGate) {
    function Invoke-Hook([hashtable]$call) {
        $json = [regex]::Replace(($call | ConvertTo-Json -Depth 5 -Compress), '[^\x00-\x7F]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })   # a pipe from 5.1 is ASCII
        $o = @($json | & $ps51 -NoProfile -ExecutionPolicy Bypass -File $hookSrc 2>&1 | ForEach-Object { [string]$_ })
        [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') }
    }
    # The same question for each item of a list, when nothing changes between them (sgc-shared#194): each is a real call of the hook in a Windows PowerShell of its
    # own, as Invoke-Hook makes it, eight at a time, since the hook only reads the repository; then every answer is judged, in the order of the list.
    # $Call gives the hook's input for an item, $Judge takes the item and the hook's answer. A call that could not be made, or that has not ended after
    # $LimitSeconds and is ended with what it started, is answered with exit code -1, which no case expects
    function Test-EachHook([object[]]$Items, [scriptblock]$Call, [scriptblock]$Judge, [int]$LimitSeconds = 120) {
        $asked = New-Object System.Collections.ArrayList
        $end = { param($p) & (Join-Path ([Environment]::SystemDirectory) 'taskkill.exe') /T /F /PID $p.Id 2>&1 | Out-Null; [void]$p.WaitForExit(10000) }
        $running = {
            foreach ($a in $asked) {
                if (-not $a.Process -or $a.Process.HasExited) { continue }
                if (((Get-Date) - $a.Started).TotalSeconds -lt $LimitSeconds) { $a; continue }
                $a.Failed = "the hook had not ended after $LimitSeconds seconds"
                & $end $a.Process
            }
        }
        # .NET Framework puts a mark in front of what it hands a program when this console reads UTF-8, as GitHub's does: another code page while the questions are asked
        $page = [Console]::InputEncoding; [Console]::InputEncoding = [Text.Encoding]::GetEncoding(437)
        try {
            foreach ($item in $Items) {
                while (@(& $running).Count -ge 8) { Start-Sleep -Milliseconds 20 }
                $a = @{ Process = $null; Said = @(); Started = (Get-Date); Failed = '' }
                [void]$asked.Add($a)
                try {
                    $json = [regex]::Replace(((& $Call $item) | ConvertTo-Json -Depth 5 -Compress), '[^\x00-\x7F]', { param($m) '\u{0:x4}' -f [int][char]$m.Value })
                    $psi = New-Object System.Diagnostics.ProcessStartInfo
                    $psi.FileName = $ps51
                    $psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$hookSrc`""
                    $psi.WorkingDirectory = (Get-Location).ProviderPath
                    $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
                    $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
                    $a.Process = [System.Diagnostics.Process]::Start($psi)
                    $a.Said = @($a.Process.StandardOutput.ReadToEndAsync(), $a.Process.StandardError.ReadToEndAsync())
                    $bytes = [Text.Encoding]::ASCII.GetBytes($json + "`r`n")
                    $wrote = $a.Process.StandardInput.BaseStream.WriteAsync($bytes, 0, $bytes.Length)
                    if (-not $wrote.Wait($LimitSeconds * 1000)) { & $end $a.Process; throw "it had not read its question after $LimitSeconds seconds" }
                    $a.Process.StandardInput.Close()
                }
                catch { $a.Failed = "the hook could not be asked: $($_.Exception.GetBaseException().Message)" }
            }
            while (@(& $running).Count) { Start-Sleep -Milliseconds 20 }
            for ($i = 0; $i -lt $Items.Count; $i++) {
                $a = $asked[$i]
                if (-not $a.Failed -and -not [System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]$a.Said, 10000)) { $a.Failed = 'the hook ended, but its output was still held' }
                $r = if ($a.Failed) { [pscustomobject]@{ Code = -1; Out = $a.Failed } }
                else { [pscustomobject]@{ Code = $a.Process.ExitCode; Out = (@($a.Said | ForEach-Object { $_.Result -split "`r?`n" } | Where-Object { $_ }) -join ' ') } }
                & $Judge $Items[$i] $r
            }
        }
        finally { [Console]::InputEncoding = $page; foreach ($a in $asked) { if ($a.Process) { if (-not $a.Process.HasExited) { & $end $a.Process }; $a.Process.Dispose() } } }
    }
    # that function itself, on a stand-in hook that says its question back, the first ones last, and hangs, reading or not, when told to
    & {
        $hookSrc = Join-Path $tmp 'echo-hook.ps1'
        [IO.File]::WriteAllText($hookSrc, "`$q = ([Console]::In.ReadToEnd() | ConvertFrom-Json).n`r`nStart-Sleep -Milliseconds `$(if (`$q -eq 11) { 60000 } else { 100 * (10 - `$q) })`r`n[Console]::Error.WriteLine(`"question `$q`")`r`nexit `$q`r`n")
        $heard = New-Object System.Collections.ArrayList
        Test-EachHook @(1..10) { param($n) @{ n = $n } } { param($n, $r) [void]$heard.Add("$n=$($r.Code):$($r.Out)") }
        $want = @(1..10 | ForEach-Object { "$_=$($_):question $_" })
        Assert (($heard -join ', ') -eq ($want -join ', ')) "questions asked side by side are each judged on their own answer, in order ($($heard -join ', '))"
        $heard.Clear()
        Test-EachHook @(11) { param($n) @{ n = $n } } { param($n, $r) [void]$heard.Add("$n=$($r.Code):$($r.Out)") } 3
        Assert (($heard -join ', ') -eq '11=-1:the hook had not ended after 3 seconds') "one that hangs is ended ($($heard -join ', '))"
        $childFile = Join-Path $tmp 'hook-child.txt'
        [IO.File]::WriteAllText($hookSrc, "`$c = Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'ping.exe') -ArgumentList '-n', '60', '127.0.0.1' -PassThru -WindowStyle Hidden`r`n[IO.File]::WriteAllText('$childFile', `$c.Id)`r`nStart-Sleep -Seconds 60`r`n")
        $heard.Clear()
        Test-EachHook @('x' * 200000) { param($n) @{ n = $n } } { param($n, $r) [void]$heard.Add("$($r.Code):$($r.Out)") } 5
        Assert ($heard.Count -eq 1 -and $heard[0] -match '^-1:the hook could not be asked: it had not read its question after 5 seconds') "and so is one that never reads a long question ($($heard -join ', '))"
        $childId = if (Test-Path -LiteralPath $childFile) { [int][IO.File]::ReadAllText($childFile) } else { 0 }
        Assert ($childId -and -not @(Get-Process -Id $childId -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -eq 'ping' }).Count) "with what it started (process $childId)"
        $ps51 = Join-Path $tmp 'no-powershell-here.exe'
        $heard.Clear()
        Test-EachHook @('a', 'b') { param($n) @{ n = $n } } { param($n, $r) [void]$heard.Add("$n=$($r.Code)") }
        Assert (($heard -join ', ') -eq 'a=-1, b=-1') "a hook that cannot be started is a wrong answer for its own case, and the cases after it still run ($($heard -join ', '))"
    }
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'git status; git tag -l' }; cwd = $g }
    Assert ($r.Code -eq 0) 'the hook lets an ordinary command through, and listing tags'
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'git tag -s puddle-jumper-v0.9.2 -m "Puddle Jumper 0.9.2"' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'REFUSED') "the hook blocks a signed tag on a commit that was not audited (exit 2): $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'PowerShell'; tool_input = @{ command = "git -C `"$g`" tag v0.9.2" }; cwd = $tmp }
    Assert ($r.Code -eq 2) 'the hook follows git -C to the repository it names'
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create v0.9.1 --draft app.msi' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'uninstall fail') 'the hook gates gh release create at the commit its tag names'
    # a notes-only release edit touches no installer, tag, commit or version: held to the audit of the tag's commit, not the installer test
    # (the newest installer test above still says uninstall failed)
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release edit v0.9.1 --notes-file notes.md' }; cwd = $g }
    Assert ($r.Code -eq 0) "the hook lets a notes-only gh release edit through on an audited commit though the installer test is not passing: $($r.Out)"
    [void](Invoke-G $g @('remote', 'add', 'origin', 'https://github.com/sgc-labs/gate.git'))
    Test-EachHook @(
            "gh release edit v0.9.1 -R sgc-labs/gate -n 'New notes; with a semicolon, a `"quote`" and `$5 | more'",
            "gh release edit 'v0.9.1' --repo sgc-labs/gate --notes '- a list`n- of two'",
            "gh release edit v0.9.1 -F 'docs/my notes.md'; gh release edit v0.9.1 -n hi && gh release edit v0.9.1 -n hi`n") { param($good) @{ tool_name = 'Bash'; tool_input = @{ command = $good }; cwd = $g } } {
        param($good, $r)
        Assert ($r.Code -eq 0) "also with -R, single-quoted values and more than one edit: $good $($r.Out)"
    }
    $r = Invoke-Hook @{ tool_name = 'PowerShell'; tool_input = @{ command = "gh release edit v0.9.1 -F docs\notes.md" }; cwd = $g }
    Assert ($r.Code -eq 0) "and a PowerShell path: $($r.Out)"
    Test-EachHook @(
            'gh release edit v0.9.1 --notes-file notes.md --title Other',
            'gh release edit v0.9.1 -n hi --tag v0.9.2',
            'gh release edit v0.9.1 -n hi --target main',
            'gh release edit v0.9.1 -n hi --draft',
            'gh release edit v0.9.1 -n hi --prerelease=false',
            'gh release edit v0.9.1 -n hi --latest',
            'gh release edit v0.9.1 --draft=false',
            'gh release edit v0.9.1',
            'gh release edit v0.9.1 -n hi extra.msi',
            'gh release edit v0.9.1 -n hi; gh release upload v0.9.1 app.msi',
            'gh release edit v0.9.1 -n hi && gh release create v0.9.4 -n hi',
            'gh release edit v0.9.1 -n "gh release upload v0.9.1 app.msi"',
            'gh release edit v0.9.1 -n "New notes"',
            'gh release edit v0.9.1 -F -',
            "gh release edit v0.9.1 -F '-'",
            'gh release edit v0.9.1 --notes-file=-',
            'gh release edit v0.9.1 --notes-file=notes.md',
            'gh release edit v0.9.1 --notes=hi',
            'gh release edit v0.9.1 -F /dev/stdin',
            'echo hi | gh release edit v0.9.1 -F notes.md',
            'gh release edit v0.9.1 -F notes.md < other.md',
            "gh release edit v0.9.1 -n 'a'--draft=false",
            "gh release edit v0.9.1 -n 'a''b'",
            "gh release edit v0.9.1 -n 'a'\\''b'",
            "gh release edit v0.9.1 -n ''",
            "gh release edit v0.9.1 -n 'left open",
            "gh release edit v0.9.1 -n a\\ b",
            'gh release edit v0.9.1 -n $NOTES',
            'gh release edit v0.9.1 -n hi # note',
            'gh release edit v0.9.1 -n hi &',
            'cd . && gh release edit v0.9.1 -n hi',
            'GH_REPO=sgc-labs/other gh release edit v0.9.1 -n hi',
            'gh release edit v0.9.1 -R sgc-labs/gate -R sgc-labs/other -n hi',
            'gh release edit v0.9.1 -R other/gate -n hi',
            'gh release edit v0.9.1 -R sgc-labs/no-such-folder -n hi',
            'gh release edit v0.9.1 v0.9.2 -n hi',
            'gh release edit v0.9.1 -n $(Get-Content notes.md)',
            'gh release edit v0.9.1 -n "left open',
            'gh release view v0.9.1; gh release edit v0.9.1 -n hi',
            'gh release upload v0.9.1 app.msi',
            'gh release create v0.9.1 --notes hi') { param($bad) @{ tool_name = 'Bash'; tool_input = @{ command = $bad }; cwd = $g } } {
        param($bad, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'uninstall fail') "anything else is still gated as a release, with the installer test: $bad"
    }
    $curly = [string][char]0x2019
    Test-EachHook @("gh release edit v0.9.1 -n 'a`" --draft=false `"b'", "gh release edit v0.9.1 -n 'a$curly --draft=false ${curly}b'", "gh release edit v0.9.1 -n 'a\' --draft", "gh release edit v0.9.1 -n a``;b") { param($bad) @{ tool_name = 'PowerShell'; tool_input = @{ command = $bad }; cwd = $g } } {
        param($bad, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'uninstall fail') "so is text PowerShell may hand on as more than one word: $bad"
    }
    $env:GH_REPO = 'sgc-labs/other'
    try { $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release edit v0.9.1 -n hi' }; cwd = $g } } finally { Remove-Item Env:\GH_REPO }
    Assert ($r.Code -eq 2) 'and an edit whose repository comes from the environment'
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release edit v9.9.9 -n hi' }; cwd = $g }
    Assert ($r.Code -eq 2) 'a notes-only edit of a tag that names no commit is gated as a release'
    [void](Invoke-G $g @('tag', 'v0.9.3', 'HEAD'))
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release edit v0.9.3 -n hi' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "a notes-only edit of a release whose commit was not audited is refused: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release edit v0.9.1 -n hi; gh release edit v0.9.3 -n hi' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "every tag named is checked, not only the first: $($r.Out)"
    Save-LifecycleRecord $g 'g-life' $g2 $msi
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release upload v0.9.1 app.msi; gh release upload v0.9.3 app.msi' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "the same for a release: $($r.Out)"
    [void](Invoke-G $g @('tag', '-d', 'v0.9.3'))
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create v0.9.1 --draft app.msi' }; cwd = $g }
    Assert ($r.Code -eq 0) "and lets it through once that commit and that installer passed: $($r.Out)"
    Test-EachHook @(@($g, 'cd . && gh release create v0.9.1 --draft app.msi'), @($tmp, "cd $($g.Replace('\', '/')) && gh release create v0.9.1 --draft app.msi")) { param($case) @{ tool_name = 'Bash'; tool_input = @{ command = $case[1] }; cwd = $case[0] } } {
        param($case, $r)
        Assert ($r.Code -eq 0) "after a cd too, the commit of the tag counts, not the one checked out: $($case[1]) $($r.Out)"
    }
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create v0.9.1 --draft other.msi' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'not the installer that was tested') 'but not with an installer that was not tested'
    $r = Invoke-Hook @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = '<VersionPrefix>0.9.1</VersionPrefix>'; new_string = '<VersionPrefix>0.9.2</VersionPrefix>' }; cwd = $g }
    Assert ($r.Code -eq 2) 'the hook blocks an edit that bumps the version of a commit that was not audited'
    $r = Invoke-Hook @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = '<Company>Test</Company>'; new_string = '<Company>SGC Labs</Company>' }; cwd = $g }
    Assert ($r.Code -eq 0) 'an edit of the same file that leaves the version alone passes'
    # the version lines before and after the edit are compared, and the path is the file Windows finds
    $gBack = $g.Replace('\', '/')
    $sneaky = [ordered]@{
        'an edit of the number alone'        = @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = '0.9.1'; new_string = '0.9.2' }; cwd = $g }
        'the same with replace_all'          = @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = '0.9.1'; new_string = '0.9.2'; replace_all = $true }; cwd = $g }
        'a MultiEdit of the number alone'    = @{ tool_name = 'MultiEdit'; tool_input = @{ file_path = $props; edits = @(@{ old_string = '>Test<'; new_string = '>Test<' }, @{ old_string = '.9.1<'; new_string = '.9.2<' }) }; cwd = $g }
        'an edit of the line around it'      = @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = "</Company>`n    <VersionPrefix>0"; new_string = "</Company>`n    <VersionPrefix>1" }; cwd = $g }
        'an edit with lines ending CRLF'     = @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = "</Company>`r`n    <VersionPrefix>0"; new_string = "</Company>`r`n    <VersionPrefix>1" }; cwd = $g }
        'a path through docs\..\'            = @{ tool_name = 'Edit'; tool_input = @{ file_path = (Join-Path $g 'docs\..\Directory.Build.props'); old_string = '<VersionPrefix>0.9.1</VersionPrefix>'; new_string = '<VersionPrefix>0.9.2</VersionPrefix>' }; cwd = $g }
        'a path through docs/../ in Git Bash' = @{ tool_name = 'Edit'; tool_input = @{ file_path = "$gBack/docs/../Directory.Build.props"; old_string = '0.9.1'; new_string = '0.9.2' }; cwd = $g }
        'a relative path'                    = @{ tool_name = 'Edit'; tool_input = @{ file_path = 'Directory.Build.props'; old_string = '0.9.1'; new_string = '0.9.2' }; cwd = $g }
        'a Write of the number alone'        = @{ tool_name = 'Write'; tool_input = @{ file_path = (Join-Path $g '.\Directory.Build.props'); content = (& $propsText '0.9.2') }; cwd = $g }
        'an edit whose old text is not there' = @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = '<Company>Test </Company>'; new_string = '<Company>SGC Labs</Company>' }; cwd = $g }
    }
    Test-EachHook @($sneaky.Keys) { param($k) $sneaky[$k] } {
        param($k, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'Blocked by the pre-release gate hook') "the hook blocks a version edit on a commit that was not audited: $k $($r.Out)"
    }
    $r = Invoke-Hook @{ tool_name = 'MultiEdit'; tool_input = @{ file_path = $props; edits = @(@{ old_string = '>Test<'; new_string = '>SGC Labs<' }, @{ old_string = '0.9.1'; new_string = '0.9.1' }) }; cwd = $g }
    Assert ($r.Code -eq 0) "a MultiEdit that leaves the version alone passes: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Write'; tool_input = @{ file_path = $props; content = (& $propsText '0.9.1').Replace('>Test<', '>SGC Labs<') }; cwd = $g }
    Assert ($r.Code -eq 0) "a Write that leaves the version alone passes: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Edit'; tool_input = @{ file_path = (Join-Path $g 'docs\..\notes.md'); old_string = '0.9.1'; new_string = '0.9.2' }; cwd = $g }
    Assert ($r.Code -eq 0) "a file that is not a version file passes: $($r.Out)"

    # every way of making a tag or a release that the hook reads; the commit checked out here was not audited
    $gSh = $g.Replace('\', '/'); $gBash = '/' + $gSh.Substring(0, 1).ToLowerInvariant() + $gSh.Substring(2)
    Test-EachHook @(
            'git tag v2', 'git tag -am "m" v2', 'git tag -m "m" v2', 'git tag -a v2 -m m', 'git tag -sm m v2', 'git tag -fam m v2', 'git tag --annotate --message=m v2', 'git tag --sign v2',
            'git tag -f v0.9.1 HEAD', 'git tag -u KEY v2', 'git tag --no-sign v2', 'git tag -F notes.md v2', 'git  tag   v2', "git`ttag v2",
            'git.exe tag v2', '"git" tag v2', '"C:\Program Files\Git\cmd\git.exe" tag v2', '/usr/bin/git tag v2',
            'git -c x=y tag v2', 'git -c "x=y z" tag v2', 'git -c "x=\"y\"" tag v2', 'git --no-pager tag v2', 'git -P -c a=b --literal-pathspecs tag v2', 'git "tag" v2', "git 'tag' 'v2'",
            "git \`n  tag v2", "git tag \`n  -a \`n  -m m v2", 'true && git tag v2', 'git tag -l; git tag v2', 'git tag v2 > out.txt', 'git tag > out.txt v2', 'git tag -l | xargs git tag v2',
            'bash -c "git tag v2"', "sh -c 'git tag v2'", '(git tag v2)', 'x=$(git tag v2)', "echo it's; git tag v2", 'for t in a; do git tag v$t; done',
            'git update-ref refs/tags/v2 HEAD', 'git update-ref -m why refs/tags/v2 HEAD', 'git update-ref --stdin', 'git symbolic-ref refs/tags/v2 refs/heads/main',
            'git push origin HEAD:refs/tags/v2', 'git push origin +main:refs/tags/v2', 'git push -f origin "main:refs/tags/v2"', 'git fetch . main:refs/tags/v2',
            'gh release create v2', 'gh release new v2', 'gh.exe release create v2', 'gh release -R sgc-labs/gate create v2', 'gh -R sgc-labs/gate release create v2', 'gh release create --draft v2', 'gh release "create" v2',
            'git tag `cat name`', 'x=`git tag v2`', 'git tag -i v2', 'git tag v2 -i', 'xargs -a names.txt git tag', 'echo tag v2 | xargs git', "git `$'tag' v2", 'git t\ag v2', 'git push origin a:\refs/tags/v2', 'bash -c "git \"tag\" v2"',
            'git tag &>/dev/null v2', 'git tag &>>log v2 HEAD', 'git tag 2>&- v2', 'git tag 2>&1 v2', 'git &>/dev/null tag v2', 'git</dev/null tag v2', "xargs -d ';' git tag < names", "xargs -d '|' -n1 git tag < names",
            'bash -c "gh \"release\" \"create\" v2"', 'bash -c "git update-ref \"refs/tags/v2\" HEAD"', 'gh release -t title create v2', 'gh release &>/dev/null create v2',
            'gh release create', 'gh release upload v2 a.txt', 'gh release edit v2 --draft=false', "gh release \`n create v2",
            'gh api repos/sgc-labs/gate/releases -f tag_name=v2', 'gh api -X POST /repos/sgc-labs/gate/releases --input body.json', 'gh api --method PATCH "repos/sgc-labs/gate/releases/12" -F draft=false',
            'gh api --method=POST repos/{owner}/{repo}/releases', 'gh api repos/sgc-labs/gate/releases/12/assets?name=a.msi --input a.bin', 'gh api https://api.github.com/repos/sgc-labs/gate/releases -f tag_name=v2',
            'gh api repos/sgc-labs/gate/git/tags -f tag=v2', 'gh api repos/sgc-labs/gate/git/refs -f ref=refs/tags/v2 -f sha=abc', 'gh api repos/sgc-labs/gate/git/refs --input ref.json',
            'gh api -XPATCH repos/sgc-labs/gate/git/refs/tags/v2 -f sha=abc', "gh api graphql -f query='mutation { createRelease(input: {}) { release { id } } }'", "gh api graphql -f query='mutation { createRef(input: {}) { ref { id } } }'", 'gh api graphql -F query=@make.graphql') { param($bad) @{ tool_name = 'Bash'; tool_input = @{ command = $bad }; cwd = $g } } {
        param($bad, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "the hook gates: $bad"
    }
    Test-EachHook @("git -C $gSh tag v2", "git -C $gBash tag v2", "git -C '$gSh' -c x=y tag -am m v2", "git -C $(Split-Path -Parent $gSh) -C gate tag v2", "git --git-dir=$gSh/.git tag v2", "git --git-dir $gSh/.git tag v2",
            "cd $gSh && git tag v2", "cd '$gBash'; git tag -am m v2", "cd $(Split-Path -Parent $gSh) && cd gate && git tag v2", "cd $(Split-Path -Parent $gSh) && git -C gate tag v2", "(cd $gSh && gh release create v2)", "bash -c 'cd $gSh && git tag v2'") { param($bad) @{ tool_name = 'Bash'; tool_input = @{ command = $bad }; cwd = $tmp } } {
        param($bad, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "the hook gates, in the repository the command names: $bad"
    }
    # a cd in the text may be in a ( ), a quote or a heredoc, or be undone: each folder the command may run in is held to its rules
    $plain = Join-Path $tmp 'plain'; New-Item -ItemType Directory -Force -Path $plain | Out-Null; [void](Invoke-G $plain @('init', '-q'))
    Test-EachHook @(@($g, '(cd ../plain && ls); git -C . tag v2'), @($g, 'echo "cd ../plain"; git -C . tag v2'), @($g, 'cd ../plain & git -C . tag v2'), @($g, "cat > n.md <<'EOF'`ncd ../plain`nEOF`ngit -C . tag v2"), @($g, '(cd ../plain && ls); git tag v2'),
            @($tmp, 'cd gate; (cd ../plain; ls); git tag v2'), @($tmp, 'cd gate; pushd ../plain; popd; git tag v2'), @($tmp, 'cd gate; (cd ../plain; ls); gh release create v2')) { param($case) @{ tool_name = 'Bash'; tool_input = @{ command = $case[1] }; cwd = $case[0] } } {
        param($case, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "a cd that may not apply hides no repository: $($case[1]) $($r.Out)"
    }
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'git -C $SOMEWHERE tag v2' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'not a folder of a git repository this hook can find') "a tag in a folder the hook cannot tell is refused: $($r.Out)"
    Test-EachHook @('cd $SOMEWHERE && git tag v2', 'cd "$SOMEWHERE" && gh release create v2') { param($bad) @{ tool_name = 'Bash'; tool_input = @{ command = $bad }; cwd = $tmp } } {
        param($bad, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'not a folder of a git repository this hook can find') "and one it cannot tell after a cd: $bad $($r.Out)"
    }
    $r = Invoke-Hook @{ tool_name = 'PowerShell'; tool_input = @{ command = "Set-Location -LiteralPath '$g'; git tag v2" }; cwd = $tmp }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "a tag after Set-Location is held to the folder it names: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = "cd $gSh && git tag -l && git push origin main" }; cwd = $tmp }
    Assert ($r.Code -eq 0) "a cd before a command that makes no tag passes: $($r.Out)"
    Test-EachHook @('& git tag v2', "& 'C:\Program Files\Git\cmd\git.exe' tag v2", "git ```n tag v2", 'git -c "x=`"y`"" tag v2', 'Invoke-Expression "git tag v2"', 'git.exe tag -am "m" v2', 'gh release create v2 --notes "a `"b`""',
            "git$([char]0xA0)tag$([char]0xA0)v2", "git tag$([char]0x3000)v2", "git tag$([char]12)v2", "git $([char]0x201C)tag$([char]0x201D) v2", 'git tag <# the tag #> v2', 'git <# make #> tag v2', "Write-Host 'cd ../plain'; git -C . tag v2") { param($bad) @{ tool_name = 'PowerShell'; tool_input = @{ command = $bad }; cwd = $g } } {
        param($bad, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "the hook gates in PowerShell: $bad"
    }
    Test-EachHook @(
            'git tag', 'git tag -l', 'git tag -i', 'git tag -l -i v0*', 'x=`git tag -l`', 'x=`git tag` && echo v2', 'git tag -l | xargs git tag -d', 'git tag -l | xargs git log', 'git ls-files | xargs grep -n git', 'ls *.md | xargs grep -l git | head', 'ls | xargs -I{} rm -rf {}/.git', 'git commit -m "xargs runs git"', 'git tag -ln "v*"',
            'cd $(ls -d */ | head -1) && git tag -l', 'cd Q:/x && cd y && git tag -l', 'git -C "$(ls | head -1)" tag -l', 'git tag -l 2>&1 | head', 'git tag --list "v*"', 'git tag -n3', 'git tag -l -n v0*', 'git tag -d v0.9.1', 'git tag --delete v0.9.1', 'git tag -v v0.9.1', 'git tag --contains HEAD', 'git tag --contains=HEAD', 'git tag --merged main',
            'git tag --points-at HEAD', 'git tag --sort=-creatordate', 'git tag --sort -creatordate', 'git tag --format "%(refname)"', 'git tag | head -3', 'git tag > tags.txt', 'git -c x=y tag -l', 'git tag 2>/dev/null',
            'git log --oneline --tags', 'git describe --tags', 'git for-each-ref refs/tags/', 'git ls-remote --tags origin', 'git show-ref --tags', 'git fetch origin refs/tags/v1:refs/tags/v1', 'git fetch --tags', 'git push origin :refs/tags/v2',
            'git update-ref -d refs/tags/v2', 'git update-ref refs/heads/x HEAD', 'git push origin main', 'git commit -m "tag it"', 'git checkout tag', 'echo digit tag v2', 'grep "git tag" notes.md', 'git stage tag',
            'gh release list', 'gh release view v0.9.1', 'gh release download v0.9.1', 'gh api repos/sgc-labs/gate/releases', 'gh api repos/sgc-labs/gate/releases/latest --jq .tag_name', 'gh api -X GET repos/sgc-labs/gate/releases -f per_page=5',
            'gh api repos/sgc-labs/gate/releases/generate-notes -f tag_name=v2', 'gh api repos/sgc-labs/gate/git/refs -f ref=refs/heads/x -f sha=abc', 'gh api repos/sgc-labs/gate/issues -f title=release', 'gh issue create --title "release create"', "gh api graphql -f query='{ viewer { login } }'") { param($good) @{ tool_name = 'Bash'; tool_input = @{ command = $good }; cwd = $g } } {
        param($good, $r)
        Assert ($r.Code -eq 0) "the hook leaves alone: $good $($r.Out)"
    }
    # an installer named for a release that is not there cannot be the tested one
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create v0.9.1 missing.msi' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'missing\.msi does not exist') "a release that names an installer the hook cannot find is refused: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create v0.9.1 "app.msi#The installer"' }; cwd = $g }
    Assert ($r.Code -eq 0) "a file named with a label is read without it: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create v0.9.1 --draft' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No installer was named') "a release that names no installer is refused where the repository ships one: $($r.Out)"
    # the git program itself, named by its path, is not an installer of the release
    $r = Invoke-Hook @{ tool_name = 'PowerShell'; tool_input = @{ command = "& 'C:\Program Files\Git\cmd\git.exe' tag v2 v0.9.1; gh release create v0.9.1 app.msi" }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -notmatch 'git\.exe is not the installer') "the path of the git program is not taken for an installer: $($r.Out)"
    # files it cannot name, and a repository it cannot find, are refused and not guessed at
    Test-EachHook @('gh release upload v0.9.1 app.msi dist/*', 'gh release upload v0.9.1 app.msi "$MORE"', 'gh release create v0.9.1 app.msi $(ls dist)', 'ls dist | xargs gh release upload v0.9.1 app.msi', 'echo create v2 | xargs gh release', 'echo release create v2 | xargs gh') { param($bad) @{ tool_name = 'Bash'; tool_input = @{ command = $bad }; cwd = $g } } {
        param($bad, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'names files for a release in a way this hook cannot read') "a release with files the hook cannot name is refused: $bad $($r.Out)"
    }
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = "gh release create v0.9.1 app.msi --title 'all * of it' --notes 'a [b] `$5'" }; cwd = $g }
    Assert ($r.Code -eq 0) "such characters in its title and notes are no files: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create -t x v0.9.1 app.msi' }; cwd = $g }
    Assert ($r.Code -eq 0) "the value of a flag before the tag is not taken for the tag: $($r.Out)"
    Test-EachHook @(foreach ($bad in @('gh release create v0.9.1 app.msi -R "$REPO"', 'gh api "repos/$REPO/releases" -f tag_name=v0.9.1')) { foreach ($d in @($g, $tmp)) { , @($bad, $d) } }) { param($pair) @{ tool_name = 'Bash'; tool_input = @{ command = $pair[0] }; cwd = $pair[1] } } {
        param($pair, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'in a way this hook cannot read') "a release to a repository the hook cannot read is refused: $($pair[0]) $($r.Out)"
    }
    Test-EachHook @(foreach ($bad in @('GH_REPO=sgc-labs/other gh release create v0.9.1 app.msi', 'gh release create v0.9.1 app.msi -R sgc-labs/no-such-folder')) { foreach ($d in @($g, $tmp)) { , @($bad, $d) } }) { param($pair) @{ tool_name = 'Bash'; tool_input = @{ command = $pair[0] }; cwd = $pair[1] } } {
        param($pair, $r)
        Assert ($r.Code -eq 2 -and $r.Out -match 'cannot find the repository this releases to') "and to one it cannot find: $($pair[0]) $($r.Out)"
    }
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh release create v0.9.1 a.txt -R someone/else' }; cwd = $tmp }
    Assert ($r.Code -eq 0) "a release to a repository outside the family, named in full, passes: $($r.Out)"
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'gh api "repos/{owner}/{repo}/releases" -f tag_name=v2' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') "{owner}/{repo} is the repository of the folder: $($r.Out)"
    # a hook that runs out of time (60 seconds in the settings) lets the call through, so a long text must not slow it down
    $long = "cat > notes.md <<'EOF'`n" + ((1..1500 | ForEach-Object { "line $_ says `"git status`" and cd docs; it's 'gh pr list' here" }) -join "`n") + "`nEOF`ngit tag v2"
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = $long }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit|took too long' -and $watch.Elapsed.TotalSeconds -lt 50) "a long text is read, or refused, well inside the time a hook has ($([int]$watch.Elapsed.TotalSeconds) s): $($r.Out)"
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'git commit -m "' + ('what git does here ' * 500) + '"' }; cwd = $g }
    Assert ($r.Code -eq 0 -and $watch.Elapsed.TotalSeconds -lt 25) "nor does one long line that only says git often ($([int]$watch.Elapsed.TotalSeconds) s): $($r.Out)"
    # the rules of the last commit hold though the file is gone from the work tree, and a version element with more on its line is a bump
    $gRules = Join-Path $g 'docs\audit\release-gate.json'; $gRulesText = [IO.File]::ReadAllText($gRules)
    Remove-Item -LiteralPath $gRules
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'git tag v2' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') 'deleting the rules from the work tree does not switch the hook off'
    [IO.File]::WriteAllText($gRules, $gRulesText.Replace('<Version(Prefix|Suffix)?>', 'nothing'))
    $r = Invoke-Hook @{ tool_name = 'Edit'; tool_input = @{ file_path = $props; old_string = '<VersionPrefix>0.9.1</VersionPrefix>'; new_string = '<VersionPrefix Condition="true">0.9.2</VersionPrefix>' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'No release audit') 'nor does changing them, and a version element in any form is a bump'
    [IO.File]::WriteAllText($gRules, $gRulesText)
    # a question that begins with UTF-8's mark, as a console in UTF-8 hands it over, is read all the same: in a console of its own, whose code page is not UTF-8
    $psi = New-Object System.Diagnostics.ProcessStartInfo $ps51, "-NoProfile -ExecutionPolicy Bypass -File `"$hookSrc`""
    $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true; $psi.RedirectStandardInput = $true; $psi.RedirectStandardError = $true
    $page = [Console]::InputEncoding; [Console]::InputEncoding = [Text.Encoding]::GetEncoding(437)
    try { $p = [System.Diagnostics.Process]::Start($psi) } finally { [Console]::InputEncoding = $page }
    $bytes = [byte[]](0xEF, 0xBB, 0xBF) + [Text.Encoding]::ASCII.GetBytes((@{ tool_name = 'Bash'; tool_input = @{ command = 'git status' }; cwd = $g } | ConvertTo-Json -Compress))
    $p.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length); $p.StandardInput.Close(); $why = $p.StandardError.ReadToEnd(); $p.WaitForExit()
    Assert ($p.ExitCode -eq 0) "a question that begins with UTF-8's mark is read: $why"
    # what it cannot read it blocks: Claude Code lets a call through on every exit code but 2
    foreach ($text in @('not json', '', '{}', '{ "tool_name": "Bash", "tool_input": ')) {
        $o = @($text | & $ps51 -NoProfile -ExecutionPolicy Bypass -File $hookSrc 2>&1 | ForEach-Object { [string]$_ }); $code = $LASTEXITCODE
        Assert ($code -eq 2 -and ($o -join ' ') -match 'nothing was checked') "input the hook cannot read is blocked: '$text' $($o -join ' ')"
    }
    [void](Invoke-G $g @('add', '-A'))
    [IO.File]::WriteAllText($gRules, '{ broken'); [void](Invoke-G $g @('commit', '-q', '-a', '-m', 'docs: broken rules'))
    $r = Invoke-Hook @{ tool_name = 'Bash'; tool_input = @{ command = 'git tag v2' }; cwd = $g }
    Assert ($r.Code -eq 2 -and $r.Out -match 'nothing was checked') "an error inside the hook blocks: $($r.Out)"
    }
}
catch {
    # an error out of a case ends the run here, with the cases after it not run: that is a failure, never a count of the ones before it
    Assert $false "the tests stopped before their end, at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)"
}
finally {
    foreach ($f in $strays) { Remove-Item -LiteralPath $f -Recurse -Force -ErrorAction SilentlyContinue }
    # only what this run started: the lock holder, and any step of the stand-in check left running (their command lines name this run's folder); never another run's
    if ($child -and -not $child.HasExited) { Stop-Process -Id $child.Id -Force -ErrorAction SilentlyContinue }
    Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($tmp + '\') } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $tmp) { & git -C (Join-Path $tmp 'work') worktree prune 2>$null; & git -C (Join-Path $tmp 'fw') worktree prune 2>$null; Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
Complete-Sections
Write-Host ''
Write-Host "$($script:Pass) passed, $($script:Fail) failed"
exit $script:Fail
