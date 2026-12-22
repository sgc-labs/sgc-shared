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
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Sgc.Shell.Design;

/// <summary>
/// The title bar button that sends its window to a corner or the middle of its screen (DESIGN_SYSTEM.md sections 5 and 6): a menu of the five places, each with a small picture of
/// it. An app puts it in the window's title bar, or beside any other control, and sets nothing on it. Where the window goes is <see cref="WindowCorner"/>'s work.
/// </summary>
public sealed class MoveWindowButton : Button
{
    /// <summary>What the button is called, to a screen reader and in its tooltip.</summary>
    internal const string Words = "Move window";

    /// <summary>The most it grows with the text: it stands in a title bar.</summary>
    internal const double MostGrowth = 1.5;

    // The room round the menu's card that its shadow is drawn in (Brand.Style.ContextMenu): the popup is that much larger than the card.
    private const double ShadowSide = 12, ShadowTop = 8, ShadowBottom = 16;

    private static readonly DependencyProperty GrowthProperty =
        DependencyProperty.Register("Growth", typeof(double), typeof(MoveWindowButton), new PropertyMetadata(0.0, static (d, e) =>
            ((MoveWindowButton)d).MinWidth = 46 * Math.Min((double)e.NewValue, MostGrowth)));

    [ThreadStatic]
    private static Action<string>? s_heard;

    private readonly Places _menu;
    private bool _byMouse;
    private int? _closedBy;   // when the mouse button that closed the menu went down

