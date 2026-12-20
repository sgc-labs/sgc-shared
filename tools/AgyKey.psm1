# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
Starting agy (the Antigravity CLI) for the audit runner, with a Gemini API key for that one process only, or with no key at all.
Loads in Windows PowerShell 5.1 and PowerShell 7.

- Get-AgyApiKey reads a generic credential from Windows Credential Manager (CredReadW, CRED_TYPE_GENERIC, freed with CredFree).
  The credential's blob is the key as UTF-16 text, as cmdkey and the Credential Manager window store a generic password.
- Invoke-AgyProcess starts agy with UseShellExecute off and its own copy of this process's environment: with -ApiKey it adds
  GEMINI_API_KEY to that copy (removes the other sign-in routes and folder moves agy reads, $AgyOtherAuthAndHome, and turns
  agy's self-update off), without it removes GEMINI_API_KEY from it. This process's own environment, the user's and the
  machine's are never changed, and the key is never on the command line. agy reads the key only from that variable, and only
  when its settings say modelProvider "gemini" (antigravity.google/docs/cli/install); the runner sets that per run with
  agy's --settings, which is never saved.
- Output is read as UTF-8 (agy is a Go program), stdout first, then stderr, and every copy of the key is replaced before
  anything is returned; KeyInOutput says whether there was one.
- agy and every process it starts run in a Windows job object that ends them all when agy is done, at a time limit
  (TimedOut), when the call is stopped (Ctrl+C), and when this PowerShell itself ends (its window closed).
- Test-AgyKeyModeSafe says why agy may not be given the key (not read-only and on its own, or its settings allow more than
  reading files), Find-AgyKeyCopy finds the files written during a run that hold the key, Get-AgySignIn reads from agy's log
  how it signed in, Get-AgyModelId reads `agy models`.
#>
Set-StrictMode -Version 3
# the environment variables a key run leaves out of agy's environment: other ways to sign in, and moves of agy's own folder
$AgyOtherAuthAndHome = @('GOOGLE_API_KEY', 'AGY_ADC_AUTH', 'GOOGLE_APPLICATION_CREDENTIALS', 'GEMINI_HOME', 'ANTIGRAVITY_APP_DATA_DIR')

if (-not ('SgcAgyCredential' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class SgcAgyCredential
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDENTIAL
    {
        public uint Flags; public uint Type; public IntPtr TargetName; public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize; public IntPtr CredentialBlob; public uint Persist;
        public uint AttributeCount; public IntPtr Attributes; public IntPtr TargetAlias; public IntPtr UserName;
    }
    const uint CRED_TYPE_GENERIC = 1;
    const int ERROR_NOT_FOUND = 1168;
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("advapi32.dll")]
    static extern void CredFree(IntPtr buffer);

    // the key, or null when there is no generic credential with that target
    public static string Read(string target)
    {
        IntPtr p;
        if (!CredRead(target, CRED_TYPE_GENERIC, 0, out p))
        {
            int e = Marshal.GetLastWin32Error();
            if (e == ERROR_NOT_FOUND) return null;
            throw new System.ComponentModel.Win32Exception(e);
        }
        try
        {
            CREDENTIAL c = (CREDENTIAL)Marshal.PtrToStructure(p, typeof(CREDENTIAL));
            if (c.CredentialBlobSize == 0 || c.CredentialBlob == IntPtr.Zero) return null;
            byte[] b = new byte[c.CredentialBlobSize];
            Marshal.Copy(c.CredentialBlob, b, 0, b.Length);
            string s = Encoding.Unicode.GetString(b).Trim();
            Array.Clear(b, 0, b.Length);
            return s.Length == 0 ? null : s;
        }
        finally { CredFree(p); }
    }
}
'@
}

