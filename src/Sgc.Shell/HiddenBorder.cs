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
using System.Runtime.InteropServices;

namespace Sgc.Shell;

/// <summary>
/// The invisible borders of a window, in device pixels: how far the rectangle Windows gives for it (GetWindowRect, and WPF's Left, Top and size) reaches beyond the frame a person sees.
/// They are there to be grabbed for sizing (Microsoft Learn, GetWindowRect): several pixels at the left, right and bottom of a window with a title bar, and the same on one that cannot be sized.
/// </summary>
/// <param name="Left">At the left.</param>
/// <param name="Top">At the top.</param>
/// <param name="Right">At the right.</param>
/// <param name="Bottom">At the bottom.</param>
internal readonly record struct HiddenBorder(int Left, int Top, int Right, int Bottom)
{
    private const int ExtendedFrameBounds = 9;   // DWMWA_EXTENDED_FRAME_BOUNDS: device pixels, whatever the window's scale

    /// <summary>The borders of a window now, shown or not; none when Windows cannot tell, or tells of a frame that is not inside the window.</summary>
    /// <param name="window">The window's handle.</param>
    internal static HiddenBorder Of(IntPtr window)
    {
        if (window == IntPtr.Zero || !NativeMethods.GetWindowRect(window, out NativeRect all)
            || NativeMethods.DwmGetWindowAttribute(window, ExtendedFrameBounds, out NativeRect seen, Marshal.SizeOf<NativeRect>()) != 0) { return default; }
        bool inside = seen.Left >= all.Left && seen.Top >= all.Top && seen.Right <= all.Right && seen.Bottom <= all.Bottom && seen.Right > seen.Left && seen.Bottom > seen.Top;
        return inside ? new HiddenBorder(seen.Left - all.Left, seen.Top - all.Top, all.Right - seen.Right, all.Bottom - seen.Bottom) : default;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect value, int size);
    }
}
