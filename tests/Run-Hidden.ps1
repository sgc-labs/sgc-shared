# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Run-Hidden.ps1 - runs a program on a Windows desktop of its own, so the windows it opens are never seen and never take the keyboard (#280):
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-Hidden.ps1 "C:\path\dotnet.exe" test Some.sln --nologo
# Writes what the program wrote and exits with its exit code. The desktop belongs to this run only and is gone when the last program on it ends.
# For tests that open windows. Not for a test that needs a person's own desktop (PJ_REAL_DESKTOP), nor for looking at a window.
# Nothing here is elevated and nothing is changed. Windows PowerShell 5.1 or later.
$ErrorActionPreference = 'Stop'
if ($args.Count -lt 1) { throw 'Give the program to run, then its arguments.' }
$exe = [string]$args[0]
if (-not (Test-Path -LiteralPath $exe)) { throw "No program at $exe." }
# Windows PowerShell splits an argument like -m:1 into -m: and 1, so it is put together again
$list = New-Object Collections.Generic.List[string]
foreach ($a in @($args | Select-Object -Skip 1)) { if ($list.Count -and $list[$list.Count - 1] -match '^-[A-Za-z]+:$') { $list[$list.Count - 1] += [string]$a } else { $list.Add([string]$a) } }
$rest = @($list | ForEach-Object { $a = [string]$_; if ($a -match '[\s"]') { '"' + $a.Replace('"', '\"') + '"' } else { $a } })
$command = (@('"' + $exe + '"') + $rest) -join ' '
Add-Type -TypeDefinition @"
using System; using System.ComponentModel; using System.Runtime.InteropServices;
public static class HiddenDesktop {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SI { public int cb; public string r, desktop, title; public int x, y, xs, ys, xc, yc, fa, fl; public short sw, cr; public IntPtr r2, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p, t; public int pid, tid; }
    [DllImport("user32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateDesktop(string name, IntPtr d, IntPtr m, int f, uint access, IntPtr s);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr d);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcess(string a, string c, IntPtr pa, IntPtr ta, bool inherit, int f, IntPtr env, string dir, ref SI si, out PI pi);
    [DllImport("kernel32")] static extern int WaitForSingleObject(IntPtr h, int ms);
    [DllImport("kernel32", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr h, out int code);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    public static int Run(string command, string name) {
        IntPtr d = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);   // GENERIC_ALL
        if (d == IntPtr.Zero) throw new Win32Exception();
        try {
            SI si = new SI(); si.cb = Marshal.SizeOf(si); si.desktop = name; PI pi;
            if (!CreateProcess(null, command, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref si, out pi)) throw new Win32Exception();   // no console window
            CloseHandle(pi.t);
            try { WaitForSingleObject(pi.p, -1); int code; if (!GetExitCodeProcess(pi.p, out code)) throw new Win32Exception(); return code; }
            finally { CloseHandle(pi.p); }
        } finally { CloseDesktop(d); }
    }
}
"@
$log = Join-Path ([IO.Path]::GetTempPath()) ('run-hidden-' + [guid]::NewGuid().ToString('N') + '.log')
try {
    # cmd.exe only to send the program's output to a file: /s keeps the quotes inside as they are
    $cmd = '"' + (Join-Path ([Environment]::SystemDirectory) 'cmd.exe') + '" /d /s /c "' + $command + ' > "' + $log + '" 2>&1"'
    $code = [HiddenDesktop]::Run($cmd, 'sgc-hidden-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Encoding UTF8 }
} finally { Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue }
exit $code
