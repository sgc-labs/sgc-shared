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
    /// Whether the band draws the app's name. It always does, on every Windows and in high contrast (DESIGN_SYSTEM section 5, sgc-labs/sgc-shared#48): the window asks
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
/// The one large, calm statement a window makes (issue #4): a state emblem (a shape as well as a colour: circle, ring, triangle or diamond, as in the
/// tray), a headline and at most one short line. A screen reader is told the headline, the line and the level, and again when they change.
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
    /// A new level is drawn with the old one fading out over it (DESIGN_SYSTEM.md section 9.2). The picture of the old one is taken here, before the template's triggers redraw the
    /// emblem; the level itself, and what a screen reader is told, change at once.
    /// </summary>
    /// <param name="e">The change.</param>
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
    /// A new state sets the level, the line and the headline one after the other: one announcement once they are all in, not three.
    /// It goes through LiveRegion, which raises the event for a screen reader that is listening (and makes the control's peer then, if no one had asked for it yet).
    /// </summary>
    private void ScheduleAnnouncement()
    {
        if (_announcing) { return; }
        _announcing = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _announcing = false;
            if (!IsVisible) { return; }
            // Only a change of what it says, not of a number in it: "Helping 3 people" becoming "Helping 4 people" with each reading would be
            // spoken every few seconds. The name still holds the current figure for a person who goes to read it.
            string key = AnnouncementKey();
            if (key == _announced) { return; }
            _announced = key;
            LiveRegion.Announce(this);
        });
    }

    /// <summary>
    /// Tells a screen reader what the statement says now even though nothing in it changed: the news is that it happened again (a second try that fails for the same
    /// reason as the first). Nothing is said while it is not on screen.
    /// </summary>
    public void AnnounceAgain()
    {
        if (!IsVisible) { return; }
        _announced = null;   // whatever it says now counts as new
        ScheduleAnnouncement();
    }

    /// <summary>
    /// Changes the line without telling a screen reader: for the line going back to what the state itself says once a note about a button press has run its time. The person
    /// was told the note; the state, which they were told before it, has not changed.
    /// </summary>
    /// <param name="line">The line.</param>
    public void SetLineQuietly(string line)
    {
        _quiet = true;
        try { Line = line; }
        finally { _quiet = false; }
        if (!_announcing) { _announced = AnnouncementKey(); }   // what is on show is what was last said, as far as the next change is concerned
    }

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
            string said = owner.Line.Length == 0 ? owner.Headline : Then(owner.Headline, owner.Line);
            foreach (string more in owner.More ?? []) { said = Then(said, more); }
            return said;
        }

        private static string Then(string said, string next) => said + (EndsASentence(said) ? " " : ". ") + next;   // not "Checking…. It will be a moment."

        private static bool EndsASentence(string text) => text.EndsWith('.') || text.EndsWith('…') || text.EndsWith('!') || text.EndsWith('?');

        protected override string GetItemStatusCore() => owner.Status.Length > 0 ? owner.Status : owner.Checking ? CheckingName : LevelName(owner.Level);

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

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
/// Holds one line of text (a figure) and draws it smaller when it is wider than the room it has, but never smaller than <see cref="MinScale"/> of its size: a figure that
/// shrinks without limit is unreadable. Below that it is not made smaller or wrapped (a figure on two lines reads as two numbers) but cut short with an ellipsis, so the
/// control that holds it must carry the whole figure for a screen reader (<see cref="StatTile"/> does). A figure that fits is drawn at full size, and it is never made bigger.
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
        ToolTipService.SetShowsToolTipOnKeyboardFocus(this, true);   // .NET Framework 4.8 has no keyboard-focus tooltip (it came in 4.8.1); a setup window uses no figure (issue #60)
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
    /// A figure that does not fit even at its smallest size is cut short with an ellipsis ("123,45…" could be read as a smaller number), so while it is cut the tile shows
    /// the whole figure in a tooltip, for the pointer and for the keyboard (the tile is a tab stop exactly then, as a scroll area is only while there is more to scroll to).
    /// While the figure is whole it is neither, except that a person who has the keyboard on the tile when its figure stops being cut keeps it there until they leave (taking it away would lose their
    /// place without a word). A tooltip, <see cref="UIElement.Focusable"/> or <see cref="Control.IsTabStop"/> that the app set itself is the app's: the tile only manages what it set.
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

        // "3, Helping now, 350 KB": the figure first, then what it counts. An app that knows better how its figure reads (the number and its unit are one phrase:
        // "5 connections, Today, 350 KB") says so with AutomationProperties.Name, which wins.
        protected override string GetNameCore() =>
            AutomationProperties.GetName(owner) is { Length: > 0 } given
                ? given
                : string.Join(", ", new[] { owner.Content?.ToString(), owner.Header?.ToString(), owner.Detail }.Where(s => !string.IsNullOrEmpty(s)));

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}

