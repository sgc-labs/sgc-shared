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
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Shell;

/// <summary>
/// Follows Windows' Settings &gt; Accessibility &gt; Text size, which WPF ignores. Windows stores it per user as a percentage
/// (100 to 225) in <c>HKCU\Software\Microsoft\Accessibility\TextScaleFactor</c>; this class only reads it.
/// A window marks its text sizes with <see cref="FontSizeProperty"/>, <see cref="LineHeightProperty"/>, <see cref="WidthProperty"/>
/// and <see cref="ZoomProperty"/>, and they follow the setting while the app runs. <see cref="GrowsProperty"/> lets the window grow to fit, never past the screen.
/// </summary>
public static class TextScale
{
    /// <summary>The smallest setting Windows offers, in percent: the text as designed.</summary>
    public const int MinPercent = 100;

    /// <summary>The largest setting Windows offers, in percent.</summary>
    public const int MaxPercent = 225;

    /// <summary>The key Windows keeps the setting in, under the current user.</summary>
    internal const string KeyPath = @"Software\Microsoft\Accessibility";

    /// <summary>The value Windows keeps the setting in: a DWORD, 100 to 225.</summary>
    internal const string ValueName = "TextScaleFactor";

    /// <summary>How much of the extra size a window gives to its own width and height, as against its text: half, so the window stays a window.</summary>
    private const double GrowShare = 0.5;

    /// <summary>The most of the screen's working area a window takes when it grows.</summary>
    private const double ScreenShare = 0.92;

