# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Run-Hidden.ps1 - runs a program on a Windows desktop of its own, so the windows it opens are never seen and never take the keyboard (sgc-labs/Chappaai#280):
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-Hidden.ps1 "C:\path\dotnet.exe" test Some.sln --nologo
# Writes what the program writes and exits with its exit code (124 when it took over 90 minutes and was ended). The desktop and every program started on
# it end with this run.
# For tests that open windows. Not for a test that needs a person's own desktop (PJ_REAL_DESKTOP), nor for looking at a window.
# Nothing here is elevated and nothing is changed. Windows PowerShell 5.1 or later.
$ErrorActionPreference = 'Stop'
# Windows PowerShell splits -m:1 into -m: and 1 in $args, so the arguments are read from this process's own command line: those after this file's name
$line = [Environment]::GetCommandLineArgs()
$at = -1
for ($i = 1; $i -lt $line.Count; $i++) { if ((Split-Path -Leaf $line[$i]) -eq 'Run-Hidden.ps1') { $at = $i; break } }
if ($at -lt 0) { throw 'Start it as in its first lines: powershell.exe ... -File tests\Run-Hidden.ps1 program arguments' }
$list = @($line | Select-Object -Skip ($at + 1))
if ($list.Count -lt 1) { throw 'Give the program to run, then its arguments.' }
$exe = $list[0]
if (-not (Test-Path -LiteralPath $exe)) { throw "No program at $exe." }
$list = @($list | Select-Object -Skip 1)
# an argument as Windows programs read it back (CommandLineToArgvW): quoted when empty or with a space or a quote, backslashes doubled before a quote
function Format-Arg([string]$a) { if ($a -ne '' -and $a -notmatch '[\s"]') { return $a }; '"' + (($a -replace '(\\*)"', '$1$1\"') -replace '(\\+)$', '$1$1') + '"' }
$command = (@($exe) + $list | ForEach-Object { Format-Arg $_ }) -join ' '
Add-Type -TypeDefinition @"
using System; using System.ComponentModel; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class HiddenDesktop {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SI { public int cb; public string r, desktop, title; public int x, y, xs, ys, xc, yc, fa, fl; public short sw, cr; public IntPtr r2, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p, t; public int pid, tid; }
    [StructLayout(LayoutKind.Sequential)] struct SA { public int n; public IntPtr d; public int inherit; }
    [StructLayout(LayoutKind.Sequential)] struct LIMIT { public long a, b; public uint flags; public UIntPtr c, d; public uint e; public UIntPtr f; public uint g, h; public long i1, i2, i3, i4, i5, i6; public UIntPtr j, k, l, m; }
    [DllImport("user32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateDesktop(string name, IntPtr d, IntPtr m, int f, uint access, IntPtr s);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr d);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcess(string a, System.Text.StringBuilder c, IntPtr pa, IntPtr ta, bool inherit, int f, IntPtr env, string dir, ref SI si, out PI pi);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint access, uint share, ref SA sa, uint how, uint flags, IntPtr t);
    [DllImport("kernel32", SetLastError = true)] static extern IntPtr CreateJobObject(IntPtr s, IntPtr n);
    [DllImport("kernel32", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr j, int what, ref LIMIT l, int size);
    [DllImport("kernel32", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    [DllImport("kernel32")] static extern uint ResumeThread(IntPtr t);
    [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr p, int code);
    [DllImport("kernel32")] static extern int WaitForSingleObject(IntPtr h, int ms);
    [DllImport("kernel32", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr h, out int code);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    static IntPtr desktop, job, process;
    public static void Start(string command, string name, string log) {
        desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);   // GENERIC_ALL
        if (desktop == IntPtr.Zero) throw new Win32Exception();
        // whatever it starts ends with this script, also when the script is stopped
        job = CreateJobObject(IntPtr.Zero, IntPtr.Zero); LIMIT l = new LIMIT(); l.flags = 0x2000;   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (job == IntPtr.Zero || !SetInformationJobObject(job, 9, ref l, Marshal.SizeOf(l))) throw new Win32Exception();
        SA sa = new SA(); sa.n = Marshal.SizeOf(sa); sa.inherit = 1;
        using (SafeFileHandle o = CreateFile(log, 0x40000000, 7, ref sa, 2, 0, IntPtr.Zero))
        using (SafeFileHandle i = CreateFile("NUL", 0x80000000, 7, ref sa, 3, 0, IntPtr.Zero)) {
            if (o.IsInvalid || i.IsInvalid) throw new Win32Exception();
            SI si = new SI(); si.cb = Marshal.SizeOf(si); si.desktop = name; si.fl = 0x100; si.i = i.DangerousGetHandle(); si.o = si.e = o.DangerousGetHandle(); PI pi;
            if (!CreateProcess(null, new System.Text.StringBuilder(command), IntPtr.Zero, IntPtr.Zero, true, 0x08000004, IntPtr.Zero, null, ref si, out pi)) throw new Win32Exception();   // no console window, suspended
            process = pi.p;
            if (!AssignProcessToJobObject(job, pi.p)) { Win32Exception e = new Win32Exception(); TerminateProcess(pi.p, 1); CloseHandle(pi.t); throw e; }
            ResumeThread(pi.t); CloseHandle(pi.t);
        }
    }
    public static bool Ended(int ms) { return WaitForSingleObject(process, ms) == 0; }
    public static int Code() { int code; if (!GetExitCodeProcess(process, out code)) throw new Win32Exception(); return code; }
    public static void Close() {
        if (process != IntPtr.Zero) CloseHandle(process);
        if (job != IntPtr.Zero) CloseHandle(job);
        if (desktop != IntPtr.Zero) CloseDesktop(desktop);
        process = job = desktop = IntPtr.Zero;
    }
}
"@
# build helpers that stay after a build would be ended with it, perhaps while another build uses them: none are left behind
$env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$limit = [TimeSpan]::FromMinutes(90)   # a message box nobody can see would wait for ever
$log = Join-Path ([IO.Path]::GetTempPath()) ('run-hidden-' + [guid]::NewGuid().ToString('N') + '.log')
$reader = $null
try {
    [HiddenDesktop]::Start($command, 'sgc-hidden-' + [guid]::NewGuid().ToString('N').Substring(0, 8), $log)
    $reader = New-Object IO.StreamReader ([IO.File]::Open($log, 'Open', 'Read', 'ReadWrite, Delete')), ([Text.Encoding]::UTF8)
    $clock = [Diagnostics.Stopwatch]::StartNew(); $ended = $false; $late = $false; $part = ''
    while (-not $ended -and -not $late) {
        $ended = [HiddenDesktop]::Ended(500)
        $late = -not $ended -and $clock.Elapsed -gt $limit
        $part += $reader.ReadToEnd()
        $lines = $part -split "\r?\n"
        $part = $lines[-1]   # a line not yet whole
        if ($lines.Count -gt 1) { $lines[0..($lines.Count - 2)] }
    }
    if ($part) { $part }
    if ($late) { "Ended after $($limit.TotalMinutes) minutes: it had not finished. A window that waits for an answer cannot be seen on this desktop."; $code = 124 } else { $code = [HiddenDesktop]::Code() }
}
finally {
    if ($reader) { $reader.Dispose() }
    [HiddenDesktop]::Close()
    Start-Sleep -Milliseconds 200
    Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue
}
exit $code
