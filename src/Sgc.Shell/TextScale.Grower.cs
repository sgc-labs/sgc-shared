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
using System.ComponentModel;
using System.Windows;

namespace Sgc.Shell;

public static partial class TextScale
{
    /// <summary>Makes a window as big as its text needs, and follows the text size while it is open.</summary>
    private sealed class Grower
    {
        private readonly Window _window;
        private readonly Designed _minWidth = new();
        private readonly Designed _minHeight = new();
        private readonly Designed _width = new();
        private readonly Designed _height = new();
        private double _applied = 1.0;
        private double _appliedAcross = 1.0;   // the same for its width, which a window of the one column grows in one step
        private double _designedWidth;   // its size before anything changed it; NaN where it is as big as its content
        private double _designedHeight;
        private SizeToContent _designedFit;
        private Size? _content;    // the size its content last gave it, for a window that is as big as its content
        private bool _fitAgain;    // it left its normal state as big as its content, and is to be that again

        internal Grower(Window window)
        {
            _window = window;
            if (window.IsInitialized) { Start(); }
            // after every attribute of the window is read: its width may come after this one
            else { window.Initialized += (_, _) => Start(); }
        }

        private void Start()
        {
            (_designedWidth, _designedHeight, _designedFit) = (_window.Width, _window.Height, _window.SizeToContent);
            // the window holds this through Closed, so the (weak) listener lives as long as the window does
            PropertyChangedEventManager.AddHandler(Source.Instance, OnChanged, nameof(Source.Value));
            _window.Closed += OnClosed;
            if (_designedFit != SizeToContent.Manual)
            {
                _window.SizeChanged += (_, _) =>
                {
                    if (_window.SizeToContent != SizeToContent.Manual && _window.WindowState == WindowState.Normal)
                    {
                        _content = new Size(_window.ActualWidth, _window.ActualHeight);
                    }
                };
                _window.StateChanged += (_, _) =>
                {
                    if (_fitAgain && !_window.Dispatcher.HasShutdownStarted) { _ = _window.Dispatcher.InvokeAsync(FitAgain); }
                };
            }
            // ScreenFollower knows the window's screen and owns the rule; it calls this now and whenever the screen, its DPI or its usable
            // area changes
            ScreenFollower.Of(_window).Grow(Apply, Note);
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _window.Closed -= OnClosed;
            PropertyChangedEventManager.RemoveHandler(Source.Instance, OnChanged, nameof(Source.Value));
        }

        private bool Resizable => _window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;

        internal Size? Chosen()
        {
            if (!Resizable || _fitAgain) { return null; }
            if (_window.WindowState == WindowState.Normal)
            {
                // a resize they let go of is otherwise taken only at the next Size, or when the window is minimised or maximised
                Size now = new(_window.Width, _window.Height);
                if (FitsContent(now)) { return null; }
                Note(now, ScreenFollower.Of(_window).Suggested);
            }
            (double width, double height) = (_width.Design, _height.Design);
            if (double.IsNaN(width) || double.IsNaN(height)) { return null; }
            return Designed.Is(width, _designedWidth) && Designed.Is(height, _designedHeight) ? null : new Size(width, height);
        }

        internal void Reopen(Size size)
        {
            if (!Resizable) { return; }
            _window.SizeToContent = SizeToContent.Manual;
            // a side that was as big as its content has no size to work from until it is given one
            (_window.Width, _window.Height) = (size.Width, size.Height);
            _width.Choose(size.Width, _window.Width);
            _height.Choose(size.Height, _window.Height);
            // the Size of the rule, from what was chosen and not from what this screen let through
            ScreenFollower.Of(_window).Refit(force: true);
        }

        /// <summary>
        /// Whether a size-to-content window still fits its content at <paramref name="size"/>. WPF stops fitting on a resize, but also on a
        /// maximise, when the window still has the size its content gave it.
        /// </summary>
        private bool FitsContent(Size size) => _designedFit != SizeToContent.Manual
            && (_window.SizeToContent == _designedFit
                || (_content is { } content && Designed.Is(size.Width, content.Width) && Designed.Is(size.Height, content.Height)));

        /// <summary>In its normal state again, the window that was as big as its content follows it again.</summary>
        private void FitAgain()
        {
            if (!_fitAgain || _window.WindowState != WindowState.Normal) { return; }
            _fitAgain = false;
            _window.SizeToContent = _designedFit;
        }

        /// <summary>The side's size, or NaN when it is the content's to decide.</summary>
        private double Side(double size, SizeToContent side) =>
            _fitAgain && (_designedFit == side || _designedFit == SizeToContent.WidthAndHeight) ? double.NaN : size;

        private void OnChanged(object? sender, PropertyChangedEventArgs e) => ScreenFollower.Of(_window).Refit(force: true);

