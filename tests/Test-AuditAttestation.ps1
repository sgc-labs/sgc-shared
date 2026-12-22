# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Test-AuditAttestation.ps1 - tests of the server-side release check: tools\Test-AuditAttestation.ps1 (what the Audit workflow runs on GitHub's side)
# and tools\Start-ReleaseAttestation.ps1 (what starts it from this PC), against throwaway repositories with a local bare remote and a stand-in
# `gh` (never GitHub). The server script runs under Windows PowerShell 5.1 and, when installed, PowerShell 7 (the runner's). Exit code is the number of failures.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Test-AuditAttestation.ps1
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$script:Pass = 0
$script:Fail = 0
function Assert([bool]$cond, [string]$name) {
    if ($cond) { $script:Pass++; Write-Host "  PASS  $name" } else { $script:Fail++; Write-Host "  FAIL  $name" -ForegroundColor Red }
}
$toolsDir = @((Join-Path $root 'tools'), (Join-Path $root 'lib\sgc-shared\tools')) | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'Test-AuditAttestation.ps1') } | Select-Object -First 1
if (-not $toolsDir) { Write-Host '  FAIL  tools\Test-AuditAttestation.ps1 does not exist'; exit 1 }
$tmp = Join-Path $env:TEMP "sgc-test-attestation-$PID"
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
$shells = @([pscustomobject]@{ Name = 'Windows PowerShell 5.1'; Exe = (Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe') })
$pwsh = Get-Command pwsh -ErrorAction SilentlyContinue
if ($pwsh) { $shells += [pscustomobject]@{ Name = 'PowerShell 7'; Exe = $pwsh.Source } }

function Invoke-G([string]$dir, [string[]]$GitArgs) {
    $o = @(& git -C $dir @GitArgs 2>&1 | ForEach-Object { [string]$_ })
    $script:GitCode = $LASTEXITCODE
    return @($o)
}
function Save-File([string]$work, [string]$file, [string]$text) {
    $p = Join-Path $work $file
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $p) | Out-Null
    [IO.File]::WriteAllText($p, $text)
}
function Save-Commit([string]$work, [string]$message) {
    [void](Invoke-G $work @('add', '-A'))
    [void](Invoke-G $work @('-c', 'user.name=Test', '-c', 'user.email=gate-test', '-c', 'commit.gpgsign=false', 'commit', '-q', '-m', $message))
    return @(Invoke-G $work @('rev-parse', 'HEAD'))[0].Trim()
}
$props = "<Project>`n  <PropertyGroup>`n    <VersionPrefix>0.9.0</VersionPrefix>`n    <Company>SGC Labs</Company>`n  </PropertyGroup>`n</Project>`n"
$gateJson = '{ "versionFiles": ["Directory.Build.props"], "versionLine": "<Version(Prefix|Suffix)?>", "installer": false }'
function New-Repo([string]$name) {
    $work = Join-Path $tmp $name
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    [void](Invoke-G $work @('init', '-q', '-b', 'main'))
    Save-File $work 'Directory.Build.props' $props
    Save-File $work 'docs\audit\release-gate.json' $gateJson
    Save-File $work 'src\app.txt' "app`n"
    Save-File $work '.gitignore' "docs/audit/reports/`n"   # the records stay on the PC, as in the real repositories
    return $work
}
# the server script, as the Audit workflow runs it: exit code and the words it prints
function Invoke-Server($shell, [string]$work, [string[]]$ScriptArgs) {
    $o = @(& $shell.Exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $toolsDir 'Test-AuditAttestation.ps1') -Repo $work @ScriptArgs 2>&1 | ForEach-Object { [string]$_ })
    return [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' ') }
}