# A Windows job object for agy and every process it starts (learn.microsoft.com/windows/win32/procthread/job-objects): with
# JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE, closing its last handle ends them all, also when this PowerShell ends without running
# its finally blocks (its window closed). The handle is not inheritable, so agy never holds it. Nested jobs (Windows 8 and later)
# let it work when this PowerShell is itself in a job.
if (-not ('SgcAgyJob' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class SgcAgyJob
{
    [StructLayout(LayoutKind.Sequential)]
    struct BASIC_LIMIT
    {
        public long PerProcessUserTimeLimit; public long PerJobUserTimeLimit; public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize; public UIntPtr MaximumWorkingSetSize; public uint ActiveProcessLimit;
        public UIntPtr Affinity; public uint PriorityClass; public uint SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS { public ulong R, W, O, RB, WB, OB; }
    [StructLayout(LayoutKind.Sequential)]
    struct EXTENDED_LIMIT
    {
        public BASIC_LIMIT Basic; public IO_COUNTERS Io; public UIntPtr ProcessMemoryLimit; public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed; public UIntPtr PeakJobMemoryUsed;
    }
    const int JobObjectExtendedLimitInformation = 9;
    const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref EXTENDED_LIMIT info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool TerminateJobObject(IntPtr job, uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);

    // a job that ends every process in it when its last handle closes, or IntPtr.Zero when one cannot be made
    public static IntPtr Create()
    {
        IntPtr job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero) return IntPtr.Zero;
        EXTENDED_LIMIT info = new EXTENDED_LIMIT();
        info.Basic.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref info, (uint)Marshal.SizeOf(typeof(EXTENDED_LIMIT))))
        {
            CloseHandle(job);
            return IntPtr.Zero;
        }
        return job;
    }
    public static bool Assign(IntPtr job, IntPtr process) { return job != IntPtr.Zero && AssignProcessToJobObject(job, process); }
    // ends every process in the job and closes it, once: the caller's handle is set to IntPtr.Zero before it is closed, so a
    // second call (a stop that lands during the first) does nothing
    public static void End(ref IntPtr job)
    {
        IntPtr h = System.Threading.Interlocked.Exchange(ref job, IntPtr.Zero);
        if (h == IntPtr.Zero) return;
        TerminateJobObject(h, 1);
        CloseHandle(h);
    }
}
'@
}

# The Gemini API key stored under this target in Windows Credential Manager (a generic credential of this user), or $null.
function Get-AgyApiKey {
    [CmdletBinding()]
    param([string]$Target = 'SGC-Gemini-API-Key')
    [SgcAgyCredential]::Read($Target)
}

# One argument quoted as CommandLineToArgvW and the C runtime read it back: Windows PowerShell 5.1 (.NET Framework) has only
# ProcessStartInfo.Arguments, one string, where PowerShell 7 has ArgumentList.
function ConvertTo-AgyCommandLineArgument([string]$Value) {
    if ($Value.Length -gt 0 -and $Value -notmatch '[\s"]') { return $Value }
    $sb = New-Object Text.StringBuilder
    [void]$sb.Append('"')
    $slashes = 0
    foreach ($c in $Value.ToCharArray()) {
        if ($c -eq [char]92) { $slashes++; continue }
        if ($c -eq '"') { [void]$sb.Append([char]92, $slashes * 2 + 1); [void]$sb.Append('"') }
        else { if ($slashes) { [void]$sb.Append([char]92, $slashes) }; [void]$sb.Append($c) }
        $slashes = 0
    }
    if ($slashes) { [void]$sb.Append([char]92, $slashes * 2) }
    [void]$sb.Append('"')
    $sb.ToString()
}

# Ends agy and every process it started: the job when there is one (and sets the caller's handle to zero, so it is closed
# once), otherwise the tree from a still-running agy down (Process.Kill(true) in PowerShell 7, taskkill /T /F in Windows
# PowerShell 5.1, whose .NET Framework has no tree kill). Without the job, what agy started cannot be found once agy has ended.
function Stop-AgyProcessTree([Diagnostics.Process]$Process, [ref]$Job, [bool]$InJob) {
    [SgcAgyJob]::End($Job)
    try {
        if ($InJob -and $Process.WaitForExit(5000)) { return }
        if ($Process.HasExited) { return }
        if ($Process.GetType().GetMethod('Kill', [type[]]@([bool]))) { $Process.Kill($true) }
        else { & (Join-Path ([Environment]::GetFolderPath('System')) 'taskkill.exe') /T /F /PID $Process.Id 2>&1 | Out-Null }
        [void]$Process.WaitForExit(5000)
    } catch { }   # never started, or already gone
}

