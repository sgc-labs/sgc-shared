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
/// Progress window shown while an app's elevated helper runs: the current step and a thin bar, with no buttons until the run ends. At the
/// end it shows one statement, the reason (shortened, full text behind "Learn more") and a Close button. It displays an
/// <see cref="ElevatedProgressModel"/>, which the app feeds from <see cref="ElevatedLauncher"/>. It uses the app's look if the application
/// has one, else its own.
/// </summary>
public partial class ProgressWindow : Window
{
    /// <summary>
    /// The plain statement, and title, once the run has done everything, for a run that names no job (see <see cref="Headlines"/>).
    /// </summary>
    public const string DoneTitle = "Done";

    /// <summary>The plain statement, and title, once the run ended without finishing, for a run that names no job.</summary>
    public const string FailedTitle = "It did not finish";

    private readonly ElevatedProgressModel _model = new();
    private readonly bool _ownLook, _ownBar;
    private ITimer? _hintClock;
    private bool _closed;
    private IDisposable? _following;
    private readonly string _appName;
    private ProgressHeadlines _headlines = ProgressHeadlines.Plain;

    /// <summary>
    /// The statements the window ends with, which name the job; <see cref="ProgressHeadlines.Plain"/> unless the app sets them before the
    /// run ends.
    /// </summary>
    public ProgressHeadlines Headlines
    {
        get => _headlines;
        set => _headlines = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The app's own picture across the top of the window, as high as it asks for; none for a window without one. Set it before the window
    /// is shown.
    /// </summary>
    public FrameworkElement? Picture
    {
        get => APicture.Content as FrameworkElement;
        set
        {
            APicture.Content = value;
            APage.Margin = new Thickness(28, value is null ? 32 : 24, 28, 24);
            WindowBar.GetBar(this)?.StandOver(value is null ? BarOver.Page : BarOver.Picture);
        }
    }

    /// <summary>
    /// Creates the window, waiting for approval. Its bar has the app's name, so the person knows whose window it is, and its title says how
    /// the run ended too (the plain "Working" is for an app that gives no name).
    /// </summary>
    /// <param name="appName">The app's name.</param>
    public ProgressWindow(string? appName = null)
    {
        if (appName is not null) { ArgumentException.ThrowIfNullOrWhiteSpace(appName); }
        _appName = appName ?? "";
        BrandMode mode = BrandTheme.Current;   // high contrast included: the same answer the title bar and the follow take
        _ownLook = Application.Current?.TryFindResource("Brand.Style.Window") is null;
        if (_ownLook) { BrandTheme.Use(this, mode); }   // an app without the look (or a test) gets one of its own
        BrandParts.PressOnce(this);   // a key held down since before the end came must not press Close
        InitializeComponent();
        AHero.Style = BrandParts.Style("StateLine.Statement");
        ALineSaid.SaidBy = AHero;
        if (appName is not null) { Title = appName; }
        _ownBar = BrandWindow.GiveSmallBar(this, appName);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "What is happening, scrolling text");
        AClose.Click += (_, _) => Close();
        Show(_model);
        Loaded += (_, _) =>
        {
            // it opens on its end: the statement tells itself as it opens
            if (!_opening || _model.Finished)
            {
                _opening = false;
                return;
            }
            LiveRegion.WhenOpened(this, heard =>
            {
                _opening = false;
                // what it says by now, once: a step or the end that came since it opened is part of it
                if (heard) { LiveRegion.Announce(_model.Finished ? AHero : ASay); }
            });
        };
    }

    // until the sentence it opens with is told: the window has nothing for the keyboard, so only this says what it waits for
    private bool _opening = true;

    /// <summary>The clock the waiting hint is timed by; a test sets one it moves by hand, before the window is shown.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>
    /// A step was announced, or Windows' question was answered (<see cref="ElevatedProgress.Approved"/>); call on the window's thread.
    /// </summary>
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
    /// Starts the one wait after which the window says where Windows' question is (<see cref="ElevatedProgressModel.WaitingHintAfter"/>),
    /// when it is first shown and only while it waits.
    /// </summary>
    private void StartHintClock()
    {
        if (_hintClock is not null || !_model.Waiting) { return; }
        _hintClock = Clock.CreateTimer(_ => Dispatcher.InvokeAsync(WaitedLong), null,
            ElevatedProgressModel.WaitingHintAfter, Timeout.InfiniteTimeSpan);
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
    /// Shows the end of the run; call on the window's thread. On failure with both <paramref name="fix"/> and <paramref name="onFix"/>, a
    /// fix button appears and takes the keyboard; pressing it closes this window and calls <paramref name="onFix"/>. A
    /// <paramref name="note"/> is the statement's line on success, whose shape is then the warning's.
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
            // the fix is the one primary button; Close stays, quieter
            AClose.SetResourceReference(StyleProperty, "Brand.Style.Button.Secondary");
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
        // the title follows the sentence: a finished window is not "Working"
        if (model.Finished)
        {
            Title = (_appName.Length > 0 ? _appName + ": " : "") + (model.Succeeded ? _headlines.Done : _headlines.Failed);
        }
        AFooter.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        AClose.Visibility = model.Finished ? Visibility.Visible : Visibility.Collapsed;
        AFix.Visibility = model.Finished && _fix is not null ? Visibility.Visible : Visibility.Collapsed;
        ABar.Value = model.Fraction;
        // A screen reader is told each new step, as the window has nothing the keyboard could be on until it ends. The statement tells the
        // end (ShowEnd), so the sentence, hidden then, is set without a word.
        if (model.Finished || _opening) { ASay.Text = model.OnShow; }
        else { LiveRegion.Say(ASay, model.OnShow); }
        if (model.Finished && !wasFinished)
        {
            ShowCloseCommand();   // the title bar's Close works again
            _ = (_fix is null ? AClose : AFix).Focus();   // Enter presses the fix when there is one, otherwise Close; Esc closes
        }
    }

