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
/// The room left for a taskbar that hides itself. Windows counts nothing for it in a screen's usable area, and for the pointer it comes out
/// only at the edge it hides at: a window kept in front that covers that edge keeps it away, and so does one whose inside fills the screen,
/// which Windows takes for a full screen one. Chromium and Windows Terminal leave the same two pixels.
/// </summary>
internal static class HiddenTaskbar
{
    /// <summary>How much of the edge is left free, in device pixels.</summary>
    internal const int Room = 2;

    /// <summary>
    /// For a test: whether a taskbar hides at an edge (left, top, right, bottom), in place of what Windows says. The usable part of the
    /// screen then stands for all of it, since a real taskbar that stays out takes room from the one and not from the other.
    /// </summary>
    [ThreadStatic]
    internal static Func<int, bool>? HidesAt;

    /// <summary>
    /// The edges of a screen where a taskbar hides: left, top, right, bottom. Windows is asked only about an edge that
    /// <paramref name="part"/> reaches.
    /// </summary>
    /// <param name="screen">The whole screen, in device pixels.</param>
    /// <param name="part">What a window may fill of it.</param>
    internal static bool[] Edges(Box screen, Box part) =>
    [
        part.Left < screen.Left + Room && At(0, screen), part.Top < screen.Top + Room && At(1, screen),
        part.Right > screen.Right - Room && At(2, screen), part.Bottom > screen.Bottom - Room && At(3, screen),
    ];

    /// <summary>That part of the screen without the room for a taskbar that hides at one of its edges.</summary>
    /// <param name="screen">The whole screen, in device pixels.</param>
    /// <param name="part">What a window may fill of it.</param>
    /// <param name="hides">The edges where one hides (<see cref="Edges"/>).</param>
    internal static Box Clear(Box screen, Box part, bool[] hides) => new(
        hides[0] ? Math.Max(part.Left, screen.Left + Room) : part.Left, hides[1] ? Math.Max(part.Top, screen.Top + Room) : part.Top,
        hides[2] ? Math.Min(part.Right, screen.Right - Room) : part.Right,
        hides[3] ? Math.Min(part.Bottom, screen.Bottom - Room) : part.Bottom);

    /// <summary>The usable area of a screen, without that room.</summary>
    /// <param name="screen">The whole screen, in device pixels.</param>
    /// <param name="usable">Its usable area, as Windows gives it.</param>
    internal static Box Clear(Box screen, Box usable)
    {
        if (HidesAt is not null) { screen = usable; }
        return Clear(screen, usable, Edges(screen, usable));
    }

    private static bool At(int edge, Box screen)
    {
        if (HidesAt is { } test) { return test(edge); }
        AppBar asked = new() { Size = Marshal.SizeOf<AppBar>(), Edge = edge, Place = screen };
        return NativeMethods.SHAppBarMessage(0xB, ref asked) != IntPtr.Zero;   // ABM_GETAUTOHIDEBAREX
    }

    /// <summary>A rectangle on the screens, in device pixels (Windows' RECT).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Box(int Left, int Top, int Right, int Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBar
    {
        internal int Size;
        internal IntPtr Window;
        internal int Message, Edge;
        internal Box Place;
        internal IntPtr More;
    }

    private static class NativeMethods
    {
        [DllImport("shell32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SHAppBarMessage(int message, ref AppBar about);
    }
}
