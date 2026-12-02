// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Midway.App.Tests;

/// <summary>
/// What the accessibility, scaling and high contrast tests share: the real Windows 11 (Fluent) theme the apps run in, which a test has no
/// Application to supply; windows shown out of sight; pictures of a window at a display scale; and pixels read back from them.
/// </summary>
internal static class Looks
{
    internal enum Theme { Light, Dark }

    /// <summary>The colour of the base layer of the Fluent theme, which Windows' backdrop shows behind a window of that theme.</summary>
    internal static Color Backdrop(Theme theme) => theme == Theme.Light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20);

    /// <summary>Makes the <c>pack:</c> addresses WPF's own theme files are named by work without an Application (touching the type does it).</summary>
    private static void PackAddresses() => _ = Application.Current;

    private static ResourceDictionary Load(string file)
    {
        PackAddresses();
        return new ResourceDictionary { Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/" + file) };
    }

    /// <summary>Gives the window the theme the app gives it (<c>ThemeMode="System"</c> on the Application): the Fluent control styles and its light or dark colours.</summary>
    internal static void UseFluent(Window window, Theme theme)
    {
#pragma warning disable WPF0001 // the theme switch the apps themselves use (ThemeMode on the Application), here on one window
        window.ThemeMode = theme == Theme.Light ? ThemeMode.Light : ThemeMode.Dark;
#pragma warning restore WPF0001
    }

    /// <summary>Shows the window where nobody can see it and without taking the keyboard, with its layout done.</summary>
    internal static void ShowOutOfSight(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.ShowActivated = false;
        window.Show();
        window.UpdateLayout();
    }

    /// <summary>A picture of the window's client area at a display scale (1.25 is 125%), as a device-sized bitmap.</summary>
    /// <param name="window">The window, shown.</param>
    /// <param name="scale">1 for 100%, 1.5 for 150%.</param>
    /// <param name="backdrop">What is behind it: the Fluent window paints nothing of its own (Windows draws its Mica backdrop behind it), so this stands in.</param>
    internal static BitmapSource Picture(Window window, double scale, Color backdrop)
    {
        Size size = window.RenderSize;
        int w = (int)Math.Ceiling(size.Width * scale);
        int h = (int)Math.Ceiling(size.Height * scale);
        RenderTargetBitmap bitmap = new(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        DrawingVisual behind = new();
        using (DrawingContext dc = behind.RenderOpen()) { dc.DrawRectangle(new SolidColorBrush(backdrop), null, new Rect(size)); }
        bitmap.Render(behind);
        bitmap.Render(window);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The pixels of a picture, as a way to ask about colours.</summary>
    internal sealed class Pixels
    {
        private readonly byte[] _bytes;

        internal Pixels(BitmapSource source)
        {
            Width = source.PixelWidth;
            Height = source.PixelHeight;
            _bytes = new byte[Width * Height * 4];
            source.CopyPixels(_bytes, Width * 4, 0);
        }

        internal int Width { get; }

        internal int Height { get; }

        internal Color At(int x, int y)
        {
            int i = ((y * Width) + x) * 4;
            return Color.FromRgb(_bytes[i + 2], _bytes[i + 1], _bytes[i]);   // premultiplied, but the window is opaque
        }

        /// <summary>How many pixels in the box (device pixels) are not the colour <paramref name="back"/>.</summary>
        internal int NotBackground(Color back, int x0, int y0, int x1, int y1)
        {
            int count = 0;
            for (int y = Math.Max(0, y0); y < Math.Min(Height, y1); y++)
            {
                for (int x = Math.Max(0, x0); x < Math.Min(Width, x1); x++)
                {
                    if (At(x, y) != back) { count++; }
                }
            }
            return count;
        }

        /// <summary>How many pixels of the whole picture are exactly <paramref name="colour"/>.</summary>
        internal int Count(Color colour) => (Width * Height) - NotBackground(colour, 0, 0, Width, Height);
    }

    /// <summary>The elements of a window's logical tree in document order.</summary>
    internal static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject d)
            {
                foreach (DependencyObject inner in Walk(d)) { yield return inner; }
            }
        }
    }

    /// <summary>The WCAG contrast ratio of two colours, from 1 to 21.</summary>
    internal static double Ratio(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
    }

    /// <summary>The element that has the keyboard, or that would when its window is active.</summary>
    internal static IInputElement? Focused(Window window) => FocusManager.GetFocusedElement(window);

    /// <summary>Moves the focus one Tab on from where it is, and returns what has it.</summary>
    internal static IInputElement? Tab(Window window)
    {
        UIElement from = Focused(window) as UIElement ?? window;
        _ = from.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        return Focused(window);
    }

    /// <summary>Types one character as the keyboard would: <c>(char)13</c> is Enter and <c>(char)27</c> is Esc. It goes to what has the keyboard.</summary>
    internal static void Type(Window window, char key)
    {
        IInputElement target = Keyboard.FocusedElement ?? Focused(window) ?? window;
        TextComposition composition = new(InputManager.Current, target, key.ToString());
        TextCompositionEventArgs args = new(Keyboard.PrimaryDevice, composition) { RoutedEvent = TextCompositionManager.TextInputEvent };
        _ = InputManager.Current.ProcessInput(args);
    }

    internal const char Enter = (char)13;

    internal const char Esc = (char)27;

    /// <summary>
    /// Shows the window as the app does (a dialog), waits for Windows to make it the active window, types <paramref name="key"/> into it, and says
    /// whether that ended it. True: the key ended it. False: it did nothing. Null: Windows would not activate the window within three seconds (a
    /// busy desktop), so no key can be typed and nothing is shown either way. It never waits for a person.
    /// </summary>
    internal static bool? DialogEndedByKey(Window window, char key)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.ShowActivated = false;
        bool? ended = null;
        bool typed = false;
        window.Activated += (_, _) =>
        {
            if (typed) { return; }
            typed = true;
            _ = window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
            {
                Type(window, key);
                ended = !window.IsVisible;
                if (window.IsVisible) { window.Close(); }
            });
        };
        System.Windows.Threading.DispatcherTimer giveUp = new() { Interval = TimeSpan.FromSeconds(3) };
        giveUp.Tick += (_, _) =>
        {
            giveUp.Stop();
            if (window.IsVisible) { window.Close(); }
        };
        giveUp.Start();
        _ = window.ShowDialog();
        giveUp.Stop();
        return ended;
    }
}
