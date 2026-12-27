// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;

namespace Sgc.Shell.Tests;

/// <summary>A bare window that is not one of WPF's, out of sight, to stand for another app's:
/// WPF sees only that its own lost the keyboard.</summary>
internal sealed class PlainWindow : IDisposable
{
    // WS_POPUP, WS_VISIBLE, WS_EX_TOOLWINDOW (no taskbar button)
    private const uint Popup = 0x80000000, Visible = 0x10000000, ToolWindow = 0x80;

    /// <param name="visible">False for one that is never shown, as the window behind a tray icon is.</param>
    public PlainWindow(bool visible = true) =>
        Handle = NativeMethods.CreateWindowExW(ToolWindow, "STATIC", string.Empty, Popup | (visible ? Visible : 0),
            -32000, -32000, 10, 10, 0, 0, 0, 0);

    public IntPtr Handle { get; }

    /// <summary>Makes it the window its thread uses, without bringing anything to the front.</summary>
    public void Use() => Use(Handle);

    /// <summary>The same for any window of this thread.</summary>
    public static void Use(IntPtr window) => _ = NativeMethods.SetFocus(window);

    /// <summary>What Windows sends a window when the person clicks in another program (WM_ACTIVATEAPP).</summary>
    public static void TellAnotherProgramIsUsed(IntPtr window) => _ = NativeMethods.SendMessageW(window, 0x001C, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Windows' own desktop window, which belongs to another program.</summary>
    public static IntPtr NotOurs => NativeMethods.GetDesktopWindow();

    public void Dispose() => _ = NativeMethods.DestroyWindow(Handle);

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr CreateWindowExW(uint extended, string className, string title, uint style, int x, int y, int width,
            int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SetFocus(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyWindow(IntPtr window);
    }
}
