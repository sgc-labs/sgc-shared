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
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sgc.Shell.Design;

/// <summary>
/// A number with its label and one small detail (a total of data) under them. Style: <c>Brand.Stat</c>. The panel that holds a row of them
/// sets <c>Grid.IsSharedSizeScope</c>, so that their figures stand level when one name takes two lines.
/// </summary>
public sealed class StatTile : HeaderedContentControl
{
    /// <summary>The small line under the label.</summary>
    public static readonly DependencyProperty DetailProperty =
        DependencyProperty.Register(nameof(Detail), typeof(string), typeof(StatTile), new PropertyMetadata(string.Empty));

    /// <summary>The small line under the label; empty for none.</summary>
    public string Detail
    {
        get => (string)GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }

    private FigureFit? _fit;
    private bool _ownsToolTip;
    private bool _consumerFocus;
    private bool _asked;

    /// <summary>Creates the tile.</summary>
    public StatTile()
    {
        Loaded += (_, _) => ShowWholeFigure();
        SizeChanged += (_, _) => ShowWholeFigure();
        // a tab stop kept for the person who was on it ends when they leave
        LostKeyboardFocus += (_, e) => { if (ReferenceEquals(e.OldFocus, this)) { ShowWholeFigure(losingFocus: true); } };
#if NET
        // .NET Framework 4.8 has no keyboard-focus tooltip (it came in 4.8.1); a setup window uses no figure
        ToolTipService.SetShowsToolTipOnKeyboardFocus(this, true);
#endif
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _fit = GetTemplateChild("AFit") as FigureFit;
        ShowWholeFigure();
    }

    /// <inheritdoc />
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        // after the new figure has been laid out: whether it is cut is known only then
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ShowWholeFigure());
    }

    /// <summary>
    /// While the figure is cut with an ellipsis ("123,45…" could read as a smaller number), shows the whole figure in a tooltip and makes
    /// the tile a tab stop. When it is no longer cut, a tile that has the keyboard stays a stop until the person leaves it. A tooltip,
    /// <see cref="UIElement.Focusable"/> or <see cref="Control.IsTabStop"/> the app set itself is left alone.
    /// </summary>
    private void ShowWholeFigure(bool losingFocus = false)
    {
        if (!_asked)
        {
            _asked = true;   // the first time is after the XAML has been read: a value set then, and not by the tile, is the app's
            _consumerFocus = DependencyPropertyHelper.GetValueSource(this, FocusableProperty).BaseValueSource == BaseValueSource.Local
                || DependencyPropertyHelper.GetValueSource(this, IsTabStopProperty).BaseValueSource == BaseValueSource.Local;
        }
        bool cut = _fit is { IsCut: true };
        if (cut && (ToolTip is null || _ownsToolTip))
        {
            ToolTip = Content?.ToString();
            _ownsToolTip = true;
        }
        else if (!cut && _ownsToolTip)
        {
            ToolTip = null;
            _ownsToolTip = false;
        }
        if (_consumerFocus) { return; }
        bool reachable = cut || (IsKeyboardFocused && !losingFocus);
        Focusable = reachable;
        IsTabStop = reachable;
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new StatTilePeer(this);

    private sealed class StatTilePeer(StatTile owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(StatTile);

        // "3, Helping now, 350 KB": figure first. An app whose figure reads better as one phrase sets AutomationProperties.Name, which
        // wins.
        protected override string GetNameCore() =>
            AutomationProperties.GetName(owner) is { Length: > 0 } given
                ? given
                : string.Join(", ",
                    new[] { owner.Content?.ToString(), owner.Header?.ToString(), owner.Detail }.Where(s => !string.IsNullOrEmpty(s)));

        // not while it is hidden (the base says so) or has nothing to say: a screen reader would stop on nothing
        protected override bool IsContentElementCore() => base.IsContentElementCore() && GetNameCore().Length > 0;

        protected override bool IsControlElementCore() => base.IsControlElementCore() && GetNameCore().Length > 0;

        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}
