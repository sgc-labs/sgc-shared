// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>A small window's one statement: what it shows in every state, set, scale and text size, what a screen reader hears, and where the keyboard stops.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class StateLineTests
{
    private static readonly SummaryLevel[] s_levels = [SummaryLevel.Good, SummaryLevel.Paused, SummaryLevel.Warning, SummaryLevel.Problem];

    private static StateLine Line(SummaryLevel level) => new()
    {
        Level = level,
        Headline = "Helping 3 people now",
        Line = "Your connection is shared while this PC is on.",
        About = "sharing",
    };

    private static AutomationPeer Named(Window window, string name) => Assert.Single(Looks.ControlView(window), p => p.GetName() == name && p.GetAutomationControlType() == AutomationControlType.Button);

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void EveryStateIsCentredAndWholeInEverySetAndScale(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            foreach (SummaryLevel level in s_levels)
            {
                StateLine line = Line(level);
                line.Margin = new Thickness(28, 16, 28, 16);
                using PartSheet sheet = new(line, mode, 420);
                foreach (double scale in PartSheet.Scales)
                {
                    _ = sheet.Draw($"state-{level.ToString().ToLowerInvariant()}-text{text}", scale);
                    string where = $"{mode}, {level}, {text}%, {scale}";
                    foreach (FrameworkElement words in new FrameworkElement[] { PartSheet.Inside<TextBlock>(line, "AHeadline"), PartSheet.Inside<TextBlock>(line, "ALine"), PartSheet.Inside<Button>(line, "AMore") })
                    {
                        Rect at = sheet.Place(words);
                        Assert.True(at.Left >= 27.5 && at.Right <= 392.5, $"{where}: {words.Name} leaves the window's margins ({at})");
                    }
                    Assert.Empty(sheet.WeakWords("Brand.Window"));
                    double left = sheet.Place(PartSheet.Inside<TextBlock>(line, "ALine")).Left, right = sheet.Place(PartSheet.Inside<Button>(line, "AMore")).Right;
                    if (text == 100) { Assert.InRange((left + right) / 2, 208, 212); }
                }
            }
        }
    });

    [Fact]
    public void EachStateHasAShapeOfItsOwnAndNoneWhileChecking() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            List<string> shapes = [];
            foreach (SummaryLevel level in s_levels)
            {
                StateLine line = Line(level);
                using PartSheet sheet = new(line, mode, 420);
                Looks.Pixels pixels = sheet.Draw("state-shape", 1);
                Grid shape = (Grid)PartSheet.Inside<Grid>(line, "AShapes").Children[0];
                Assert.Equal("A" + level, Assert.Single(shape.Children.Cast<FrameworkElement>(), s => s.IsVisible).Name);
                Rect at = sheet.Place(shape);
                Assert.True(shape.IsVisible && at.Width is > 11 and < 20, $"{mode}, {level}: the shape is {at}");
                Color back = sheet.Colour("Brand.Window");
                // drawn as dots and gaps, so two states are told apart without their colours
                System.Text.StringBuilder dots = new();
                for (int y = (int)at.Top; y < at.Bottom; y++)
                {
                    for (int x = (int)at.Left; x < at.Right; x++) { _ = dots.Append(Looks.Ratio(pixels.At(x, y), back) > 2 ? '#' : '.'); }
                }
                shapes.Add(dots.ToString());
            }
            Assert.Equal(shapes.Count, shapes.Distinct().Count());
        }

        StateLine checking = Line(SummaryLevel.Good);
        checking.Checking = true;
        using PartSheet one = new(checking, BrandMode.Light, 420);
        Assert.False(PartSheet.Inside<Grid>(checking, "AShapes").IsVisible);
    });

    [Fact]
    public void WhileCheckingTheLinesPlaceIsKeptSoTheAnswerMovesNothing() => Sta.Run(() =>
    {
        StateLine line = new() { Headline = "Checking", Checking = true };
        using PartSheet sheet = new(line, BrandMode.Light, 420);
        double before = line.ActualHeight;
        line.Checking = false;
        line.Level = SummaryLevel.Good;
        line.Headline = "Helping 3 people now";
        line.Line = "Your connection is shared while this PC is on.";
        line.About = "sharing";
        Looks.Settle(sheet.Window);
        Assert.Equal(before, line.ActualHeight, 1.0);
    });

    [Fact]
    public void TheStatementIsHeardOnceAndTheLinksSayWhatTheyAreAbout() => Sta.Run(() =>
    {
        StateLine line = Line(SummaryLevel.Warning);
        line.Fix = "Try again";
        line.FixHelp = "Checks the connection again";
        using PartSheet sheet = new(line, BrandMode.Light, 420);
        List<AutomationPeer> heard = Looks.ControlView(sheet.Window);
        AutomationPeer statement = Assert.Single(heard, p => p.GetName().Contains("Helping 3 people now", StringComparison.Ordinal));
        Assert.Equal("Helping 3 people now. Your connection is shared while this PC is on.", statement.GetName());
        Assert.Equal(AutomationControlType.Text, statement.GetAutomationControlType());
        Assert.Equal("Working, with a warning", statement.GetItemStatus());
        Assert.Equal(AutomationHeadingLevel.Level1, statement.GetHeadingLevel());
        _ = Assert.Single(heard, p => p.GetName().Contains("while this PC is on", StringComparison.Ordinal));
        Assert.Equal(AutomationControlType.Button, Named(sheet.Window, "Learn more about sharing").GetAutomationControlType());
        Assert.Equal("Checks the connection again", Named(sheet.Window, "Try again").GetHelpText());

        line.SpokenLine = "Said in other words.";
        Assert.Equal("Helping 3 people now. Said in other words.", statement.GetName());
    });

    [Fact]
    public void AChangeOfStateIsAnnouncedOnce() => Sta.Run(() =>
    {
        StateLine line = Line(SummaryLevel.Good);
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        using PartSheet sheet = new(line, BrandMode.Light, 420);
        Assert.True(Sta.Until(() => said.Count > 0));   // the opening says the state it opens on
        Assert.Same(line.Statement, Assert.Single(said));
        said.Clear();
        line.Level = SummaryLevel.Paused;
        line.Headline = "Stopped";
        line.Line = string.Empty;
        Looks.Settle(sheet.Window);
        Assert.Same(line.Statement, Assert.Single(said));
    });

    [Fact]
    public void TheKeyboardStopsOnTheLinksAndOnTheStatementOnlyWhereItStandsAlone() => Sta.Run(() =>
    {
        StateLine line = Line(SummaryLevel.Good);
        line.Fix = "Try again";
        int fixes = 0, mores = 0;
        line.FixPressed += (_, _) => fixes++;
        line.MorePressed += (_, _) => mores++;
        using PartSheet sheet = new(line, BrandMode.Light, 420);
        Button fix = PartSheet.Inside<Button>(line, "AFix"), more = PartSheet.Inside<Button>(line, "AMore");
        Assert.Equal([fix, more], Looks.TabStops(sheet.Window));
        fix.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal((1, 0), (fixes, mores));
        more.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal((1, 1), (fixes, mores));
        Assert.False(line.Statement!.Focusable);

        line.Alone = true;
        Assert.True(line.Statement.Focusable);
        line.Fix = line.About = string.Empty;
        Looks.Settle(sheet.Window);
        Assert.Equal([line.Statement], Looks.TabStops(sheet.Window));
    });

    [Fact]
    public void TheKeyboardGoesToTheLinkThatIsLeftWhenItsOwnGoes() => Sta.Run(() =>
    {
        StateLine line = Line(SummaryLevel.Warning);
        line.Fix = "Try again";
        using PartSheet sheet = new(line, BrandMode.Light, 420);
        Button fix = PartSheet.Inside<Button>(line, "AFix"), more = PartSheet.Inside<Button>(line, "AMore");
        FocusManager.SetFocusedElement(sheet.Window, fix);
        line.Fix = string.Empty;
        Assert.Same(more, Looks.Focused(sheet.Window));
        line.Fix = "Try again";
        Assert.Same(more, Looks.Focused(sheet.Window));   // a link that comes takes nothing
        line.About = string.Empty;
        Assert.Same(fix, Looks.Focused(sheet.Window));
    });

    [Fact]
    public void WhileAnotherProgramIsUsedTheLinkThatIsLeftWaitsForTheKeyboard() => Sta.Run(() =>
    {
        StateLine line = Line(SummaryLevel.Warning);
        line.Fix = "Try again";
        using PartSheet sheet = new(line, BrandMode.Light, 420);
        Assert.True(PartSheet.Inside<Button>(line, "AFix").Focus());
        sheet.WhileAnotherIsUsed(() => line.Fix = string.Empty);
        Assert.Same(PartSheet.Inside<Button>(line, "AMore"), Keyboard.FocusedElement);
    });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void AKeyHeldDownDoesNotPressTheLinkThatIsLeft(Key key) => Sta.Run(() =>
    {
        StateLine line = Line(SummaryLevel.Warning);
        line.Fix = "Try again";
        BottomBar bar = new() { Figure = "3", FigureWords = "people today" };
        using PartSheet sheet = new(new StackPanel { Children = { line, bar } }, BrandMode.Light, 420);
        Assert.True(sheet.PressesOnce(PartSheet.Inside<Button>(line, "AMore"), key));
        Assert.True(sheet.PressesOnce(PartSheet.Inside<Button>(bar, "ASettings"), key));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheKeyboardIsNotLeftOnALinkThatIsGoneWhenNoOtherIsLeft(bool somethingElse) => Sta.Run(() =>
    {
        StateLine line = Line(SummaryLevel.Warning);
        line.Fix = "Try again";
        line.About = string.Empty;
        Button after = new() { Content = "Close", IsEnabled = somethingElse };
        using PartSheet sheet = new(new StackPanel { Children = { line, after } }, BrandMode.Light, 420);
        Button fix = PartSheet.Inside<Button>(line, "AFix");
        FocusManager.SetFocusedElement(sheet.Window, fix);
        Assert.Same(fix, Looks.Focused(sheet.Window));
        line.Fix = string.Empty;
        Assert.NotSame(fix, Looks.Focused(sheet.Window));
    });

    [Fact]
    public void NoWordsGivenIsTheSameAsEmpty() => Sta.Run(() =>
    {
        StateLine line = new() { Headline = null!, Line = null!, SpokenLine = null!, Status = null!, Fix = null!, FixHelp = null!, About = null! };
        BottomBar bar = new() { Figure = null!, FigureWords = null!, FigureHelp = null! };
        TrayCard card = new() { AppName = null!, State = null! };
        TrayState state = new() { Words = null! };
        using PartSheet sheet = new(new StackPanel { Children = { line, bar, card, state } }, BrandMode.Light, 420);
        foreach (string words in new[] { line.Headline, line.Line, line.About, bar.Figure, bar.FigureWords, card.AppName, state.Words }) { Assert.Equal(string.Empty, words); }
        Assert.Equal(2, Looks.TabStops(sheet.Window).Count);   // Settings and About
    });

    [Fact]
    public void WithoutALineOrLinksOnlyTheHeadlineTakesRoom() => Sta.Run(() =>
    {
        StateLine whole = Line(SummaryLevel.Good), bare = new() { Headline = "Stopped" };
        using PartSheet a = new(whole, BrandMode.Light, 420), b = new(bare, BrandMode.Light, 420);
        Assert.True(bare.ActualHeight <= whole.ActualHeight - 32, $"{bare.ActualHeight} against {whole.ActualHeight}");
    });

    [Fact]
    public void ALineNeverEndsInOneLoneWord()
    {
        char kept = (char)0xA0;
        Assert.Equal($"Your PC is{kept}offline{kept}now", StateLine.Together("Your PC is offline now"));
        Assert.Equal($"One{kept}two", StateLine.Together("One two"));
        Assert.Equal("One", StateLine.Together("One"));
        Assert.Equal(string.Empty, StateLine.Together(string.Empty));
    }
}
