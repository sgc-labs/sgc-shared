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
/// A question with two buttons named for what they do, or a notice with Close and an optional fix button. An app window, not a Windows
/// message box, so it follows Windows' Text size.
/// <para>The button that changes nothing is the default and has focus; Enter and Esc both press it, and going ahead takes a click or Tab
/// and Space. Where going ahead is the safe, expected action (<see cref="ConfirmCopy.GoesAheadIsMain"/>) it is the default and has focus,
/// and Esc still changes nothing.</para>
/// </summary>
public partial class ConfirmWindow : Window
{
    /// <summary>The label of the button that closes a notice: a verb, as every button's (<c>DESIGN_SYSTEM.md</c> section 11).</summary>
    public const string CloseLabel = "Close";

    /// <summary>What a screen reader says the button that goes ahead does.</summary>
    public const string GoesAheadHelp = "Goes ahead.";

    /// <summary>
    /// What a screen reader says it does when it wears the shield (<see cref="ConfirmCopy.AsksForPermission"/>), which is drawn and never
    /// spoken.
    /// </summary>
    public const string AsksForPermissionHelp = "Windows asks for your permission.";

    /// <summary>
    /// What a screen reader says the button that changes nothing does (unless the copy says something else,
    /// <see cref="ConfirmCopy.NoHelp"/>).
    /// </summary>
    public const string ChangesNothingHelp = "Changes nothing.";

    /// <summary>What a screen reader says a notice's one button does.</summary>
    public const string ClosesNoticeHelp = "Closes this message.";

    /// <summary>Builds a question from its words.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="copy">The question, the line, Learn more and the two buttons.</param>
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
        // The question and its line are announced as the window opens, and nowhere else: as the window's description too they were given
        // twice.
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

    /// <summary>The words this window shows.</summary>
    public ConfirmCopy Copy { get; }

    /// <summary>
    /// True once the person chose the button that goes ahead (also when the window was not shown as a dialog, as in a test).
    /// </summary>
    public bool Chosen { get; private set; }

    /// <summary>True once the person pressed the other button of a question whose Esc is neither (<see cref="ConfirmCopy.EscapeGoesBack"/>).</summary>
    public bool Declined { get; private set; }

    /// <summary>
    /// A notice tells the person something; its Close button closes it, and its one other button, when it has one, is the fix.
    /// </summary>
    public bool IsNotice { get; private init; }

    /// <summary>Builds a notice: a sentence and one button that closes it.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="text">What to tell the person.</param>
    public static ConfirmWindow Notice(string appName, string text) => Notice(appName, string.Empty, text, null);

    /// <summary>
    /// Builds a notice with a statement line (what happened), the sentence under it and, when there is a fix, a button that does it
    /// (<c>DESIGN_SYSTEM.md</c> section 11). The fix is then the main button and has the keyboard, and Esc presses Close.
    /// <see cref="Chosen"/> says whether the fix was pressed.
    /// </summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="statement">What happened, in a few words; empty for none.</param>
    /// <param name="text">What to tell the person.</param>
    /// <param name="fix">The label of the button that does the fix, a verb (for example "Open installed apps"); null for none.</param>
    /// <param name="address">Where to go, on a line of its own that can be copied (<see cref="ConfirmCopy.Address"/>).</param>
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
    /// Turns the question around for an action that is the safe, expected choice (an update, a put-back, a save): the action is the main
    /// button, rightmost, and Enter presses it; Esc presses the way out, the quiet button before it (<c>DESIGN_SYSTEM.md</c> section 5).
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

    /// <summary>What a screen reader says a notice's fix button does.</summary>
    public const string FixesHelp = "Does the fix, then closes this message.";

    /// <summary>Asks the question and returns whether the person chose to go ahead. Closing it any other way is no.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="owner">The window it belongs to, or null (it is then centred on the screen).</param>
    /// <param name="copy">The question, its line, Learn more and the two buttons.</param>
    public static bool Ask(string appName, Window? owner, ConfirmCopy copy)
    {
        ConfirmWindow w = new(appName, copy);
        ModalOwner.StandOver(w, owner);
        using (ModalOwner.Hold(w.Owner)) { _ = w.ShowDialog(); }   // the window under the question is off while it is up
        return w.Chosen;
    }

    /// <summary>Tells the person something, with one button to close it.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="owner">The window it belongs to, or null.</param>
    /// <param name="text">What to tell them.</param>
    public static void Tell(string appName, Window? owner, string text) => _ = Tell(appName, owner, string.Empty, text, null);

    /// <summary>Shows a notice with a statement line and an optional fix button; returns whether the fix was chosen.</summary>
    /// <param name="statement">What happened, in a few words; empty for none.</param>
    /// <param name="fix">The fix button's label, or null for Close alone.</param>
    /// <param name="address">Where to go, on a line of its own that can be copied; empty for none.</param>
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
