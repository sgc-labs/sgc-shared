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
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>
/// The dark band at the top of a window: the app's mark and name on the brand surface, with the app's own links (Settings, About) at the other end,
/// and the gate's blue-to-orange hairline under it. The mark is the app's (<see cref="Mark"/>), never the library's: the shared library holds no
/// app's logo. Style: <c>Brand.Header</c>. In high contrast it is the window's own colours with a line under it.
/// </summary>
public sealed class BrandHeader : Control
{
    /// <summary>The app's mark (a <see cref="MarkView"/> with its own accessible name).</summary>
    public static readonly DependencyProperty MarkProperty =
        DependencyProperty.Register(nameof(Mark), typeof(object), typeof(BrandHeader));

    /// <summary>The app's name, set beside the mark.</summary>
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(BrandHeader), new PropertyMetadata(string.Empty));

    /// <summary>What sits at the end of the band: the app's quiet header buttons.</summary>
    public static readonly DependencyProperty ActionsProperty =
        DependencyProperty.Register(nameof(Actions), typeof(object), typeof(BrandHeader));

    /// <summary>
    /// Whether the band draws the app's name. It always does, on every Windows and in high contrast (DESIGN_SYSTEM section 5): the window asks
    /// <see cref="BrandTitleBar.Apply(Window, BrandMode, bool)"/> to hide its title, so the name is said once, here. An app may still leave it out on purpose.
    /// </summary>
    public static readonly DependencyProperty ShowNameProperty =
        DependencyProperty.Register(nameof(ShowName), typeof(bool), typeof(BrandHeader), new PropertyMetadata(true));

    /// <summary>
    /// The side of the square the band gives the app's mark, at 100% text, before it grows with the text. Set by the style from a token, never by an app:
    /// <c>Brand.Size.Mark</c> in <c>Brand.Style.Header</c>, the larger <c>Brand.Size.Mark.Setup</c> in <c>Brand.Style.Header.Setup</c> (DESIGN_SYSTEM section 1.1).
    /// The mark fills the square, so an app's mark is made without a size of its own.
    /// </summary>
    public static readonly DependencyProperty MarkSizeProperty =
        DependencyProperty.Register(nameof(MarkSize), typeof(double), typeof(BrandHeader), new PropertyMetadata(double.NaN));

    /// <summary>The side of the square the band gives the app's mark.</summary>
    public double MarkSize
    {
        get => (double)GetValue(MarkSizeProperty);
        set => SetValue(MarkSizeProperty, value);
    }

    /// <summary>Whether the band draws the app's name.</summary>
    public bool ShowName
    {
        get => (bool)GetValue(ShowNameProperty);
        set => SetValue(ShowNameProperty, value);
    }

    /// <summary>The app's mark.</summary>
    public object? Mark
    {
        get => GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    /// <summary>The app's name.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The buttons at the end of the band.</summary>
    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }
}

/// <summary>
/// The one large, calm statement a window makes: a state emblem (a shape as well as a colour: circle, ring, triangle or diamond, as in the
/// tray), a headline and at most one short line. A screen reader is told the headline, the line and the level when the window opens, and again when they change.
/// Style: <c>Brand.Hero</c>. While <see cref="SummaryLevel.Good"/> the emblem's halo breathes slowly, unless Windows' animation settings are off.
/// While <see cref="Checking"/> the state is not known yet: the emblem is the shape-less ring, still, and the words say what is being looked at
/// (DESIGN_SYSTEM section 12), whatever the level.
/// </summary>
public sealed class StatusHero : Control
{
    /// <summary>How much attention the state asks for.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StatusHero), new PropertyMetadata(SummaryLevel.Paused, OnChanged));

