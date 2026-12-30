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
using System.Windows.Controls;
using System.Windows.Input;

namespace Sgc.Shell;

/// <summary>
/// A question with two buttons named for what they do, or a notice with Close and an optional fix button. Not a Windows message box, so
/// that it follows Windows' Text size.
/// <para>The button that changes nothing is the default and has the keyboard, so going ahead takes a click or Tab and Space.
/// <see cref="ConfirmCopy.GoesAheadIsMain"/> turns that round. Esc never goes ahead.</para>
/// </summary>
public partial class ConfirmWindow : Window
{
    public const string CloseLabel = "Close";

    /// <summary>What a screen reader says the button that goes ahead does.</summary>
    public const string GoesAheadHelp = "Goes ahead.";

    /// <summary>Said for the shield (<see cref="ConfirmCopy.AsksForPermission"/>), which is drawn and never spoken.</summary>
    public const string AsksForPermissionHelp = "Windows asks for your permission.";

    /// <summary>Said for the button that changes nothing, unless the copy has its own words (<see cref="ConfirmCopy.NoHelp"/>).</summary>
    public const string ChangesNothingHelp = "Changes nothing.";

    public const string ClosesNoticeHelp = "Closes this message.";

    /// <param name="appName">The window's title.</param>
    /// <param name="copy">The words of the question.</param>
    public ConfirmWindow(string appName, ConfirmCopy copy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentException.ThrowIfNullOrWhiteSpace(copy.Yes);
        ArgumentException.ThrowIfNullOrWhiteSpace(copy.No);
        if (string.IsNullOrWhiteSpace(copy.Question) && string.IsNullOrWhiteSpace(copy.Line))
        {
            throw new ArgumentException("A confirmation says something.", nameof(copy));
        }
        if (copy is { Removes: true, GoesAheadIsMain: true })
        {
            throw new ArgumentException("A removal is never the main button.", nameof(copy));
        }
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        Title = appName;
        // the name is in the title bar, the family's or Windows' own
        if (!BrandWindow.GiveSmallBar(this)) { DialogLook.Follow(this, hideTitle: false); }
        SetText(AQuestion, copy.Question);
        SetText(ALine, copy.Line);
        if (string.IsNullOrWhiteSpace(copy.Question)) { ALine.Margin = new Thickness(0); }
        AAddress.Text = copy.Address;
        AAddress.Visibility = string.IsNullOrWhiteSpace(copy.Address) ? Visibility.Collapsed : Visibility.Visible;
        AMoreText.Text = copy.More;
        AMore.Visibility = string.IsNullOrWhiteSpace(copy.More) ? Visibility.Collapsed : Visibility.Visible;
        AYes.Content = copy.Yes;
        ANo.Content = copy.No;
        // a removal looks like one wherever it is offered
        if (copy.Removes) { AYes.SetResourceReference(StyleProperty, "Brand.Style.Button.QuietDanger"); }
        // the shield before the label, where going ahead always ends in Windows' permission prompt
        ActionButton.WithAccessKey(AYes, copy.AsksForPermission);
        AutomationProperties.SetName(AYes, copy.Yes);
        AutomationProperties.SetName(ANo, copy.No);
        // the question and its line are announced as the window opens and nowhere else: as its description too they were heard twice
        AutomationProperties.SetHelpText(AYes, copy.AsksForPermission ? AsksForPermissionHelp : GoesAheadHelp);
        AutomationProperties.SetHelpText(ANo, copy.NoHelp ?? ChangesNothingHelp);
        AutomationProperties.SetName(this, Title);
        // Announced together, as two announcements cut each other short. A live region is read by its name, so the question's name carries
        // both. The cost: walking the window reads the line twice. A notice has no question, so its line is announced instead.
        TextBlock spoken = AQuestion.Visibility == Visibility.Visible ? AQuestion : ALine;
        AutomationProperties.SetLiveSetting(spoken, AutomationLiveSetting.Polite);
        if (ReferenceEquals(spoken, AQuestion))
        {
            AutomationProperties.SetName(AQuestion, copy.Spoken);
        }
        // after the window's title and its button, which would cut it short
        Loaded += (_, _) => LiveRegion.WhenOpened(spoken, heard => { if (heard) { LiveRegion.Announce(spoken); } });
        if (copy.GoesAheadIsMain) { MakeGoingAheadTheMainButton(); }
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "The question, scrolling text");
        AYes.Click += (_, _) => Choose();
        if (copy.EscapeGoesBack)
        {
            ANo.IsCancel = false;
            ANo.Click += (_, _) => { Declined = true; Close(); };
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        }
        Copy = copy;
    }

    private static void SetText(TextBlock block, string text)
    {
        block.Text = text;
        block.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    public ConfirmCopy Copy { get; }

    /// <summary>True once the person chose to go ahead, or pressed a notice's fix.</summary>
    public bool Chosen { get; private set; }

    /// <summary>True once the person pressed the other button of a question whose Esc is neither (<see cref="ConfirmCopy.EscapeGoesBack"/>).</summary>
    public bool Declined { get; private set; }

    /// <summary>A notice tells the person something. Its one other button, when it has one, is the fix.</summary>
    public bool IsNotice { get; private init; }

    public static ConfirmWindow Notice(string appName, string text) => Notice(appName, string.Empty, text, null);

    /// <summary>
    /// A fix is the main button and has the keyboard, and Esc presses Close. <see cref="Chosen"/> says whether it was pressed.
    /// </summary>
    /// <param name="appName">The window's title.</param>
    /// <param name="statement">What happened, in a few words; empty for none.</param>
    /// <param name="text">What to tell the person.</param>
    /// <param name="fix">The label of the button that does the fix, a verb; null for none.</param>
    /// <param name="address">Where to go, on a line of its own that can be copied.</param>
    public static ConfirmWindow Notice(string appName, string statement, string text, string? fix, string address = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (fix is not null) { ArgumentException.ThrowIfNullOrWhiteSpace(fix); }
        ConfirmWindow w = new(appName,
            new ConfirmCopy(statement ?? string.Empty, text, string.Empty, fix ?? CloseLabel, CloseLabel) { Address = address })
        {
            IsNotice = true,
        };
        AutomationProperties.SetHelpText(w.ANo, ClosesNoticeHelp);
        AutomationProperties.SetName(w.AScroll, "The message, scrolling text");
        if (fix is null)
        {
            w.AYes.Visibility = Visibility.Collapsed;
            return w;
        }
        // the fix is the main button, rightmost as in a question, and Enter presses it; Close stays the way out, by Esc as well
        w.MakeGoingAheadTheMainButton();
        AutomationProperties.SetHelpText(w.AYes, FixesHelp);
        return w;
    }

    /// <summary>
    /// Puts the action rightmost, where Enter presses it. Esc presses the quiet button before it (DESIGN_SYSTEM.md, section 5).
    /// </summary>
    private void MakeGoingAheadTheMainButton()
    {
        Panel row = (Panel)AYes.Parent;
        row.Children.Remove(AYes);
        _ = row.Children.Add(AYes);
        AYes.SetResourceReference(StyleProperty, "Brand.Style.Button.Primary");
        ANo.SetResourceReference(StyleProperty, "Brand.Style.Button.Secondary");
        ANo.IsDefault = false;
        AYes.IsDefault = true;
        FocusManager.SetFocusedElement(this, AYes);
    }

    public const string FixesHelp = "Does the fix, then closes this message.";

    /// <summary>True when the person chose to go ahead. Closing it any other way is no.</summary>
    public static bool Ask(string appName, Window? owner, ConfirmCopy copy)
    {
        ConfirmWindow w = new(appName, copy);
        ModalOwner.StandOver(w, owner);
        using (ModalOwner.Hold(w.Owner)) { _ = w.ShowDialog(); }   // the window under the question is off while it is up
        return w.Chosen;
    }

    /// <summary>Tells the person something, with one button to close it.</summary>
    public static void Tell(string appName, Window? owner, string text) => _ = Tell(appName, owner, string.Empty, text, null);

    /// <summary>Shows a <see cref="Notice(string, string, string, string?, string)"/>. True when its fix was chosen.</summary>
    public static bool Tell(string appName, Window? owner, string statement, string text, string? fix, string address = "")
    {
        ConfirmWindow w = Notice(appName, statement, text, fix, address);
        ModalOwner.StandOver(w, owner);
        using (ModalOwner.Hold(w.Owner)) { _ = w.ShowDialog(); }
        return w.Chosen;
    }

    private void Choose()
    {
        Chosen = true;
        try { DialogResult = true; }
        catch (InvalidOperationException) { Close(); }   // not shown with ShowDialog: only closing is left
    }
}
