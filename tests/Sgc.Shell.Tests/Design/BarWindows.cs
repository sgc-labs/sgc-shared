// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Sgc.Shell.Design;

namespace Sgc.Shell.Tests.Design;

/// <summary>Windows with the family's title bar, and what Windows itself says of them, for the tests of <see cref="WindowBar"/>.</summary>
internal static class BarWindows
{
    internal const int Caption = 2, Client = 1;

    internal static DrawingImage Mark()
    {
        DrawingImage mark = new(new GeometryDrawing(Brushes.DeepSkyBlue, null, new EllipseGeometry(new Point(8, 8), 8, 8)));
        mark.Freeze();
        return mark;
    }

    internal static Window Open(ResizeMode sizes = ResizeMode.CanMinimize, BrandMode mode = BrandMode.Light, Point? at = null,
        bool fit = false, string title = "Sample", BarOver over = BarOver.Page)
    {
        StackPanel page = new();
        _ = page.Children.Add(new Button { Content = "First", Height = 40 });
        _ = page.Children.Add(new Button { Content = "Last", Height = 40 });
        Window window = new() { Title = title, Content = page, ResizeMode = sizes, ShowInTaskbar = false };
        window.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Window");
        if (fit) { (window.SizeToContent, page.Width) = (SizeToContent.WidthAndHeight, 300); }
        else { (window.Width, window.Height) = (420, 376); }
        BrandTheme.Use(window, mode);
        WindowBar.Give(window, Mark(), over: over);
        if (at is { } place)
        {
            (window.WindowStartupLocation, window.Left, window.Top, window.ShowActivated) = (WindowStartupLocation.Manual,
                place.X, place.Y, false);
            window.Show();
        }
        else { Looks.ShowOutOfSight(window); }
        if (mode == BrandMode.HighContrast) { ContrastStandIn.Set(window.Resources, on: true); }
        Looks.Settle(window);
        return window;
    }

    internal static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;

    internal static IntPtr At(Visual on, double x, double y)
    {
        Point p = on.PointToScreen(new Point(x, y));
        return ((int)p.Y << 16) | ((int)p.X & 0xFFFF);
    }

    internal static Button Named(Window window, string name) =>
        Looks.ControlView(window).OfType<ButtonAutomationPeer>().Where(p => p.GetName() == name).Select(p => (Button)p.Owner).Single();

    [StructLayout(LayoutKind.Sequential)]
    internal struct Box
    {
        public int Left, Top, Right, Bottom;

        public override readonly string ToString() => $"({Left},{Top} to {Right},{Bottom})";
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct TitleBarInfo
    {
        public int Size;
        public Box Bar;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public int[] State;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public Box[] Place;
    }

    internal static class Native
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(nint window);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint TitleBar(IntPtr window, int message, IntPtr w, ref TitleBarInfo info);

        [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out Box place);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int left, int top, int width, int height, uint how);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetClientRect(IntPtr window, out Box place);
    }
}