    /// <summary>The state in a few words.</summary>
    public static readonly DependencyProperty HeadlineProperty =
        DependencyProperty.Register(nameof(Headline), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>One short line under the headline; empty for none.</summary>
    public static readonly DependencyProperty LineProperty =
        DependencyProperty.Register(nameof(Line), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>
    /// What a screen reader hears in place of <see cref="Line"/> when the line on show is a short form of a longer sentence (a failed run's reason, whose whole is behind
    /// "Learn more"); empty for the line itself.
    /// </summary>
    public static readonly DependencyProperty SpokenLineProperty =
        DependencyProperty.Register(nameof(SpokenLine), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>Set when the halo should breathe (the state is good and the person has not asked for stillness).</summary>
    public static readonly DependencyProperty BreathesProperty =
        DependencyProperty.Register(nameof(Breathes), typeof(bool), typeof(StatusHero), new PropertyMetadata(false));

    /// <summary>
    /// The state in the window's own words, which is what a screen reader hears as the control's status. Empty means the words for the level
    /// (<see cref="LevelName"/>): those say whether something is working, which is wrong for a window that reports how a run ended.
    /// </summary>
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(string), typeof(StatusHero), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>
    /// Set while the state is still being found out (DESIGN_SYSTEM section 12): the emblem is a ring with no state shape in it, which neither breathes nor locks in, and
    /// a screen reader hears "Checking" unless <see cref="Status"/> says otherwise. It is not a fifth state: the level is kept, and shown again when checking ends.
    /// </summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StatusHero), new PropertyMetadata(false, OnChanged));

    /// <summary>
    /// Lines the window shows beneath the statement as part of it (an install's consent facts): a screen reader is told them after the line, in the statement's
    /// name. Put the lines on show inside a <see cref="SaidByStatement"/>, so they are heard once. Null or empty for none.
    /// </summary>
    public static readonly DependencyProperty MoreProperty =
        DependencyProperty.Register(nameof(More), typeof(IReadOnlyList<string>), typeof(StatusHero), new PropertyMetadata(null, OnChanged));

    /// <summary>Makes a statement, which says itself once when its window opens.</summary>
    public StatusHero()
    {
        Loaded += (_, _) => FollowWindow();
        IsEnabledChanged += (_, e) => { if ((bool)e.NewValue && _heldBack) { Open(onlyNews: true); } };
    }

    static StatusHero() => AutomationProperties.LiveSettingProperty.OverrideMetadata(typeof(StatusHero), new FrameworkPropertyMetadata(AutomationLiveSetting.Polite));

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

    /// <summary>The level in words, which is what a screen reader hears as the control's status (the shape is a picture it cannot see).</summary>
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
    /// Crossfades a new level over the old one (DESIGN_SYSTEM.md section 9.2). The old emblem is captured here, before the template's triggers redraw it;
    /// the level and what a screen reader hears change at once.
    /// </summary>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        if ((e.Property == LevelProperty || e.Property == CheckingProperty) && !Equals(e.OldValue, e.NewValue)
            && GetTemplateChild("AFace") is FrameworkElement face && GetTemplateChild("AGhost") is Image ghost && GetTemplateChild("AMarks") is FrameworkElement marks)
        {
            BrandMotion.Crossfade(face, ghost, marks);
        }
        base.OnPropertyChanged(e);
    }

    /// <summary>
    /// The signature moment (DESIGN_SYSTEM.md section 9.3): the ring of a good state locks in, drawn round from the top as it turns into place, over about a second, once. Call it
    /// when the state has just become good because of something that happened while the window was open (sharing connecting), never for the state a window opens on: only the app
    /// knows which is which. Nothing happens when the level is not good, when Windows asks for stillness or when nobody can see it; a moment missed is not played later. It
    /// never holds anything up: the level, the words and the window's buttons are what they are while it plays. Nothing happens while <see cref="Checking"/> either.
    /// </summary>
    /// <returns>True when it plays.</returns>
    public bool LockIn() => Level == SummaryLevel.Good && !Checking && GetTemplateChild("AEmblemRing") is System.Windows.Shapes.Shape ring && BrandMotion.LockIn(ring);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        StatusHero hero = (StatusHero)d;
        if (e.Property == LevelProperty || e.Property == CheckingProperty) { hero.Breathes = hero.Level == SummaryLevel.Good && !hero.Checking; }
        if (hero._quiet || hero._announcing || !hero.IsVisible) { return; }   // not while it is not on screen: a window that is built, or hidden, says nothing
        hero.ScheduleAnnouncement();
    }

