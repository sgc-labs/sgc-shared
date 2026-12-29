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
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Sgc.Shell.Design;

/// <summary>One line of a <see cref="ChoiceButton"/>'s menu.</summary>
/// <param name="Words">What it says.</param>
/// <param name="Chosen">Whether it is the one in use, which has a tick. Null for a command, which never has one.</param>
/// <param name="Choose">What choosing it does.</param>
public sealed record Choice(string Words, bool? Chosen, Action Choose);

/// <summary>
/// The family's control for a choice of several (DESIGN_SYSTEM.md section 6): a button that says what is chosen and opens a menu of the
/// choices. With choices that are commands it keeps its word and ticks nothing. All are the same width, so that a column of them lines up;
/// in a card's row each is as wide as its words (<c>Brand.Style.ChoiceButton.InRow</c>).
/// </summary>
public sealed class ChoiceButton : Button
{
    // The room round the menu's card that its shadow is drawn in (Brand.Style.ContextMenu): the popup is that much larger than the card.
    private const double ShadowSide = 12, ShadowTop = 8, ShadowBottom = 16;

    /// <summary>Whether it is only as wide as its words, and never wider than <see cref="Room"/>.</summary>
    public static readonly DependencyProperty IsSnugProperty = DependencyProperty.Register(
        nameof(IsSnug), typeof(bool), typeof(ChoiceButton),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private readonly TextBlock _words = new()
    {
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly ContextMenu _menu = new();
    private readonly DockPanel _content;
    private string _label = "";
    private bool _byMouse, _closes;
    private string? _whole;   // the words in the tooltip that the button gave itself
    private int? _closedBy;   // when the mouse button that closed the menu went down

    /// <summary>Makes the button, with no choices yet.</summary>
    public ChoiceButton()
    {
        SetResourceReference(StyleProperty, "Brand.Style.Button.Secondary");
        Path chevron = new()
        {
            Data = Geometry.Parse("M0,0 L4.5,4.5 L9,0"),
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Margin = new Thickness(8, 2, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _ = chevron.SetBinding(Shape.StrokeProperty, new Binding(nameof(Foreground)) { Source = this });
        Border arrow = new() { Child = chevron };   // the frame is what zooms, so the gap beside the words grows with them
        TextScale.SetZoom(arrow, true);
        DockPanel content = new();
        DockPanel.SetDock(arrow, Dock.Right);
        _ = content.Children.Add(arrow);
        _ = content.Children.Add(_words);
        TextScale.SetWidth(content, 148);
        Content = _content = content;

        _menu.SetResourceReference(StyleProperty, "Brand.Style.ContextMenu");
        _menu.PlacementTarget = this;
        _menu.Placement = PlacementMode.Custom;
        _menu.CustomPopupPlacementCallback = Places;
        _menu.Opened += (_, _) => Changed(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
        _menu.Closed += (_, _) => Changed(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
        _menu.AddHandler(Mouse.PreviewMouseDownOutsideCapturedElementEvent,
            new MouseButtonEventHandler((_, e) => _closedBy = e.Timestamp), handledEventsToo: true);
        _menu.PreviewKeyDown += (_, e) => e.Handled = InTheMenu(e.Key);
        ContextMenu = _menu;

        _words.SizeChanged += (_, _) => ShowWholeWords();
        ToolTipService.SetShowOnDisabled(this, true);   // the words can be cut then too
#if NET
        ToolTipService.SetShowsToolTipOnKeyboardFocus(this, true);   // .NET Framework 4.8 has no keyboard-focus tooltip (it came in 4.8.1)
#endif
    }

    /// <summary>
    /// What the choice is about, as the words beside the button say it. A screen reader hears it before <see cref="Words"/>.
    /// </summary>
    public string Label
    {
        get => _label;
        set
        {
            _label = value;
            AutomationProperties.SetName(_menu, value);
            Rename();
        }
    }

    /// <summary>What is chosen, on the button; or what the commands do.</summary>
    public string Words
    {
        get => _words.Text;
        set
        {
            if (value == _words.Text) { return; }
            _words.Text = value;
            Rename();
            ShowWholeWords();
        }
    }

    /// <summary>How wide the words and the chevron are at 100% text: 148, or more where a choice alone in its column says more.</summary>
    public double Room
    {
        get => TextScale.GetWidth(_content);
        set => TextScale.SetWidth(_content, value);
    }

    /// <summary>Whether it is only as wide as its words, and never wider than <see cref="Room"/>.</summary>
    public bool IsSnug
    {
        get => (bool)GetValue(IsSnugProperty);
        set => SetValue(IsSnugProperty, value);
    }

    /// <summary>Lists the choices, anew each time the menu opens.</summary>
    public Func<IReadOnlyList<Choice>> Choices { get; set; } = static () => [];

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        if (IsSnug) { (_content.Width, _content.MaxWidth) = (double.NaN, Room * TextScale.Factor); }
        return base.MeasureOverride(constraint);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <inheritdoc />
    protected override void OnClick()
    {
        base.OnClick();
        OpenOrClose(byKeyboard: !_byMouse);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _byMouse = true;
        try { base.OnMouseLeftButtonUp(e); }
        finally { _byMouse = false; }
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        // The press that closes an open menu then reaches what is under it: here it would open the menu again.
        _closes = e.Timestamp == _closedBy;
        _closedBy = null;
        if (_closes) { e.Handled = true; }
        base.OnPreviewMouseDown(e);
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        // WPF opens a menu when the right button is let go, whatever became of the press
        if (_closes && e.ChangedButton == MouseButton.Right) { e.Handled = true; }
        _closes = false;
        base.OnPreviewMouseUp(e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (Held(e)) { return; }
        if (_menu.IsOpen && e.Key is Key.Escape or Key.Tab or Key.Enter or Key.Space)
        {
            // An open menu has the keyboard, but not one that Windows did not give the mouse to: its keys come here, and close it.
            e.Handled = true;
            _menu.IsOpen = false;
            return;
        }
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;   // with Alt it arrives as a system key
        if (key == Key.Down && (Keyboard.Modifiers & ~ModifierKeys.Alt) == ModifierKeys.None)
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
        OpenOrClose(byKeyboard: e.CursorLeft < 0);
    }

    /// <summary>
    /// A key that is held down presses again for each repeat, on the button and then on the menu's row: the menu would open, choose and
    /// open again by itself.
    /// </summary>
    private static bool Held(KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space) || !BrandParts.StillHeld(e)) { return false; }
        e.Handled = true;
        return true;
    }

    /// <summary>
    /// The keys that WPF's own menu does not answer as a list should: it goes round its rows with Tab, which here leaves it as Esc does,
    /// back to the button.
    /// </summary>
    private bool InTheMenu(Key key)
    {
        switch (key)
        {
            case Key.Tab or Key.Escape:
                _menu.IsOpen = false;
                _ = Focus();   // WPF gives the keyboard back only when the menu has faded away
                return true;
            case Key.Home: return ((Row)_menu.Items[0]!).Focus();
            case Key.End: return ((Row)_menu.Items[_menu.Items.Count - 1]!).Focus();
            default: return false;
        }
    }

    private void OpenOrClose(bool byKeyboard)
    {
        if (_menu.IsOpen) { _menu.IsOpen = false; }   // a menu that Windows did not give the mouse to does not close by a press outside it
        else { Open(byKeyboard); }
    }

    private void Open(bool byKeyboard)
    {
        if (_menu.IsOpen) { return; }
        _menu.Items.Clear();
        Row? start = null;
        foreach (Choice choice in Choices())
        {
            Row row = new(choice);
            row.Click += (_, _) =>
            {
                _menu.IsOpen = false;   // WPF closes it after a choice only when Windows gave it the mouse
                _ = Focus();            // and it gives the keyboard back to what had it before, which a right click need not have been on
                choice.Choose();
            };
            _ = _menu.Items.Add(row);
            if (start is null || (choice.Chosen == true && !start.IsChecked)) { start = row; }
        }
        if (start is null) { return; }
        _menu.MinWidth = ActualWidth + (2 * ShadowSide);
        _menu.IsOpen = true;
        if (byKeyboard) { _ = start.Focus(); }
    }

    /// <summary>
    /// The menu's card straight under the button, right edge on right edge (it stands at the right end of its row), or above it where the
    /// screen ends.
    /// </summary>
    private CustomPopupPlacement[] Places(Size popup, Size target, Point offset)
    {
        double s = ActualWidth > 0 ? target.Width / ActualWidth : 1;   // the sizes come in the screen's pixels
        double x = target.Width + (ShadowSide * s) - popup.Width;
        return
        [
            new(new Point(x, target.Height - (ShadowTop * s)), PopupPrimaryAxis.Horizontal),
            new(new Point(x, (ShadowBottom * s) - popup.Height), PopupPrimaryAxis.Horizontal),
        ];
    }

    private void Changed(ExpandCollapseState was, ExpandCollapseState now) =>
        UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
            was, now);

    private void Rename() => AutomationProperties.SetName(this, _label + ", " + _words.Text);

    /// <summary>Whether the tooltip is the one the button gave itself, and not one the app has set since.</summary>
    private bool OwnsToolTip => _whole is not null && ReferenceEquals(ToolTip, _whole);

    /// <summary>
    /// While the words are cut with an ellipsis, they are whole in a tooltip. A tooltip that the app set itself is left alone, and so is a
    /// binding that has none to give yet. Less than one unit is the layout's rounding.
    /// </summary>
    private void ShowWholeWords()
    {
        bool own = OwnsToolTip;
        if (_words.ActualWidth <= 0) { return; }   // not laid out yet: it is asked again then
        if (!own && (ToolTip is not null || DependencyPropertyHelper.GetValueSource(this, ToolTipProperty).IsExpression)) { return; }
        TextBlock whole = new()
        {
            Text = _words.Text,
            FontFamily = _words.FontFamily,
            FontSize = _words.FontSize,
            FontStretch = _words.FontStretch,
            FontStyle = _words.FontStyle,
            FontWeight = _words.FontWeight,
        };
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (whole.DesiredSize.Width >= _words.ActualWidth + 1) { ToolTip = _whole = _words.Text; }
        else if (own) { ClearValue(ToolTipProperty); }
    }

    private sealed class Peer(ChoiceButton owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        protected override string GetClassNameCore() => nameof(ChoiceButton);

        // WPF gives the tooltip as the help text: here that would be the name's own words a second time
        protected override string GetHelpTextCore() => owner.OwnsToolTip ? AutomationProperties.GetHelpText(owner) : base.GetHelpTextCore();

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPattern(patternInterface);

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

    private sealed class Row : MenuItem
    {
        private readonly Choice _choice;

        public Row(Choice choice)
        {
            _choice = choice;
            Header = choice.Words.Replace("_", "__");   // one underscore would mark an access key
            AutomationProperties.SetName(this, choice.Words);
            SetResourceReference(StyleProperty, "Brand.Style.MenuItem");
            // and never IsCheckable: WPF would switch the tick at the press, before the choice is made, and two rows could have one
            IsChecked = choice.Chosen == true;
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Held(e)) { return; }
            if (e.Key == Key.Space)   // WPF's own row answers to Enter only
            {
                e.Handled = true;
                OnClick();
            }
            base.OnKeyDown(e);
        }

        /// <summary>
        /// A row of a choice has a tick, and pressing it is choosing it. WPF's own peer knows ticks only on rows that switch, and takes an
        /// underscore out of the name.
        /// </summary>
        private sealed class RowPeer(Row owner) : MenuItemAutomationPeer(owner), IToggleProvider
        {
            protected override string GetNameCore() => owner._choice.Words;

            public override object? GetPattern(PatternInterface patternInterface) =>
                patternInterface == PatternInterface.Toggle && owner._choice.Chosen is not null ? this : base.GetPattern(patternInterface);

            ToggleState IToggleProvider.ToggleState => owner.IsChecked ? ToggleState.On : ToggleState.Off;

            void IToggleProvider.Toggle()
            {
                if (!IsEnabled()) { throw new ElementNotEnabledException(); }
                _ = owner.Dispatcher.BeginInvoke(owner.OnClick);   // the press does not wait for what the choice does
            }
        }
    }
}