    /// <summary>Makes the button and its menu.</summary>
    public MoveWindowButton()
    {
        SetResourceReference(StyleProperty, "Brand.Style.Button.TitleBar");
        AutomationProperties.SetName(this, Words);
        ToolTip = Words;
        WindowChrome.SetIsHitTestVisibleInChrome(this, true);   // in a title bar the app draws, the mouse would drag the window instead
        Content = new SpotGlyph(ScreenSpot.BottomRight, inMenu: false);
        TextScale.Follow(this, GrowthProperty);

        _menu = new Places(this);
        _menu.SetResourceReference(StyleProperty, "Brand.Style.ContextMenu");
        AutomationProperties.SetName(_menu, Words);
        foreach (ScreenSpot spot in Enum.GetValues<ScreenSpot>()) { _ = _menu.Items.Add(Row(spot)); }
        _menu.PlacementTarget = this;
        _menu.Placement = PlacementMode.Custom;
        _menu.CustomPopupPlacementCallback = UnderOrAbove;
        _menu.AddHandler(Mouse.PreviewMouseDownOutsideCapturedElementEvent, new MouseButtonEventHandler((_, e) => _closedBy = e.Timestamp), handledEventsToo: true);
        _menu.UseLayoutRounding = true;   // its pictures are drawn in whole pixels, so they must begin on one
        _menu.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                // WPF's own menu goes round its rows with Tab; here Tab leaves it, back to the button. Esc does too, also in a menu that Windows did not give the mouse to: WPF's own leaves that one open.
                case Key.Tab or Key.Escape: _menu.IsOpen = false; break;
                case Key.Home: _ = ((MenuItem)_menu.Items[0]!).Focus(); break;   // WPF's menus do not know these two
                case Key.End: _ = ((MenuItem)_menu.Items[^1]!).Focus(); break;
                default: return;
            }
            e.Handled = true;
        };
        ContextMenu = _menu;
    }

    /// <summary>What a place is called, in the menu and by a screen reader once the window is there.</summary>
    internal static string PlaceName(ScreenSpot spot) => spot switch
    {
        ScreenSpot.TopLeft => "Top left",
        ScreenSpot.TopRight => "Top right",
        ScreenSpot.BottomLeft => "Bottom left",
        ScreenSpot.BottomRight => "Bottom right",
        _ => "Centre",
    };

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <inheritdoc />
    protected override void OnClick()
    {
        base.OnClick();
        Open(byKeyboard: !_byMouse);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _byMouse = true;
        try { base.OnMouseLeftButtonUp(e); }
        finally { _byMouse = false; }
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        // An open menu closes when the mouse goes down outside it, and the same press then reaches what is under it: here it would open the menu again.
        if (e.Timestamp == _closedBy) { e.Handled = true; }
        _closedBy = null;
        base.OnPreviewMouseLeftButtonDown(e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        // The key that chose a row, still held down, comes here once the menu is closed: it would open it again, and choose again.
        if (e.IsRepeat && e.Key is Key.Enter or Key.Space or Key.Down)
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            Open(byKeyboard: true);
        }
        base.OnKeyDown(e);
    }

    /// <summary>The right button and the menu key open the same menu in the same place, not a second one at the pointer.</summary>
    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        e.Handled = true;
        Open(byKeyboard: e.CursorLeft < 0);
    }

    private void Open(bool byKeyboard)
    {
        _menu.IsOpen = true;
        if (byKeyboard) { _ = ((MenuItem)_menu.Items[0]!).Focus(); }
    }

    private MenuItem Row(ScreenSpot spot)
    {
        string name = PlaceName(spot);
        StackPanel words = new() { Orientation = Orientation.Horizontal };
        _ = words.Children.Add(new SpotGlyph(spot, inMenu: true));
        _ = words.Children.Add(new TextBlock { Text = name, Margin = new Thickness(12, 0, 0, 0) });
        MenuItem row = new() { Header = words };
        row.SetResourceReference(StyleProperty, "Brand.Style.MenuItem");
        AutomationProperties.SetName(row, name);
        row.Click += (_, _) => Send(spot);
        row.PreviewKeyDown += static (sender, e) =>
        {
            // A menu row of WPF's answers to Enter only. And the key that opened the menu, still held down, chooses nothing.
            if (e.Key is not (Key.Enter or Key.Space)) { return; }
            if (e.IsRepeat) { e.Handled = true; }
            else if (e.Key == Key.Space)
            {
                e.Handled = true;
                MenuItem row = (MenuItem)sender;
                ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(row).GetPattern(PatternInterface.Invoke)).Invoke();
            }
        };
        return row;
    }

    private void Send(ScreenSpot spot)
    {
        _menu.IsOpen = false;   // WPF closes it after a choice only when Windows gave it the mouse
        if (Window.GetWindow(this) is not { } window) { return; }
        WindowCorner.Send(window, spot, () => Say(PlaceName(spot)));
    }

    /// <summary>
    /// Tells a screen reader where the window went, once. The words stand nowhere in the window, so there is no text for a live region (<see cref="LiveRegion"/>) to read: this is
    /// Windows' event for something done that has no words of its own.
    /// </summary>
    private void Say(string place)
    {
        s_heard?.Invoke(place);
        if (!AutomationPeer.ListenerExists(AutomationEvents.Notification)) { return; }
        UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, place, nameof(MoveWindowButton));
    }

    /// <summary>For the tests: records what a screen reader is told on this thread, until it is given null.</summary>
    internal static void Hear(Action<string>? into) => s_heard = into;

    /// <summary>The menu's card straight under the button with its right edge on the button's, or above it where the screen ends.</summary>
    private CustomPopupPlacement[] UnderOrAbove(Size popup, Size target, Point offset)
    {
        double s = ActualWidth > 0 ? target.Width / ActualWidth : 1;   // the sizes come in the screen's pixels
        double x = target.Width - popup.Width + (ShadowSide * s);
        return
        [
            new(new Point(x, target.Height - (ShadowTop * s)), PopupPrimaryAxis.Horizontal),
            new(new Point(x, (ShadowBottom * s) - popup.Height), PopupPrimaryAxis.Horizontal),
        ];
    }

    /// <summary>The menu. It tells a screen reader that it opened or closed at once: WPF's own Closed event comes only when the menu has faded away, after the new place was said.</summary>
    private sealed class Places(MoveWindowButton owner) : ContextMenu
    {
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != IsOpenProperty) { return; }
            (ExpandCollapseState was, ExpandCollapseState now) = (bool)e.NewValue ? (ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded) : (ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
            s_heard?.Invoke(now.ToString());
            UIElementAutomationPeer.FromElement(owner)?.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, was, now);
        }
    }

    private sealed class Peer(MoveWindowButton owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        protected override string GetClassNameCore() => nameof(MoveWindowButton);

        // WPF gives the tooltip when there is none: here that is the name again.
        protected override string GetHelpTextCore() => AutomationProperties.GetHelpText(Owner);

        public override object? GetPattern(PatternInterface patternInterface) => patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPattern(patternInterface);

        public ExpandCollapseState ExpandCollapseState => owner._menu.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand()
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            owner.Open(byKeyboard: true);
        }

        public void Collapse()
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            owner._menu.IsOpen = false;
        }
    }
}