# Starts agy (an .exe, or a .ps1 stand-in run by this same PowerShell) in a folder and waits for it, at most TimeoutSeconds.
# Returns the output lines, with every copy of the key replaced, the exit code, and whether it was stopped at the time limit.
# agy and every process it starts are in a job of their own: when agy ends, runs out of time, or this call is stopped
# (Ctrl+C, which PowerShell acts on between statements, so the wait is in short steps), whatever is left of them is ended.
function Invoke-AgyProcess {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$FilePath,
        [string[]]$ArgumentList = @(),
        [Parameter(Mandatory)][string]$WorkingDirectory,
        [string]$ApiKey,
        [ValidateRange(1, 86400)][int]$TimeoutSeconds = 3600,
        # no job: only the tests use it, to reach the tree kill that is used when agy cannot be put in a job
        [Parameter(DontShow)][switch]$NoJob
    )
    $file = $FilePath
    $all = @($ArgumentList)
    if ([IO.Path]::GetExtension($FilePath) -eq '.ps1') {
        $file = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        $all = @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $FilePath) + $all
    }
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = $file
    $psi.WorkingDirectory = $WorkingDirectory
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object Text.UTF8Encoding($false)
    if ($psi.PSObject.Properties.Name -contains 'ArgumentList') { foreach ($a in $all) { $psi.ArgumentList.Add([string]$a) } }
    else { $psi.Arguments = (@($all | ForEach-Object { ConvertTo-AgyCommandLineArgument ([string]$_) }) -join ' ') }
    # the child's own copy of this process's environment (Environment in .NET Core and .NET Framework 4.6 and later)
    # (assigned inside the if, not from it: the output of an if would be enumerated into an array of its entries)
    if ($psi.PSObject.Properties.Name -contains 'Environment') { $envBlock = $psi.Environment } else { $envBlock = $psi.EnvironmentVariables }
    [void]$envBlock.Remove('GEMINI_API_KEY')
    if ($ApiKey) {
        # with the key, no other way to sign in, and agy's folder where the runner searches it afterwards (~\.gemini)
        # (the names are those in agy 1.6.1's program file)
        foreach ($n in $AgyOtherAuthAndHome) { [void]$envBlock.Remove($n) }
        $envBlock['AGY_CLI_DISABLE_AUTO_UPDATE'] = 'true'   # no update of agy in the middle of a key run
        $envBlock['GEMINI_API_KEY'] = $ApiKey
    }

    $p = New-Object Diagnostics.Process
    $p.StartInfo = $psi
    $job = $(if ($NoJob) { [IntPtr]::Zero } else { [SgcAgyJob]::Create() })
    $inJob = $false; $ended = $false; $timedOut = $false
    try {
        [void]$p.Start()
        $inJob = [SgcAgyJob]::Assign($job, $p.Handle)
        $stdout = $p.StandardOutput.ReadToEndAsync()
        $stderr = $p.StandardError.ReadToEndAsync()
        $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
        while (-not $p.WaitForExit(250)) { if ([DateTime]::UtcNow -ge $deadline) { $timedOut = $true; break } }
        # whatever agy left running (or agy itself, out of time) ends before its output is read: nothing holds the pipes then
        Stop-AgyProcessTree $p ([ref]$job) $inJob
        $ended = $true
        $text = ''
        foreach ($t in $stdout, $stderr) {
            try { if ($t.Wait(10000)) { $text += $t.Result.TrimEnd() + "`n" } } catch { }
        }
        $keyInOutput = $false
        if ($ApiKey) { $keyInOutput = $text.Contains($ApiKey); $text = $text.Replace($ApiKey, '[the API key, removed]') }
        [pscustomobject]@{
            Output      = @($text.Trim() -split '\r?\n')
            ExitCode    = $(if ($timedOut) { -1 } else { $p.ExitCode })
            KeyInOutput = $keyInOutput
            TimedOut    = $timedOut
        }
    } finally {
        # stopped part-way (Ctrl+C, an error): agy and all it started end here
        if (-not $ended) { Stop-AgyProcessTree $p ([ref]$job) $inJob }
        if ($ApiKey) { [void]$envBlock.Remove('GEMINI_API_KEY') }
        $p.Dispose()
    }
}

# Why agy may not be given the key with these arguments and this settings.json, one line each; nothing when it may. With the
# key, agy runs only read-only: --mode plan, once, and no --dangerously-skip-permissions; and its settings.json allows no tool
# but reading files (a community report against agy 1.1.12 has the agent list its environment, key included, into its transcript).
function Test-AgyKeyModeSafe {
    [CmdletBinding()]
    param([string[]]$ArgumentList = @(), [string]$SettingsPath)
    $modes = @()
    for ($i = 0; $i -lt $ArgumentList.Count; $i++) {
        $a = $ArgumentList[$i]
        if ($a -eq '-p' -or $a -eq '--print' -or $a -eq '--prompt') { $i++; continue }   # the prompt is text, not a switch
        if ($a -eq '--mode') { $modes += $(if ($i + 1 -lt $ArgumentList.Count) { $ArgumentList[$i + 1] } else { '' }); $i++ }
        elseif ($a -like '--mode=*') { $modes += $a.Substring(7) }
        elseif ($a -like '--dangerously-skip-permissions*') { 'agy would approve its own tool use (--dangerously-skip-permissions)' }
        elseif ($a -eq '--server' -or $a -like '--server=*' -or $a -like '--remote-control*' -or $a -like '--remote-agent*') {
            "agy would use a shared or remote session, which may be signed in another way ($a)"
        }
    }
    if ($ArgumentList -notcontains '--no-server') { 'agy would not run on its own (--no-server)' }
    if ($modes.Count -ne 1 -or $modes[0] -ne 'plan') { 'agy would not run in read-only plan mode (--mode plan, once)' }
    if ($SettingsPath -and (Test-Path -LiteralPath $SettingsPath)) {
        $s = $null
        try { $s = [IO.File]::ReadAllText($SettingsPath) | ConvertFrom-Json } catch { "agy's settings.json could not be read ($SettingsPath)" }
        if ($s -and $s.PSObject.Properties.Name -contains 'permissions' -and $null -ne $s.permissions) {
            foreach ($prop in $s.permissions.PSObject.Properties) {
                if ($prop.Name -eq 'deny') { continue }
                if ($prop.Name -ne 'allow') { "agy's settings.json has a permission setting this runner does not know (permissions.$($prop.Name))"; continue }
                foreach ($rule in @($prop.Value)) {
                    if ([string]$rule -notmatch '^read_file\(') { "agy's settings.json allows a tool other than reading files ($rule)" }
                }
            }
        }
    }
}