    /// <summary>
    /// Batches the level, line and headline changes of one new state into one announcement, not three. LiveRegion raises the event for a listening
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
            // Only a change of what it says, not of a number in it: "Helping 3 people" becoming "Helping 4 people" with each reading would be
            // spoken every few seconds. The name still holds the current figure for a person who goes to read it.
            string key = AnnouncementKey();
            if (key == _announced) { _heldBack = false; return; }   // back to what was last said: no news waits any more
            // under another window (a run's progress, a question) it waits until that has closed: the two would speak at once, and the one in front is the one to hear
            if (ModalOwner.IsHeld(_window)) { _heldBack = true; return; }
            _announced = key;
            LiveRegion.Announce(this);
        });
    }

    /// <summary>
    /// Says the state when the window comes up, first or again: a person who opens it hears its title and the control in focus, neither of which is the state.
    /// Follows the window, not this control: a statement that comes on show in an open window is announced by whoever shows it.
    /// </summary>
    private void FollowWindow()
    {
        Window? window = Window.GetWindow(this);
        if (window is null || ReferenceEquals(window, _window)) { return; }   // Loaded comes again when a theme or a parent changes: not an opening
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
    /// Re-announces the statement though nothing changed, because the news is that it happened again (a retry failing for the same reason). Silent while off screen.
    /// </summary>
    public void AnnounceAgain()
    {
        if (!IsVisible) { return; }
        _announced = null;   // whatever it says now counts as new
        ScheduleAnnouncement();
    }

    /// <summary>
    /// Changes the line without telling a screen reader: for going back to the state's own line after a note about a button press expires.
    /// The person heard the note, and the state they heard before it has not changed.
    /// </summary>
    public void SetLineQuietly(string line) => Quietly(() => Line = line);

    /// <summary>The same for a change made another way, such as through a template's binding.</summary>
    internal void Quietly(Action change)
    {
        _quiet = true;
        try { change(); }
        finally { _quiet = false; }
        if (!_announcing && !_heldBack) { _announced = AnnouncementKey(); }   // what is on show is what was last said, as far as the next change is concerned; news that waits is not
    }

    private Window? _window;
    private bool _opening;
    private bool _heldBack;   // its state changed while another window was over its own
    private bool _announcing;
    private bool _quiet;
    private string? _announced;

    /// <summary>The level, the headline and the line with every number in them made the same, so a change of count alone is not a change.</summary>
    private string AnnouncementKey() => (Checking ? CheckingName : Level.ToString()) + "|" + Digits.Replace(Headline, "#") + "|" + Digits.Replace(Line, "#")
        + "|" + Digits.Replace(string.Join("|", More ?? []), "#");

    private static readonly System.Text.RegularExpressions.Regex Digits = new("[0-9]+", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private sealed class StatusHeroPeer(StatusHero owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(StatusHero);

        // a headline that already ends in a stop ("Checking…") is not given a second one
        protected override string GetNameCore()
        {
            string line = owner.Line.Length == 0 ? string.Empty : owner.SpokenLine.Length > 0 ? owner.SpokenLine : owner.Line;   // the whole of a short line, where there is one
            string said = line.Length == 0 ? owner.Headline : Then(owner.Headline, line);
            foreach (string more in owner.More ?? []) { said = Then(said, more); }
            return said;
        }

        private static string Then(string said, string next) => said + (EndsASentence(said) ? " " : ". ") + next;   // not "Checking…. It will be a moment."

        private static bool EndsASentence(string text) => text.EndsWith('.') || text.EndsWith('…') || text.EndsWith('!') || text.EndsWith('?');

        protected override string GetItemStatusCore() => owner.Status.Length > 0 ? owner.Status : owner.Checking ? CheckingName : LevelName(owner.Level);

        // not while it is hidden (the base says so) or has no words yet: a screen reader would stop on nothing
        protected override bool IsContentElementCore() => base.IsContentElementCore() && owner.Headline.Length > 0;

        protected override bool IsControlElementCore() => base.IsControlElementCore() && owner.Headline.Length > 0;

        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the words are the name; the emblem is a picture
    }
}

/// <summary>
/// Holds lines that are on show beneath a statement whose name says them (<see cref="StatusHero.More"/>): they are left out of what a screen reader walks,
/// so they are heard once, and a point on them finds the statement.
/// </summary>
public sealed class SaidByStatement : Decorator
{
    /// <summary>The statement whose name says these lines: what pointing at them finds.</summary>
    public UIElement? SaidBy { get; set; }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(SaidByStatement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(SaidByStatement);

        protected override bool IsContentElementCore() => false;

        protected override bool IsControlElementCore() => false;

        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the words are the statement's name

        protected override AutomationPeer? GetPeerFromPointCore(Point point)
        {
            AutomationPeer? here = base.GetPeerFromPointCore(point);   // this group when the point is on the lines, else nothing
            if (here is null || owner.SaidBy is null) { return here; }
            return UIElementAutomationPeer.CreatePeerForElement(owner.SaidBy) ?? here;
        }
    }
}

/// <summary>
/// Holds one line of text (a figure) and shrinks it to fit, down to <see cref="MinScale"/> of its size; a figure shrunk without limit is unreadable.
/// Past that it is cut with an ellipsis, not wrapped (two lines read as two numbers), so the parent must give a screen reader the whole figure
/// (<see cref="StatTile"/> does). It is never enlarged.
/// </summary>
public sealed class FigureFit : Decorator
{
    /// <summary>The smallest share of its size the child is drawn at, from 0.1 to 1.</summary>
    public static readonly DependencyProperty MinScaleProperty =
        DependencyProperty.Register(nameof(MinScale), typeof(double), typeof(FigureFit),
            new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.AffectsMeasure), value => value is double d && d is >= 0.1 and <= 1.0);

    private readonly ScaleTransform _scale = new(1, 1);

    /// <summary>Creates the control.</summary>
    public FigureFit() => RenderTransform = _scale;

    /// <summary>The smallest share of its size the child is drawn at (0.5 by default: half).</summary>
    public double MinScale
    {
        get => (double)GetValue(MinScaleProperty);
        set => SetValue(MinScaleProperty, value);
    }

    /// <summary>How much of its size the child is drawn at now: 1 while it fits.</summary>
    internal double Scale => _scale.ScaleX;

    /// <summary>Whether the child is wider than the room even at its smallest size, so that it is cut short (with its own ellipsis) as of the last layout.</summary>
    internal bool IsCut { get; private set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not { } child) { IsCut = false; return default; }
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double natural = child.DesiredSize.Width;
        bool bounded = !double.IsInfinity(constraint.Width);
        double scale = 1;
        if (bounded && natural > constraint.Width + 0.01 && natural > 0) { scale = Math.Max(MinScale, constraint.Width / natural); }
        _scale.ScaleX = _scale.ScaleY = scale;   // drawn at this size; the layout below is in the child's own
        IsCut = bounded && natural * scale > constraint.Width + 0.01;
        // A child that fits at this size keeps the measure it was just given, with all the room it wants. Measured again at the room divided by the scale, which is
        // its own width give or take a rounding (to whole pixels where the window lays out so, or in the last place of a double), a text block that trims cut
        // the last digits of a figure that fitted: "12,3…" for 12,345. Only a child that does not fit even at the floor is measured into the room, and cut there.
        if (IsCut) { child.Measure(new Size(constraint.Width / scale, double.PositiveInfinity)); }
        return new Size(Math.Min(child.DesiredSize.Width * scale, bounded ? constraint.Width : double.PositiveInfinity), child.DesiredSize.Height * scale);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is { } child)
        {
            double scale = _scale.ScaleX;
            child.Arrange(new Rect(0, 0, arrangeSize.Width / scale, arrangeSize.Height / scale));
        }
        return arrangeSize;
    }
}

