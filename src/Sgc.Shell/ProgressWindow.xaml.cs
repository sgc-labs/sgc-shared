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
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using Sgc.Core;
using Sgc.Shell.Design;

namespace Sgc.Shell;

/// <summary>
/// Progress window shown while an app's elevated helper runs: the current step and a thin bar, with no buttons until the run ends.
/// At the end it shows one statement with a done or not-finished shape, the reason (shortened, full text behind "Learn more")
/// and a Close button. The end is always announced to screen readers.
/// It displays an <see cref="ElevatedProgressModel"/>, which the app feeds from <see cref="ElevatedLauncher"/>.
/// It uses the app's look if the application has one, else its own in the current Windows colours.
/// </summary>
public partial class ProgressWindow : Window
{
    /// <summary>The plain statement, and title, once the run has done everything, for a run that names no job (see <see cref="Headlines"/>).</summary>
    public const string DoneTitle = "Done";

    /// <summary>The plain statement, and title, once the run ended without finishing, for a run that names no job.</summary>
    public const string FailedTitle = "It did not finish";

    private readonly ElevatedProgressModel _model = new();
    private readonly bool _ownLook, _ownBar;
    private ITimer? _hintClock;
    private bool _closed;
    private IDisposable? _following;
    private string _appName = "";
    private ProgressHeadlines _headlines = ProgressHeadlines.Plain;

    /// <summary>The statements the window ends with, which name the job; <see cref="ProgressHeadlines.Plain"/> unless the app sets them before the run ends.</summary>
    public ProgressHeadlines Headlines
    {
        get => _headlines;
        set => _headlines = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Creates the window, waiting for approval.</summary>
    public ProgressWindow()
    {
        BrandMode mode = BrandTheme.Current;   // high contrast included: the same answer the title bar and the follow take
        _ownLook = Application.Current?.TryFindResource("Brand.Style.Window") is null;
        if (_ownLook) { BrandTheme.Use(this, mode); }   // an app without the look (or a test) gets one of its own
        BrandParts.PressOnce(this);   // a key held down since before the end came must not press Close
        InitializeComponent();
        AHero.Style = BrandParts.Style("StateLine.Statement");
        ALineSaid.SaidBy = AHero;
        _ownBar = BrandWindow.GiveSmallBar(this);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "What is happening, scrolling text");
        AClose.Click += (_, _) => Close();
        Show(_model);
        Loaded += (_, _) =>
        {
            if (!_opening || _model.Finished) { _opening = false; return; }   // it opens on its end: the statement tells itself as it opens
            LiveRegion.WhenOpened(this, heard =>
            {
                _opening = false;
                if (heard) { LiveRegion.Announce(_model.Finished ? AHero : ASay); }   // what it says by now, once: a step or the end that came since it opened is part of it
            });
        };
    }

    private bool _opening = true;   // until the sentence it opens with is told: the window has nothing for the keyboard, so only this says what it waits for

