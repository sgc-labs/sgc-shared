// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Midway.Core;

namespace Midway.Shell;

/// <summary>
/// A tray app's own icon with a small health mark at the bottom right, drawn here so an app has one
/// icon file and four states. The dot has a white ring so it can be told from the icon on a dark or a light taskbar,
/// and its colour is never the only signal: the tooltip says the same in words.
/// </summary>
public static class TrayIconPainter
{
    private const int Size = 32;

    private const string IconResource = "PuddleJumper.icon-32.png";   // embedded: no pack: address, so it loads with or without an Application

    /// <summary>The colour of the dot for a level.</summary>
    public static Color DotColour(SummaryLevel level) => level switch
    {
        SummaryLevel.Good => Color.FromRgb(0x2E, 0x9E, 0x5B),
        SummaryLevel.Warning => Color.FromRgb(0xE0, 0x9A, 0x10),
        SummaryLevel.Problem => Color.FromRgb(0xD0, 0x3B, 0x3B),
        _ => Color.FromRgb(0x8A, 0x8A, 0x8A),
    };

    /// <summary>
    /// The mark inside the white disc. Each level has its own shape as well as its own colour, so the states can be told
    /// apart without seeing colour: a filled circle for working, a ring for paused, a triangle for a warning, a diamond for a problem.
    /// </summary>
    private static void DrawMark(DrawingContext dc, SummaryLevel level, Point c)
    {
        // In high contrast the mark is the system text colour on the system window colour: the shape alone carries the state.
        SolidColorBrush fill = new(SystemParameters.HighContrast ? SystemColors.WindowTextColor : DotColour(level));
        const double r = 6.5;
        switch (level)
        {
            case SummaryLevel.Good:
                dc.DrawEllipse(fill, null, c, r, r);
                break;
            case SummaryLevel.Paused:
                dc.DrawEllipse(SystemParameters.HighContrast ? SystemColors.WindowBrush : Brushes.White, new Pen(fill, 2.2), c, r - 1.1, r - 1.1);
                break;
            case SummaryLevel.Warning:
                dc.DrawGeometry(fill, null, Polygon(new Point(c.X, c.Y - r), new Point(c.X + r, c.Y + r * 0.8), new Point(c.X - r, c.Y + r * 0.8)));
                break;
            default:
                dc.DrawGeometry(fill, null, Polygon(new Point(c.X, c.Y - r), new Point(c.X + r, c.Y), new Point(c.X, c.Y + r), new Point(c.X - r, c.Y)));
                break;
        }
    }

    private static StreamGeometry Polygon(params Point[] points)
    {
        StreamGeometry g = new();
        using (StreamGeometryContext ctx = g.Open())
        {
            ctx.BeginFigure(points[0], isFilled: true, isClosed: true);
            ctx.PolyLineTo(points.Skip(1).ToArray(), isStroked: true, isSmoothJoin: false);
        }
        g.Freeze();
        return g;
    }

    /// <summary>The icon (a PNG stream, 32 by 32) with the mark for a level, as a frozen 32 by 32 picture.</summary>
    public static BitmapSource Render(Stream basePng, SummaryLevel level)
    {
        ArgumentNullException.ThrowIfNull(basePng);
        BitmapImage icon = new();
        icon.BeginInit();
        icon.StreamSource = basePng;
        icon.CacheOption = BitmapCacheOption.OnLoad;
        icon.EndInit();
        icon.Freeze();

        DrawingVisual visual = new();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawImage(icon, new Rect(0, 0, Size, Size));
            Point centre = new(Size - 9, Size - 9);
            dc.DrawEllipse(SystemParameters.HighContrast ? SystemColors.WindowBrush : Brushes.White, null, centre, 9, 9);
            DrawMark(dc, level, centre);
        }
        RenderTargetBitmap target = new(Size, Size, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    /// <summary>
    /// The same picture as a Windows icon. The tray library cannot take a bitmap drawn in memory (it crashed the app
    /// at start), nor one with no file address, so the icon is handed over whole. It owns its handle; make four, once.
    /// </summary>
    public static System.Drawing.Icon RenderIcon(Stream basePng, SummaryLevel level)
    {
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(Render(basePng, level)));
        using MemoryStream stream = new();
        encoder.Save(stream);
        stream.Position = 0;
        using System.Drawing.Bitmap bitmap = new(stream);
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using System.Drawing.Icon borrowed = System.Drawing.Icon.FromHandle(handle);
            return (System.Drawing.Icon)borrowed.Clone();   // a copy that owns its own handle, so the one above can go
        }
        finally
        {
            _ = NativeMethods.DestroyIcon(handle);
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr handle);
    }
}