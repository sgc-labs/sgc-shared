// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Sgc.Shell.Tests;

/// <summary>Sends keys to a window as Windows does, message by message,
/// so that what Windows says of a key held down is part of the test.</summary>
internal static class KeyMessages
{
    /// <summary>A key goes down, or repeats, in whatever in the window has the keyboard.</summary>
    /// <param name="held">Whether Windows says that the key was down already.</param>
    /// <param name="alt">Whether Alt is held with it.</param>
    internal static void Down(Window window, Key key, bool held, bool alt = false) =>
        Post(window, alt ? 0x0104 : 0x0100, key, 1 | (held ? 1 << 30 : 0) | (alt ? 1 << 29 : 0));

    /// <summary>A key is let go.</summary>
    internal static void Up(Window window, Key key) => Post(window, 0x0101, key, 1 | (1 << 30) | (1 << 31));

    private static void Post(Window window, int message, Key key, int about)
    {
        Assert.True(NativeMethods.PostMessageW(new WindowInteropHelper(window).Handle, message, KeyInterop.VirtualKeyFromKey(key), about));
        Looks.Settle(window);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
