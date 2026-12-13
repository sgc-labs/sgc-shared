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
/// A question with two buttons that say what they do, or a notice with Close and, when there is a fix, a button that does it (issues sgc-labs/Chappaai#196 and sgc-labs/PuddleJumper#24): the question, one line that says
/// what happens, Learn more for the rest (<see cref="ConfirmCopy"/>). It is an app window rather than Windows' message box so that it follows Windows' Text size like
/// every other window of the app. The button that changes nothing is the main one and has the keyboard, and Enter and Esc both press it, as in the message box it
/// replaces; going ahead takes a click or Tab and Space. Its title is the app's name, which the app passes in.
/// </summary>
public partial class ConfirmWindow : Window
{
    /// <summary>The label of the button that closes a notice: a verb, as every button's (<c>DESIGN_SYSTEM.md</c> section 11).</summary>
    public const string CloseLabel = "Close";

    /// <summary>What a screen reader says the button that goes ahead does.</summary>
    public const string GoesAheadHelp = "Goes ahead.";

    /// <summary>What a screen reader says the button that changes nothing does (unless the copy says something else, <see cref="ConfirmCopy.NoHelp"/>).</summary>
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
        if (string.IsNullOrWhiteSpace(copy.Question) && string.IsNullOrWhiteSpace(copy.Line)) { throw new ArgumentException("A confirmation says something.", nameof(copy)); }
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        Title = appName;
        DialogLook.Follow(this, hideTitle: false);   // no band, so the title bar shows the name
        SetText(AQuestion, copy.Question);
        SetText(ALine, copy.Line);
        if (string.IsNullOrWhiteSpace(copy.Question)) { ALine.Margin = new Thickness(0); }
        AMoreText.Text = copy.More;
        AMore.Visibility = string.IsNullOrWhiteSpace(copy.More) ? Visibility.Collapsed : Visibility.Visible;
        AYes.Content = copy.Yes;
        ANo.Content = copy.No;
        if (copy.Removes) { AYes.SetResourceReference(StyleProperty, "Brand.Style.Button.QuietDanger"); }   // a removal looks like one wherever it is offered
        AutomationProperties.SetName(AYes, copy.Yes);
        AutomationProperties.SetName(ANo, copy.No);
        // The question and its line are the window's description and are announced as it opens (Loaded below); each button says only what it does, short, so a person who moves between the two is not read
        // the whole question again at each (it was 60 to 80 words for the longest warnings).
        AutomationProperties.SetHelpText(AYes, GoesAheadHelp);
        AutomationProperties.SetHelpText(ANo, copy.NoHelp ?? ChangesNothingHelp);
        AutomationProperties.SetName(this, Title);
        AutomationProperties.SetHelpText(this, copy.Spoken);
        // One live announcement, not two: the question and its line said together (two at once were each cut short by the next). The question carries both as its name, because a live region is read by
        // its name (a reader that then walks the window reads the line once more, and a heading list reads the whole paragraph: the price of one announcement); a notice has no question, so its sentence
        // is the one said. The keyboard starts on a button here, so its own announcement of that button still comes with this one: only a window where the keyboard starts on the heading is
        // arranged so that nothing competes with the consent.
        TextBlock spoken = AQuestion.Visibility == Visibility.Visible ? AQuestion : ALine;
        AutomationProperties.SetLiveSetting(spoken, AutomationLiveSetting.Polite);
        if (ReferenceEquals(spoken, AQuestion))
        {
            AutomationProperties.SetName(AQuestion, copy.Spoken);
        }
        Loaded += (_, _) => LiveRegion.Announce(spoken);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "The question, scrolling text");
        AYes.Click += (_, _) => Choose();
        Copy = copy;
    }

    private static void SetText(TextBlock block, string text)
    {
        block.Text = text;
        block.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The words this window shows.</summary>
    public ConfirmCopy Copy { get; }

    /// <summary>True once the person chose the button that goes ahead (also when the window was not shown as a dialog, as in a test).</summary>
    public bool Chosen { get; private set; }

    /// <summary>A notice tells the person something; its Close button closes it, and its one other button, when it has one, is the fix.</summary>
    public bool IsNotice { get; private init; }

    /// <summary>Builds a notice: a sentence and one button that closes it.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="text">What to tell the person.</param>
    public static ConfirmWindow Notice(string appName, string text) => Notice(appName, string.Empty, text, null);

    /// <summary>
    /// Builds a notice with a statement line (what happened, in the title's place), the sentence under it and, when there is a fix, a button that does it
    /// (<c>DESIGN_SYSTEM.md</c> section 11: every fix is a button). The fix is then the main button and has the keyboard; Close beside it closes the notice, and Esc
    /// presses Close. <see cref="Chosen"/> says whether the fix was pressed.
    /// </summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="statement">What happened, in a few words; empty for none.</param>
    /// <param name="text">What to tell the person.</param>
    /// <param name="fix">The label of the button that does the fix, a verb (for example "Open installed apps"); null for none.</param>
    public static ConfirmWindow Notice(string appName, string statement, string text, string? fix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (fix is not null) { ArgumentException.ThrowIfNullOrWhiteSpace(fix); }
        ConfirmWindow w = new(appName, new ConfirmCopy(statement ?? string.Empty, text, string.Empty, fix ?? CloseLabel, CloseLabel)) { IsNotice = true };
        AutomationProperties.SetHelpText(w.ANo, ClosesNoticeHelp);
        if (fix is null)
        {
            w.AYes.Visibility = Visibility.Collapsed;
            return w;
        }
        // the fix is the main button, and Enter presses it; Close stays the way out, by Esc as well
        w.AYes.SetResourceReference(StyleProperty, "Brand.Style.Button.Primary");
        w.ANo.SetResourceReference(StyleProperty, "Brand.Style.Button.Secondary");
        w.ANo.IsDefault = false;
        w.AYes.IsDefault = true;
        AutomationProperties.SetHelpText(w.AYes, FixesHelp);
        FocusManager.SetFocusedElement(w, w.AYes);
        return w;
    }

    /// <summary>What a screen reader says a notice's fix button does.</summary>
    public const string FixesHelp = "Does the fix, then closes this message.";

    /// <summary>Asks the question and returns whether the person chose to go ahead. Closing it any other way is no.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="owner">The window it belongs to, or null (it is then centred on the screen).</param>
    /// <param name="copy">The question, its line, Learn more and the two buttons.</param>
    public static bool Ask(string appName, Window? owner, ConfirmCopy copy)
    {
        ConfirmWindow w = new(appName, copy) { Owner = owner is { IsVisible: true } ? owner : null };
        using (ModalOwner.Hold(w.Owner)) { _ = w.ShowDialog(); }   // the window under the question is off while it is up (issue sgc-labs/Chappaai#311)
        return w.Chosen;
    }

    /// <summary>Tells the person something, with one button to close it.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="owner">The window it belongs to, or null.</param>
    /// <param name="text">What to tell them.</param>
    public static void Tell(string appName, Window? owner, string text) => _ = Tell(appName, owner, string.Empty, text, null);

    /// <summary>Tells the person something, with a statement line and, when there is one, a button for the fix; returns whether the fix was chosen.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="owner">The window it belongs to, or null.</param>
    /// <param name="statement">What happened, in a few words; empty for none.</param>
    /// <param name="text">What to tell them.</param>
    /// <param name="fix">The fix button's label, or null for Close alone.</param>
    public static bool Tell(string appName, Window? owner, string statement, string text, string? fix)
    {
        ConfirmWindow w = Notice(appName, statement, text, fix);
        w.Owner = owner is { IsVisible: true } ? owner : null;
        using (ModalOwner.Hold(w.Owner)) { _ = w.ShowDialog(); }
        return w.Chosen;
    }

    private void Choose()
    {
        Chosen = true;
        try { DialogResult = true; }
        catch (InvalidOperationException) { Close(); }   // not shown with ShowDialog: only closing is left
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (Owner is null) { WindowStartupLocation = WindowStartupLocation.CenterScreen; }   // no window to centre over (it is in the tray)
    }
}