    /// <summary>
    /// What the window shows once the run ends: the statement (<see cref="Headlines"/>), the reason under a failure (a long one as a short
    /// line, whole behind "Learn more" and in what a screen reader hears), and no bar. The sentence is hidden then, so the statement itself
    /// is announced, after it is on show.
    /// </summary>
    private void ShowEnd(ElevatedProgressModel model, bool announce)
    {
        if (!model.Finished) { return; }
        AHero.Level = !model.Succeeded ? SummaryLevel.Problem : model.Note is null ? _headlines.DoneLevel : SummaryLevel.Warning;
        // what ended, not whether something is working: "Working" would be said of a window that has stopped
        AHero.Status = model.Succeeded ? FinishedStatus : NotFinishedStatus;
        AHero.Headline = model.Succeeded ? _headlines.Done : _headlines.Failed;
        // Set before the statement is on show, so the end is one announcement.
        AHero.Line = model.Succeeded ? model.Note ?? _headlines.DoneLine : model.OnShow;
        AHero.SpokenLine = model.Succeeded ? string.Empty : model.Detail ?? string.Empty;
        ALine.Text = StateLine.Together(AHero.Line);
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
        if (!_ownBar) { BrandTitleBar.Apply(this, BrandTheme.Current); }   // in the set Windows asks for now, not when the window was made
        // The window is open for the length of Windows' prompt and the helper's steps, so the theme can change meanwhile. The app follows
        // for its own look; a window that wears one of its own follows here.
        _following = BrandTheme.FollowWhile(_ownLook ? Resources : null, mode => { if (!_ownBar) { BrandTitleBar.Apply(this, mode); } });
        ShowCloseCommand();   // held open before it was made: the Close greys now
        StartHintClock();   // shown now: Windows' question is about to be asked
    }

    /// <summary>
    /// While true, the window refuses to close (Alt+F4, title bar Close) until the run ends, since it is the only place that shows the
    /// outcome. <see cref="ElevatedFlow"/> sets it for a run.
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
    /// Greys the title bar's Close (and the window menu's) while the window is held open. Windows draws its own title bar's Close from the
    /// window menu's Close command. A window not made yet is set when it is made. The family's title bar has a Close of its own.
    /// </summary>
    private void ShowCloseCommand()
    {
        if (BarsClose is { } close) { close.IsEnabled = !_heldOpen || _model.Finished; }
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) { return; }
        IntPtr menu = NativeMethods.GetSystemMenu(handle, false);
        if (menu == IntPtr.Zero) { return; }
        bool held = _heldOpen && !_model.Finished;
        _ = NativeMethods.EnableMenuItem(menu, NativeMethods.ScClose,
            NativeMethods.MfByCommand | (held ? NativeMethods.MfGrayed : NativeMethods.MfEnabled));
    }

    /// <summary>The Close of the family's title bar; null when the window has Windows' own.</summary>
    internal System.Windows.Controls.Button? BarsClose =>
        WindowBar.GetBar(this)?.Children.OfType<System.Windows.Controls.Panel>()
            .SelectMany(p => p.Children.OfType<CaptionButton>())
            .FirstOrDefault(b => b.Part == CaptionPart.Close);

    /// <summary>Whether the window menu's Close command is greyed now: what the title bar's Close shows. For tests.</summary>
    internal bool CloseCommandGreyed
    {
        get
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            IntPtr menu = handle == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetSystemMenu(handle, false);
            return menu != IntPtr.Zero
                && (NativeMethods.GetMenuState(menu, NativeMethods.ScClose, NativeMethods.MfByCommand) & NativeMethods.MfGrayed) != 0;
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