        /// <summary>
        /// Sizes the window for the current text size and the usable <paramref name="area"/> of its screen, from its designed size.
        /// <paramref name="suggested"/> is unused: <see cref="Note"/> has already taken any size the person chose.
        /// </summary>
        private void Apply(Rect area, Size? suggested)
        {
            double growth = GrowthFor(Factor);
            double across = !GetColumn(_window) ? growth : Percent >= WideFrom ? Wider : 1;
            double most = Math.Max(0, ScreenShare * area.Height);
            double widest = Math.Max(0, ScreenShare * area.Width);
            // Each is worked out from the designed size, not from the last answer, which a clamp to a small screen may have cut, and all
            // four before any is set: a minimum above the width or height makes the window raise it by itself.
            double minWidth = _minWidth.At(_window.MinWidth, _appliedAcross, across, v => Math.Min(v, widest), chosen: true);
            double minHeight = _minHeight.At(_window.MinHeight, _applied, growth, v => Math.Min(v, most), chosen: true);
            double width = _width.At(Side(_window.Width, SizeToContent.Width), _appliedAcross, across,
                v => Math.Clamp(v, minWidth, Math.Max(minWidth, widest)), chosen: false);
            double height = _height.At(Side(_window.Height, SizeToContent.Height), _applied, growth,
                v => Math.Clamp(v, minHeight, Math.Max(minHeight, most)), chosen: false);
            // growing, each size is set before its minimum; shrinking, after it (so the old minimum never holds the new size up)
            if (growth > _applied)
            {
                if (!double.IsNaN(width)) { _window.Width = width; }
                if (!double.IsNaN(height)) { _window.Height = height; }
                _window.MinWidth = minWidth;
                _window.MinHeight = minHeight;
            }
            else
            {
                _window.MinWidth = minWidth;
                _window.MinHeight = minHeight;
                if (!double.IsNaN(width)) { _window.Width = width; }
                if (!double.IsNaN(height)) { _window.Height = height; }
            }
            (_applied, _appliedAcross) = (growth, across);
        }

        /// <summary>
        /// Records a width or height the person chose since the last Size (letting go of a resize runs no Size). A size from the DPI-change
        /// rectangle Windows suggested (<paramref name="suggested"/>), from a screen clamp or from the content is not theirs.
        /// </summary>
        private void Note(Size now, Size? suggested)
        {
            if (_window.WindowState != WindowState.Normal) { _fitAgain = FitsContent(now); }   // it was just maximised or minimised
            now = new Size(Side(now.Width, SizeToContent.Width), Side(now.Height, SizeToContent.Height));
            _width.Note(now.Width, _appliedAcross,
                chosen: !Designed.Is(now.Width, suggested?.Width) && !_width.CutTo(now.Width, _window.MaxWidth));
            _height.Note(now.Height, _applied,
                chosen: !Designed.Is(now.Height, suggested?.Height) && !_height.CutTo(now.Height, _window.MaxHeight));
        }

        /// <summary>
        /// One size of the window and what it was designed at: the size it has at 100%. A change by anyone else (the person, the window's
        /// own code) is taken as the new size at the growth it was made at. The rectangle Windows suggests for a DPI change is not: it is
        /// no one's choice.
        /// </summary>
        private sealed class Designed
        {
            private double _design = double.NaN;
            private double _set = double.NaN;

            /// <summary>The size at 100%.</summary>
            internal double Design => _design;

            /// <summary>Takes <paramref name="design"/> as someone's choice at 100%, whatever size the window has now.</summary>
            internal void Choose(double design, double current) => (_design, _set) = (design, current);

            /// <summary>
            /// Whether the window is as big as its screen lets it be (<paramref name="most"/>) and was to be bigger: the screen's doing,
            /// not a choice.
            /// </summary>
            internal bool CutTo(double current, double most) => Is(current, most) && _set > most;

            internal double At(double current, double applied, double growth, Func<double, double> hold, bool chosen)
            {
                // not a size the window has (it is as big as its content)
                if (double.IsNaN(current) || double.IsInfinity(current)) { return current; }
                Note(current, applied, chosen);
                // at 100% the window is the size it was designed at, as it is when it starts there
                double next = growth > 1.0 ? hold(_design * growth) : _design;
                _set = next;
                return next;
            }

            /// <summary>
            /// Takes <paramref name="current"/> as the size at <paramref name="applied"/> growth when it is someone's choice: it is not
            /// what was last set, and <paramref name="chosen"/>.
            /// </summary>
            internal void Note(double current, double applied, bool chosen)
            {
                if (double.IsNaN(current) || double.IsInfinity(current)) { return; }
                if (double.IsNaN(_design) || (chosen && !Is(current, _set)))
                {
                    _design = current / applied;
                    _set = current;
                }
            }

            /// <summary>
            /// Whether a size the window has is <paramref name="size"/>. WPF rounds a window to whole device pixels, so the two can differ
            /// by a fraction.
            /// </summary>
            internal static bool Is(double current, double? size) => size is { } s && !double.IsNaN(s) && Math.Abs(current - s) <= 1.0;
        }
    }
}
