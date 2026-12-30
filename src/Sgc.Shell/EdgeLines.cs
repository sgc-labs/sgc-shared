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
/// The light where a window in hand will meet an edge when it is let go of (<see cref="WindowSnap"/>). It is as long as the two will touch,
/// fades to nothing at both ends, and grows as the window comes nearer. The edge may be a window of another app, so each light is a window
/// of its own: it lets every click through (Microsoft Learn, "Layered Windows"), never takes the keyboard, and is not in the taskbar.
/// </summary>
/// <param name="window">The window in hand.</param>
internal sealed class EdgeLines(Window window)
{
    /// <summary>How far a plain line stops short of the ends, which Windows 11 rounds by as much.</summary>
    internal const double Corner = 8;

    /// <summary>How near the window is when the light has all its strength, in device-independent pixels.</summary>
    internal const double Full = 4;

    /// <summary>How far the light reaches in from the edge, in device-independent pixels.</summary>
    internal const double Depth = 8;

    /// <summary>How thick the plain line of high contrast is, where a gradient would be lost.</summary>
    internal const double PlainDepth = 2;

    /// <summary>From nothing where the snap begins to 1 at <see cref="Full"/>.</summary>
    /// <param name="away">How far the edges are apart, in device-independent pixels.</param>
    internal static double StrengthAt(double away) => Math.Clamp((WindowSnap.Reach - away) / (WindowSnap.Reach - Full), 0, 1);

    private readonly List<Line> _lines = [];
    private double _scale = 1;
    private bool _isPlain;

    /// <summary>Where the lights on show are, those that are leaving left out.</summary>
    internal IEnumerable<PixelRect> Places => _lines.Where(l => !l.Leaves && l.IsShown).Select(l => l.Place);

    /// <summary>Shows the lights of these meetings and lets every other one go.</summary>
    /// <param name="mine">The frame of the window in hand, as a person sees it.</param>
    /// <param name="place">Where that frame goes if the window is let go of now.</param>
    /// <param name="area">The usable area of its screen.</param>
    /// <param name="meetings">The edges that will meet.</param>
    /// <param name="scale">Device pixels to a unit.</param>
    internal void Show(PixelRect mine, PixelRect place, PixelRect area, IReadOnlyList<WindowSnap.Meeting> meetings, double scale)
    {
        _scale = scale;
        if (_lines.Count == 0) { _isPlain = BrandTheme.Current == BrandMode.HighContrast; }
        foreach (WindowSnap.Meeting met in meetings)
        {
            double away = Math.Abs(WindowSnap.EdgeOf(mine, met.Side) - WindowSnap.EdgeOf(place, met.Side)) / scale;
            double strength = _isPlain ? 1 : StrengthAt(away);
            PixelRect other = met.With ?? area;
            WindowSnap.Side edge = met.With is null ? met.Side : WindowSnap.Facing(met.Side);
            (int start, int end) = Touch(place, other, met.Side);
            if (_isPlain && end - start > 4 * Corner * scale) { (start, end) = (start + Pixels(Corner), end - Pixels(Corner)); }
            Put(met, Along(other, edge, start, end), edge, strength);
        }
        LetGo(line => !meetings.Contains(line.Met));
    }

    /// <summary>Lets every light go.</summary>
    internal void LetGo() => LetGo(_ => true);

