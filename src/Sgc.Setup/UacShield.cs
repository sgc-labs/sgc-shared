// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sgc.Setup;

/// <summary>
/// The Windows UAC shield (the stock "security shield" icon, SIID_SHIELD = 77 of SHSTOCKICONID), which Windows' own guideline puts on a button whose task
/// asks for permission straight away: "If all paths of a wizard and page flow require elevation, display the UAC shield at the task's entry point"
/// (Microsoft Learn, "User Account Control", Windows UX guidelines). Setup asks for it before it changes anything, whatever the job, so the button that starts
/// the job wears it. Taken from Windows (<c>SHGetStockIconInfo</c>, Windows Vista and later) so it is the system's own picture and follows its theme.
/// </summary>
internal static class UacShield
{
    private const int StockIdShield = 77;
    private const uint GetIcon = 0x100;
    private const uint SmallIcon = 0x1;
    private const int MaxPath = 260;
    private static ImageSource? _shield;
    private static bool _tried;

    /// <summary>The shield as a frozen picture to put beside a label, or null when Windows will not give it (the button then has no shield, and nothing else changes).</summary>
    internal static ImageSource? Picture
    {
        get
        {
            if (_tried) { return _shield; }
            _tried = true;
            try { _shield = Read(); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or ArgumentException or COMException or Win32Exception) { _shield = null; }
            return _shield;
        }
    }

    private static BitmapSource? Read()
    {
        StockIconInfo info = new() { Size = (uint)Marshal.SizeOf<StockIconInfo>() };
        if (NativeMethods.SHGetStockIconInfo(StockIdShield, GetIcon | SmallIcon, ref info) != 0 || info.Icon == IntPtr.Zero) { return null; }
        try
        {
            BitmapSource picture = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();   // the icon is destroyed below; the picture has its own copy of the pixels
            return picture;
        }
        finally { _ = NativeMethods.DestroyIcon(info.Icon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StockIconInfo
    {
        public uint Size;
        public IntPtr Icon;
        public int SysImageIndex;
        public int IconIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)]
        public string Path;
    }

    private static class NativeMethods
    {
        [DllImport("shell32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int SHGetStockIconInfo(int id, uint flags, ref StockIconInfo info);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr icon);
    }
}