    /// <summary>Creates the window titled with the app's name, so the person knows whose window it is (the plain "Working" is for an app that gives none).</summary>
    /// <param name="appName">The app's name.</param>
    public ProgressWindow(string appName)
        : this()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);
        _appName = appName;
        Title = appName;
    }

    /// <summary>The clock the waiting hint is timed by; a test sets one it moves by hand, before the window is shown.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>A step was announced, or Windows' question was answered (<see cref="ElevatedProgress.Approved"/>); call on the window's thread.</summary>
    public void Step(ElevatedProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        _model.Step(progress);
        StopHintClock();   // answered: the hint can never be needed now
        if (progress.IsApproval)
        {
            ShowHint();   // nothing else changes: the line stays until the first step
            return;
        }
        Show(_model);
    }

    /// <summary>
    /// Starts the one wait after which the window says where Windows' question is (<see cref="ElevatedProgressModel.WaitingHintAfter"/>), when it is first shown
    /// and only while it waits. The timer's callback comes back to the window's thread.
    /// </summary>
    private void StartHintClock()
    {
        if (_hintClock is not null || !_model.Waiting) { return; }
        _hintClock = Clock.CreateTimer(_ => Dispatcher.InvokeAsync(WaitedLong), null, ElevatedProgressModel.WaitingHintAfter, Timeout.InfiniteTimeSpan);
    }

    private void StopHintClock()
    {
        _hintClock?.Dispose();
        _hintClock = null;
    }

    private void WaitedLong()
    {
        if (_closed) { return; }
        _model.WaitedLong();
        ShowHint();
    }

    /// <summary>The hint on show and told once, or gone without a word.</summary>
    private void ShowHint()
    {
        if (_model.Hint is not { } hint)
        {
            AHint.Visibility = Visibility.Collapsed;
            AHint.Text = string.Empty;
            return;
        }
        AHint.Visibility = Visibility.Visible;   // on show before it is told: what is not shown is not in what a screen reader sees
        LiveRegion.Say(AHint, hint);
    }

    /// <summary>
    /// Shows the end of the run; call on the window's thread. The bar fills on success, the reason shows on failure, and Close appears.
    /// On failure with both <paramref name="fix"/> and <paramref name="onFix"/>, a fix button appears and takes the keyboard;
    /// pressing it closes this window and calls <paramref name="onFix"/>. A <paramref name="note"/> is the statement's line on success, whose shape is then the warning's: done, with
    /// something to look at.
    /// </summary>
    public void End(ElevatedResult result, ElevatedFix? fix = null, Action<ElevatedFix>? onFix = null, string? note = null)
    {
        _model.End(result, note);
        StopHintClock();
        if (!result.Done && fix is not null && onFix is not null)
        {
            _fix = fix;
            AFix.Content = fix.ButtonText;
            AutomationProperties.SetName(AFix, fix.ButtonText);
            AutomationProperties.SetHelpText(AFix, fix.HelpText);
            AFix.IsDefault = true;
            AClose.IsDefault = false;
            AClose.SetResourceReference(StyleProperty, "Brand.Style.Button.Secondary");   // the fix is the one primary button; Close stays, quieter
            AFix.Click += (_, _) =>
            {
                Close();
                onFix(fix);
            };
        }
        Show(_model);
    }

    private ElevatedFix? _fix;

    private void Show(ElevatedProgressModel model)
    {
        bool wasFinished = AClose.Visibility == Visibility.Visible;
        ShowHint();   // a step or the end takes the hint away
        ShowEnd(model, announce: !wasFinished);
        if (model.Finished) { Title = (_appName.Length > 0 ? _appName + ": " : "") + (model.Succeeded ? _headlines.Done : _headlines.Failed); }   // the title follows the sentence: a finished window is not "Working"
        AFooter.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        AClose.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        AFix.Visibility = model.Finished && _fix is not null ? Visibility.Visible : Visibility.Collapsed;
        ABar.Value = model.Fraction;
        // a screen reader is told each new step; the window has nothing the keyboard could be on until it ends. The end is told by the statement (ShowEnd), so the
        // sentence, hidden then, is set without a word: the end is heard once.
        if (model.Finished || _opening) { ASay.Text = model.OnShow; }
        else { LiveRegion.Say(ASay, model.OnShow); }
        if (model.Finished && !wasFinished)
        {
            ShowCloseCommand();   // the title bar's Close works again
            _ = (_fix is null ? AClose : AFix).Focus();   // Enter presses the fix when there is one, otherwise Close; Esc closes
        }
    }

    /// <summary>
    /// What the window shows once the run ends: the statement with its small shape (a circle and what is done, or a diamond and what was not done, from <see cref="Headlines"/>: a shape as well as a colour), the reason
    /// under a failure as the statement's line (a long one as a short line, with the whole reason behind "Learn more" and in what a screen reader hears), and no bar. While it runs, the step and the bar only.
    /// The end is told to a screen reader here, whatever else is on show: the statement is the one thing that changes (the sentence is hidden then, and
    /// what is not shown is not in what a screen reader sees), so it is announced itself, after it is on show.
    /// </summary>
    private void ShowEnd(ElevatedProgressModel model, bool announce)
    {
        if (!model.Finished) { return; }
        AHero.Level = !model.Succeeded ? SummaryLevel.Problem : model.Note is null ? SummaryLevel.Good : SummaryLevel.Warning;
        AHero.Status = model.Succeeded ? FinishedStatus : NotFinishedStatus;   // what ended, not whether something is working: "Working" would be said of a window that has stopped
        AHero.Headline = model.Succeeded ? _headlines.Done : _headlines.Failed;
        // a failure's reason is the statement's own line, drawn as the main window's line under its headline is; a reason too long to be on show is a short line,
        // and a screen reader hears all of it. Set before the statement is on show, so the end is one announcement.
        AHero.Line = model.Succeeded ? model.Note ?? string.Empty : model.OnShow;
        AHero.SpokenLine = model.Succeeded ? string.Empty : model.Detail ?? string.Empty;
        ALine.Text = AHero.Line;
        ALineSaid.Visibility = AHero.Line.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AHero.Visibility = Visibility.Visible;
        ABar.Visibility = Visibility.Collapsed;
        ASay.Visibility = Visibility.Collapsed;   // the statement says it; the sentence is still set, for what reads the window's text
        if (!model.Succeeded)
        {
            AWhy.Text = model.Detail ?? string.Empty;
            AMore.Visibility = model.Detail is null ? Visibility.Collapsed : Visibility.Visible;
        }
        if (announce && IsLoaded && !_opening) { LiveRegion.Announce(AHero); }   // while it opens, the opening tells it
    }

    /// <summary>What a screen reader hears as the status of the statement once the run is done.</summary>
    public const string FinishedStatus = "Finished";

    /// <summary>What a screen reader hears as the status of the statement once the run ended without finishing.</summary>
    public const string NotFinishedStatus = "Not finished";

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (!_ownBar) { BrandTitleBar.Apply(this, BrandTheme.Current); }   // the family's bar follows by itself; the title bar in the band's colour (Windows 11), with its title (the window has no band of its own): in the set Windows asks for now, not when the window was made
        // Windows' theme or high contrast switched while the window is open (it is open for the length of Windows' permission prompt and the helper's steps): the title bar is
        // Windows' own or the brand's at once, and a window that wears a look of its own (the app has none) gets the colours Windows asks for now. An app that holds the look
        // has its body followed by the app.
        _following = BrandTheme.FollowWhile(_ownLook ? Resources : null, mode => { if (!_ownBar) { BrandTitleBar.Apply(this, mode); } });
        ShowCloseCommand();   // held open before it was made: the Close greys now
        StartHintClock();   // shown now: Windows' question is about to be asked
    }

    /// <summary>
    /// While true, the window refuses to close (Alt+F4, title bar Close) until the run ends, since it is the only place that shows the outcome.
    /// <see cref="ElevatedFlow"/> sets it for a run; a standalone window (a picture, a test) closes normally.
    /// </summary>
    internal bool HeldOpen
    {
        get => _heldOpen;
        set
        {
            _heldOpen = value;
            ShowCloseCommand();
        }
    }

    private bool _heldOpen;

    /// <summary>
    /// Greys the title bar's Close (and the window menu's) while the window is held open, so it does not look like it would close it.
    /// Windows draws its own title bar's Close from the window menu's Close command. A window not made yet is set when it is made. The family's title bar has a Close of its own.
    /// </summary>
    private void ShowCloseCommand()
    {
        if (BarsClose is { } close) { close.IsEnabled = !_heldOpen || _model.Finished; }
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) { return; }
        IntPtr menu = NativeMethods.GetSystemMenu(handle, false);
        if (menu == IntPtr.Zero) { return; }
        bool held = _heldOpen && !_model.Finished;
        _ = NativeMethods.EnableMenuItem(menu, NativeMethods.ScClose, NativeMethods.MfByCommand | (held ? NativeMethods.MfGrayed : NativeMethods.MfEnabled));
    }

    /// <summary>The Close of the family's title bar; null when the window has Windows' own.</summary>
    internal System.Windows.Controls.Button? BarsClose =>
        WindowBar.GetBar(this)?.Children.OfType<System.Windows.Controls.Panel>().SelectMany(p => p.Children.OfType<CaptionButton>()).FirstOrDefault(b => b.Part == CaptionPart.Close);

    /// <summary>Whether the window menu's Close command is greyed now: what the title bar's Close shows. For tests.</summary>
    internal bool CloseCommandGreyed
    {
        get
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            IntPtr menu = handle == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetSystemMenu(handle, false);
            return menu != IntPtr.Zero && (NativeMethods.GetMenuState(menu, NativeMethods.ScClose, NativeMethods.MfByCommand) & NativeMethods.MfGrayed) != 0;
        }
    }

    private static class NativeMethods
    {
        internal const uint ScClose = 0xF060;
        internal const uint MfByCommand = 0x0;
        internal const uint MfEnabled = 0x0;
        internal const uint MfGrayed = 0x1;

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetSystemMenu(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool revert);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int EnableMenuItem(IntPtr menu, uint item, uint enable);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetMenuState(IntPtr menu, uint item, uint flags);
    }

    /// <inheritdoc />
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (HeldOpen && !_model.Finished) { e.Cancel = true; }
        base.OnClosing(e);
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        StopHintClock();
        _following?.Dispose();
        _following = null;
        base.OnClosed(e);
    }
}