/// <summary>
/// A screen with a window at one of the five places, in the colour of the words beside it. Its line is whole pixels wide at every scale, so it is as sharp and as thin as the icons
/// Windows draws beside it. It says nothing to a screen reader: the button or the menu row it is in has the words.
/// </summary>
internal sealed class SpotGlyph : FrameworkElement
{
    private static readonly DependencyProperty InkProperty =
        TextElement.ForegroundProperty.AddOwner(typeof(SpotGlyph), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty GrowthProperty =
        DependencyProperty.Register("Growth", typeof(double), typeof(SpotGlyph), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly ScreenSpot _spot;
    private readonly bool _inMenu;

    internal SpotGlyph(ScreenSpot spot, bool inMenu)
    {
        _spot = spot;
        _inMenu = inMenu;
        TextScale.Follow(this, GrowthProperty);
    }

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>A length of the drawing in whole pixels, one at least.</summary>
    private double Pixels(double length) =>
        Math.Max(1, Math.Round(length * Dpi * Math.Min((double)GetValue(GrowthProperty), MoveWindowButton.MostGrowth), MidpointRounding.AwayFromZero));

    /// <inheritdoc />
    protected override AutomationPeer? OnCreateAutomationPeer() => null;

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(Pixels(_inMenu ? 16 : 12) / Dpi, Pixels(_inMenu ? 12 : 10) / Dpi);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        double dpi = Dpi, line = Math.Max(1, Math.Floor(dpi)), gap = Pixels(1);
        double width = Pixels(_inMenu ? 16 : 12), height = Pixels(_inMenu ? 12 : 10), block = Pixels(_inMenu ? 6 : 5), tall = Pixels(4);
        double left = Math.Round(((ActualWidth * dpi) - width) / 2), top = Math.Round(((ActualHeight * dpi) - height) / 2);
        Brush ink = (Brush)GetValue(InkProperty);
        Rect At(double x, double y, double w, double h) => new((left + x) / dpi, (top + y) / dpi, w / dpi, h / dpi);

        drawingContext.DrawRoundedRectangle(null, new Pen(ink, line / dpi), At(line / 2, line / 2, width - line, height - line), 1.5, 1.5);
        double inside = line + gap;
        double x = _spot switch
        {
            ScreenSpot.TopLeft or ScreenSpot.BottomLeft => inside,
            ScreenSpot.TopRight or ScreenSpot.BottomRight => width - inside - block,
            _ => Math.Round((width - block) / 2),
        };
        double y = _spot switch
        {
            ScreenSpot.TopLeft or ScreenSpot.TopRight => inside,
            ScreenSpot.BottomLeft or ScreenSpot.BottomRight => height - inside - tall,
            _ => Math.Round((height - tall) / 2),
        };
        drawingContext.DrawRectangle(ink, null, At(x, y, block, tall));
    }
}