# Every file under the given folders (or the given files) written since a time that holds the key, as UTF-8 or UTF-16 text,
# as Path (its full path) and Result 'key'; every file written since then that could not be opened, so was not checked, as
# Result 'unreadable'; and every folder that could not be looked in (what is in it, of any age, was not checked), as Result
# 'unlisted'. Never the text around the key.
function Find-AgyKeyCopy {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$ApiKey,
        [string[]]$Path = @(),
        [datetime]$Since = [datetime]::MinValue
    )
    $latin = [Text.Encoding]::GetEncoding(28591)   # one character per byte, so a byte search is a text search
    $needles = @($latin.GetString([Text.Encoding]::UTF8.GetBytes($ApiKey)), $latin.GetString([Text.Encoding]::Unicode.GetBytes($ApiKey)))
    $sinceUtc = $Since.ToUniversalTime()
    foreach ($root in $Path) {
        if (-not $root -or -not (Test-Path -LiteralPath $root)) { continue }
        $listErrors = @()
        if (Test-Path -LiteralPath $root -PathType Leaf) { $files = @(Get-Item -LiteralPath $root -Force) }
        else { $files = @(Get-ChildItem -LiteralPath $root -Recurse -File -Force -ErrorAction SilentlyContinue -ErrorVariable listErrors) }
        # a folder that could not be listed: what is in it was not checked
        foreach ($e in @($listErrors)) { [pscustomobject]@{ Path = [string]$e.TargetObject; Result = 'unlisted' } }
        foreach ($f in $files) {
            if ($f.LastWriteTimeUtc -lt $sinceUtc) { continue }
            $bytes = $null
            try {
                $fs = New-Object IO.FileStream($f.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
                try { $ms = New-Object IO.MemoryStream; $fs.CopyTo($ms); $bytes = $ms.ToArray() } finally { $fs.Dispose() }
            } catch { [pscustomobject]@{ Path = $f.FullName; Result = 'unreadable' }; continue }
            $text = $latin.GetString($bytes)
            foreach ($n in $needles) { if ($text.IndexOf($n, [StringComparison]::Ordinal) -ge 0) { [pscustomobject]@{ Path = $f.FullName; Result = 'key' }; break } }
        }
    }
}

# How agy says it signed in, from its log (--log-file): the "effective" route of its last "ChainedAuth: authenticated via"
# line (gemini_api_key with the key, keyring for the signed-in account), or nothing when the log has no such line.
function Get-AgySignIn([string]$LogPath) {
    if (-not $LogPath -or -not (Test-Path -LiteralPath $LogPath -PathType Leaf)) { return }
    $fs = New-Object IO.FileStream($LogPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try { $text = (New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)).ReadToEnd() } finally { $fs.Dispose() }
    $found = [regex]::Matches($text, 'ChainedAuth: authenticated via [A-Za-z0-9_]+ \(effective: ([A-Za-z0-9_]+)\)')
    if ($found.Count) { $found[$found.Count - 1].Groups[1].Value }
}

# The model ids `agy models` lists (the first column of each line).
function Get-AgyModelId([string[]]$Output) {
    foreach ($line in $Output) { if ($line -match '^([A-Za-z0-9][A-Za-z0-9._-]*)\t') { $Matches[1] } }
}

Export-ModuleMember -Function Get-AgyApiKey, ConvertTo-AgyCommandLineArgument, Invoke-AgyProcess, Test-AgyKeyModeSafe, Find-AgyKeyCopy, Get-AgySignIn, Get-AgyModelId