/// <summary>
/// A "Learn more" (the <c>Brand.Style.Disclosure</c> expander): an expander that a screen reader and the keyboard meet once, as its header. A stock expander is a group (with its own
/// open and close) that holds a button of the same name, so a reader met the name twice, the first time as a group it could stop on, and Tab had to be told to pass it. A style cannot change
/// that, since the expander makes its own automation peer, so this one makes another: it is not a control and not a stop, it has no name of its own and no open and close of its own, and
/// what it holds (the header, which says whether it is open, and the text that opens) is found where the group was. Use it wherever <c>Brand.Style.Disclosure</c> is used.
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
/// The header of a "Learn more": the one control a person reaches with the keyboard, and the one a screen reader finds. It is a toggle button whose
/// template is <c>Brand.Style.DisclosureHeader</c>, used inside the <c>Brand.Style.Disclosure</c> expander. It does what a plain toggle button would
/// not: a screen reader is told "expanded" or "collapsed" (the ExpandCollapse pattern, not "on" and "off"), under the name the window gave the expander,
/// and Enter and Space open and close it and do nothing else. In particular Enter never goes on to press the window's default button (in a confirmation
/// that is Keep it; in a window whose default button agrees to something, a person pressing Enter to read more would agree to it). A stock toggle button
/// mostly behaves so already: it takes Enter itself, but only while <see cref="KeyboardNavigation.AcceptsReturnProperty"/> is true for it (a check box does
/// not take it at all). The header takes Enter and Space in the tunnelling half of the key whatever that property says, and acts once per press, not again
/// for each repeat of a held key, so it does not depend on what a toggle button happens to do; the tests send the real keys.
/// </summary>
public sealed class DisclosureHeader : ToggleButton
{
    /// <inheritdoc />
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key is Key.Enter or Key.Space && (e.KeyboardDevice.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == ModifierKeys.None)
        {
            // Said in the tunnelling half of the key, before anything else: a window's default button is offered the key by the bubbling half, and is
            // not offered one that was handled. Held down, the key opens it once, not again and again.
            e.Handled = true;
            if (!e.IsRepeat) { IsChecked = IsChecked != true; }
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
/// The small round "i" that shows or hides the note beside a setting (issue sgc-labs/PuddleJumper#24). It is a toggle to the keyboard, and to a screen reader it is something that
/// expands and collapses, so it reads "collapsed" and "expanded" and not "off" and "on". Open or closed is also shown by its shape (an "i" when closed, a cross
/// when open), never by colour alone. Style: <c>Brand.Style.InfoGlyph</c>.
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
/// The small state shape beside a line of words (sgc-labs/sgc-shared#88): the same four shapes as the tray and the large state emblem, at the size of a line of text
/// and growing with the text, so a state is never told by colour alone. A diamond for a problem, a ring for a note such as "nothing was changed", a disc for good and
/// a triangle for a warning. It is a picture beside words that say the same thing, so it is not in what a screen reader sees and takes no keyboard.
/// Style: <c>Brand.Style.StateMark</c>.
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

    /// <summary>No peer: the words beside it say the state, and a shape with no name would only be noise to a screen reader.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