try {
    foreach ($sh in $shells) {
        Write-Host "Server check under $($sh.Name)"
        $w = New-Repo ('srv-' + ($sh.Name -replace '\W', ''))
        $A = Save-Commit $w 'audited'
        $r = Invoke-Server $sh $w @('-Commit', $A, '-Audited', $A, '-Verdict', 'PASS')
        Assert ($r.Code -eq 0) "$($sh.Name): the audited commit itself passes ($($r.Out))"
        $r = Invoke-Server $sh $w @('-Commit', $A, '-Audited', $A, '-Verdict', 'SIGNED-OFF')
        Assert ($r.Code -eq 0) "$($sh.Name): a signed-off verdict passes"
        foreach ($v in @('FAIL', 'PASS WITH MINOR FIXES', 'pass', '', 'PASS ')) {
            $r = Invoke-Server $sh $w @('-Commit', $A, '-Audited', $A, '-Verdict', $v)
            Assert ($r.Code -ne 0) "$($sh.Name): the verdict '$v' is refused"
        }
        # a version-only bump after the audit
        Save-File $w 'Directory.Build.props' ($props -replace '0\.9\.0', '0.9.1')
        $B = Save-Commit $w 'bump'
        $r = Invoke-Server $sh $w @('-Commit', $B, '-Audited', $A, '-Verdict', 'PASS')
        Assert ($r.Code -eq 0) "$($sh.Name): a version-only bump after the audit passes ($($r.Out))"
        foreach ($setting in @('diff.noprefix', 'diff.mnemonicPrefix')) {
            [void](Invoke-G $w @('config', $setting, 'true'))
            $r = Invoke-Server $sh $w @('-Commit', $B, '-Audited', $A, '-Verdict', 'PASS')
            [void](Invoke-G $w @('config', '--unset', $setting))
            Assert ($r.Code -eq 0) "$($sh.Name): and passes whatever git's $setting says ($($r.Out))"
        }
        # a submodule that git's settings leave out of a diff is a change all the same
        [void](Invoke-G $w @('config', 'diff.ignoreSubmodules', 'all'))
        New-Item -ItemType Directory -Force -Path (Join-Path $w 'lib\s') | Out-Null
        [void](Invoke-G $w @('update-index', '--add', '--cacheinfo', "160000,$A,lib/s"))
        $M = Save-Commit $w 'a submodule'
        $r = Invoke-Server $sh $w @('-Commit', $M, '-Audited', $A, '-Verdict', 'PASS')
        [void](Invoke-G $w @('config', '--unset', 'diff.ignoreSubmodules')); [void](Invoke-G $w @('reset', '-q', '--hard', $B))
        Assert ($M -ne $B -and $r.Code -ne 0 -and $r.Out -match 'lib/s') "$($sh.Name): a submodule changed after the audit is refused, whatever git's settings leave out ($($r.Out))"
        $r = Invoke-Server $sh $w @('-Commit', $A, '-Audited', $A, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0) "$($sh.Name): a commit that is not the one checked out is refused"
        # the bump also changed a line that is not a version line
        Save-File $w 'Directory.Build.props' ($props -replace '0\.9\.0', '0.9.2' -replace 'SGC Labs', 'Someone')
        $C = Save-Commit $w 'bump and company'
        $r = Invoke-Server $sh $w @('-Commit', $C, '-Audited', $A, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0) "$($sh.Name): a version file changed beyond its version lines is refused"
        # the rules of this repository are loose, and still only a version passes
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
            [void](Invoke-G $w @('reset', '-q', '--hard', $A))
            Save-File $w 'Directory.Build.props' $props.Replace('0.9.0', $more[$k])
            $H = Save-Commit $w 'more than a version'
            $r = Invoke-Server $sh $w @('-Commit', $H, '-Audited', $A, '-Verdict', 'PASS')
            Assert ($r.Code -ne 0 -and $r.Out -match 'holds more than a version') "$($sh.Name): more than the version on its line is refused: $k ($($r.Out))"
        }
        # what git shows no lines of, and a line of the version file hidden behind a lone carriage return
        foreach ($case in @(
                @{ Name = 'a version file that git takes for binary'; Text = ($props -replace '0\.9\.0', '0.9.1' -replace 'SGC Labs', 'Someone') + [char]0 }
                @{ Name = 'a version file an attribute hides from the diff'; Text = ($props -replace '0\.9\.0', '0.9.1' -replace 'SGC Labs', 'Someone'); Attributes = "*.props -diff`n" }
                @{ Name = 'a line hidden behind a lone carriage return'; Text = ($props -replace '0\.9\.0</VersionPrefix>', "0.9.1</VersionPrefix>`r<Company>Someone</Company>") }
                @{ Name = 'a line hidden behind a lone carriage return and a backslash'; Text = ($props -replace '0\.9\.0</VersionPrefix>', "0.9.1</VersionPrefix>`r\ <Company>Someone</Company>") }
                @{ Name = 'a line hidden behind a lone carriage return and a hunk mark'; Text = ($props -replace '0\.9\.0</VersionPrefix>', "0.9.1</VersionPrefix>`r@@ <Company>Someone</Company>") }
                @{ Name = 'a line hidden behind a lone carriage return and a diff header'; Text = ($props -replace '0\.9\.0</VersionPrefix>', "0.9.1</VersionPrefix>`rdiff --git <Company>Someone</Company>") })) {
            [void](Invoke-G $w @('reset', '-q', '--hard', $A))
            if ($case.Attributes) { Save-File $w '.git\info\attributes' $case.Attributes }
            Save-File $w 'Directory.Build.props' $case.Text
            $H = Save-Commit $w 'a hidden change'
            $r = Invoke-Server $sh $w @('-Commit', $H, '-Audited', $A, '-Verdict', 'PASS')
            Assert ($r.Code -ne 0 -and $r.Out -match 'Directory\.Build\.props') "$($sh.Name): $($case.Name) is refused ($($r.Out))"
            Remove-Item -LiteralPath (Join-Path $w '.git\info\attributes') -Force -ErrorAction SilentlyContinue
        }
        # a version file whose name git's output may give in other letters than its own
        $wOdd = New-Repo ('srvodd-' + ($sh.Name -replace '\W', '')); $odd = 'Versi' + [char]0xF3 + 'n.props'
        Save-File $wOdd 'docs\audit\release-gate.json' ('{ "versionFiles": ["Directory.Build.props", "' + $odd + '"], "versionLine": "<VersionPrefix>", "installer": false }')
        Save-File $wOdd $odd $props
        $AOdd = Save-Commit $wOdd 'audited'
        Save-File $wOdd $odd ($props -replace '0\.9\.0</VersionPrefix>', "0.9.1</VersionPrefix>`r\ <Company>Someone</Company>")
        $r = Invoke-Server $sh $wOdd @('-Commit', (Save-Commit $wOdd 'a hidden change'), '-Audited', $AOdd, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0 -and $r.Out -match 'Audit check: REFUSED') "$($sh.Name): a hidden line in a version file with an accent in its name is refused ($($r.Out))"
        # a version file added after the audit, with a version and nothing else
        $wNew = New-Repo ('srvnew-' + ($sh.Name -replace '\W', ''))
        Save-File $wNew 'docs\audit\release-gate.json' '{ "versionFiles": ["Directory.Build.props", "VERSION"], "versionLine": "<VersionPrefix>|^[0-9.]+$", "installer": false }'
        $ANew = Save-Commit $wNew 'audited'
        Save-File $wNew 'VERSION' "0.9.1`n"
        $r = Invoke-Server $sh $wNew @('-Commit', (Save-Commit $wNew 'a version file'), '-Audited', $ANew, '-Verdict', 'PASS')
        Assert ($r.Code -eq 0) "$($sh.Name): a version file added since the audit, with only a version in it, is taken ($($r.Out))"
        # another file changed after the audit
        $w2 = New-Repo ('srv2-' + ($sh.Name -replace '\W', ''))
        $A2 = Save-Commit $w2 'audited'
        Save-File $w2 'src\app.txt' "changed`n"
        $D = Save-Commit $w2 'code change'
        $r = Invoke-Server $sh $w2 @('-Commit', $D, '-Audited', $A2, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0) "$($sh.Name): a commit that changed another file since the audit is refused"
        # the later commit widens the gate's own file list and changes a file it now names
        $w3 = New-Repo ('srv3-' + ($sh.Name -replace '\W', ''))
        $A3 = Save-Commit $w3 'audited'
        Save-File $w3 'docs\audit\release-gate.json' '{ "versionFiles": ["Directory.Build.props", "src/app.txt"], "versionLine": ".", "installer": false }'
        Save-File $w3 'src\app.txt' "evil`n"
        $E = Save-Commit $w3 'widen the gate'
        $r = Invoke-Server $sh $w3 @('-Commit', $E, '-Audited', $A3, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0) "$($sh.Name): a later change to docs\audit\release-gate.json cannot widen what counts as a version line"
        # not an ancestor: a sibling commit, and a descendant
        [void](Invoke-G $w3 @('checkout', '-q', '-b', 'side', $A3))
        Save-File $w3 'src\other.txt' "x`n"
        $F = Save-Commit $w3 'side'
        $r = Invoke-Server $sh $w3 @('-Commit', $F, '-Audited', $E, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0) "$($sh.Name): an audited commit that is not an ancestor is refused"
        $r = Invoke-Server $sh $w3 @('-Commit', $F, '-Audited', $F, '-Verdict', 'PASS')
        Assert ($r.Code -eq 0) "$($sh.Name): the same commit checked out on another branch passes ($($r.Out))"
        # inputs that are not full commit ids
        $short = $F.Substring(0, 10)
        foreach ($bad in @('HEAD', $short, '--help', 'main', "$F^", ($F.ToUpper()), '')) {
            $r = Invoke-Server $sh $w3 @('-Commit', $bad, '-Audited', $F, '-Verdict', 'PASS')
            Assert ($r.Code -ne 0) "$($sh.Name): the commit input '$bad' is refused"
            $r = Invoke-Server $sh $w3 @('-Commit', $F, '-Audited', $bad, '-Verdict', 'PASS')
            Assert ($r.Code -ne 0) "$($sh.Name): the audited input '$bad' is refused"
        }
        # no gate file at the audited commit
        $w4 = Join-Path $tmp ('srv4-' + ($sh.Name -replace '\W', ''))
        New-Item -ItemType Directory -Force -Path $w4 | Out-Null
        [void](Invoke-G $w4 @('init', '-q', '-b', 'main'))
        Save-File $w4 'Directory.Build.props' $props
        $G = Save-Commit $w4 'no gate file'
        $r = Invoke-Server $sh $w4 @('-Commit', $G, '-Audited', $G, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0) "$($sh.Name): a repository with no docs\audit\release-gate.json is refused"
        $r = Invoke-Server $sh (Join-Path $tmp 'nowhere') @('-Commit', $G, '-Audited', $G, '-Verdict', 'PASS')
        Assert ($r.Code -ne 0) "$($sh.Name): a folder that is not a repository is refused"
    }
    # ---- the local half: what the gate hands over, and what the starter does with it ----
    $gateScript = Join-Path $toolsDir 'Test-ReleaseGate.ps1'
    $startScript = Join-Path $toolsDir 'Start-ReleaseAttestation.ps1'
    $fakeGh = Join-Path $tmp 'gh.cmd'
    [IO.File]::WriteAllText($fakeGh, "@echo off`r`necho %*>>`"%FAKE_LOG%`"`r`nif defined FAKE_NOISE echo a notice from gh 1>&2`r`nif `"%1`"==`"run`" if `"%2`"==`"list`" (type `"%FAKE_LIST%`" & exit /b 0)`r`nif `"%1`"==`"run`" if `"%2`"==`"watch`" exit /b %FAKE_WATCH_EXIT%`r`nexit /b %FAKE_RUN_EXIT%`r`n")
    $env:FAKE_LOG = Join-Path $tmp 'gh.log'
    $env:FAKE_LIST = Join-Path $tmp 'list.json'
    $env:FAKE_WATCH_EXIT = '0'
    $env:FAKE_RUN_EXIT = '0'
    # an audit report and its record; a PASS lists no MAJOR unless -Major, any other verdict lists MAJOR 1
    function Save-Audit([string]$work, [string]$commit, [string]$verdict, [switch]$Major) {
        $dir = Join-Path $work 'docs\audit\reports'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $name = "audit-$($verdict -replace ' ', '-')-" + $commit.Substring(0, 8)
        $report = Join-Path $dir "$name.md"
        $majors = if ($verdict -ne 'PASS' -or $Major) { '### 1. A finding' } else { 'No findings' }
        # as Invoke-AgyAudit.ps1 writes it: the runner's header, then agy's verdict and findings by severity
        [IO.File]::WriteAllText($report, "# Audit`n`n- Folders:`n- repo at commit $($commit.Substring(0, 9)) (committed files only), in the folder repo`n`n---`n$verdict`n`n## BLOCKER`n`nNo findings`n`n## MAJOR`n`n$majors`n`n## MINOR`n`nNo findings`n")
        $rec = [ordered]@{ kind = 'audit'; mode = 'baseline'; repo = 'repo'; release = $true; clean = $true; commit = $commit; time = '2026-01-01T00:00:00Z'; verdict = $verdict; report = $report; reportSha256 = (Get-FileHash -LiteralPath $report -Algorithm SHA256).Hash.ToLowerInvariant() }
        [IO.File]::WriteAllText((Join-Path $dir "$name.json"), ($rec | ConvertTo-Json))
        return $report
    }
    function New-Remote([string]$work) {
        $bare = $work + '.git'
        [void](& git init -q --bare -b main $bare 2>&1)
        [void](Invoke-G $work @('remote', 'add', 'origin', $bare))
        [void](Invoke-G $work @('push', '-q', 'origin', 'main'))
    }
    function Invoke-Start($shell, [string]$work, [string[]]$More) {
        Remove-Item -LiteralPath $env:FAKE_LOG -Force -ErrorAction SilentlyContinue
        $o = @(& $shell.Exe -NoProfile -ExecutionPolicy Bypass -File $startScript -Repo $work -Gh $fakeGh @More 2>&1 | ForEach-Object { [string]$_ })
        $log = if (Test-Path -LiteralPath $env:FAKE_LOG) { (Get-Content -LiteralPath $env:FAKE_LOG -Raw) } else { '' }
        return [pscustomobject]@{ Code = $LASTEXITCODE; Out = ($o -join ' '); Log = $log }
    }
    foreach ($sh in $shells) {
        Write-Host "Local half under $($sh.Name)"
        $tag = ($sh.Name -replace '\W', '')
        # the gate writes the commit, the audited commit and the verdict
        $w = New-Repo ("loc-$tag")
        $A = Save-Commit $w 'audited'
        [void](Save-Audit $w $A 'PASS')
        Save-File $w 'Directory.Build.props' ($props -replace '0\.9\.0', '0.9.1')
        $B = Save-Commit $w 'bump'
        $att = Join-Path $tmp "att-$tag.json"
        $o = @(& $sh.Exe -NoProfile -ExecutionPolicy Bypass -File $gateScript -Repo $w -Stage Release -Commit $B -AttestationFile $att 2>&1)
        Assert ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $att)) "$($sh.Name): the gate passes a version bump after the audit and writes the attestation"
        $j = if (Test-Path -LiteralPath $att) { Get-Content -LiteralPath $att -Raw | ConvertFrom-Json } else { $null }
        Assert ($j -and $j.commit -eq $B -and $j.audited -eq $A -and $j.verdict -eq 'PASS') "$($sh.Name): the attestation names the commit, the audited commit and PASS"
        # a failing audit with the sign-off beside it
        $w2 = New-Repo ("loc2-$tag")
        $A2 = Save-Commit $w2 'audited'
        $rep = Save-Audit $w2 $A2 'FAIL'
        $att2 = Join-Path $tmp "att2-$tag.json"
        [void](& $sh.Exe -NoProfile -ExecutionPolicy Bypass -File $gateScript -Repo $w2 -Stage Release -Commit $A2 -AttestationFile $att2 2>&1)
        Assert ($LASTEXITCODE -ne 0 -and -not (Test-Path -LiteralPath $att2)) "$($sh.Name): a failing audit without sign-off passes nothing and writes no attestation"
        [IO.File]::WriteAllText(($rep -replace '\.md$', '.approved.md'), "approved`n")
        [void](& $sh.Exe -NoProfile -ExecutionPolicy Bypass -File $gateScript -Repo $w2 -Stage Release -Commit $A2 -AttestationFile $att2 2>&1)
        Assert ($LASTEXITCODE -ne 0 -and -not (Test-Path -LiteralPath $att2)) "$($sh.Name): a sign-off that names no finding passes nothing and writes no attestation"
        $repHash = (Get-FileHash -LiteralPath $rep -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText(($rep -replace '\.md$', '.approved.md'), "approved`n`nReport SHA-256: $repHash`nSigned off: MAJOR 1`n")
        [void](& $sh.Exe -NoProfile -ExecutionPolicy Bypass -File $gateScript -Repo $w2 -Stage Release -Commit $A2 -AttestationFile $att2 2>&1)
        $j2 = if (Test-Path -LiteralPath $att2) { Get-Content -LiteralPath $att2 -Raw | ConvertFrom-Json } else { $null }
        Assert ($LASTEXITCODE -eq 0 -and $j2 -and $j2.verdict -eq 'SIGNED-OFF') "$($sh.Name): a failing audit whose sign-off names every BLOCKER and MAJOR is attested as SIGNED-OFF"
        # a PASS whose report still lists a MAJOR: refused like a FAIL until the sign-off names it, then attested as SIGNED-OFF
        $wm = New-Repo ("locm-$tag")
        $Am = Save-Commit $wm 'audited'
        $repm = Save-Audit $wm $Am 'PASS' -Major
        $attm = Join-Path $tmp "attm-$tag.json"
        [void](& $sh.Exe -NoProfile -ExecutionPolicy Bypass -File $gateScript -Repo $wm -Stage Release -Commit $Am -AttestationFile $attm 2>&1)
        Assert ($LASTEXITCODE -ne 0 -and -not (Test-Path -LiteralPath $attm)) "$($sh.Name): a PASS that lists a MAJOR without sign-off passes nothing and writes no attestation"
        [IO.File]::WriteAllText(($repm -replace '\.md$', '.approved.md'), "approved`n`nReport SHA-256: $((Get-FileHash -LiteralPath $repm -Algorithm SHA256).Hash.ToLowerInvariant())`nSigned off: MAJOR 1`n")
        [void](& $sh.Exe -NoProfile -ExecutionPolicy Bypass -File $gateScript -Repo $wm -Stage Release -Commit $Am -AttestationFile $attm 2>&1)
        $jm = if (Test-Path -LiteralPath $attm) { Get-Content -LiteralPath $attm -Raw | ConvertFrom-Json } else { $null }
        Assert ($LASTEXITCODE -eq 0 -and $jm -and $jm.verdict -eq 'SIGNED-OFF') "$($sh.Name): a PASS whose MAJOR the sign-off names is attested as SIGNED-OFF, not PASS"

        # the starter
        New-Remote $w
        $r = Invoke-Start $sh $w @('-NoWait')
        $bareRepo = $w + '.git'
        $attBranch = "attest/$A-PASS"
        $pushed = @(& git -C $bareRepo rev-parse --verify -q "refs/heads/$attBranch" 2>$null)
        Assert ($r.Code -eq 0 -and $pushed.Count -eq 1 -and ([string]$pushed[0]).Trim() -eq $B) "$($sh.Name): the starter pushes the commit to attest/<audited>-PASS, which starts the workflow ($($r.Out))"
        $other = @(& git -C $bareRepo branch --list 'attest/*' 2>$null)
        Assert ($other.Count -eq 1) "$($sh.Name): only the one attest branch exists"
        [IO.File]::WriteAllText($env:FAKE_LIST, "[{`"databaseId`":77,`"headSha`":`"$B`",`"createdAt`":`"2999-01-01T00:00:00Z`"}]")
        $r = Invoke-Start $sh $w @()
        $left = @(& git -C $bareRepo branch --list 'attest/*' 2>$null)
        Assert ($r.Code -eq 0 -and $r.Log -match "run list --workflow audit\.yml --branch $([regex]::Escape($attBranch)) --event push" -and $r.Log -match 'run watch 77' -and $r.Out -match 'audit check passed') "$($sh.Name): the starter waits for the push-started run and reports the audit check passed ($($r.Out) | $($r.Log))"
        Assert ($left.Count -eq 0) "$($sh.Name): the attest branch is removed once the check passed"
        $env:FAKE_WATCH_EXIT = '1'
        $r = Invoke-Start $sh $w @()
        $env:FAKE_WATCH_EXIT = '0'
        $left = @(& git -C $bareRepo branch --list 'attest/*' 2>$null)
        Assert ($r.Code -ne 0 -and $r.Out -match 'run 77 did not pass' -and $r.Out -notmatch 'audit check passed') "$($sh.Name): a run that did not pass fails the starter ($($r.Out))"
        Assert ($left.Count -eq 0) "$($sh.Name): and its attest branch is removed too"
        # git and gh that write to their error streams on work that succeeded: a server's "remote:" lines, a notice from gh
        $hook = Join-Path $bareRepo 'hooks\pre-receive'
        [IO.File]::WriteAllText($hook, "#!/bin/sh`necho 'a note from the server' >&2`nexit 0`n")
        $env:FAKE_NOISE = '1'
        $r = Invoke-Start $sh $w @()
        Remove-Item Env:\FAKE_NOISE
        $left = @(& git -C $bareRepo branch --list 'attest/*' 2>$null)
        Assert ($r.Code -eq 0 -and $r.Out -match 'audit check passed' -and $r.Out -notmatch 'REFUSED') "$($sh.Name): lines on an error stream do not make a failure of a push and a run that succeeded ($($r.Out))"
        Assert ($left.Count -eq 0) "$($sh.Name): and the attest branch is removed"
        $env:FAKE_NOISE = '1'
        $env:FAKE_WATCH_EXIT = '1'
        $r = Invoke-Start $sh $w @()
        $env:FAKE_WATCH_EXIT = '0'
        Remove-Item Env:\FAKE_NOISE
        Remove-Item -LiteralPath $hook -Force -ErrorAction SilentlyContinue
        Assert ($r.Code -ne 0 -and $r.Out -match 'did not pass') "$($sh.Name): nor do they make a pass of a run that failed ($($r.Out))"
        # a remote that refuses the push
        $hook = Join-Path $bareRepo 'hooks\pre-receive'
        [IO.File]::WriteAllText($hook, "#!/bin/sh`necho 'the server says no' >&2`nexit 1`n")
        $r = Invoke-Start $sh $w @('-NoWait')
        Remove-Item -LiteralPath $hook -Force -ErrorAction SilentlyContinue
        Assert ($r.Code -ne 0 -and $r.Out -match 'could not push' -and $r.Log -eq '') "$($sh.Name): an attest branch that cannot be pushed fails the starter ($($r.Out))"
        # a commit that is not the tip of origin/main
        Save-File $w 'src\app.txt' "later`n"
        [void](Save-Commit $w 'unpushed')
        $r = Invoke-Start $sh $w @('-NoWait')
        Assert ($r.Code -ne 0 -and $r.Log -eq '') "$($sh.Name): a commit that is not the tip of origin/main is refused and gh is not called"
        # no audit covers the commit
        $w3 = New-Repo ("loc3-$tag")
        [void](Save-Commit $w3 'nothing audited')
        New-Remote $w3
        $r = Invoke-Start $sh $w3 @('-NoWait')
        Assert ($r.Code -ne 0 -and $r.Log -eq '') "$($sh.Name): a commit the local gate refuses is not attested and gh is not called"
        $r = Invoke-Start $sh (Join-Path $tmp 'nowhere') @('-NoWait')
        Assert ($r.Code -ne 0) "$($sh.Name): a folder that is not a repository is refused"
    }

    # what starts the workflow, and that the two texts about it say the same
    Write-Host 'What the Audit workflow and the server check say about themselves'
    $audit = ([IO.File]::ReadAllText((Join-Path $root '.github\workflows\audit.yml'))) -replace "`r`n", "`n"
    $on = [regex]::Match($audit, '(?ms)^on:\n(.*?)^\S').Groups[1].Value -replace '(?m)^\s*#.*\n', ''
    Assert ($on -match "^  push:\n    branches:\n      - 'attest/\*\*'\s*$") 'the Audit workflow starts only on a push to an attest/ branch'
    $serverText = ([IO.File]::ReadAllText((Join-Path $toolsDir 'Test-AuditAttestation.ps1'))) -replace '\s+', ' '
    $auditText = $audit -replace '\n# ', ' ' -replace '\s+', ' '
    Assert ($serverText -notmatch 'dispatch|three inputs') 'the server check does not say the workflow can be started by hand or with inputs'
    Assert ($auditText -notmatch 'the only thing that makes') 'the workflow does not claim that nothing else can make its check'
    Assert ($auditText -match 'anyone who may push to this repository can make such a branch' -and $serverText -match 'Anyone who may push to the repository can still make an attest/ branch') 'both say that anyone with push rights can make an attest/ branch'
}
catch {
    # an error out of a case ends the run here, with the cases after it not run: that is a failure, never a count of the ones before it
    Assert $false "the tests stopped before their end, at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)"
}
finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host ''
Write-Host "Test-AuditAttestation.ps1: $script:Pass passed, $script:Fail failed"
exit $script:Fail
