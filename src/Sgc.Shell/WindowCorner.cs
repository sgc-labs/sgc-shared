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
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell;

/// <summary>A place on a screen, clear of the taskbar, that a window can be sent to.</summary>
public enum ScreenSpot
{
    /// <summary>The top left corner.</summary>
    TopLeft,

    /// <summary>The top right corner.</summary>
    TopRight,

    /// <summary>The bottom left corner.</summary>
    BottomLeft,

    /// <summary>The bottom right corner.</summary>
    BottomRight,

    /// <summary>The middle.</summary>
    Centre,
}

/// <summary>
/// Sends a window to a corner or the middle of a screen, once and at the size it has (DESIGN_SYSTEM.md section 5). It is not tied to the
/// place: the person can drag it away. What counts is the frame a person sees, so its invisible borders leave no gap. A corner where a
/// person can see another window of the family is not covered while there is room beside it.
/// </summary>
public static class WindowCorner
{
    /// <summary>
    /// How far a window's edge may be from where the sent one's would go and still count as there, in device-independent pixels: enough for
    /// one sent with another gap.
    /// </summary>
    private const double Near = 16;

    /// <summary>
    /// The room between a sent window and the edges of a corner, in device-independent pixels: none, as between two of the family's windows
    /// that meet.
    /// </summary>
    private const double FamilyGap = 0;

    /// <summary>
    /// Sends a window to a place on the screen it is on. A maximised window goes back to its own size first; one that is minimised, closed,
    /// or maximised and hidden is left alone.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="spot">Where to.</param>
    /// <param name="gap">The room to leave at the edges of a corner, in device-independent pixels.</param>
    public static void Send(Window window, ScreenSpot spot, double gap = FamilyGap)
    {
        ArgumentNullException.ThrowIfNull(window);
        Send(window, spot, gap, WindowSnap.UsableArea(new WindowInteropHelper(window).Handle));
    }

    /// <summary>
    /// Sends a window to a place on the screen it is on, and runs <paramref name="there"/> once it is there; never when it is not sent.
    /// </summary>
    internal static void Send(Window window, ScreenSpot spot, Action there) =>
        Send(window, spot, FamilyGap, WindowSnap.UsableArea(new WindowInteropHelper(window).Handle), there);

    /// <summary>
    /// Sends a window to a place on the main screen: for one opened for the first time, with no place of its own yet. Call it once the
    /// window is shown.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="spot">Where to.</param>
    /// <param name="gap">The room to leave at the edges of a corner, in device-independent pixels.</param>
    public static void SendOnMainScreen(Window window, ScreenSpot spot, double gap = FamilyGap)
    {
        ArgumentNullException.ThrowIfNull(window);
        // the main screen's top left is always 0, 0 (Microsoft Learn, The Virtual Screen)
        Send(window, spot, gap, Placement.UsableAreaOf(new PixelRect(0, 0, 100, 100)));
    }

    /// <summary>
    /// Moves a window that reaches past the usable area of its screen back inside it: for one that changed size by itself, or came back
    /// after the screens changed.
    /// </summary>
    /// <param name="window">The window.</param>
    public static void KeepInside(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (window.WindowState != WindowState.Normal
            || WindowSnap.UsableArea(handle) is not { } area
            || WindowSnap.SeenFrame(handle) is not { } seen)
        {
            return;
        }
        Move(handle, seen, seen.PulledInto(area));
    }