/// <summary>
/// A number with its label and, under them, one small detail (a total of data): one of the row of figures on a main window. Style: <c>Brand.Stat</c>.
/// The panel that holds a row of them sets <c>Grid.IsSharedSizeScope</c>, so that their figures stand level when one name takes two lines.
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
        LostKeyboardFocus += (_, e) => { if (ReferenceEquals(e.OldFocus, this)) { ShowWholeFigure(losingFocus: true); } };   // a tab stop kept for the person who was on it ends when they leave
#if NET
        ToolTipService.SetShowsToolTipOnKeyboardFocus(this, true);   // .NET Framework 4.8 has no keyboard-focus tooltip (it came in 4.8.1); a setup window uses no figure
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
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ShowWholeFigure());   // after the new figure has been laid out: whether it is cut is known only then
    }

    /// <summary>
    /// While the figure is cut with an ellipsis ("123,45…" could read as a smaller number), shows the whole figure in a tooltip for pointer and keyboard,
    /// and makes the tile a tab stop, as a scroll area is only while there is more to scroll to. Otherwise it is neither, except that keyboard focus
    /// already on the tile stays until the person leaves, so they do not lose their place.
    /// A tooltip, <see cref="UIElement.Focusable"/> or <see cref="Control.IsTabStop"/> the app set itself is left alone.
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
        if (cut && (ToolTip is null || _ownsToolTip)) { ToolTip = Content?.ToString(); _ownsToolTip = true; }
        else if (!cut && _ownsToolTip) { ToolTip = null; _ownsToolTip = false; }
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

        // Reads "3, Helping now, 350 KB": figure first, then what it counts. An app whose figure reads better as one phrase
        // ("5 connections, Today, 350 KB") sets AutomationProperties.Name, which wins.
        protected override string GetNameCore() =>
            AutomationProperties.GetName(owner) is { Length: > 0 } given
                ? given
                : string.Join(", ", new[] { owner.Content?.ToString(), owner.Header?.ToString(), owner.Detail }.Where(s => !string.IsNullOrEmpty(s)));

        // not while it is hidden (the base says so) or has nothing to say: a screen reader would stop on nothing
        protected override bool IsContentElementCore() => base.IsContentElementCore() && GetNameCore().Length > 0;

        protected override bool IsControlElementCore() => base.IsControlElementCore() && GetNameCore().Length > 0;

        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}