    /// <summary>Set to a size in points to make an element's text that size at 100%, and bigger when Windows' Text size is.</summary>
    public static readonly DependencyProperty FontSizeProperty =
        DependencyProperty.RegisterAttached("FontSize", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnFontSizeChanged));

    /// <summary>Set to a line height to make an element's lines that tall at 100%, and taller when Windows' Text size is bigger.</summary>
    public static readonly DependencyProperty LineHeightProperty =
        DependencyProperty.RegisterAttached("LineHeight", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnLineHeightChanged));

    /// <summary>Set to a width for an element that is as wide as some text (a box for a number): wider when Windows' Text size is bigger.</summary>
    public static readonly DependencyProperty WidthProperty =
        DependencyProperty.RegisterAttached("Width", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnWidthChanged));

    /// <summary>Set to a smallest height for a control that sits in a row of text (a switch, a text box): taller when Windows' Text size is bigger, so rows stay one height.</summary>
    public static readonly DependencyProperty MinHeightProperty =
        DependencyProperty.RegisterAttached("MinHeight", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnMinHeightChanged));

    /// <summary>Set to true on a shape or picture that sits beside text and should stay in proportion to it (the state mark by the headline).</summary>
    public static readonly DependencyProperty ZoomProperty =
        DependencyProperty.RegisterAttached("Zoom", typeof(bool), typeof(TextScale), new PropertyMetadata(false, OnZoomChanged));

    /// <summary>
    /// Set beside <see cref="ZoomProperty"/> to the most an element zooms (1.5: at most one and a half times its size, however big the text): for a picture that
    /// would otherwise fill the window at the biggest text size and push the words off it. 0, the default, is no limit.
    /// </summary>
    public static readonly DependencyProperty ZoomLimitProperty =
        DependencyProperty.RegisterAttached("ZoomLimit", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnZoomLimitChanged));

    /// <summary>Set to true on a window to make it grow with the text size, never past the screen, and shrink back.</summary>
    public static readonly DependencyProperty GrowsProperty =
        DependencyProperty.RegisterAttached("Grows", typeof(bool), typeof(TextScale), new PropertyMetadata(false, OnGrowsChanged));

    /// <summary>
    /// Set to true on a window of the family's one column (DESIGN_SYSTEM.md section 5, "Widths"): it keeps its width until the text is <see cref="WideFrom"/> percent, and is half as wide
    /// again from there. Its height still grows with the text (<see cref="GrowsProperty"/>).
    /// </summary>
    public static readonly DependencyProperty ColumnProperty =
        DependencyProperty.RegisterAttached("Column", typeof(bool), typeof(TextScale), new PropertyMetadata(false));

    /// <summary>The text size, in percent, from which a window of the one column is wider.</summary>
    public const int WideFrom = 150;

    /// <summary>How much wider it is then.</summary>
    private const double Wider = 1.5;

    private static readonly List<WeakReference<Source>> s_sources = [];
    private static readonly Lock s_lock = new();
    private static int s_percent = -1;

    [ThreadStatic]
    private static int? s_forced;

    /// <summary>What reads the setting (the registry; the tests swap it). Returns percent.</summary>
    internal static Func<int> Reader { get; set; } = ReadSetting;

    /// <summary>The setting now, in percent, 100 to 225. 100 when Windows has none (the person never changed it).</summary>
    public static int Percent
    {
        get
        {
            if (s_forced is { } forced) { return forced; }
            lock (s_lock)
            {
                if (s_percent < 0) { s_percent = Clamp(Reader()); }
                return s_percent;
            }
        }
    }

    /// <summary>The setting now as a factor: 1.0 to 2.25.</summary>
    public static double Factor => Percent / 100.0;

    /// <summary>How much bigger a window is made for a text factor: half of what the text grew by.</summary>
    /// <param name="factor">1.0 to 2.25.</param>
    public static double GrowthFor(double factor) => 1 + ((Math.Clamp(factor, 1.0, MaxPercent / 100.0) - 1) * GrowShare);

    /// <summary>A setting held to what Windows offers.</summary>
    /// <param name="percent">Any number.</param>
    public static int Clamp(int percent) => Math.Clamp(percent, MinPercent, MaxPercent);

    /// <summary>The setting as Windows keeps it: a number in the registry. Anything else (nothing, text, a number out of range) is held to 100 to 225, or 100.</summary>
    /// <param name="stored">What the registry holds, or null.</param>
    public static int Parse(object? stored) => stored is int number ? Clamp(number) : MinPercent;

    /// <summary>The setting in the registry (under the current user, read only), or 100 if it cannot be read.</summary>
    public static int ReadSetting() => ReadSetting(KeyPath);

    /// <summary>The setting under another key (for the tests, which never touch the real one).</summary>
    /// <param name="keyPath">The key under the current user.</param>
    internal static int ReadSetting(string keyPath)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath);
            return Parse(key?.GetValue(ValueName));
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return MinPercent;
        }
    }

    /// <summary>
    /// Reads the setting again and, if it changed, tells every window that follows it. Called when Windows says its settings changed
    /// and when its registry key does; cheap, and safe from any thread.
    /// </summary>
    public static void Refresh()
    {
        int now = Clamp(Reader());
        Source[] listening;
        lock (s_lock)
        {
            if (now == s_percent) { return; }
            s_percent = now;
            s_sources.RemoveAll(w => !w.TryGetTarget(out _));
            listening = [.. s_sources.Select(w => w.TryGetTarget(out Source? s) ? s : null).OfType<Source>()];
        }
        foreach (Source source in listening) { source.Post(); }
    }

    /// <summary>Starts listening for Windows changing the setting while the app runs (once; there is nothing to stop).</summary>
    public static void Watch() => Watcher.Start();

    /// <summary>Makes the element's text <paramref name="points"/> at 100%.</summary>
    /// <param name="element">The element.</param>
    /// <param name="points">The size at 100%.</param>
    public static void SetFontSize(DependencyObject element, double points)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(FontSizeProperty, points);
    }

    /// <summary>The size an element's text has at 100%, or 0 if it does not follow.</summary>
    /// <param name="element">The element.</param>
    public static double GetFontSize(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(FontSizeProperty);
    }

    /// <summary>Makes the element's lines <paramref name="height"/> tall at 100%.</summary>
    /// <param name="element">The element.</param>
    /// <param name="height">The line height at 100%.</param>
    public static void SetLineHeight(DependencyObject element, double height)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(LineHeightProperty, height);
    }

    /// <summary>The line height at 100%, or 0.</summary>
    /// <param name="element">The element.</param>
    public static double GetLineHeight(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(LineHeightProperty);
    }

    /// <summary>Makes the element <paramref name="width"/> wide at 100%.</summary>
    /// <param name="element">The element.</param>
    /// <param name="width">The width at 100%.</param>
    public static void SetWidth(DependencyObject element, double width)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(WidthProperty, width);
    }

    /// <summary>The width at 100%, or 0.</summary>
    /// <param name="element">The element.</param>
    public static double GetWidth(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(WidthProperty);
    }

    /// <summary>Makes the element at least <paramref name="height"/> tall at 100%.</summary>
    /// <param name="element">The element.</param>
    /// <param name="height">The smallest height at 100%.</param>
    public static void SetMinHeight(DependencyObject element, double height)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(MinHeightProperty, height);
    }

    /// <summary>The smallest height at 100%, or 0.</summary>
    /// <param name="element">The element.</param>
    public static double GetMinHeight(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(MinHeightProperty);
    }

    /// <summary>Makes the element stay in proportion to the text (or not).</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True to follow the text size.</param>
    public static void SetZoom(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ZoomProperty, value);
    }

    /// <summary>Whether the element stays in proportion to the text.</summary>
    /// <param name="element">The element.</param>
    public static bool GetZoom(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(ZoomProperty);
    }

    /// <summary>Sets the most an element zooms.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The most it zooms (1.5 is one and a half times); 0 for no limit.</param>
    public static void SetZoomLimit(DependencyObject element, double value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ZoomLimitProperty, value);
    }

    /// <summary>The most an element zooms, or 0 for no limit.</summary>
    /// <param name="element">The element.</param>
    public static double GetZoomLimit(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(ZoomLimitProperty);
    }

    /// <summary>Makes the window grow with the text size (or not).</summary>
    /// <param name="element">The window.</param>
    /// <param name="value">True to grow.</param>
    public static void SetGrows(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(GrowsProperty, value);
    }

    /// <summary>Whether the window grows with the text size.</summary>
    /// <param name="element">The window.</param>
    public static bool GetGrows(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(GrowsProperty);
    }

    /// <summary>Makes the window one of the family's one column (or not). Set it before the window is shown.</summary>
    /// <param name="element">The window.</param>
    /// <param name="value">True for a window of the column.</param>
    public static void SetColumn(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ColumnProperty, value);
    }

    /// <summary>Whether the window is one of the family's one column.</summary>
    /// <param name="element">The window.</param>
    public static bool GetColumn(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(ColumnProperty);
    }

    /// <summary>For the tests: answers as if Windows' Text size were <paramref name="percent"/>, on this thread, until the result is disposed.</summary>
    /// <param name="percent">100 to 225.</param>
    internal static IDisposable Force(int percent)
    {
        int? before = s_forced;
        s_forced = Clamp(percent);
        Source.Instance.Changed();
        return new Undo(() =>
        {
            s_forced = before;
            Source.Instance.Changed();
        });
    }

    /// <summary>Keeps a control's own property at the factor (1.0 to 2.25), for one that draws in proportion to the text beside it.</summary>
    internal static void Follow(DependencyObject element, DependencyProperty property) => Bind(element, property, 1);

    private static void Bind(DependencyObject element, DependencyProperty property, double design)
    {
        if (design <= 0)
        {
            BindingOperations.ClearBinding(element, property);
            return;
        }
        _ = BindingOperations.SetBinding(element, property, new Binding(nameof(Source.Value))
        {
            Source = Source.Instance,
            Mode = BindingMode.OneWay,
            Converter = Times.Instance,
            ConverterParameter = design,
        });
    }

    private static void OnFontSizeChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) =>
        Bind(element, System.Windows.Documents.TextElement.FontSizeProperty, (double)e.NewValue);

    private static void OnLineHeightChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) =>
        Bind(element, TextBlock.LineHeightProperty, (double)e.NewValue);

    private static void OnWidthChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) =>
        Bind(element, FrameworkElement.WidthProperty, (double)e.NewValue);

    private static void OnMinHeightChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) =>
        Bind(element, FrameworkElement.MinHeightProperty, (double)e.NewValue);

    private static void OnZoomChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) => Zoom(element, (bool)e.NewValue);

    private static void OnZoomLimitChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (GetZoom(element)) { Zoom(element, true); }   // the limit came after the zoom: bind again with it
    }

    private static void Zoom(DependencyObject element, bool on)
    {
        if (element is not FrameworkElement shape) { return; }
        if (on)
        {
            ScaleTransform zoom = new();
            Capped cap = new(shape);
            foreach (DependencyProperty axis in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            {
                _ = BindingOperations.SetBinding(zoom, axis, new Binding(nameof(Source.Value)) { Source = Source.Instance, Mode = BindingMode.OneWay, Converter = cap });
            }
            shape.LayoutTransform = zoom;
        }
        else
        {
            shape.LayoutTransform = Transform.Identity;
        }
    }

    /// <summary>The factor, but no more than the element's <see cref="ZoomLimitProperty"/> when it has one.</summary>
    private sealed class Capped(FrameworkElement shape) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double factor = (double)value;
            double limit = GetZoomLimit(shape);
            return limit >= 1 ? Math.Min(factor, limit) : factor;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private static void OnGrowsChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is Window window && (bool)e.NewValue) { window.SetValue(GrowerProperty, new Grower(window)); }
    }

    private static readonly DependencyProperty GrowerProperty = DependencyProperty.RegisterAttached("Grower", typeof(Grower), typeof(TextScale));

    /// <summary>The size the person gave a window that grows with the text, as it is at 100% text (<see cref="Placement"/>); null when they left it at its designed size, or cannot size it.</summary>
    /// <param name="window">The window.</param>
    internal static Size? ChosenSize(Window window) => (window.GetValue(GrowerProperty) as Grower)?.Chosen();

    /// <summary>Gives a window that grows with the text a size <see cref="ChosenSize"/> answered before, at the text size now and held to the screen it is on.</summary>
    /// <param name="window">The window.</param>
    /// <param name="size">That size.</param>
    internal static void Reopen(Window window, Size size) => (window.GetValue(GrowerProperty) as Grower)?.Reopen(size);

    private static void Register(Source source)
    {
        lock (s_lock) { s_sources.Add(new WeakReference<Source>(source)); }
        Watcher.Start();
    }

    /// <summary>The one object every following element binds to, one per UI thread (it passes the change on to that thread).</summary>
    private sealed class Source : INotifyPropertyChanged
    {
        [ThreadStatic]
        private static Source? s_instance;

        private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;

        private Source() => Register(this);

        internal static Source Instance => s_instance ??= new Source();

        public event PropertyChangedEventHandler? PropertyChanged;

#pragma warning disable CA1822 // a binding reads an instance property
        /// <summary>The factor, 1.0 to 2.25.</summary>
        public double Value => Factor;
#pragma warning restore CA1822

        internal void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));

        /// <summary>Says it changed, on this source's own thread, from any thread.</summary>
        internal void Post()
        {
            if (_dispatcher.HasShutdownStarted) { return; }
            _ = _dispatcher.InvokeAsync(Changed);
        }
    }

    private sealed class Times : IValueConverter
    {
        internal static readonly Times Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            Math.Round((double)value * (double)parameter, 2);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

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
            else { window.Initialized += (_, _) => Start(); }   // after every attribute of the window is read: its width may come after this one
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
                    if (_window.SizeToContent != SizeToContent.Manual && _window.WindowState == WindowState.Normal) { _content = new Size(_window.ActualWidth, _window.ActualHeight); }
                };
                _window.StateChanged += (_, _) => { if (_fitAgain && !_window.Dispatcher.HasShutdownStarted) { _ = _window.Dispatcher.InvokeAsync(FitAgain); } };
            }
            // ScreenFollower knows the window's screen and owns the rule; it calls this now and whenever the screen, its DPI or its usable area changes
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
            (_window.Width, _window.Height) = (size.Width, size.Height);   // a side that was as big as its content has no size to work from until it is given one
            _width.Choose(size.Width, _window.Width);
            _height.Choose(size.Height, _window.Height);
            ScreenFollower.Of(_window).Refit(force: true);   // the Size of the rule, from what was chosen and not from what this screen let through
        }

        /// <summary>Whether a size-to-content window still fits its content at <paramref name="size"/>. WPF stops fitting on a resize,
        /// but also on a maximise, when the window still has the size its content gave it.</summary>
        private bool FitsContent(Size size) => _designedFit != SizeToContent.Manual
            && (_window.SizeToContent == _designedFit || (_content is { } content && Designed.Is(size.Width, content.Width) && Designed.Is(size.Height, content.Height)));

        /// <summary>In its normal state again, the window that was as big as its content follows it again.</summary>
        private void FitAgain()
        {
            if (!_fitAgain || _window.WindowState != WindowState.Normal) { return; }
            _fitAgain = false;
            _window.SizeToContent = _designedFit;
        }

        /// <summary>The side's size, or NaN when it is the content's to decide.</summary>
        private double Side(double size, SizeToContent side) => _fitAgain && (_designedFit == side || _designedFit == SizeToContent.WidthAndHeight) ? double.NaN : size;

        private void OnChanged(object? sender, PropertyChangedEventArgs e) => ScreenFollower.Of(_window).Refit(force: true);

        /// <summary>Sizes the window for the current text size and the usable <paramref name="area"/> of its screen, from its designed size.
        /// <paramref name="suggested"/> is unused: <see cref="Note"/> has already taken any size the person chose.</summary>
        private void Apply(Rect area, Size? suggested)
        {
            double growth = GrowthFor(Factor);
            double across = !GetColumn(_window) ? growth : Percent >= WideFrom ? Wider : 1;
            double most = Math.Max(0, ScreenShare * area.Height);
            double widest = Math.Max(0, ScreenShare * area.Width);
            // each size is worked out from the size the window was designed at, not from the last answer, which a clamp to a small screen may have cut;
            // all four are worked out before any is set (a minimum above the width or height makes the window raise it by itself); the minimums grow with the text
            // too, so a window made as small as it goes still holds its bigger words
            double minWidth = _minWidth.At(_window.MinWidth, _appliedAcross, across, v => Math.Min(v, widest), chosen: true);
            double minHeight = _minHeight.At(_window.MinHeight, _applied, growth, v => Math.Min(v, most), chosen: true);
            double width = _width.At(Side(_window.Width, SizeToContent.Width), _appliedAcross, across, v => Math.Clamp(v, minWidth, Math.Max(minWidth, widest)), chosen: false);
            double height = _height.At(Side(_window.Height, SizeToContent.Height), _applied, growth, v => Math.Clamp(v, minHeight, Math.Max(minHeight, most)), chosen: false);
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

        /// <summary>Records a width or height the person chose since the last Size (letting go of a resize runs no Size). A size from the
        /// DPI-change rectangle Windows suggested (<paramref name="suggested"/>), from a screen clamp or from the content is not theirs.</summary>
        private void Note(Size now, Size? suggested)
        {
            if (_window.WindowState != WindowState.Normal) { _fitAgain = FitsContent(now); }   // it was just maximised or minimised
            now = new Size(Side(now.Width, SizeToContent.Width), Side(now.Height, SizeToContent.Height));
            _width.Note(now.Width, _appliedAcross, chosen: !Designed.Is(now.Width, suggested?.Width) && !_width.CutTo(now.Width, _window.MaxWidth));
            _height.Note(now.Height, _applied, chosen: !Designed.Is(now.Height, suggested?.Height) && !_height.CutTo(now.Height, _window.MaxHeight));
        }

        /// <summary>
        /// One size of the window and what it was designed at: the size it has at 100%. A change by anyone else (the person resizing the window, the
        /// window's own code) is taken as the new size at the growth it was made at; the rectangle Windows suggests for a DPI change is not (it is no one's choice, and it
        /// is the size the window had at the old DPI, which a screen with more room should not be held to).
        /// </summary>
        private sealed class Designed
        {
            private double _design = double.NaN;
            private double _set = double.NaN;

            /// <summary>The size at 100%.</summary>
            internal double Design => _design;

            /// <summary>Takes <paramref name="design"/> as someone's choice at 100%, whatever size the window has now.</summary>
            internal void Choose(double design, double current) => (_design, _set) = (design, current);

            /// <summary>Whether the window is as big as its screen lets it be (<paramref name="most"/>) and was to be bigger: the screen's doing, not a choice.</summary>
            internal bool CutTo(double current, double most) => Is(current, most) && _set > most;

            internal double At(double current, double applied, double growth, Func<double, double> hold, bool chosen)
            {
                if (double.IsNaN(current) || double.IsInfinity(current)) { return current; }   // not a size the window has (it is as big as its content)
                Note(current, applied, chosen);
                double next = growth > 1.0 ? hold(_design * growth) : _design;   // at 100% the window is the size it was designed at, as it is when it starts there
                _set = next;
                return next;
            }

            /// <summary>Takes <paramref name="current"/> as the size at <paramref name="applied"/> growth when it is someone's choice: it is not what was last set, and <paramref name="chosen"/>.</summary>
            internal void Note(double current, double applied, bool chosen)
            {
                if (double.IsNaN(current) || double.IsInfinity(current)) { return; }
                if (double.IsNaN(_design) || (chosen && !Is(current, _set)))
                {
                    _design = current / applied;
                    _set = current;
                }
            }

            /// <summary>Whether a size the window has is <paramref name="size"/>: WPF rounds a window to whole device pixels, so what it holds can differ from what was set by a fraction.</summary>
            internal static bool Is(double current, double? size) => size is { } s && !double.IsNaN(s) && Math.Abs(current - s) <= 1.0;
        }
    }

    /// <summary>Hears Windows change the setting: its registry key, and its general "settings changed" message.</summary>
    internal sealed class Watcher : IDisposable
    {
        private const uint NotifyLastSet = 0x4;
        private const uint NotifyName = 0x1;

        private static Watcher? s_instance;

        private readonly string _keyPath;
        private readonly Action _changed;
        private readonly TimeSpan _retry;
        private readonly ManualResetEvent _stop = new(false);
        private readonly Thread _thread;

        /// <summary>Watches <paramref name="keyPath"/> under the current user; the key may not exist until the person first changes an Accessibility setting.
        /// <paramref name="changed"/> runs on a worker thread when a value under it is set, and about every <paramref name="retry"/> while the key is missing.</summary>
        internal Watcher(string keyPath, Action changed, TimeSpan retry)
        {
            (_keyPath, _changed, _retry) = (keyPath, changed, retry);
            _thread = new Thread(Run) { IsBackground = true, Name = "Text size watcher" };
            _thread.Start();
        }

        internal static void Start()
        {
            lock (s_lock)
            {
                if (s_instance is not null) { return; }
                s_instance = new Watcher(KeyPath, Refresh, TimeSpan.FromSeconds(5));
                SystemEvents.UserPreferenceChanged += (_, _) => Refresh();
            }
        }

        /// <summary>Stops watching and waits for the worker to end.</summary>
        public void Dispose()
        {
            _ = _stop.Set();
            _ = _thread.Join(TimeSpan.FromSeconds(5));
            _stop.Dispose();
        }

        private void Run()
        {
            using ManualResetEvent changed = new(false);
            while (!_stop.WaitOne(0))
            {
                try
                {
                    using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_keyPath);
                    if (key is null)
                    {
                        _changed();   // not there yet: look at the setting anyway, then try the key again
                        if (_stop.WaitOne(_retry)) { return; }
                        continue;
                    }
                    _ = changed.Reset();
                    if (NativeMethods.RegNotifyChangeKeyValue(key.Handle, false, NotifyLastSet | NotifyName, changed.SafeWaitHandle, true) != 0)
                    {
                        if (_stop.WaitOne(_retry)) { return; }
                        continue;
                    }
                    _changed();   // after the request is in, so a change between the last look and now is not missed
                    if (WaitHandle.WaitAny([changed, _stop]) == 1) { return; }
                    _changed();
                }
                catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException or ObjectDisposedException)
                {
                    if (_stop.WaitOne(_retry)) { return; }
                }
            }
        }

        private static class NativeMethods
        {
            [DllImport("advapi32.dll", ExactSpelling = true)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            internal static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, [MarshalAs(UnmanagedType.Bool)] bool watchSubtree, uint filter, SafeWaitHandle eventHandle, [MarshalAs(UnmanagedType.Bool)] bool asynchronous);
        }
    }
}
