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
using System.Windows.Interop;
using System.Windows.Media;
using Sgc.Shell.Design;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell;

/// <summary>
/// The line on the two edges that will meet when a window in hand is let go of (<see cref="WindowSnap"/>). The other edge may be a window
/// of another app, so each line is a window of its own: it lets every click through (Microsoft Learn, "Layered Windows"), never takes the
/// keyboard, and is not in the taskbar.
/// </summary>
/// <param name="window">The window in hand.</param>
internal sealed class EdgeLines(Window window)
{
    /// <summary>How thick a line is, and how far it stops short of a window's corners, which Windows 11 rounds by as much.</summary>
    internal const double Thick = 4, Corner = 8;

    private readonly List<Line> _lines = [];
    private int _thick, _corner;

    /// <summary>Where the lines on show are, those that are leaving left out.</summary>
    internal IEnumerable<PixelRect> Places => _lines.Where(l => !l.Leaves && l.IsShown).Select(l => l.Place);

    /// <summary>Shows the lines of these meetings and lets every other one go.</summary>
    /// <param name="mine">The frame of the window in hand, as a person sees it.</param>
    /// <param name="area">The usable area of its screen.</param>
    /// <param name="meetings">The edges that will meet.</param>
    /// <param name="scale">Device pixels to a unit.</param>
    internal void Show(PixelRect mine, PixelRect area, IReadOnlyList<WindowSnap.Meeting> meetings, double scale)
    {
        (_thick, _corner) = (Math.Max(1, (int)Math.Round(Thick * scale)), (int)Math.Round(Corner * scale));
        foreach (WindowSnap.Meeting met in meetings)
        {
            Put(met, true, Along(mine, met.Side, _corner));
            Put(met, false, met.With is { } other ? Along(other, WindowSnap.Facing(met.Side), _corner) : Along(area, met.Side, 0));
        }
        LetGo(line => !meetings.Contains(line.Met));
        Follow(mine);
    }

    /// <summary>Lets every line go.</summary>
    /// <param name="mine">Where the window in hand has come to.</param>
    internal void LetGo(PixelRect? mine)
    {
        LetGo(_ => true);
        if (mine is { } now) { Follow(now); }
    }

    /// <summary>Takes every line away at once.</summary>
    internal void End()
    {
        foreach (Line line in _lines) { line.Dispose(); }
        _lines.Clear();
    }

    // a line that is fading stays on its window
    private void Follow(PixelRect mine)
    {
        foreach (Line line in _lines.Where(l => l.Leaves && l.IsMine)) { line.Move(Along(mine, line.Met.Side, _corner)); }
    }

    private void LetGo(Func<Line, bool> which)
    {
        foreach (Line line in _lines.Where(l => !l.Leaves && which(l)).ToList())
        {
            line.Leaves = true;
            Fade(line, false, () =>
            {
                _ = _lines.Remove(line);
                line.Dispose();
            });
        }
    }

    private void Put(WindowSnap.Meeting met, bool isMine, PixelRect place)
    {
        Line? line = _lines.Find(l => l.Met == met && l.IsMine == isMine);
        bool comes = line is null or { Leaves: true };
        if (line is null)
        {
            line = new Line(met, isMine, window.TryFindResource("Brand.Accent") as Brush ?? SystemColors.HighlightBrush);
            _lines.Add(line);
        }
        line.Leaves = false;
        line.Move(place);
        if (comes) { Fade(line, true, null); }
    }

    // judged by the window in hand, which is in view: the line's own window has only just been made
    private void Fade(Line line, bool comes, Action? done) =>
        BrandMotion.Go(window, line.Paint, UIElement.OpacityProperty, comes ? 1 : 0, BrandMotion.Fast,
            comes ? BrandMotion.EaseEnter : BrandMotion.EaseExit, done: done);

    private PixelRect Along(PixelRect of, WindowSnap.Side side, int corner) => side switch
    {
        WindowSnap.Side.Left => new PixelRect(of.Left, of.Top + corner, of.Left + _thick, of.Bottom - corner),
        WindowSnap.Side.Right => new PixelRect(of.Right - _thick, of.Top + corner, of.Right, of.Bottom - corner),
        WindowSnap.Side.Top => new PixelRect(of.Left + corner, of.Top, of.Right - corner, of.Top + _thick),
        _ => new PixelRect(of.Left + corner, of.Bottom - _thick, of.Right - corner, of.Bottom),
    };

    /// <summary>One line: on the window in hand, or on what it will meet.</summary>
    private sealed class Line : IDisposable
    {
        private readonly HwndSource _source;

        internal Line(WindowSnap.Meeting met, bool isMine, Brush paint)
        {
            const int Popup = unchecked((int)0x80000000);   // WS_POPUP, and not yet shown
            const int Layered = 0x80000, Transparent = 0x20, NoActivate = 0x8000000, ToolWindow = 0x80, Topmost = 0x8;   // WS_EX_
            (Met, IsMine, Paint) = (met, isMine, new Border { Background = paint, Opacity = 0 });
            _source = new HwndSource(new HwndSourceParameters(string.Empty, 1, 1)
            {
                WindowStyle = Popup,
                ExtendedWindowStyle = Layered | Transparent | NoActivate | ToolWindow | Topmost,
                UsesPerPixelOpacity = true,
            })
            {
                RootVisual = Paint,
            };
            // On a screen of another scale WPF would set the size Windows suggests, and activate the line (HwndTarget.OnDpiChanged). Its
            // place is in device pixels already.
            _source.DpiChanged += (_, e) => e.Handled = true;
        }

        internal WindowSnap.Meeting Met { get; }

        internal bool IsMine { get; }

        internal Border Paint { get; }

        internal bool Leaves { get; set; }

        internal bool IsShown => NativeMethods.IsWindowVisible(_source.Handle);

        internal PixelRect Place { get; private set; }

        internal void Move(PixelRect place)
        {
            const uint NoActivate = 0x10, ShowWindow = 0x40;
            const int OverTheOthers = -1;   // HWND_TOPMOST
            Place = place;
            _ = NativeMethods.SetWindowPos(_source.Handle, OverTheOthers, place.Left, place.Top, place.Right - place.Left,
                place.Bottom - place.Top, NoActivate | ShowWindow);
        }

        public void Dispose() => _source.Dispose();
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(IntPtr window);
    }
}
