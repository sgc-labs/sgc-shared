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
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace Sgc.Shell;

/// <summary>
/// Follows Windows' Settings &gt; Accessibility &gt; Text size, which WPF ignores: a percentage from 100 to 225, only read here. A window
/// marks its text sizes with the attached properties below, and they follow the setting while the app runs.
/// <para><c>TextScale.Grower.cs</c> sizes a window that grows; <c>TextScale.Watcher.cs</c> hears that the setting changed.</para>
/// </summary>
public static partial class TextScale
{
    /// <summary>The smallest setting Windows offers: the text as designed.</summary>
    public const int MinPercent = 100;

    public const int MaxPercent = 225;

    internal const string KeyPath = @"Software\Microsoft\Accessibility";

    internal const string ValueName = "TextScaleFactor";

    /// <summary>How much of the text's extra size the window takes on: half, so the window stays a window.</summary>
    private const double GrowShare = 0.5;

    /// <summary>The most of the screen's working area a window takes when it grows.</summary>
    private const double ScreenShare = 0.92;

    /// <summary>Set to a size in points to make an element's text that size at 100%, and bigger when Windows' Text size is.</summary>
    public static readonly DependencyProperty FontSizeProperty =
        DependencyProperty.RegisterAttached("FontSize", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnFontSizeChanged));

    /// <summary>The same for a line height.</summary>
    public static readonly DependencyProperty LineHeightProperty =
        DependencyProperty.RegisterAttached("LineHeight", typeof(double), typeof(TextScale),
            new PropertyMetadata(0.0, OnLineHeightChanged));

    /// <summary>The same for an element that is as wide as some text, such as a box for a number.</summary>
    public static readonly DependencyProperty WidthProperty =
        DependencyProperty.RegisterAttached("Width", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnWidthChanged));

    /// <summary>The same for the smallest height of a control in a row of text, so rows stay one height at every text size.</summary>
    public static readonly DependencyProperty MinHeightProperty =
        DependencyProperty.RegisterAttached("MinHeight", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnMinHeightChanged));

    /// <summary>For a shape or picture that should stay in proportion to the text beside it.</summary>
    public static readonly DependencyProperty ZoomProperty =
        DependencyProperty.RegisterAttached("Zoom", typeof(bool), typeof(TextScale), new PropertyMetadata(false, OnZoomChanged));

    /// <summary>
    /// The most a <see cref="ZoomProperty"/> element zooms (1.5: one and a half times), or 0 for no limit. A picture could fill the window
    /// at the biggest text size.
    /// </summary>
    public static readonly DependencyProperty ZoomLimitProperty =
        DependencyProperty.RegisterAttached("ZoomLimit", typeof(double), typeof(TextScale), new PropertyMetadata(0.0, OnZoomLimitChanged));

    /// <summary>Makes a window grow with the text size, never past the screen, and shrink back.</summary>
    public static readonly DependencyProperty GrowsProperty =
        DependencyProperty.RegisterAttached("Grows", typeof(bool), typeof(TextScale), new PropertyMetadata(false, OnGrowsChanged));

    /// <summary>
    /// For a window of the family's one column (DESIGN_SYSTEM.md, section 5, "Widths"): wider only from <see cref="WideFrom"/> percent,
    /// while its height still grows with the text. Set it before the window is shown.
    /// </summary>
    public static readonly DependencyProperty ColumnProperty =
        DependencyProperty.RegisterAttached("Column", typeof(bool), typeof(TextScale), new PropertyMetadata(false));

    /// <summary>The text size, in percent, from which a window of the one column is wider.</summary>
    public const int WideFrom = 150;

    private const double Wider = 1.5;

    private static readonly List<WeakReference<Source>> s_sources = [];
    private static readonly Lock s_lock = new();
    private static int s_percent = -1;

    [ThreadStatic]
    private static int? s_forced;

    /// <summary>Reads the setting, in percent; the tests swap it.</summary>
    internal static Func<int> Reader { get; set; } = ReadSetting;

    /// <summary>The person's text size. 100 when Windows has no setting: they never changed it.</summary>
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

    /// <summary>The text size as a factor, 1.0 to 2.25.</summary>
    public static double Factor => Percent / 100.0;

    /// <summary>How much bigger a window is made for a text factor.</summary>
    public static double GrowthFor(double factor) => 1 + ((Math.Clamp(factor, 1.0, MaxPercent / 100.0) - 1) * GrowShare);

    public static int Clamp(int percent) => Math.Clamp(percent, MinPercent, MaxPercent);

    /// <summary>The registry's number. Anything else (nothing, text) is 100.</summary>
    public static int Parse(object? stored) => stored is int number ? Clamp(number) : MinPercent;

    /// <summary>The setting in the registry, or 100 if it cannot be read.</summary>
    public static int ReadSetting() => ReadSetting(KeyPath);

    /// <summary>The same under another key: the tests never touch the real one.</summary>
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

    /// <summary>Reads the setting again and tells every window that follows it of a change. Safe from any thread.</summary>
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

    /// <summary>Starts listening for a change while the app runs. Once is enough; there is nothing to stop.</summary>
    public static void Watch() => Watcher.Start();

    public static void SetFontSize(DependencyObject element, double points)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(FontSizeProperty, points);
    }

    public static double GetFontSize(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(FontSizeProperty);
    }

    public static void SetLineHeight(DependencyObject element, double height)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(LineHeightProperty, height);
    }

    public static double GetLineHeight(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(LineHeightProperty);
    }

    public static void SetWidth(DependencyObject element, double width)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(WidthProperty, width);
    }

    public static double GetWidth(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(WidthProperty);
    }

    public static void SetMinHeight(DependencyObject element, double height)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(MinHeightProperty, height);
    }

    public static double GetMinHeight(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(MinHeightProperty);
    }

    public static void SetZoom(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ZoomProperty, value);
    }

    public static bool GetZoom(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(ZoomProperty);
    }

    public static void SetZoomLimit(DependencyObject element, double value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ZoomLimitProperty, value);
    }

    public static double GetZoomLimit(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(ZoomLimitProperty);
    }

    public static void SetGrows(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(GrowsProperty, value);
    }

    public static bool GetGrows(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(GrowsProperty);
    }

    public static void SetColumn(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ColumnProperty, value);
    }

    public static bool GetColumn(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(ColumnProperty);
    }

    /// <summary>For the tests: answers as if the setting were <paramref name="percent"/>, on this thread, until disposed.</summary>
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

    /// <summary>Keeps a control's own property at the factor, for one that draws in proportion to the text beside it.</summary>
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
                _ = BindingOperations.SetBinding(zoom, axis,
                    new Binding(nameof(Source.Value)) { Source = Source.Instance, Mode = BindingMode.OneWay, Converter = cap });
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

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private static void OnGrowsChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is Window window && (bool)e.NewValue) { window.SetValue(GrowerProperty, new Grower(window)); }
    }

    private static readonly DependencyProperty GrowerProperty = DependencyProperty.RegisterAttached("Grower",
        typeof(Grower), typeof(TextScale));

    /// <summary>
    /// The size the person gave a window that grows, as it is at 100% text; null when they left it as designed or cannot size it.
    /// </summary>
    internal static Size? ChosenSize(Window window) => (window.GetValue(GrowerProperty) as Grower)?.Chosen();

    /// <summary>Gives a window a size <see cref="ChosenSize"/> answered before, at the text size now and held to its screen.</summary>
    internal static void Reopen(Window window, Size size) => (window.GetValue(GrowerProperty) as Grower)?.Reopen(size);

    private static void Register(Source source)
    {
        lock (s_lock) { s_sources.Add(new WeakReference<Source>(source)); }
        Watcher.Start();
    }

    /// <summary>The one object every following element binds to, one per UI thread.</summary>
    private sealed class Source : INotifyPropertyChanged
    {
        [ThreadStatic]
        private static Source? s_instance;

        private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;

        private Source() => Register(this);

        internal static Source Instance => s_instance ??= new Source();

        public event PropertyChangedEventHandler? PropertyChanged;

#pragma warning disable CA1822 // a binding reads an instance property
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

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
