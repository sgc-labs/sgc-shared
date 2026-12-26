// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sgc.TestSupport;

/// <summary>
/// What the accessibility, scaling and high contrast tests share: the real Windows 11 (Fluent) theme the apps run in, which a test has no
/// Application to supply; windows shown out of sight; pictures of a window at a display scale; and pixels read back from them.
/// </summary>
public static class Looks
{
    public enum Theme { Light, Dark }

    /// <summary>The colour of the base layer of the Fluent theme, which Windows' backdrop shows behind a window of that theme.</summary>
    public static Color Backdrop(Theme theme) => theme == Theme.Light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20);

    /// <summary>Makes the <c>pack:</c> addresses WPF's own theme files are named by work
    /// without an Application (touching the type does it).</summary>
    private static void PackAddresses() => _ = Application.Current;

    private static ResourceDictionary Load(string file)
    {
        PackAddresses();
        return new ResourceDictionary { Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/" + file) };
    }

    /// <summary>Gives the window the theme the app gives it (<c>ThemeMode="System"</c> on the Application):
    /// the Fluent control styles and its light or dark colours.</summary>
    public static void UseFluent(Window window, Theme theme)
    {
#pragma warning disable WPF0001 // the theme switch the apps themselves use (ThemeMode on the Application), here on one window
        window.ThemeMode = theme == Theme.Light ? ThemeMode.Light : ThemeMode.Dark;
#pragma warning restore WPF0001
    }

    /// <summary>Shows the window where nobody can see it and without taking the keyboard, with its layout done. It is on a roomy screen of
    /// its own, not on the real one (<see cref="ScreenLimits"/>).</summary>
    public static void ShowOutOfSight(Window window)
    {
        // on no real screen: the one it is held to is a roomy one, not the small real one of the PC the tests run on
        ScreenLimits.MarkOutOfSight(window);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.ShowActivated = false;
        using (ScreenLimits.ShowingOutOfSight())
        {
            window.Show();
            window.UpdateLayout();
        }
    }

    /// <summary>
    /// Runs the window's queued work as the app does before a person sees it: Loaded (where controls that wait for layout act),
    /// Render, then ContextIdle, and lays the window out again. Window.Show and UpdateLayout alone run none of it.
    /// </summary>
    public static void Settle(Window window)
    {
        foreach (System.Windows.Threading.DispatcherPriority priority in new[]
        {
            System.Windows.Threading.DispatcherPriority.Loaded,
            System.Windows.Threading.DispatcherPriority.Render,
            System.Windows.Threading.DispatcherPriority.ContextIdle,
        })
        {
            window.Dispatcher.Invoke(() => { }, priority);
            window.UpdateLayout();
        }
    }

    /// <summary>
    /// The window's own peer, after asking the window for it as a screen reader does (WM_GETOBJECT for UiaRootObjectId). Only from then on
    /// does WPF bring the tree up to date at each layout;
    /// without it the tree stays as it was first read, on a PC where nothing else has asked.
    /// </summary>
    private static System.Windows.Automation.Peers.AutomationPeer Heard(Window window)
    {
        nint handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (handle != 0) { _ = SendMessageW(handle, 0x003D, 0, -25); }
        return System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(window);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    /// <summary>
    /// The UI Automation control view a screen reader walks, from the window's own peer: every control element, in order, whatever its
    /// parents say. Elements that are not controls are left out, but their children are still found.
    /// </summary>
    public static List<System.Windows.Automation.Peers.AutomationPeer> ControlView(Window window)
    {
        List<System.Windows.Automation.Peers.AutomationPeer> found = [];
        Collect(Heard(window), found);
        return found;

        static void Collect(System.Windows.Automation.Peers.AutomationPeer peer, List<System.Windows.Automation.Peers.AutomationPeer> into)
        {
            foreach (System.Windows.Automation.Peers.AutomationPeer child in peer.GetChildren() ?? [])
            {
                if (child.IsControlElement()) { into.Add(child); }
                Collect(child, into);
            }
        }
    }

    /// <summary>Every element of a window's UI Automation tree, the control view and the rest (the raw view), in order.</summary>
    public static List<System.Windows.Automation.Peers.AutomationPeer> RawView(Window window)
    {
        List<System.Windows.Automation.Peers.AutomationPeer> found = [];
        Collect(Heard(window), found);
        return found;

        static void Collect(System.Windows.Automation.Peers.AutomationPeer peer, List<System.Windows.Automation.Peers.AutomationPeer> into)
        {
            foreach (System.Windows.Automation.Peers.AutomationPeer child in peer.GetChildren() ?? [])
            {
                into.Add(child);
                Collect(child, into);
            }
        }
    }

    /// <summary>
    /// Code a screen reader would read out: a name, help text or status with a brace, as a record writes itself, or a type's full name.
    /// An item in a list gets such a name when it has none of its own. What a control keeps from a screen reader does not count.
    /// </summary>
    public static List<string> CodeInWords(Window window) =>
        [.. RawView(window).Prepend(Heard(window))
            .SelectMany(peer => new[] { peer.GetName(), peer.GetHelpText(), peer.GetItemStatus() }
                .Where(IsCode)
                .Select(words => peer.GetAutomationControlType() + " \"" + words + "\""))];

    private static bool IsCode(string words) =>
        words.AsSpan().IndexOfAny('{', '}') >= 0
        || words.Split([' ', ',', ':', ';', '[', ']', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Any(word => IsTypeName(word.TrimEnd('.')));

    private static bool IsTypeName(string word) =>
        word.Contains('.', StringComparison.Ordinal)
        && AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetType(word, throwOnError: false) is not null);

    /// <summary>Every element Tab stops on, in order, from the start of the window until it comes round again.</summary>
    public static List<IInputElement> TabStops(Window window)
    {
        List<IInputElement> stops = [];
        for (int i = 0; i < 80; i++)
        {
            IInputElement? next = Tab(window);
            if (next is null || stops.Contains(next)) { break; }
            stops.Add(next);
        }
        return stops;
    }

    /// <summary>The part of a scroll viewer that shows its content (the scroll bars are not in it),
    /// in the viewer's own coordinates.</summary>
    public static Rect Viewport(ScrollViewer viewer)
    {
        FrameworkElement presenter = (FrameworkElement)viewer.Template.FindName("PART_ScrollContentPresenter", viewer);
        return presenter.TransformToAncestor(viewer).TransformBounds(new Rect(presenter.RenderSize));
    }

    /// <summary>Where an element is in a scroll viewer's own coordinates, scrolled as it is now: what is inside <see cref="Viewport"/> is
    /// what a person sees.</summary>
    public static Rect Placed(FrameworkElement element, ScrollViewer viewer) =>
        element.TransformToAncestor(viewer).TransformBounds(new Rect(element.RenderSize));

    /// <summary>
    /// What a person sees of an opened "Learn more": null when what the design asks for is in the viewer, else what is wrong with it. With
    /// the expander (whose header, the control that holds the keyboard, is then looked at too): the header and the text both, when they fit
    /// together; else, when the text fits, the text's last line wholly in view with more than half of the header, or the header's top at
    /// the viewer's top (the end of the text may then be below the fold); when the text is taller than the viewer, the whole header and the
    /// whole of the text's first line. Without it, only the text:
    /// its last line wholly in view, or, when it is taller than the viewer, its first line.
    /// </summary>
    /// <param name="viewer">The scroll viewer that holds it.</param>
    /// <param name="opened">The opened text, whose end is the end of its last line.</param>
    /// <param name="expander">The expander with the <c>Brand.Style.Disclosure</c> style, or null to look at the text only.</param>
    public static string? OpenedNotInView(ScrollViewer viewer, FrameworkElement opened, Expander? expander = null)
    {
        Rect view = Viewport(viewer);
        Rect text = Placed(opened, viewer);
        Rect? head = expander?.Template?.FindName("AHeader", expander) is FrameworkElement header ? Placed(header, viewer) : null;
        string where =
            "the opened text is at "
                + $"{text.Top:0.#}..{text.Bottom:0.#}{(head is { } h0 ? $", its header at {h0.Top:0.#}..{h0.Bottom:0.#}" : string.Empty)} "
                + $"and the window shows {view.Top:0.#}..{view.Bottom:0.#} (scrolled {viewer.VerticalOffset:0.#} of "
                + $"{viewer.ScrollableHeight:0.#})";
        const double Slack = 0.5;
        double line = Math.Min(FirstLineHeight(opened), text.Height);
        bool firstLineShown = text.Top >= view.Top - Slack && text.Top + line <= view.Bottom + Slack;
        if (text.Height > view.Height + Slack)
        {
            if (!firstLineShown) { return "its first line is not wholly shown: " + where; }
            return head is { } tall && (tall.Top < view.Top - Slack || tall.Bottom > view.Bottom + Slack)
                ? "the header is not wholly shown: " + where
                : null;
        }
        bool lastLineShown = text.Top >= view.Top - Slack && text.Bottom <= view.Bottom + Slack;
        if (head is not { } header1) { return lastLineShown ? null : "its last line is not shown: " + where; }
        if (text.Bottom - header1.Top <= view.Height + Slack)
        {
            return header1.Top >= view.Top - Slack && text.Bottom <= view.Bottom + Slack
                ? null
                : "the header and its text fit, and are not both shown: " + where;
        }
        // what is above the text, as the reveal counts it: the header and the space under it
        double above = Math.Max(0, text.Top - header1.Top);
        double shown = Math.Max(0, Math.Min(text.Top, view.Bottom) - Math.Max(header1.Top, view.Top));
        if (lastLineShown && shown >= (above / 2) - Slack) { return null; }
        return Math.Abs(header1.Top - view.Top) <= Slack && firstLineShown
            ? null
            : "neither its last line with most of the header, nor the header at the top, is shown: " + where;
    }

    /// <summary>How tall the first line of a text is: the first text block in it (or it), by its line height,
    /// or by its font's spacing when it sets none.</summary>
    private static double FirstLineHeight(DependencyObject element)
    {
        if (element is TextBlock block) { return block.LineHeight > 0 ? block.LineHeight : block.FontSize * block.FontFamily.LineSpacing; }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            double found = FirstLineHeight(VisualTreeHelper.GetChild(element, i));
            if (found > 0) { return found; }
        }
        return 0;
    }

    /// <summary>
    /// Gives an element the keyboard as it has it for a person who pressed it, in a window that is not the one Windows has made active:
    /// what the window gives the keyboard to (the element <see cref="Focused"/>, <see cref="Type"/> and <see cref="Press"/> address) is
    /// set, with no request to Windows for the foreground, which a desktop in use may refuse and which would otherwise make an out-of-sight
    /// window take the keystrokes of whoever is using the PC. Real keyboard focus is asked for too (it is given only where the window
    /// already is the active one, and is never forced). True when the keyboard really is on it, which is not a thing a test may need.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="target">What is to have the keyboard.</param>
    public static bool FocusWithoutActivating(Window window, UIElement target)
    {
        FocusManager.SetFocusedElement(window, target);
        if (!ReferenceEquals(Focused(window), target))
        {
            throw new InvalidOperationException("the window would not give the element the keyboard (it is not "
                + "focusable, or not in the window)");
        }
        if (!target.IsKeyboardFocused) { _ = Keyboard.Focus(target); }
        return target.IsKeyboardFocused;
    }

    /// <summary>
    /// The size of the window's client area: its content's root, which the window lays out to the room inside Windows' frame. The window's
    /// own RenderSize is the whole window, frame and all, so a picture of that size had a strip of backdrop at the right and the bottom.
    /// </summary>
    public static Size ClientSize(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return VisualTreeHelper.GetChildrenCount(window) > 0 && VisualTreeHelper.GetChild(window, 0) is UIElement root
            ? root.RenderSize
            : window.RenderSize;
    }

    /// <summary>A picture of the window's client area at a display scale (1.25 is 125%), as a device-sized bitmap.</summary>
    /// <param name="window">The window, shown.</param>
    /// <param name="scale">1 for 100%, 1.5 for 150%.</param>
    /// <param name="backdrop">What is behind it: the Fluent window paints nothing of its own (Windows draws its Mica backdrop behind it),
    /// so this stands in.</param>
    /// <remarks>
    /// The window is laid out for the picture's scale while it is drawn, and put back after. Layout rounding puts edges on whole pixels of
    /// the scale the window is laid out for, so one laid out for 150% and drawn at 100% had one-unit dividers two pixels thick
    /// (sgc-labs/PuddleJumper#209). Element positions read from the window afterwards are those of its own layout, which can differ from
    /// the picture's by a unit or so of rounding when the two scales differ: a test that looks for an element in the picture reads its
    /// position inside <see cref="AtScale{T}"/>, or after <see cref="LayOutAt"/> (sgc-labs/PuddleJumper#229).
    /// </remarks>
    public static BitmapSource Picture(Window window, double scale, Color backdrop)
    {
        ArgumentNullException.ThrowIfNull(window);
        return AtScale(window, scale, () => Draw(window, scale, backdrop));
    }

    /// <summary>
    /// Runs <paramref name="draw"/> with the window laid out for <paramref name="scale"/>, and puts its layout back after: for a picture
    /// that draws the window's elements itself (sgc-labs/PuddleJumper#209).
    /// </summary>
    /// <param name="window">The window, shown: a window not yet shown keeps the machine's own layout.</param>
    /// <param name="scale">1 for 100%, 1.5 for 150%.</param>
    /// <param name="draw">Draws the picture.</param>
    public static T AtScale<T>(Window window, double scale, Func<T> draw)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(draw);
        DpiScale was = VisualTreeHelper.GetDpi(window);
        // even at the window's own scale: a border drawn before may still hold a pen from another one
        LayOutFor(window, new DpiScale(scale, scale));
        try { return draw(); }
        finally { LayOutFor(window, was); }
    }

    /// <summary>
    /// Lays a shown window out for a display scale and leaves it so, and throws unless every element in it says it is at that scale: for a
    /// test of the layout at a scale. The scale cannot be set before the window is shown: the window then says it has it, while everything
    /// in it takes the machine's own (sgc-labs/PuddleJumper#229).
    /// </summary>
    /// <param name="window">The window, shown.</param>
    /// <param name="scale">1 for 100%, 1.5 for 150%.</param>
    public static void LayOutAt(Window window, double scale)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (PresentationSource.FromVisual(window) is null)
        {
            throw new InvalidOperationException("the window is not shown: it would be laid out again for the "
                + "machine's own scale when it is");
        }
        LayOutFor(window, new DpiScale(scale, scale));
        if (OtherScale(window, scale) is { } other)
        {
            throw new InvalidOperationException($"{other.GetType().Name} in the window is laid out for "
                + $"{VisualTreeHelper.GetDpi(other).DpiScaleX:0.##}, not {scale:0.##}");
        }
    }

    /// <summary>
    /// The first element of a window, or the window, that is not laid out for <paramref name="scale"/>; null when all of it is. Only
    /// elements are asked: they are what is laid out. A line of text a text box has drawn is a drawing, not an element:
    /// it has no layout of its own and keeps the scale it was drawn at.
    /// </summary>
    public static Visual? OtherScale(Visual from, double scale)
    {
        if (from is UIElement && Math.Abs(VisualTreeHelper.GetDpi(from).DpiScaleX - scale) > 0.001) { return from; }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            if (VisualTreeHelper.GetChild(from, i) is Visual child && OtherScale(child, scale) is { } other) { return other; }
        }
        return null;
    }

    private static void LayOutFor(Window window, DpiScale dpi)
    {
        // again for what the layout itself makes: a part shown for the first time builds its template then,
        // and those elements take the machine's scale
        for (int pass = 0; pass < 4 && (pass == 0 || OtherScale(window, dpi.DpiScaleX) is not null); pass++)
        {
            VisualTreeHelper.SetRootDpi(window, dpi);
            Invalidate(window);   // a new scale alone leaves every element with the sizes it rounded for the old one
            window.UpdateLayout();
        }
    }

    // A rounded Border keeps the pen it first drew with, its thickness rounded for that scale, and a new scale does not clear it: redrawn
    // without clearing them, a switch had a second ring inside its edge that no screen at the picture's scale shows.
    private static readonly PropertyInfo[] BorderPens = [.. new[] { "LeftPenCache", "RightPenCache", "TopPenCache", "BottomPenCache" }
        .Select(name => typeof(Border).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("WPF's Border has no " + name + " any more"))];

    private static void Invalidate(DependencyObject element)
    {
        if (element is UIElement laid)
        {
            laid.InvalidateMeasure();
            laid.InvalidateArrange();
            laid.InvalidateVisual();
        }
        if (element is Border border)
        {
            foreach (PropertyInfo pen in BorderPens) { pen.SetValue(border, null); }
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++) { Invalidate(VisualTreeHelper.GetChild(element, i)); }
    }

    private static RenderTargetBitmap Draw(Window window, double scale, Color backdrop)
    {
        Size size = ClientSize(window);
        // the window is drawn from its own corner, so its content's root must sit there:
        // a root drawn further in would put a strip of backdrop on two sides of the picture
        if (VisualTreeHelper.GetChildrenCount(window) > 0
            && VisualTreeHelper.GetChild(window, 0) is Visual root
            && root.TransformToAncestor(window).Transform(new Point(0, 0)) is { } at
            && (Math.Abs(at.X) > 0.5 || Math.Abs(at.Y) > 0.5))
        {
            throw new InvalidOperationException($"the window's content starts at {at.X:0.#}, {at.Y:0.#}, not at its corner: the picture "
                + "would show backdrop beside it");
        }
        // whole device pixels the window covers: a client area of a fractional size (a frame
        // measured at another DPI) leaves its last pixel part backdrop
        int w = (int)Math.Floor(size.Width * scale);
        int h = (int)Math.Floor(size.Height * scale);
        RenderTargetBitmap bitmap = new(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        DrawingVisual behind = new();
        using (DrawingContext dc = behind.RenderOpen()) { dc.DrawRectangle(new SolidColorBrush(backdrop), null, new Rect(size)); }
        bitmap.Render(behind);
        bitmap.Render(window);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The pixels of a picture, as a way to ask about colours.</summary>
    public sealed class Pixels
    {
        private readonly byte[] _bytes;

        public Pixels(BitmapSource source)
        {
            Width = source.PixelWidth;
            Height = source.PixelHeight;
            _bytes = new byte[Width * Height * 4];
            source.CopyPixels(_bytes, Width * 4, 0);
        }

        public int Width { get; }

        public int Height { get; }

        public Color At(int x, int y)
        {
            int i = ((y * Width) + x) * 4;
            return Color.FromRgb(_bytes[i + 2], _bytes[i + 1], _bytes[i]);   // premultiplied, but the window is opaque
        }

        /// <summary>How many pixels in the box (device pixels) are not the colour <paramref name="back"/>.</summary>
        public int NotBackground(Color back, int x0, int y0, int x1, int y1)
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
        public int Count(Color colour) => (Width * Height) - NotBackground(colour, 0, 0, Width, Height);
    }

    /// <summary>The elements of a window's logical tree in document order.</summary>
    public static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            foreach (DependencyObject inner in Walk(child)) { yield return inner; }
        }
    }

    /// <summary>The WCAG contrast ratio of two colours, from 1 to 21.</summary>
    public static double Ratio(Color a, Color b)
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
    public static IInputElement? Focused(Window window) => FocusManager.GetFocusedElement(window);

    /// <summary>Moves the focus one Tab on from where it is, and returns what has it.</summary>
    public static IInputElement? Tab(Window window)
    {
        UIElement from = Focused(window) as UIElement ?? window;
        _ = from.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        return Focused(window);
    }

    /// <summary>
    /// Types one character as the keyboard would: <c>(char)13</c> is Enter and <c>(char)27</c> is Esc. It goes to what has the keyboard, or
    /// to what would have it in a window Windows has not made the active one, so it gives the same answer on every PC at every moment.
    /// </summary>
    /// <remarks>
    /// Why not <c>InputManager.ProcessInput</c>: WPF drops text typed into a window that is not Windows' active window (the keyboard has no
    /// active source then), and on a desktop in use the active window is never certain, so the same test passed or failed by what else was
    /// on screen. Enter and Esc also reach a window from Windows as control text, which a text box leaves alone, where a plain text
    /// composition made a number box swallow the Enter. The events are raised on the element as WPF raises them, and what WPF then does
    /// with a key nothing handled (offers it to the window's access keys, which is how a default and a cancel button work) is done here
    /// through its public <see cref="AccessKeyManager"/>.
    /// </remarks>
    public static void Type(Window window, char key)
    {
        DependencyObject target = KeyboardOwner(window);
        PresentationSource source = PresentationSource.FromDependencyObject(target) ?? PresentationSource.FromVisual(window)!;
        string text = key.ToString();
        if (Raise(target, UIElement.PreviewTextInputEvent, text) || Raise(target, UIElement.TextInputEvent, text)) { return; }
        _ = AccessKeyManager.ProcessKey(source, text, isMultiple: false);
    }

    /// <summary>
    /// Presses a key whole into what has the keyboard, or would have it in an inactive window: the tunnelling then the bubbling half.
    /// As in WPF, the bubbling half is raised even when the tunnelling half was handled, and handled things are then skipped.
    /// If nothing handled Enter or Esc, its control text goes to the window's access keys, which is how default and cancel buttons work
    /// (<see cref="Type"/>). Returns true when the focused element or something above it handled the key itself.
    /// </summary>
    /// <param name="key">Enter, Escape or Space; other keys are only raised.</param>
    public static bool Press(Window window, Key key)
    {
        DependencyObject target = KeyboardOwner(window);
        PresentationSource source = PresentationSource.FromDependencyObject(target) ?? PresentationSource.FromVisual(window)!;
        KeyEventArgs args = new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        RaiseKey(target, args);
        args.RoutedEvent = Keyboard.KeyDownEvent;
        RaiseKey(target, args);
        if (args.Handled) { return true; }
        if (key == Key.Enter) { Type(window, Enter); }
        else if (key == Key.Escape) { Type(window, Esc); }
        return false;
    }

    private static void RaiseKey(DependencyObject target, KeyEventArgs args)
    {
        if (target is UIElement element) { element.RaiseEvent(args); }
        else if (target is ContentElement content) { content.RaiseEvent(args); }
    }

    /// <summary>The element a typed key goes to: what has the keyboard when that is in this window, else what would have it.</summary>
    private static DependencyObject KeyboardOwner(Window window) =>
        Keyboard.FocusedElement is DependencyObject real
        && PresentationSource.FromDependencyObject(real) == PresentationSource.FromVisual(window)
            ? real
            : Focused(window) as DependencyObject ?? window;

    /// <summary>A key as Windows hands it over: a control character (Enter, Esc) is control text and has no ordinary text.</summary>
    private sealed class KeyText : TextComposition
    {
        public KeyText(IInputElement source, string text)
            : base(InputManager.Current, source, char.IsControl(text[0]) ? string.Empty : text)
        {
            if (char.IsControl(text[0])) { ControlText = text; }
        }
    }

    /// <summary>Raises a text event on <paramref name="target"/> and says whether something handled it.</summary>
    private static bool Raise(DependencyObject target, RoutedEvent routed, string text)
    {
        TextCompositionEventArgs args = new(Keyboard.PrimaryDevice,
            new KeyText((IInputElement)target, text)) { RoutedEvent = routed, Source = target };
        if (target is UIElement element) { element.RaiseEvent(args); }
        else if (target is ContentElement content) { content.RaiseEvent(args); }
        return args.Handled;
    }

    public const char Enter = (char)13;

    public const char Esc = (char)27;

    /// <summary>
    /// Shows the window as a dialog, as the app does, types <paramref name="key"/> once it is drawn, and returns true if that ended it.
    /// Otherwise the window is closed anyway, so a test never waits for a person. It does not wait for Windows to activate the window,
    /// so a busy desktop behaves like an empty one.
    /// </summary>
    public static bool DialogEndedByKey(Window window, char key)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.ShowActivated = false;
        bool ended = false;
        window.ContentRendered += (_, _) =>
        {
            _ = window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
            {
                Type(window, key);
                // a save that finishes on a later turn of the dispatcher; it ends as soon as the dialog has gone, so a busy PC is given the
                // time
                _ = Sgc.TestSupport.Sta.Until(() => !window.IsVisible);
                ended = !window.IsVisible;
                if (window.IsVisible) { window.Close(); }
            });
        };
        _ = window.ShowDialog();
        return ended;
    }
}
