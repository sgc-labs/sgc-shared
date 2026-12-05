# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Gives GitHub's Windows runner a 1920 x 1080 screen before the window tests (sgc-labs/PuddleJumper#41).
#
# The runner's desktop is 1024 x 768 (a usable 1024 x 720), smaller than any screen the tests are
# written on, and window tests failed there that pass on a real PC (sgc-labs/Chappaai#314). The
# runner's tests run in a signed-in desktop session, where the display mode can be changed like on
# any PC. This lists the modes the display offers, picks 1920 x 1080 (or the largest offered when it
# is not), switches to it for this session only (nothing is saved), and prints the screen before and
# after. It never fails the build: when the mode cannot be changed it says so as a warning, and the
# tests run on the screen there is. check.ps1's run on the emulated small screen still covers small
# screens on the dev PC.
#
# It does nothing outside GitHub Actions, so running it by mistake can't change your own screen.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { Write-Host 'Set-RunnerScreen: not on a GitHub Actions runner, so the screen is left as it is.'; exit 0 }

try {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class RunnerScreen
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool SystemParametersInfo(int action, int param, ref RECT rect, int winIni);
    static DEVMODE Blank() { DEVMODE dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); return dm; }
    // every mode the primary display offers, as width, height, bits per pixel
    public static int[][] Modes()
    {
        var all = new System.Collections.Generic.List<int[]>();
        for (int i = 0; ; i++)
        {
            DEVMODE dm = Blank();
            if (!EnumDisplaySettings(null, i, ref dm)) { break; }
            all.Add(new[] { dm.dmPelsWidth, dm.dmPelsHeight, dm.dmBitsPerPel });
        }
        return all.ToArray();
    }
    // switches the primary display to that size for this session only (flags 0: nothing is saved); 0 is done
    public static int Switch(int width, int height)
    {
        DEVMODE dm = Blank();
        if (!EnumDisplaySettings(null, -1, ref dm)) { return -100; }   // ENUM_CURRENT_SETTINGS
        dm.dmPelsWidth = width; dm.dmPelsHeight = height;
        dm.dmFields = 0x00080000 | 0x00100000;   // DM_PELSWIDTH | DM_PELSHEIGHT
        return ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
    }
    public static string Now()
    {
        RECT work = new RECT();
        SystemParametersInfo(0x30, 0, ref work, 0);   // SPI_GETWORKAREA
        return GetSystemMetrics(0) + " x " + GetSystemMetrics(1) + " (usable " + (work.Right - work.Left) + " x " + (work.Bottom - work.Top) + ")";
    }
}
'@
    Write-Host "Screen before: $([RunnerScreen]::Now())"
    $modes = @([RunnerScreen]::Modes())
    Write-Host "Modes the display offers: $(@($modes | ForEach-Object { '{0}x{1}' -f $_[0], $_[1] } | Select-Object -Unique) -join ', ')"
    $want = @($modes | Where-Object { $_[0] -eq 1920 -and $_[1] -eq 1080 } | Select-Object -First 1)
    if (-not $want.Count) { $want = @($modes | Sort-Object { $_[0] * $_[1] } -Descending | Select-Object -First 1) }
    if (-not $want.Count) { Write-Host '::warning::Set-RunnerScreen: the display lists no modes, so the screen stays as it is.'; exit 0 }
    $w = $want[0][0]; $h = $want[0][1]
    if ([RunnerScreen]::GetSystemMetrics(0) -ge $w -and [RunnerScreen]::GetSystemMetrics(1) -ge $h) { Write-Host "The screen is already $w x $h or bigger."; exit 0 }
    $code = [RunnerScreen]::Switch($w, $h)
    Write-Host "Asked for $w x ${h}: Windows answered $code (0 is done)"
    Start-Sleep -Seconds 2   # the shell moves the taskbar and the work area after the change
    Write-Host "Screen after: $([RunnerScreen]::Now())"
    if ($code -ne 0) { Write-Host "::warning::Set-RunnerScreen: Windows refused the change ($code), so the tests run on the screen there is." }
} catch {
    Write-Host "::warning::Set-RunnerScreen: $($_.Exception.Message) The tests run on the screen there is."
}
exit 0
