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
using Sgc.Core;

namespace Sgc.Shell.Design;

/// <summary>
/// A small window's one statement: the state's shape and headline, and under them one line with "Learn more" beside it, or under it where
/// it does not fit. Given a text (<see cref="Details"/>), "Learn more" opens it in place. A screen reader hears the headline and the line
/// once, as the statement, and again when they change.
/// </summary>
public sealed class StateLine : Control
{
    /// <summary>Which shape stands before the headline.</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.Register(nameof(Level), typeof(SummaryLevel), typeof(StateLine), new PropertyMetadata(SummaryLevel.Paused));

    /// <summary>
    /// No shape: the state is not known yet, or the words are a question. A screen reader then hears "Checking" unless <see cref="Status"/>
    /// says otherwise.
    /// </summary>
    public static readonly DependencyProperty CheckingProperty =
        DependencyProperty.Register(nameof(Checking), typeof(bool), typeof(StateLine), new PropertyMetadata(false, OnWords));

    /// <summary>The state in a few words.</summary>
    public static readonly DependencyProperty HeadlineProperty =
        DependencyProperty.Register(nameof(Headline), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, null, BrandParts.Words));

    /// <summary>One short line under the headline; empty for none.</summary>
    public static readonly DependencyProperty LineProperty =
        DependencyProperty.Register(nameof(Line), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What a screen reader hears in place of <see cref="Line"/>; empty for the line itself.</summary>
    public static readonly DependencyProperty SpokenLineProperty =
        DependencyProperty.Register(nameof(SpokenLine), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, null, BrandParts.Words));

    /// <summary>What a screen reader hears as the state; empty for the words of <see cref="Level"/>.</summary>
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, null, BrandParts.Words));

    /// <summary>The words of a link that puts something right, before "Learn more"; empty for none.</summary>
    public static readonly DependencyProperty FixProperty =
        DependencyProperty.Register(nameof(Fix), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What that link does, for a screen reader, where its words do not say it.</summary>
    public static readonly DependencyProperty FixHelpProperty =
        DependencyProperty.Register(nameof(FixHelp), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>What there is to learn more about, as in "Learn more about sharing"; empty for no "Learn more".</summary>
    public static readonly DependencyProperty AboutProperty =
        DependencyProperty.Register(nameof(About), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>
    /// The text "Learn more" opens in place; empty where the window opens something else (<see cref="MorePressed"/>). It closes when it
    /// becomes empty.
    /// </summary>
    public static readonly DependencyProperty DetailsProperty =
        DependencyProperty.Register(nameof(Details), typeof(string), typeof(StateLine),
            new PropertyMetadata(string.Empty, OnWords, BrandParts.Words));

    /// <summary>Whether the text is on show. A window's picture gives way to it meanwhile.</summary>
    public static readonly DependencyProperty IsOpenProperty =
        DependencyProperty.Register(nameof(IsOpen), typeof(bool), typeof(StateLine),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnWords));

    /// <summary>Set while the window has no button to start on: the keyboard then stops on the statement.</summary>
    public static readonly DependencyProperty AloneProperty =
        DependencyProperty.Register(nameof(Alone), typeof(bool), typeof(StateLine), new PropertyMetadata(false, OnWords));

    /// <summary>Which shape stands before the headline.</summary>
    public SummaryLevel Level
    {
        get => (SummaryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>
    /// No shape: the state is not known yet, or the words are a question. A screen reader then hears "Checking" unless <see cref="Status"/>
    /// says otherwise.
    /// </summary>
    public bool Checking
    {
        get => (bool)GetValue(CheckingProperty);
        set => SetValue(CheckingProperty, value);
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

    /// <summary>What a screen reader hears in place of <see cref="Line"/>; empty for the line itself.</summary>
    public string SpokenLine
    {
        get => (string)GetValue(SpokenLineProperty);
        set => SetValue(SpokenLineProperty, value);
    }

    /// <summary>What a screen reader hears as the state; empty for the words of <see cref="Level"/>.</summary>
    public string Status
    {
        get => (string)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>The words of a link that puts something right, before "Learn more"; empty for none.</summary>
    public string Fix
    {
        get => (string)GetValue(FixProperty);
        set => SetValue(FixProperty, value);
    }

    /// <summary>What that link does, for a screen reader, where its words do not say it.</summary>
    public string FixHelp
    {
        get => (string)GetValue(FixHelpProperty);
        set => SetValue(FixHelpProperty, value);
    }

    /// <summary>What there is to learn more about, as in "Learn more about sharing"; empty for no "Learn more".</summary>
    public string About
    {
        get => (string)GetValue(AboutProperty);
        set => SetValue(AboutProperty, value);
    }

    /// <summary>
    /// The text "Learn more" opens in place; empty where the window opens something else (<see cref="MorePressed"/>). It closes when it
    /// becomes empty.
    /// </summary>
    public string Details
    {
        get => (string)GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }

    /// <summary>Whether the text is on show. A window's picture gives way to it meanwhile.</summary>
    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <summary>Set while the window has no button to start on: the keyboard then stops on the statement.</summary>
    public bool Alone
    {
        get => (bool)GetValue(AloneProperty);
        set => SetValue(AloneProperty, value);
    }

    private StatusHero? _statement;
    private CentredRow? _row;
    private TextBlock? _line;
    private Button? _fix;
    private LearnMoreLink? _more;
    private TextBlock? _details;

    /// <summary>The words of the link while the text is closed, and while it is open.</summary>
    internal const string LearnMore = "Learn more", ShowLess = "Show less";

    /// <summary>Creates the part with its own look.</summary>
    public StateLine()
    {
        Style = BrandParts.Style("StateLine");
        BrandParts.PressOnce(this);
    }

    /// <summary>The link <see cref="Fix"/> was pressed.</summary>
    public event EventHandler? FixPressed;

    /// <summary>"Learn more" was pressed, after the text it opens has come or gone.</summary>
    public event EventHandler? MorePressed;

    /// <summary>
    /// Goes back to the state's own line after a note, without telling a screen reader (<see cref="StatusHero.SetLineQuietly"/>).
    /// </summary>
    public void SetLineQuietly(string line)
    {
        _ = ApplyTemplate();
        if (_statement is null) { Line = line; }
        else { _statement.Quietly(() => Line = line); }
    }

    /// <summary>
    /// Has a screen reader hear the statement again though nothing in it changed (<see cref="StatusHero.AnnounceAgain"/>).
    /// </summary>
    public void AnnounceAgain()
    {
        _ = ApplyTemplate();
        _statement?.AnnounceAgain();
    }

    /// <summary>The statement itself, for a window whose keyboard starts on it (<see cref="Alone"/>).</summary>
    public UIElement? Statement
    {
        get
        {
            _ = ApplyTemplate();
            return _statement;
        }
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _statement = GetTemplateChild("AStatement") as StatusHero;
        _row = GetTemplateChild("ARow") as CentredRow;
        _line = GetTemplateChild("ALine") as TextBlock;
        _fix = GetTemplateChild("AFix") as Button;
        _more = GetTemplateChild("AMore") as LearnMoreLink;
        _details = GetTemplateChild("ADetails") as TextBlock;
        if (GetTemplateChild("ASeen") is SaidByStatement seen) { seen.SaidBy = _statement; }
        if (_fix is not null) { _fix.Click += (_, _) => FixPressed?.Invoke(this, EventArgs.Empty); }
        if (_more is not null) { _more.Click += (_, _) => OnMore(); }
        Put();
    }

    /// <summary>How much of the opened text is brought into view with the link: two lines.</summary>
    private const double FirstLines = 48;

    private void OnMore()
    {
        if (Details.Length > 0)
        {
            IsOpen = !IsOpen;
            if (IsOpen && _more is not null)
            {
                UpdateLayout();
                // where it all scrolls, the way to close it stays in view with the first lines of the text
                _more.BringIntoView(new Rect(0, 0, _more.ActualWidth, _more.ActualHeight + FirstLines));
            }
        }
        MorePressed?.Invoke(this, EventArgs.Empty);
        // read at once: the keyboard stays on the link, and there is nothing in the text to go to
        if (IsOpen && _details is not null) { LiveRegion.Announce(_details); }
    }

    private static void OnWords(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((StateLine)d).Put();

    private void Put()
    {
        if (Details.Length == 0 && IsOpen)
        {
            IsOpen = false;   // comes back here
            return;
        }
        if (_statement is null || _row is null || _line is null || _fix is null || _more is null || _details is null) { return; }
        _statement.Focusable = _statement.IsTabStop = Alone;
        bool line = Line.Length > 0, fix = Fix.Length > 0, more = About.Length > 0;
        // while checking the line's place is kept, so nothing moves when the answer comes
        _line.Text = line ? Together(Line) : NoBreak.ToString();
        ((UIElement)_line.Parent).Visibility = Shown(line || (Checking && !fix && !more));
        AutomationProperties.SetHelpText(_fix, FixHelp);
        _more.Content = IsOpen ? ShowLess : LearnMore;
        AutomationProperties.SetName(_more, (IsOpen ? ShowLess : LearnMore) + " about " + About);
        _more.Open = Details.Length == 0 ? null : IsOpen;
        _details.Text = Details;
        _details.Visibility = Shown(IsOpen && more);
        bool row = line || fix || more || Checking;
        if (row) { _row.Visibility = Visibility.Visible; }
        BrandParts.Show((_fix, fix), (_more, more));
        if (!row) { _row.Visibility = Visibility.Collapsed; }
    }

    private const char NoBreak = (char)0xA0;

    private static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The last three words stay together, so a line never ends in one lone word.</summary>
    internal static string Together(string line)
    {
        char[] words = line.ToCharArray();
        for (int i = words.Length - 1, kept = 0; i > 0 && kept < 2; i--)
        {
            if (words[i] == ' ')
            {
                words[i] = NoBreak;
                kept++;
            }
        }
        return new string(words);
    }
}

/// <summary>
/// A "Learn more" that opens a text in place: a link that tells a screen reader whether the text is open, as the family's disclosure does.
/// </summary>
internal sealed class LearnMoreLink : Button
{
    private bool? _open;

    /// <summary>Whether its text is on show; null where it opens something else.</summary>
    internal bool? Open
    {
        get => _open;
        set
        {
            if (value == _open) { return; }
            bool? before = _open;
            _open = value;
            if (UIElementAutomationPeer.FromElement(this) is { } peer)
            {
                peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
                    StateOf(before), StateOf(value));
            }
        }
    }

    private static ExpandCollapseState StateOf(bool? open) =>
        open switch { true => ExpandCollapseState.Expanded, false => ExpandCollapseState.Collapsed, null => ExpandCollapseState.LeafNode };

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(LearnMoreLink owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public ExpandCollapseState ExpandCollapseState => StateOf(owner._open);

        public void Expand() => Turn(open: true);

        public void Collapse() => Turn(open: false);

        public override object GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse && owner._open is not null ? this : base.GetPattern(patternInterface);

        private void Turn(bool open)
        {
            if (!IsEnabled()) { throw new ElementNotEnabledException(); }
            if (owner._open == !open) { owner.OnClick(); }
        }
    }
}

/// <summary>A text in a control's template that a screen reader is to meet: by itself WPF leaves such a text out.</summary>
internal sealed class ReadText : TextBlock
{
    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(ReadText owner) : TextBlockAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => owner.IsVisible;

        protected override bool IsContentElementCore() => owner.IsVisible;
    }
}
