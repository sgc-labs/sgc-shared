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
using System.Windows.Controls.Primitives;

namespace Sgc.Shell.Design;

/// <summary>
/// The small round "i" that shows or hides a setting's note. A screen reader hears "collapsed" and "expanded", not "off" and "on". Its
/// shape shows the state too: outlined closed, solid open. Style: <c>Brand.Style.InfoGlyph</c>.
/// <para>The <see cref="Note"/> stands right under the glyph's own row, before any other sentence of that row.</para>
/// </summary>
public sealed class InfoGlyphButton : ToggleButton
{
    /// <summary>The note it shows and hides, and has read out as it opens.</summary>
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(nameof(Note), typeof(FrameworkElement),
        typeof(InfoGlyphButton), new PropertyMetadata(null, OnNoteChanged));

    /// <summary>The note it shows and hides, and has read out as it opens.</summary>
    public FrameworkElement? Note
    {
        get => (FrameworkElement?)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    private static void OnNoteChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not FrameworkElement note) { return; }
        bool open = ((InfoGlyphButton)d).IsChecked == true;
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        note.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        BrandMotion.SetUnfolded(note, open);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new InfoGlyphPeer(this);

    /// <inheritdoc />
    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        if (Note is { } note)
        {
            BrandMotion.SetUnfolded(note, true);
            note.UpdateLayout();   // a screen reader finds only what has a place
            LiveRegion.Announce(note);
        }
        Changed(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
    }

    /// <inheritdoc />
    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        if (Note is { } note) { BrandMotion.SetUnfolded(note, false); }
        Changed(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
    }

    private void Changed(ExpandCollapseState was, ExpandCollapseState now) =>
        UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
            was, now);

    private sealed class InfoGlyphPeer(InfoGlyphButton owner) : ToggleButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        protected override string GetClassNameCore() => nameof(InfoGlyphButton);

        // It expands and collapses a note; it is not an "on" and "off" switch, so a screen reader is not offered the toggle pattern.
        public override object? GetPattern(PatternInterface patternInterface) => patternInterface switch
        {
            PatternInterface.ExpandCollapse => this,
            PatternInterface.Toggle => null,
            _ => base.GetPattern(patternInterface),
        };

        public ExpandCollapseState ExpandCollapseState =>
            owner.IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand()
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            owner.IsChecked = true;
        }

        public void Collapse()
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            owner.IsChecked = false;
        }
    }
}
