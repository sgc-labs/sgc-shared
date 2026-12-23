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
using System.Windows;
using System.Windows.Interop;
using Sgc.Shell.Design;

namespace Sgc.Shell;

/// <summary>The theme a person chose for an app. The numbers are what an app keeps, so they never change.</summary>
public enum ThemeChoice
{
    /// <summary>Windows' own theme, and every change of it.</summary>
    SameAsWindows = 0,

    /// <summary>Always light.</summary>
    Light = 1,

    /// <summary>Always dark.</summary>
    Dark = 2,
}

/// <summary>
/// The two choices a person has about an app's own windows: its theme, and whether they stay in front of other apps' windows. The app keeps the choices, and calls this as it starts and
/// after a change; this puts them to work, at once, in every open window. A Windows contrast theme always wins over the choice of a theme.
/// </summary>
public static class AppLook
{
    /// <summary>Set to True on an app's main window so that it follows <see cref="KeepOnTop"/>. The windows it owns come with it: Windows makes them topmost with their owner, and ends it with their owner.</summary>
    public static readonly DependencyProperty KeepsOnTopProperty =
        DependencyProperty.RegisterAttached("KeepsOnTop", typeof(bool), typeof(AppLook), new PropertyMetadata(false, OnKeepsOnTopChanged));

    private static readonly List<WeakReference<Window>> s_windows = [];
    private static bool s_reads;

    /// <summary>The theme in use.</summary>
    public static ThemeChoice Theme { get; private set; }

    /// <summary>Whether the app's windows stay in front.</summary>
    public static bool OnTop { get; private set; }

    /// <summary>Puts a theme to work, in the windows that are open and in those opened later. Call it on the app's own thread.</summary>
    /// <param name="choice">The theme. A number that is no choice counts as Windows' own.</param>
    public static void UseTheme(ThemeChoice choice)
    {
        if (choice is not (ThemeChoice.Light or ThemeChoice.Dark)) { choice = ThemeChoice.SameAsWindows; }
        if (choice == Theme) { return; }
        Theme = choice;
        if (!s_reads)
        {
            s_reads = true;
            Func<BrandMode> windows = BrandTheme.Reader;
            BrandTheme.Reader = () => Theme switch { ThemeChoice.Light => BrandMode.Light, ThemeChoice.Dark => BrandMode.Dark, _ => windows() };
        }
#if NET
#pragma warning disable WPF0001 // the theme switch the apps themselves use (ThemeMode on the Application)
        // WPF's own controls follow the same choice, in an app that has them follow Windows
        if (Application.Current is { } app && app.CheckAccess() && app.ThemeMode != ThemeMode.None)
        {
            app.ThemeMode = choice switch { ThemeChoice.Light => ThemeMode.Light, ThemeChoice.Dark => ThemeMode.Dark, _ => ThemeMode.System };
        }
#pragma warning restore WPF0001
#endif
        BrandTheme.WindowsChanged();
    }

    /// <summary>Keeps the app's windows in front of other apps' windows, or stops doing so. Call it on the app's own thread.</summary>
    /// <param name="on">Whether they stay in front.</param>
    public static void KeepOnTop(bool on)
    {
        OnTop = on;
        lock (s_windows)
        {
            _ = s_windows.RemoveAll(w => !w.TryGetTarget(out _));
            foreach (WeakReference<Window> one in s_windows)
            {
                if (one.TryGetTarget(out Window? window) && window.CheckAccess())
                {
                    window.Topmost = on;
                    if (on) { BringForward(window); }
                }
            }
        }
    }

    /// <summary>Sets <see cref="KeepsOnTopProperty"/>.</summary>
    public static void SetKeepsOnTop(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(KeepsOnTopProperty, value);
    }

    /// <summary>Gets <see cref="KeepsOnTopProperty"/>.</summary>
    public static bool GetKeepsOnTop(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(KeepsOnTopProperty);
    }

    /// <summary>For the tests: both choices as on a new PC. The test puts back <see cref="BrandTheme.Reader"/> itself.</summary>
    internal static void Forget()
    {
        (Theme, OnTop, s_reads) = (ThemeChoice.SameAsWindows, false, false);
        lock (s_windows) { s_windows.Clear(); }
    }

    /// <summary>
    /// Puts a window and those it owns among the windows in front, each over its owner as before. Windows does it for one window only when others are owned: asked for the owner, it marks the
    /// owned one and leaves the owner behind (seen on Windows 11, and not what SetWindowPos's page says). Taking them all back needs one call, which WPF makes.
    /// </summary>
    private static void BringForward(Window window)
    {
        const uint NoSize = 0x1, NoMove = 0x2, NoActivate = 0x10, NoOwnerOrder = 0x200;
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return; }   // not shown yet: it starts in front
        _ = NativeMethods.SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, NoSize | NoMove | NoActivate | NoOwnerOrder);
        foreach (Window owned in window.OwnedWindows.Cast<Window>().OrderBy(w => w.IsActive)) { BringForward(owned); }   // the one in use last, so on top
    }

    private static void OnKeepsOnTopChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Window window || !(bool)e.NewValue) { return; }
        lock (s_windows) { s_windows.Add(new WeakReference<Window>(window)); }
        window.Topmost = OnTop;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
