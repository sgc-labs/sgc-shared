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

namespace Sgc.Shell;

/// <summary>
/// A question with two buttons that say what they do, or a notice with one (issues sgc-labs/Chappaai#196 and sgc-labs/PuddleJumper#24): the question, one line that says
/// what happens, Learn more for the rest (<see cref="ConfirmCopy"/>). It is an app window rather than Windows' message box so that it follows Windows' Text size like
/// every other window of the app. The button that changes nothing is the main one and has the keyboard, and Enter and Esc both press it, as in the message box it
/// replaces; going ahead takes a click or Tab and Space. Its title is the app's name, which the app passes in.
/// </summary>
public partial class ConfirmWindow : Window
{
    /// <summary>The label of a notice's one button.</summary>
    public const string OkLabel = "OK";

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

    /// <summary>A notice has one button, which closes it.</summary>
    public bool IsNotice { get; private init; }

    /// <summary>Builds a notice: a sentence and one button that closes it.</summary>
    /// <param name="appName">The app's name, which is the window's title.</param>
    /// <param name="text">What to tell the person.</param>
    public static ConfirmWindow Notice(string appName, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ConfirmWindow w = new(appName, new ConfirmCopy(string.Empty, text, string.Empty, OkLabel, OkLabel)) { IsNotice = true };
        w.AYes.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(w.ANo, ClosesNoticeHelp);
        return w;
    }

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
    public static void Tell(string appName, Window? owner, string text)
    {
        ConfirmWindow w = Notice(appName, text);
        w.Owner = owner is { IsVisible: true } ? owner : null;
        using (ModalOwner.Hold(w.Owner)) { _ = w.ShowDialog(); }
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