    /// <summary>
    /// Where a frame goes, in device pixels. One bigger than the area begins at its top left; the gap gives way before the window leaves
    /// the area.
    /// </summary>
    /// <remarks>
    /// A corner another window of the family sits in is not covered: the frame goes on along the same side of the screen, past every window
    /// against that side, or along the top or bottom when there is no room or a window beside the line is in the way, or into the corner
    /// after all when there is no room there either.
    /// </remarks>
    /// <param name="seen">The window's visible frame.</param>
    /// <param name="area">The usable area.</param>
    /// <param name="spot">Where to.</param>
    /// <param name="gap">The room to leave at the edges of a corner.</param>
    /// <param name="family">The visible frames of the family's other windows on that screen.</param>
    /// <param name="near">How far a window may be from where the sent one would go and still count as there.</param>
    internal static PixelRect Place(PixelRect seen, PixelRect area, ScreenSpot spot, int gap, IReadOnlyList<PixelRect> family, int near)
    {
        if (spot == ScreenSpot.Centre) { return seen.CentredIn(area).PulledInto(area); }
        bool atLeft = spot is ScreenSpot.TopLeft or ScreenSpot.BottomLeft, atTop = spot is ScreenSpot.TopLeft or ScreenSpot.TopRight;
        int width = seen.Right - seen.Left, height = seen.Bottom - seen.Top;
        PixelRect corner = seen.At(atLeft ? area.Left + gap : area.Right - gap - width, atTop ? area.Top + gap : area.Bottom - gap - height)
            .PulledInto(area);
        if (!family.Any(each => AtSide(each) && AtEnd(each))) { return corner; }
        // those against the side first: the order Windows lists them in, the last one used at the front, must not change where the window
        // goes
        PixelRect[] inLine = [.. family.Where(AtSide), .. family.Where(each => AtEnd(each) && !AtSide(each))];
        return Past(each => AtSide(each) ? corner.At(corner.Left, atTop ? each.Bottom : each.Top - height) : null)
            ?? Past(each => corner.At(atLeft ? each.Right : each.Left - width, corner.Top))
            ?? corner;

        bool AtSide(PixelRect each) => Math.Abs(atLeft ? each.Left - area.Left - gap : area.Right - gap - each.Right) <= near;
        bool AtEnd(PixelRect each) => Math.Abs(atTop ? each.Top - area.Top - gap : area.Bottom - gap - each.Bottom) <= near;

        // from the corner, past each window in the way until none is; null when one cannot be passed or that leaves the area
        PixelRect? Past(Func<PixelRect, PixelRect?> beyond)
        {
            PixelRect at = corner;
            while (Array.FindIndex(inLine,
                each => each.Left < at.Right && each.Right > at.Left && each.Top < at.Bottom && each.Bottom > at.Top) is >= 0 and int met)
            {
                if (beyond(inLine[met]) is not { } next || next != next.PulledInto(area)) { return null; }
                at = next;
            }
            return at;
        }
    }

    private static void Send(Window window, ScreenSpot spot, double gap, PixelRect? on, Action? there = null)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || window.WindowState == WindowState.Minimized || on is not { } area) { return; }
        if (window.WindowState == WindowState.Maximized)
        {
            if (!window.IsVisible) { return; }   // WPF gives a hidden window its own size back only when it is shown
            window.WindowState = WindowState.Normal;
        }
        // onto that screen first when it is on another, so that it has its scale there before it is measured
        if (WindowSnap.SeenFrame(handle) is { } seen && WindowSnap.UsableArea(handle) != area) { Move(handle, seen, seen.CentredIn(area)); }
        bool sent = Go();
        ScreenFollower follower = ScreenFollower.Of(window);
        if (follower.IsSettling) { follower.WhenFitted(() => Tell(Go())); }   // its size for this screen is still to be set
        else { Tell(sent); }

        void Tell(bool isThere)
        {
            if (isThere) { there?.Invoke(); }
        }

        bool Go()
        {
            if (window.WindowState != WindowState.Normal || WindowSnap.SeenFrame(handle) is not { } now) { return false; }
            double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
            Move(handle, now,
                Place(now, area, spot, (int)Math.Round(gap * scale), WindowSnap.Neighbours(handle), (int)Math.Round(Near * scale)));
            return true;
        }
    }

    private static void Move(IntPtr handle, PixelRect seen, PixelRect place)
    {
        if (place == seen) { return; }
        HiddenBorder border = HiddenBorder.Of(handle);
        Placement.MoveTo(handle, place.At(place.Left - border.Left, place.Top - border.Top));   // only its top left counts
    }
}