/// <summary>
/// A "Learn more" expander (<c>Brand.Style.Disclosure</c>) that a screen reader and the keyboard meet once, as its header. A stock expander is a group holding
/// a button of the same name, so a reader heard the name twice, once as a group it could stop on, and Tab had to be told to skip it.
/// A style cannot fix that because the expander makes its own automation peer, so this peer is not a control or a stop and has no name or expand/collapse
/// of its own; its header (which says whether it is open) and text are found where the group was. Use it wherever <c>Brand.Style.Disclosure</c> is used.
/// </summary>
public sealed class Disclosure : Expander
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new DisclosurePeer(this);

    private sealed class DisclosurePeer(Disclosure owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(Disclosure);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        // the header is the control, and says its name: a second element of that name, however it is marked, is read twice
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;

        protected override bool IsKeyboardFocusableCore() => false;

        protected override string GetNameCore() => string.Empty;

        // not the expander's own ExpandCollapse: the header's is the one
        public override object? GetPattern(PatternInterface patternInterface) => null;
    }
}

/// <summary>
/// The header of a "Learn more": a toggle button with template <c>Brand.Style.DisclosureHeader</c> inside the <c>Brand.Style.Disclosure</c> expander, and the only
/// part the keyboard and a screen reader reach. A screen reader hears "expanded" or "collapsed" (the ExpandCollapse pattern, not "on" and "off") under the expander's name.
/// Enter and Space only open and close it; Enter never reaches the window's default button (Keep it in a confirmation; elsewhere, pressing Enter to read more could agree to something).
/// A stock toggle button takes Enter only while <see cref="KeyboardNavigation.AcceptsReturnProperty"/> is true for it (a check box never does), so the header handles
/// Enter and Space in the tunnelling half of the key regardless, once per press, not per key repeat. The tests send the real keys.
/// </summary>
public sealed class DisclosureHeader : ToggleButton
{
    /// <inheritdoc />
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key is Key.Enter or Key.Space && (e.KeyboardDevice.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == ModifierKeys.None)
        {
            // Handled in the tunnelling half: the window's default button is offered the key in the bubbling half, and not if it was handled.
            // A held key toggles once.
            e.Handled = true;
            if (!BrandParts.StillHeld(e)) { IsChecked = IsChecked != true; }
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        Say(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
    }

    /// <inheritdoc />
    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        Say(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new DisclosureHeaderPeer(this);

    /// <summary>For the tests: told each change of state that is passed on to a screen reader, on this thread.</summary>
    [ThreadStatic]
    private static List<(ExpandCollapseState Was, ExpandCollapseState Now)>? s_told;

    /// <summary>Records what is passed on to a screen reader on this thread until the returned object is disposed.</summary>
    internal static IDisposable Watch(List<(ExpandCollapseState Was, ExpandCollapseState Now)> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        List<(ExpandCollapseState, ExpandCollapseState)>? before = s_told;
        s_told = into;
        return new Undo(() => s_told = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private void Say(ExpandCollapseState was, ExpandCollapseState now)
    {
        // only when something has asked for the control's peer: until then there is no one to tell
        if (UIElementAutomationPeer.FromElement(this) is not DisclosureHeaderPeer peer) { return; }
        s_told?.Add((was, now));
        peer.Raise(was, now);
    }

    private sealed class DisclosureHeaderPeer(DisclosureHeader owner) : ToggleButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        protected override string GetClassNameCore() => nameof(DisclosureHeader);

        // The name the window gave the expander ("Legal, and what is shared") wins over the header's own text: the expander is not a stop, this is.
        protected override string GetNameCore() =>
            owner.TemplatedParent is Expander expander && AutomationProperties.GetName(expander) is { Length: > 0 } given ? given : base.GetNameCore();

        // Expanded or collapsed, not on or off: the toggle pattern is left out, so a screen reader has one way to say it.
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this : patternInterface == PatternInterface.Toggle ? null : base.GetPattern(patternInterface);

        // The words are the name: the text inside the header, listed under it, would be said again.
        protected override List<AutomationPeer>? GetChildrenCore() => null;

        public ExpandCollapseState ExpandCollapseState => owner.IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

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

        internal void Raise(ExpandCollapseState was, ExpandCollapseState now) =>
            RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, was, now);
    }
}

/// <summary>
/// The small round "i" that shows or hides a setting's note. A toggle to the keyboard; a screen reader hears "collapsed" and "expanded", not "off" and "on".
/// Its shape shows the state (an outlined "i" closed, a solid one open), not colour alone. Style: <c>Brand.Style.InfoGlyph</c>.
/// </summary>
public sealed class InfoGlyphButton : ToggleButton
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new InfoGlyphPeer(this);

    /// <inheritdoc />
    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        Changed(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
    }

    /// <inheritdoc />
    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        Changed(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
    }

    private void Changed(ExpandCollapseState was, ExpandCollapseState now) =>
        UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, was, now);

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

