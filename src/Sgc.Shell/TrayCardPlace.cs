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
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sgc.Shell.Design;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell;

/// <summary>Where a <see cref="TrayCard"/> opens: clear of the taskbar, or of the box of hidden icons, so that it covers no icon.</summary>
public static class TrayCardPlace
{
    private const double Gap = 8;

    /// <summary>Call it each time, just before the card opens.</summary>
    public static void ClearOf(Guid icon, ToolTip card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (TrayKeys.IconPointedAt(icon) is { } at && Placement.NearestArea(at) is { } area) { Put(card, at, BarOf(at), area); }
        else { card.Placement = PlacementMode.Mouse; }
    }

    internal static void Put(ToolTip card, PixelRect icon, PixelRect bar, PixelRect area)
    {
        card.PlacementRectangle = new Rect(icon.Left, icon.Top, icon.Right - icon.Left, icon.Bottom - icon.Top);
        card.CustomPopupPlacementCallback = (size, _, _) =>
        {
            PixelRect at = Beside(size, icon, bar, area, (int)Math.Round(Gap * VisualTreeHelper.GetDpi(card).DpiScaleY));
            return [new(new Point(at.Left - icon.Left, at.Top - icon.Top), PopupPrimaryAxis.None)];
        };
        card.Placement = PlacementMode.Custom;
    }

    /// <summary>Above the bar where there is room, else below it, or beside one that stands at the left or right. In device pixels.</summary>
    internal static PixelRect Beside(Size card, PixelRect icon, PixelRect bar, PixelRect area, int gap)
    {
        PixelRect over = new PixelRect(0, 0, (int)Math.Ceiling(card.Width), (int)Math.Ceiling(card.Height)).CentredIn(icon);
        PixelRect above = over.At(over.Left, bar.Top - gap - (over.Bottom - over.Top));
        PixelRect below = over.At(over.Left, bar.Bottom + gap);
        PixelRect right = over.At(bar.Right + gap, over.Top);
        PixelRect left = over.At(bar.Left - gap - (over.Right - over.Left), over.Top);
        if (above.PulledInto(area) is var a && a.Top == above.Top) { return a; }
        if (below.PulledInto(area) is var b && b.Top == below.Top) { return b; }
        if (right.PulledInto(area) is var r && r.Left == right.Left) { return r; }
        if (left.PulledInto(area) is var l && l.Left == left.Left) { return l; }
        return bar == icon ? above.PulledInto(area) : Beside(card, icon, icon, area, gap);
    }

    /// <summary>The window the icon is in: a taskbar, or the box of hidden icons.</summary>
    private static PixelRect BarOf(PixelRect icon)
    {
        const uint Root = 2;
        IntPtr part = NativeMethods.WindowFromPoint(new((icon.Left + icon.Right) / 2, (icon.Top + icon.Bottom) / 2));
        bool known = NativeMethods.GetWindowRect(NativeMethods.GetAncestor(part, Root), out PixelRect bar);
        return known && icon.PulledInto(bar) == icon ? bar : icon;
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal readonly record struct Spot(int X, int Y);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr WindowFromPoint(Spot at);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetAncestor(IntPtr window, uint which);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out PixelRect rect);
    }
}
