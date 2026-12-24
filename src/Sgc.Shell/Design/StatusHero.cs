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
/// The one large statement a window makes: a state emblem (a shape as well as a colour, as in the tray), a headline and at most one short
/// line. A screen reader is told all of it when the window opens, and again when it changes. While <see cref="SummaryLevel.Good"/> the
/// emblem's halo breathes slowly, unless Windows' animation settings are off. Style: <c>Brand.Hero</c>.
/// </summary>
public sealed class StatusHero : Control
{
    /// <summary>How much attention the state asks for.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StatusHero),
            new PropertyMetadata(SummaryLevel.Paused, OnChanged));

    /// <summary>The state in a few words.</summary>
    public static readonly DependencyProperty HeadlineProperty =
        DependencyProperty.Register(nameof(Headline), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>One short line under the headline; empty for none.</summary>
    public static readonly DependencyProperty LineProperty =
        DependencyProperty.Register(nameof(Line), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>
    /// What a screen reader hears in place of <see cref="Line"/> when that is a short form of a longer sentence; empty for the line itself.
    /// </summary>
    public static readonly DependencyProperty SpokenLineProperty =
        DependencyProperty.Register(nameof(SpokenLine), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>Set when the halo should breathe (the state is good and the person has not asked for stillness).</summary>
    public static readonly DependencyProperty BreathesProperty =
        DependencyProperty.Register(nameof(Breathes), typeof(bool), typeof(StatusHero), new PropertyMetadata(false));

    /// <summary>
    /// The state in the window's own words, heard as the control's status. Empty means the words for the level (<see cref="LevelName"/>),
    /// which say whether something is working and are wrong for a window that reports how a run ended.
    /// </summary>
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>
    /// Set while the state is still being found out (DESIGN_SYSTEM section 12): the emblem is a still ring with no state shape in it,
    /// whatever the level, and a screen reader hears "Checking" unless <see cref="Status"/> says otherwise. The level is kept, and shown
    /// again when checking ends.
    /// </summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StatusHero), new PropertyMetadata(false, OnChanged));

    /// <summary>
    /// Lines the window shows beneath the statement as part of it (an install's consent facts), heard after the line in the statement's
    /// name. Put the lines on show inside a <see cref="SaidByStatement"/>, so they are heard once.
    /// </summary>
    public static readonly DependencyProperty MoreProperty =
        DependencyProperty.Register(nameof(More), typeof(IReadOnlyList<string>), typeof(StatusHero), new PropertyMetadata(null, OnChanged));

    /// <summary>Makes a statement, which says itself once when its window opens.</summary>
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

    /// <summary>What a screen reader hears in place of the line; empty for the line itself.</summary>
    public string SpokenLine
    {
        get => (string)GetValue(SpokenLineProperty);
        set => SetValue(SpokenLineProperty, value);
    }

    /// <summary>The lines shown beneath the statement, said after the line.</summary>
    public IReadOnlyList<string>? More
    {
        get => (IReadOnlyList<string>?)GetValue(MoreProperty);
        set => SetValue(MoreProperty, value);
    }

    /// <summary>Whether the halo breathes.</summary>
    public bool Breathes
    {
        get => (bool)GetValue(BreathesProperty);
        set => SetValue(BreathesProperty, value);
    }

    /// <summary>The status a screen reader hears, in the window's own words; empty for the level's words.</summary>
    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>Whether the state is still being found out.</summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    /// <summary>What a screen reader hears as the status while <see cref="Checking"/>, when the window gives no words of its own.</summary>
    public const string CheckingName = "Checking";

    /// <summary>The level in words, heard as the control's status: a screen reader cannot see the shape.</summary>
    /// <param name="level">The level.</param>
    public static string LevelName(SummaryLevel level) => level switch
    {
        SummaryLevel.Good => "Working",
        SummaryLevel.Paused => "Not helping right now",
        SummaryLevel.Warning => "Working, with a warning",
        _ => "Not working",
    };

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new StatusHeroPeer(this);

    /// <summary>
    /// Crossfades a new level over the old one (DESIGN_SYSTEM.md section 9.2). The old emblem is captured here, before the template's
    /// triggers redraw it.
    /// </summary>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        if ((e.Property == LevelProperty || e.Property == CheckingProperty) && !Equals(e.OldValue, e.NewValue)
            && GetTemplateChild("AFace") is FrameworkElement face && GetTemplateChild("AGhost") is Image ghost
            && GetTemplateChild("AMarks") is FrameworkElement marks)
        {
            BrandMotion.Crossfade(face, ghost, marks);
        }
        base.OnPropertyChanged(e);
    }

    /// <summary>
    /// The signature moment (DESIGN_SYSTEM.md section 9.3): the ring of a good state is drawn round from the top as it turns into place,
    /// over about a second, once. Call it when the state has just become good because of something that happened while the window was open,
    /// never for the state a window opens on. Nothing happens when the level is not good, while <see cref="Checking"/>, when Windows asks
    /// for stillness or when nobody can see it; a moment missed is not played later.
    /// </summary>
    /// <returns>True when it plays.</returns>
    public bool LockIn() =>
        Level == SummaryLevel.Good
        && !Checking
        && GetTemplateChild("AEmblemRing") is System.Windows.Shapes.Shape ring
        && BrandMotion.LockIn(ring);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        StatusHero hero = (StatusHero)d;
        if (e.Property == LevelProperty || e.Property == CheckingProperty)
        {
            hero.Breathes = hero.Level == SummaryLevel.Good && !hero.Checking;
        }
        // not while it is not on screen: a window that is built, or hidden, says nothing
        if (hero._quiet || hero._announcing || !hero.IsVisible) { return; }
        hero.ScheduleAnnouncement();
    }

    /// <summary>
    /// Batches the level, line and headline changes of one new state into one announcement. LiveRegion raises the event for a listening
    /// screen reader, creating the control's peer if none exists yet.
    /// </summary>
    private void ScheduleAnnouncement()
    {
        if (_announcing || (_opening && !HoldsFocus)) { return; }   // the opening is about to say whatever the state is by then
        _announcing = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _announcing = false;
            if (!IsVisible || (_opening && !HoldsFocus)) { return; }   // the keyboard may have left it since: then the opening says it
            // Only a change of what it says, not of a number in it: "Helping 3 people" becoming "Helping 4 people" would be spoken every
            // few seconds. The name still holds the current figure.
            string key = AnnouncementKey();
            // back to what was last said: no news waits any more
            if (key == _announced)
            {
                _heldBack = false;
                return;
            }
            // under another window (a run's progress, a question) it waits until that has closed: the two would speak at once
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
    /// Says the state when the window comes up, first or again: a person who opens it hears only its title and the control in focus. A
    /// statement that comes on show in an open window is announced by whoever shows it.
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

    /// <param name="onlyNews">The window was only under another: it says its state only if that has changed since it was last said.</param>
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

    /// <summary>
    /// Announces the statement again though nothing changed, because the news is that it happened again (a retry failing for the same
    /// reason). Silent while off screen.
    /// </summary>
    public void AnnounceAgain()
    {
        if (!IsVisible) { return; }
        _announced = null;   // whatever it says now counts as new
        ScheduleAnnouncement();
    }

    /// <summary>
    /// Changes the line without telling a screen reader: for going back to the state's own line after a note about a button press expires.
    /// The state they heard before it has not changed.
    /// </summary>
    public void SetLineQuietly(string line) => Quietly(() => Line = line);

    /// <summary>The same for a change made another way, such as through a template's binding.</summary>
    internal void Quietly(Action change)
    {
        _quiet = true;
        try { change(); }
        finally { _quiet = false; }
        // what is on show is what was last said, as far as the next change is concerned; news that waits is not
        if (!_announcing && !_heldBack) { _announced = AnnouncementKey(); }
    }

    private Window? _window;
    private bool _opening;
    private bool _heldBack;   // its state changed while another window was over its own
    private bool _announcing;
    private bool _quiet;
    private string? _announced;

    /// <summary>The level, the headline and the line with every number made the same, so a change of count alone is not a change.</summary>
    private string AnnouncementKey() => (Checking ? CheckingName : Level.ToString()) + "|" + Digits.Replace(Headline, "#")
        + "|" + Digits.Replace(Line, "#")
        + "|" + Digits.Replace(string.Join("|", More ?? []), "#");

    private static readonly System.Text.RegularExpressions.Regex Digits = new("[0-9]+",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private sealed class StatusHeroPeer(StatusHero owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(StatusHero);

        // a headline that already ends in a stop ("Checking…") is not given a second one
        protected override string GetNameCore()
        {
            // the whole of a short line, where there is one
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
