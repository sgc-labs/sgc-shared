// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>A window that answers Shell_NotifyIcon as Windows' taskbar does, for a desktop that has none.</summary>
public sealed class FakeTaskbar : IDisposable
{
    private const string Name = "Shell_TrayWnd";
    private const uint CopyData = 0x4A;   // WM_COPYDATA
    private const int InfoFlag = 0x10;    // NIF_INFO
    private const int Add = 0;            // NIM_ADD
    private const int SetFocus = 3;       // NIM_SETFOCUS
    private const uint FromTheIcon = 0x400;   // what the tray package asks Windows to call it with
    private const int MessageAt = 4;      // where shell32 puts the message, uFlags and szInfo; no document says so
    private const int FlagsAt = 20;
    private const int InfoAt = 296;
    private const int TitleAt = 812;     // szInfo's 256 characters and uVersion later
    private readonly NativeMethods.WndProc _answer;
    private readonly nint _window;

    /// <summary>Puts it on this thread's desktop.</summary>
    public FakeTaskbar()
    {
        _answer = (window, message, w, l) =>
        {
            if (message != CopyData) { return NativeMethods.DefWindowProcW(window, message, w, l); }
            int length = Marshal.ReadInt32(l, nint.Size);
            nint sent = Marshal.ReadIntPtr(l, 2 * nint.Size);
            if (length <= InfoAt) { return Refuses ? 0 : 1; }
            if (Marshal.ReadInt32(sent, MessageAt) == Add) { Adds++; }
            if (Marshal.ReadInt32(sent, MessageAt) == SetFocus) { KeyboardBacks++; }
            if ((Marshal.ReadInt32(sent, FlagsAt) & InfoFlag) != 0)
            {
                Notices.Add(Marshal.PtrToStringUni(sent + InfoAt) ?? string.Empty);
                Titles.Add(length > TitleAt ? Marshal.PtrToStringUni(sent + TitleAt) ?? string.Empty : string.Empty);
            }
            return Refuses ? 0 : 1;
        };
        NativeMethods.WndClass type = new() { Proc = Marshal.GetFunctionPointerForDelegate(_answer), Name = Name };
        if (NativeMethods.RegisterClassW(ref type) == 0) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
        _window = NativeMethods.CreateWindowExW(0, Name, null, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        if (_window == 0) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
    }

    /// <summary>Whether this desktop has a taskbar.</summary>
    public static bool OneIsThere => NativeMethods.FindWindowW(Name, null) != 0;

    /// <summary>Whether it takes nothing from now on.</summary>
    public bool Refuses { get; set; }

    /// <summary>The text of each notification asked for; an empty one takes the last away.</summary>
    public IList<string> Notices { get; } = [];

    /// <summary>The title of each of them.</summary>
    public IList<string> Titles { get; } = [];

    /// <summary>How often an icon was asked to be added.</summary>
    public int Adds { get; private set; }

    /// <summary>How often the keyboard was given back to the icons.</summary>
    public int KeyboardBacks { get; private set; }

    /// <summary>Sends what Windows sends when the pointer moves on the icon and comes to rest there.</summary>
    /// <param name="window">The icon's window.</param>
    public static void PointerRests(nint window)
    {
        _ = NativeMethods.SendMessageW(window, FromTheIcon, 0, 0x200);   // WM_MOUSEMOVE
        _ = NativeMethods.SendMessageW(window, FromTheIcon, 0, 0x406);   // NIN_POPUPOPEN
    }

    /// <summary>Sends what Windows sends to every window once the taskbar is made.</summary>
    /// <param name="window">The window that hears of it.</param>
    public static void SaysItIsThere(nint window) =>
        _ = NativeMethods.SendMessageW(window, NativeMethods.RegisterWindowMessageW("TaskbarCreated"), 0, 0);

    /// <inheritdoc/>
    public void Dispose()
    {
        _ = NativeMethods.DestroyWindow(_window);
        _ = NativeMethods.UnregisterClassW(Name, 0);
    }

    private static class NativeMethods
    {
        internal delegate nint WndProc(nint window, uint message, nint w, nint l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct WndClass
        {
            internal uint Style;
            internal nint Proc;
            internal int ClassExtra, WindowExtra;
            internal nint Instance, Icon, Cursor, Background;
            internal string? Menu;
            internal string Name;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern ushort RegisterClassW(ref WndClass type);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern bool UnregisterClassW(string name, nint instance);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint CreateWindowExW(uint more, string type, string? title, uint style, int x, int y,
            int width, int height, nint parent, nint menu, nint instance, nint data);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern bool DestroyWindow(nint window);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint FindWindowW(string type, string? title);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint SendMessageW(nint window, uint message, nint w, nint l);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint RegisterWindowMessageW(string name);
    }
}

/// <summary>Skipped when the tests run in view, on the person's own desktop with its taskbar.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class NoTaskbarFactAttribute : FactAttribute
{
    /// <summary>Looks whether there is a taskbar.</summary>
    public NoTaskbarFactAttribute() => Skip = WhyNot();

    internal static string? WhyNot() => !HiddenDesktop.Wanted && FakeTaskbar.OneIsThere ? "this desktop has a taskbar" : null;
}

/// <summary>As <see cref="NoTaskbarFactAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class NoTaskbarTheoryAttribute : TheoryAttribute
{
    /// <summary>Looks whether there is a taskbar.</summary>
    public NoTaskbarTheoryAttribute() => Skip = NoTaskbarFactAttribute.WhyNot();
}