        public ExpandCollapseState ExpandCollapseState => owner.IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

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

/// <summary>
/// The small state shape beside a line of words, sized to and growing with the text, so a state is never shown by colour alone. Same shapes as the tray and the state emblem:
/// diamond for a problem, ring for a note ("nothing was changed"), disc for good, triangle for a warning. The words beside it say the same, so it is hidden from
/// screen readers and takes no keyboard. Style: <c>Brand.Style.StateMark</c>.
/// </summary>
public sealed class StateMark : Control
{
    /// <summary>Which shape it shows.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StateMark), new PropertyMetadata(SummaryLevel.Paused));

    /// <summary>Which shape it shows: a ring (<see cref="SummaryLevel.Paused"/>) unless set.</summary>
    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>Whether this line's state is still being found out: an open ring in place of the shape.</summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StateMark), new PropertyMetadata(false));

    /// <summary>True while this line of a list is still being found out (DESIGN_SYSTEM.md section 12). Never beside a statement, which has no shape then.</summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
    }

    /// <summary>Whether it sits on the dark band (<c>Brand.Header</c>), where it takes the <c>Brand.*OnHeader</c> colours.</summary>
    public static readonly DependencyProperty OnHeaderProperty =
        DependencyProperty.Register(nameof(OnHeader), typeof(bool), typeof(StateMark), new PropertyMetadata(false));

    /// <summary>True on the dark band (an About window's band), so the shape stands out from it in light as in dark; false, the default, on the window or a card.</summary>
    public bool OnHeader
    {
        get => (bool)GetValue(OnHeaderProperty);
        set => SetValue(OnHeaderProperty, value);
    }

    /// <summary>No peer: the words beside it say the state, and a shape with no name would only be noise to a screen reader.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
