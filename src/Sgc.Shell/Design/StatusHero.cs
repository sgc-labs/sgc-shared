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
using System.Windows.Input;
using System.Windows.Threading;
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>
/// A window's one large statement: the state's shape, a headline and at most one short line. A screen reader hears it when the window opens
/// and when it changes. Style: <c>Brand.Style.StateLine.Statement</c>.
/// </summary>
public sealed class StatusHero : Control
{
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StatusHero),
            new PropertyMetadata(SummaryLevel.Paused, OnChanged));

    public static readonly DependencyProperty HeadlineProperty =
        DependencyProperty.Register(nameof(Headline), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty LineProperty =
        DependencyProperty.Register(nameof(Line), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty SpokenLineProperty =
        DependencyProperty.Register(nameof(SpokenLine), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StatusHero), new PropertyMetadata(false, OnChanged));

    public static readonly DependencyProperty MoreProperty =
        DependencyProperty.Register(nameof(More), typeof(IReadOnlyList<string>), typeof(StatusHero), new PropertyMetadata(null, OnChanged));

    public StatusHero()
    {
        Loaded += (_, _) => FollowWindow();
        IsEnabledChanged += (_, e) => { if ((bool)e.NewValue && _heldBack) { Open(onlyNews: true); } };
    }

    static StatusHero() =>
        AutomationProperties.LiveSettingProperty.OverrideMetadata(typeof(StatusHero),
            new FrameworkPropertyMetadata(AutomationLiveSetting.Polite));

    /// <summary>How much attention the state asks for.</summary>
    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>The state in a few words.</summary>
    public string Headline
    {
        get => (string)GetValue(HeadlineProperty);
        set => SetValue(HeadlineProperty, value);
    }

    /// <summary>One short line under the headline; empty for none.</summary>
    public string Line
    {
        get => (string)GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    /// <summary>Heard in place of a <see cref="Line"/> that is short for a longer sentence; empty for the line itself.</summary>
    public string SpokenLine
    {
        get => (string)GetValue(SpokenLineProperty);
        set => SetValue(SpokenLineProperty, value);
    }

    /// <summary>
    /// Lines shown beneath and heard as part of the statement. Put them in a <see cref="SaidByStatement"/>, so they are heard once.
    /// </summary>
    public IReadOnlyList<string>? More
    {
        get => (IReadOnlyList<string>?)GetValue(MoreProperty);
        set => SetValue(MoreProperty, value);
    }

    /// <summary>
    /// Heard as the status. Empty gives <see cref="LevelName"/>, whose words are wrong for a window that reports how a run ended.
    /// </summary>
    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>
    /// The state is still being found out: no shape shows, whatever the level, and "Checking" is the status if none is set.
    /// </summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    public const string CheckingName = "Checking";

    /// <summary>The level in words, as a screen reader cannot see the shape.</summary>
    public static string LevelName(SummaryLevel level) => level switch
    {
        SummaryLevel.Good => "Working",
        SummaryLevel.Paused => "Not helping right now",
        SummaryLevel.Warning => "Working, with a warning",
        _ => "Not working",
    };

    protected override AutomationPeer OnCreateAutomationPeer() => new StatusHeroPeer(this);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        StatusHero hero = (StatusHero)d;
        // not while it is not on screen: a window that is built, or hidden, says nothing
        if (hero._quiet || hero._announcing || !hero.IsVisible) { return; }
        hero.ScheduleAnnouncement();
    }

    /// <summary>Makes one announcement of all the changes of one new state.</summary>
    private void ScheduleAnnouncement()
    {
        if (_announcing || (_opening && !HoldsFocus)) { return; }   // the opening is about to say whatever the state is by then
        _announcing = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _announcing = false;
            if (!IsVisible || (_opening && !HoldsFocus)) { return; }   // the keyboard may have left it since: then the opening says it
            // A change of number alone is not said: "Helping 3 people" becoming "Helping 4 people" would be spoken every few seconds.
            string key = AnnouncementKey();
            // back to what was last said: no news waits any more
            if (key == _announced)
            {
                _heldBack = false;
                return;
            }
            // under another window it waits until that has closed: the two would speak at once
            if (ModalOwner.IsHeld(_window))
            {
                _heldBack = true;
                return;
            }
            _announced = key;
            LiveRegion.Announce(this);
        });
    }

    /// <summary>
    /// Says the state when the window comes up: a screen reader reads only its title and the control in focus. A statement that is first
    /// shown in a window already open is announced by whoever shows it.
    /// </summary>
    private void FollowWindow()
    {
        Window? window = Window.GetWindow(this);
        // Loaded comes again when a theme or a parent changes: not an opening
        if (window is null || ReferenceEquals(window, _window)) { return; }
        if (_window is not null) { _window.IsVisibleChanged -= WindowShown; }
        _window = window;
        window.IsVisibleChanged += WindowShown;
        if (window.IsVisible) { Open(); }
    }

    private void WindowShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue) { Open(); }
    }

    /// <param name="onlyNews">The window was only under another: its state is said only if it has changed since.</param>
    private void Open(bool onlyNews = false)
    {
        if (_opening || Visibility != Visibility.Visible) { return; }
        _opening = true;
        LiveRegion.WhenOpened(this, heard =>
        {
            _opening = false;
            _heldBack = false;
            if (!heard || Headline.Length == 0) { return; }
            if (ModalOwner.IsHeld(_window))
            {
                _heldBack = true;
                if (!onlyNews) { _announced = null; }   // not said for this opening yet, whatever an earlier one said
                return;
            }
            string key = AnnouncementKey();
            if (onlyNews && key == _announced) { return; }
            _announced = key;
            if (!HoldsFocus) { LiveRegion.Announce(this); }   // focus reads the statement by itself: not twice
        });
    }

    /// <summary>Whether the keyboard is, or will be when the window comes to the front, on this statement.</summary>
    private bool HoldsFocus => ReferenceEquals(FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)), this);

    /// <summary>For news that it happened again, such as a retry failing for the same reason. Silent while off screen.</summary>
    public void AnnounceAgain()
    {
        if (!IsVisible) { return; }
        _announced = null;   // whatever it says now counts as new
        ScheduleAnnouncement();
    }

    /// <summary>For going back to the state's own line after a passing note: the state a person heard has not changed.</summary>
    public void SetLineQuietly(string line) => Quietly(() => Line = line);

    /// <summary>The same for a change made another way, such as through a template's binding.</summary>
    internal void Quietly(Action change)
    {
        _quiet = true;
        try { change(); }
        finally { _quiet = false; }
        // what shows now counts as said, except news that still waits
        if (!_announcing && !_heldBack) { _announced = AnnouncementKey(); }
    }

    private Window? _window;
    private bool _opening;
    private bool _heldBack;   // its state changed while another window was over its own
    private bool _announcing;
    private bool _quiet;
    private string? _announced;

    /// <summary>Every number is made the same, so a change of count alone is not a change.</summary>
    private string AnnouncementKey() => (Checking ? CheckingName : Level.ToString()) + "|" + Digits.Replace(Headline, "#")
        + "|" + Digits.Replace(Line, "#")
        + "|" + Digits.Replace(string.Join("|", More ?? []), "#");

    private static readonly System.Text.RegularExpressions.Regex Digits = new("[0-9]+",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private sealed class StatusHeroPeer(StatusHero owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(StatusHero);

        protected override string GetNameCore()
        {
            string line = owner.Line.Length == 0 ? string.Empty : owner.SpokenLine.Length > 0 ? owner.SpokenLine : owner.Line;
            string said = line.Length == 0 ? owner.Headline : Then(owner.Headline, line);
            foreach (string more in owner.More ?? []) { said = Then(said, more); }
            return said;
        }

        // not "Checking…. It will be a moment."
        private static string Then(string said, string next) => said + (EndsASentence(said) ? " " : ". ") + next;

        private static bool EndsASentence(string text) =>
            text.EndsWith('.') || text.EndsWith('…') || text.EndsWith('!') || text.EndsWith('?');

        protected override string GetItemStatusCore() =>
            owner.Status.Length > 0 ? owner.Status : owner.Checking ? CheckingName : LevelName(owner.Level);

        // not while it is hidden (the base says so) or has no words yet: a screen reader would stop on nothing
        protected override bool IsContentElementCore() => base.IsContentElementCore() && owner.Headline.Length > 0;

        protected override bool IsControlElementCore() => base.IsControlElementCore() && owner.Headline.Length > 0;

        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the words are the name; the emblem is a picture
    }
}
