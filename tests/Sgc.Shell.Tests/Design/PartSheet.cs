// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using Xunit;

namespace Sgc.Shell.Tests.Design;

/// <summary>One part of a window, shown in a real window out of sight in one of the sets, and its picture.
/// The pictures are kept only when SGC_LOOKS_DIR says where.</summary>
internal sealed class PartSheet : IDisposable
{
    internal static readonly BrandMode[] Modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast];
    internal static readonly double[] Scales = [1.0, 1.5];

    private readonly IDisposable _contrast = Contrast.Force(false);   // each set is drawn as itself, whatever contrast this PC has

    internal PartSheet(FrameworkElement content, BrandMode mode, double width)
    {
        Mode = mode;
        Window = new Window
        {
            Content = content,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        BrandTheme.Use(Window, mode);
        Window.SetResourceReference(Control.BackgroundProperty, "Brand.Window");
        Window.SetResourceReference(Control.ForegroundProperty, "Brand.Text");
        Looks.ShowOutOfSight(Window);
    }

    internal BrandMode Mode { get; }

    internal Window Window { get; }

    internal Color Colour(string token) => ((SolidColorBrush)Window.FindResource(token)).Color;

    /// <summary>The window's picture at a screen scale, written as <c>part-mode-scale.png</c> when a folder is named.</summary>
    internal Looks.Pixels Draw(string part, double scale)
    {
        Looks.LayOutAt(Window, scale);
        BitmapSource picture = Looks.Picture(Window, scale, Colour("Brand.Window"));
        if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } dir)
        {
            PngBitmapEncoder png = new();
            png.Frames.Add(BitmapFrame.Create(picture));
            using FileStream file = File.Create(Path.Combine(dir, $"{part}-{Mode.ToString().ToLowerInvariant()}-{scale * 100:0}.png"));
            png.Save(file);
        }
        return new Looks.Pixels(picture);
    }

    /// <summary>Keeps a picture of an element that stands outside the window, such as an open menu, when a folder is named.</summary>
    internal static void Keep(FrameworkElement element, string name)
    {
        if (Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is not { Length: > 0 } dir) { return; }
        RenderTargetBitmap picture = new((int)Math.Ceiling(element.ActualWidth * 1.5), (int)Math.Ceiling(element.ActualHeight * 1.5),
            144, 144, PixelFormats.Pbgra32);
        picture.Render(element);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(Path.Combine(dir, name + ".png"));
        png.Save(file);
    }

    /// <summary>Where an element stands in the window.</summary>
    internal Rect Place(FrameworkElement element) => element.TransformToAncestor(Window).TransformBounds(new Rect(element.RenderSize));

    /// <summary>The first element of a type, and of a name when one is given, inside a part's template, seen or not.</summary>
    internal static T Inside<T>(DependencyObject part, string? name = null)
        where T : FrameworkElement => Every(part).OfType<T>().First(e => name is null || e.Name == name);

    /// <summary>The words that can be seen and stand out less than 4.5 to 1 from what is behind them,
    /// in the window or in one part of it.</summary>
    internal List<string> WeakWords(string behind, DependencyObject? within = null)
    {
        Color back = Colour(behind);
        return [.. Every(within ?? Window).OfType<TextBlock>()
            .Where(t => t.IsVisible)
            // the words themselves: a run can have a colour of its own
            .SelectMany(t => t.Inlines.OfType<Run>().Select(r => (r.Text, r.Foreground)))
            .Where(t => t.Text.Trim().Length > 0)
            .Select(t => (t.Text, Ratio: Looks.Ratio(((SolidColorBrush)t.Foreground).Color, back)))
            .Where(t => t.Ratio < 4.5)
            .Select(t => $"{Mode}: {t.Text} ({t.Ratio:0.0} to 1)")];
    }

    /// <summary>Whether a key held down on an element is taken before the element sees it, though the first press is not.</summary>
    internal bool PressesOnce(UIElement on, Key key)
    {
        return !Down(repeat: false) && Down(repeat: true);

        bool Down(bool repeat)
        {
            KeyEventArgs e = new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Window)!, 0,
                key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            if (repeat)
            {
                _ = typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, [true]);
            }
            on.RaiseEvent(e);
            return e.Handled;
        }
    }

    /// <summary>
    /// An open menu gets the keyboard only when it could take the mouse, which on the hidden desktop WPF finds out only for a window the
    /// mouse was over: so the menu's window is told that it was (the reason in full: <c>ChoiceButtonTests</c>).
    /// </summary>
    internal static void LetHoldTheMouse(ContextMenu menu) => PresentationSource.AddSourceChangedHandler(menu, (_, e) =>
    {
        if (e.NewSource is not { } source) { return; }
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        object? mouse = typeof(PresentationSource).GetMethod("GetInputProvider", Hidden)?.Invoke(source, [typeof(MouseDevice)]);
        FieldInfo active = mouse?.GetType().GetField("_active", Hidden)
            ?? throw new InvalidOperationException("The mouse's part of a window is not as it was in this version of WPF");
        active.SetValue(mouse, true);
    });

    /// <summary>
    /// Does something while another program's window is used, and sees that this one is not made the active one and that nothing in it
    /// takes the keyboard; then goes back to this window.
    /// </summary>
    internal void WhileAnotherIsUsed(Action what)
    {
        using PlainWindow other = new();
        other.Use();
        Assert.False(Window.IsActive);
        what();
        Looks.Settle(Window);
        Assert.False(Window.IsActive);
        Assert.Null(Keyboard.FocusedElement);
        PlainWindow.Use(new WindowInteropHelper(Window).Handle);
        Assert.True(Window.IsActive);
    }

    /// <summary>Everything drawn inside an element, its own templates included.</summary>
    internal static IEnumerable<DependencyObject> Every(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject inner in Every(child)) { yield return inner; }
        }
    }

    public void Dispose()
    {
        Window.Close();
        _contrast.Dispose();
    }
}