    /// <summary>Takes every light away at once.</summary>
    internal void End()
    {
        foreach (Line line in _lines) { line.Dispose(); }
        _lines.Clear();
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

    private void Put(WindowSnap.Meeting met, PixelRect place, WindowSnap.Side edge, double strength)
    {
        Line? line = _lines.Find(l => l.Met == met);
        bool comes = line is null or { Leaves: true };
        if (line is null)
        {
            // on white the light needs the darker shade and more of it to be seen
            bool isLight = BrandTheme.Current == BrandMode.Light;
            string shade = isLight ? "Brand.AccentPressed" : "Brand.Accent";
            Color colour = (window.TryFindResource(shade) as SolidColorBrush ?? SystemColors.HighlightBrush).Color;
            (double glow, double fine) = isLight ? (0.30, 0.75) : (0.18, 0.50);
            line = new Line(met, _isPlain ? new EdgeLight(colour) : new EdgeLight(edge, colour, glow, fine));
            _lines.Add(line);
        }
        line.Leaves = false;
        line.Move(place);
        line.Strength = strength;
        if (comes) { Fade(line, true, null); }
    }

    // judged by the window in hand, which is in view: the line's own window has only just been made
    private void Fade(Line line, bool comes, Action? done) =>
        BrandMotion.Go(window, line.Paint, UIElement.OpacityProperty, comes ? 1 : 0, BrandMotion.Fast,
            comes ? BrandMotion.EaseEnter : BrandMotion.EaseExit, done: done);

    private int Pixels(double units) => Math.Max(1, (int)Math.Round(units * _scale));

    private static bool Upright(WindowSnap.Side side) => side is WindowSnap.Side.Left or WindowSnap.Side.Right;

    /// <summary>The stretch where a window at <paramref name="place"/> and what it meets touch.</summary>
    private static (int Start, int End) Touch(PixelRect place, PixelRect other, WindowSnap.Side side) => Upright(side)
        ? (Math.Max(place.Top, other.Top), Math.Min(place.Bottom, other.Bottom))
        : (Math.Max(place.Left, other.Left), Math.Min(place.Right, other.Right));

    private PixelRect Along(PixelRect of, WindowSnap.Side edge, int start, int end)
    {
        int deep = Pixels(_isPlain ? PlainDepth : Depth);
        return edge switch
        {
            WindowSnap.Side.Left => new PixelRect(of.Left, start, of.Left + deep, end),
            WindowSnap.Side.Right => new PixelRect(of.Right - deep, start, of.Right, end),
            WindowSnap.Side.Top => new PixelRect(start, of.Top, end, of.Top + deep),
            _ => new PixelRect(start, of.Bottom - deep, end, of.Bottom),
        };
    }

    /// <summary>One light, on what the window in hand will meet.</summary>
    private sealed class Line : IDisposable
    {
        private readonly HwndSource _source;
        private readonly EdgeLight _light;

        internal Line(WindowSnap.Meeting met, EdgeLight light)
        {
            const int Popup = unchecked((int)0x80000000);   // WS_POPUP, and not yet shown
            const int Layered = 0x80000, Transparent = 0x20, NoActivate = 0x8000000, ToolWindow = 0x80, Topmost = 0x8;   // WS_EX_
            (Met, _light) = (met, light);
            Paint = new Border { Child = _light, Opacity = 0 };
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

        /// <summary>How much of the light shows, apart from the fade in and out.</summary>
        internal double Strength { set => _light.Opacity = value; }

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

    /// <summary>What is drawn: a glow with a fine line at the edge, fading to nothing at both ends, or the plain line.</summary>
    private sealed class EdgeLight : Grid
    {
        private const double Fall = 1.4;   // of the glow: quick at the edge, slow at its end

        internal EdgeLight(Color plain) => Background = Frozen(new SolidColorBrush(plain));

        internal EdgeLight(WindowSnap.Side edge, Color colour, double glow, double line)
        {
            _ = Children.Add(Glow(edge, colour, glow));
            _ = Children.Add(Fine(edge, colour, line));
        }

        private static Border Glow(WindowSnap.Side edge, Color colour, double most)
        {
            Point inwards = edge switch
            {
                WindowSnap.Side.Left => new Point(1, 0),
                WindowSnap.Side.Right => new Point(-1, 0),
                WindowSnap.Side.Top => new Point(0, 1),
                _ => new Point(0, -1),
            };
            Point from = new(inwards.X < 0 ? 1 : 0, inwards.Y < 0 ? 1 : 0);
            LinearGradientBrush glow = new() { StartPoint = from, EndPoint = from + (Vector)inwards };
            const int Steps = 8;
            for (int i = 0; i <= Steps; i++)
            {
                double at = (double)i / Steps;
                glow.GradientStops.Add(new GradientStop(Of(colour, most * Math.Pow(1 - at, Fall)), at));
            }
            return new Border { Background = Frozen(glow), OpacityMask = Ends(edge, 0.42) };
        }

        // one unit deep, as a part of the light's depth, so it needs no scale of its own
        private static Border Fine(WindowSnap.Side edge, Color colour, double most)
        {
            Border line = new() { Background = Frozen(new SolidColorBrush(Of(colour, most))), OpacityMask = Ends(edge, 0.5) };
            line.RenderTransformOrigin = new Point(edge == WindowSnap.Side.Right ? 1 : 0, edge == WindowSnap.Side.Bottom ? 1 : 0);
            const double part = 1 / Depth;
            line.RenderTransform = Frozen(Upright(edge) ? new ScaleTransform(part, 1) : new ScaleTransform(1, part));
            return line;
        }

        /// <summary>Nothing at both ends and all of it in the middle, with no corner in the curve.</summary>
        private static LinearGradientBrush Ends(WindowSnap.Side edge, double part)
        {
            LinearGradientBrush mask = new() { EndPoint = Upright(edge) ? new Point(0, 1) : new Point(1, 0) };
            const int Steps = 8;
            for (int i = 0; i <= Steps; i++)
            {
                double at = (double)i / Steps;
                Color shows = Of(Colors.Black, at * at * (3 - (2 * at)));
                mask.GradientStops.Add(new GradientStop(shows, at * part));
                mask.GradientStops.Add(new GradientStop(shows, 1 - (at * part)));
            }
            return Frozen(mask);
        }

        private static Color Of(Color colour, double part) =>
            Color.FromArgb((byte)Math.Round(255 * part), colour.R, colour.G, colour.B);

        private static T Frozen<T>(T made) where T : Freezable
        {
            made.Freeze();
            return made;
        }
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
