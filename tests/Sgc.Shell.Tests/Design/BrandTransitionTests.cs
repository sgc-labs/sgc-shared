// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Everyday motion (DESIGN_SYSTEM.md section 9): each transition takes Windows' own duration and curve tokens, runs once,
/// and jumps to its final state when Windows asks for stillness or nobody can see it.
/// </summary>
[Trait("Tier", "Window")]
public sealed partial class BrandTransitionTests
{
    // ---- the tokens ----

    [Fact]
    public void TheTokensAreWindowsOwnTimingAndEasing()
    {
        // Microsoft Learn, "Timing and easing": ControlFastAnimationDuration 167 ms, ControlNormalAnimationDuration 250 ms; "Fast Out, Slow
        // In" (0, 0, 0, 1) to enter, "Slow Out, Fast In" (1, 0, 1, 1) to exit; "Motion in Windows": point to point (0.55, 0.55, 0, 1)
        Assert.Equal(167, BrandMotion.Fast.TotalMilliseconds);
        Assert.Equal(250, BrandMotion.Normal.TotalMilliseconds);
        Assert.InRange(BrandMotion.Signature.TotalMilliseconds, BrandMotion.Normal.TotalMilliseconds, 1000);
        foreach (TimeSpan everyday in new[] { BrandMotion.Fast, BrandMotion.Normal })
        {
            Assert.InRange(everyday.TotalMilliseconds, 150, 300);
        }
        Assert.Equal(600, BrandMotion.AlertFlash.TotalMilliseconds);     // the family's own two, for the desk widget
        Assert.Equal(380, BrandMotion.WidgetAppear.TotalMilliseconds);
        AssertSpline(BrandMotion.EaseEnter, 0, 0, 0, 1);
        AssertSpline(BrandMotion.EaseExit, 1, 0, 1, 1);
        AssertSpline(BrandMotion.EaseMove, 0.55, 0.55, 0, 1);
    }

    private static void AssertSpline(KeySpline spline, double x1, double y1, double x2, double y2)
    {
        Assert.True(spline.IsFrozen, "a token cannot be changed by whoever uses it");
        Assert.Equal(new Point(x1, y1), spline.ControlPoint1);
        Assert.Equal(new Point(x2, y2), spline.ControlPoint2);
    }

    [Fact]
    public void NoCurveOvershoots()
    {
        // no bounce, no spring: every curve stays between where it starts and where it ends
        foreach (KeySpline spline in new[] { BrandMotion.EaseEnter, BrandMotion.EaseExit, BrandMotion.EaseMove })
        {
            for (double t = 0; t <= 1; t += 0.01) { Assert.InRange(spline.GetSplineProgress(t), 0, 1); }
        }
    }

    [Fact]
    public void ATransitionRunsOnceForTheTimeItIsGivenAndHoldsItsEnd()
    {
        DoubleAnimationUsingKeyFrames tween = BrandMotion.Tween(1, BrandMotion.Normal, BrandMotion.EaseEnter, from: 0);
        Assert.Equal(new Duration(BrandMotion.Normal), tween.Duration);
        Assert.Equal(new RepeatBehavior(1), tween.RepeatBehavior);
        Assert.False(tween.AutoReverse);
        Assert.Equal(FillBehavior.HoldEnd, tween.FillBehavior);
        SplineDoubleKeyFrame last = Assert.IsType<SplineDoubleKeyFrame>(tween.KeyFrames[^1]);
        Assert.Same(BrandMotion.EaseEnter, last.KeySpline);
        Assert.Equal(KeyTime.FromTimeSpan(BrandMotion.Normal), last.KeyTime);
    }

    // ---- nothing else sets a time or loops ----

    [GeneratedRegex(@"TimeSpan\.From(Milli)?[Ss]econds|RepeatBehavior|Storyboard|AutoReverse|new Duration\(")]
    private static partial Regex Timing();

    [Fact]
    public void OnlyTheMotionCodeSetsATimeOrARepeatAndNoStyleHoldsAStoryboard()
    {
        // every value comes from BrandMotion (section 9.1): a style or a control that timed its own motion, or looped, would be found here
        string[] motion = ["BrandMotion.cs", "BrandTransitions.cs"];
        List<string> found = [];
        foreach (string file in Repo.SourceFiles(Repo.Src("Sgc.Shell"), ".cs", ".xaml"))
        {
            if (motion.Contains(System.IO.Path.GetFileName(file))) { continue; }
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (Timing().IsMatch(lines[i]) && IsMotion(lines[i]))
                {
                    found.Add($"{System.IO.Path.GetFileName(file)}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }
        Assert.True(found.Count == 0, "motion timed outside BrandMotion:" + Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    // a time that is not a motion (a timer, a wait, a regex's limit) is not counted
    private static bool IsMotion(string line) => line.Contains("Storyboard", StringComparison.Ordinal)
        || line.Contains("RepeatBehavior", StringComparison.Ordinal)
        || line.Contains("AutoReverse", StringComparison.Ordinal) || line.Contains("new Duration(", StringComparison.Ordinal)
        || line.Contains("Animation", StringComparison.Ordinal);

    [Fact]
    public void OnlyTheBreathRepeats()
    {
        // section 9.4: the breath and an app's own About mark are the two loops; in the library only the breath
        string motion = File.ReadAllText(System.IO.Path.Combine(Repo.Src("Sgc.Shell"), "Design", "BrandTransitions.cs"));
        Assert.DoesNotContain("Forever", motion, StringComparison.Ordinal);
        Assert.DoesNotContain("RepeatBehavior", motion, StringComparison.Ordinal);
    }

    // ---- the controls, in a window someone can see ----

    private static Window Shown(UIElement content, out IDisposable undo, bool still)
    {
        undo = MotionPreference.Force(still);
        Window window = new()
        {
            Content = content,
            Width = 360,
            Height = 320,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -5000,
            Top = -5000
        };
        BrandTheme.Use(window, BrandMode.Light);
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static T Part<T>(Control control, string name) where T : class
    {
        control.ApplyTemplate();
        return Assert.IsType<T>(control.Template.FindName(name, control), exactMatch: false);
    }

    private static Button Primary()
    {
        Button button = new() { Content = "Go" };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Primary");
        return button;
    }

    [Theory]
    [InlineData("Brand.Style.Button.Primary")]
    [InlineData("Brand.Style.Button.Secondary")]
    [InlineData("Brand.Style.Button.Quiet")]
    [InlineData("Brand.Style.Button.QuietDanger")]
    [InlineData("Brand.Style.Button.Header")]
    [InlineData("Brand.Style.Button.Header.Edged")]
    [InlineData("Brand.Style.Button.Header.Primary")]
    public void EveryButtonHasAHoverFillAndItsRestingFillStaysPut(string style) => Sta.Run(() =>
    {
        Button button = new() { Content = "Go" };
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        Window window = Shown(button, out IDisposable undo, still: true);
        try
        {
            Brush resting = button.Background;
            Assert.NotNull(BrandMotion.GetHoverFill(button));
            Assert.NotNull(BrandMotion.GetPressFill(button));   // a press shows as well as a hover, on the dark band too
            Border hover = Part<Border>(button, "AHover");
            Assert.Equal(0, hover.Opacity);
            BrandMotion.SetLit(hover, true);   // as the pointer comes over it
            Assert.Equal(1, hover.Opacity);
            Assert.Same(resting, button.Background);   // the hover is a plate of its own, faded over the resting fill, not a change of it
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void AHoverFadesInOverTheFastTimeAndBackOutTheSameWay() => Sta.Run(() =>
    {
        Button button = Primary();
        Window window = Shown(button, out IDisposable undo, still: false);
        List<DoubleAnimationUsingKeyFrames> started = [];
        BrandMotion.Started = (_, property, tween) => { if (property == UIElement.OpacityProperty) { started.Add(tween); } };
        try
        {
            Border hover = Part<Border>(button, "AHover");
            BrandMotion.SetLit(hover, true);
            Assert.True(hover.HasAnimatedProperties, "it fades in");
            DoubleAnimationUsingKeyFrames fade = Assert.Single(started);
            Assert.Equal(new Duration(BrandMotion.Fast), fade.Duration);
            Assert.Same(BrandMotion.EaseEnter, ((SplineDoubleKeyFrame)fade.KeyFrames[^1]).KeySpline);
            Assert.True(Sta.Until(() => hover.Opacity == 1), "and arrives");
            BrandMotion.SetLit(hover, false);
            // back to rest: the same curve
            Assert.Same(BrandMotion.EaseEnter, ((SplineDoubleKeyFrame)started[^1].KeyFrames[^1]).KeySpline);
            Assert.True(Sta.Until(() => hover.Opacity == 0), "and fades out again");
        }
        finally
        {
            BrandMotion.Started = null;
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void NothingMovesWhileTheWindowIsMinimisedEvenWhenWindowsAllowsIt() => Sta.Run(() =>
    {
        Button button = Primary();
        Window window = Shown(button, out IDisposable undo, still: false);
        try
        {
            Border hover = Part<Border>(button, "AHover");
            window.WindowState = WindowState.Minimized;
            BrandMotion.SetLit(hover, true);
            Assert.False(hover.HasAnimatedProperties);
            Assert.Equal(1, hover.Opacity);   // it lands at once where it would have ended
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void TheSwitchsKnobSlidesToTheRightEndAndTheTrackTurnsWithIt() => Sta.Run(() =>
    {
        CheckBox toggle = new() { Content = "Share" };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Switch");
        Window window = Shown(toggle, out IDisposable undo, still: false);
        try
        {
            Ellipse knob = Part<Ellipse>(toggle, "AKnob");
            Border on = Part<Border>(toggle, "ATrackOn");
            toggle.IsChecked = true;
            TranslateTransform slide = Assert.IsType<TranslateTransform>(knob.RenderTransform);
            Assert.True(slide.HasAnimatedProperties && on.HasAnimatedProperties, "the knob slides and the track turns together");
            Assert.True(Sta.Until(() => slide.X == 19 && on.Opacity == 1));
            // where the knob ends up: in the track's right end, 5 px from its edge, as before there was motion
            Grid track = (Grid)VisualTreeHelper.GetParent(knob);
            Rect at = knob.TransformToAncestor(track).TransformBounds(new Rect(knob.RenderSize));
            Assert.Equal(track.ActualWidth - 5, at.Right, 3);
            toggle.IsChecked = false;
            Assert.True(Sta.Until(() => slide.X == 0 && on.Opacity == 0));
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void ASwitchThatIsAlreadyOnWhenItsWindowOpensIsDrawnOnAtOnce() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 9.2: the knob slides when the switch is switched, not when a window opens on a setting that was already on
        CheckBox toggle = new() { Content = "Share", IsChecked = true };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Switch");
        Window window = Shown(toggle, out IDisposable undo, still: false);
        try
        {
            Ellipse knob = Part<Ellipse>(toggle, "AKnob");
            Border on = Part<Border>(toggle, "ATrackOn");
            Assert.Equal(1, on.Opacity);
            Assert.Equal(19, Assert.IsType<TranslateTransform>(knob.RenderTransform).X);
            Assert.False(on.HasAnimatedProperties || knob.RenderTransform.HasAnimatedProperties, "nothing moves as the window opens");
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void TheSwitchLandsAtOnceWhenWindowsAsksForStillness() => Sta.Run(() =>
    {
        CheckBox toggle = new() { Content = "Share" };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Switch");
        Window window = Shown(toggle, out IDisposable undo, still: true);
        try
        {
            Ellipse knob = Part<Ellipse>(toggle, "AKnob");
            toggle.IsChecked = true;
            Assert.Equal(19, ((TranslateTransform)knob.RenderTransform).X);
            Assert.Equal(1, Part<Border>(toggle, "ATrackOn").Opacity);
            Assert.False(knob.RenderTransform.HasAnimatedProperties);
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void TheHerosNewShapeIsShownAtOnceWhileAPictureOfTheOldOneFadesOut() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Paused" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Window window = Shown(hero, out IDisposable undo, still: false);
        try
        {
            Image ghost = Part<Image>(hero, "AGhost");
            FrameworkElement marks = Part<FrameworkElement>(hero, "AMarks");
            hero.Level = SummaryLevel.Problem;
            window.UpdateLayout();
            // the state changed at once: the new shape is the one shown, the old one is not (a screen reader and a test see the same)
            Assert.True(Part<FrameworkElement>(hero, "AShapeProblem").IsVisible);
            Assert.False(Part<FrameworkElement>(hero, "AShapePaused").IsVisible);
            // and the drawing eases: the old emblem's picture is laid over it and fades, the new marks fade in
            Assert.Equal(Visibility.Visible, ghost.Visibility);
            Assert.NotNull(ghost.Source);
            Assert.True(ghost.HasAnimatedProperties && marks.HasAnimatedProperties);
            Assert.True(Sta.Until(() => ghost.Visibility == Visibility.Collapsed && ghost.Source is null && marks.Opacity == 1),
                "the picture goes once it has faded");
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void CheckingEndingInANewLevelFadesFromTheCheckingRingOnceNotFromAHalfDrawnEmblem() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused, Checking = true, Headline = "Checking…" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Window window = Shown(hero, out IDisposable undo, still: false);
        try
        {
            Image ghost = Part<Image>(hero, "AGhost");
            hero.Checking = false;                // the run ended before it began: both change at once, as the setup window sets them
            ImageSource? picture = ghost.Source;
            Assert.NotNull(picture);
            hero.Level = SummaryLevel.Problem;
            Assert.Same(picture, ghost.Source);   // the picture is still the checking ring the person saw, not the marks caught at nothing
            window.UpdateLayout();
            Assert.True(Part<FrameworkElement>(hero, "AShapeProblem").IsVisible);
            Assert.True(Sta.Until(() => ghost.Visibility == Visibility.Collapsed && Part<FrameworkElement>(hero, "AMarks").Opacity == 1),
                "and it fades as one change");
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void TheHeroChangesWithNoPictureWhenWindowsAsksForStillness() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Paused" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Window window = Shown(hero, out IDisposable undo, still: true);
        try
        {
            hero.Level = SummaryLevel.Good;
            Assert.Equal(Visibility.Collapsed, Part<Image>(hero, "AGhost").Visibility);
            Assert.Equal(1, Part<FrameworkElement>(hero, "AMarks").Opacity);
            Assert.False(hero.LockIn(), "and the signature moment does not play");
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void TheRingLocksInOnceOverTheSignatureTimeOnlyInAGoodStateAndEndsAsTheStillRing() => Sta.Run(() =>
    {
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Paused" };
        hero.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Hero");
        Window window = Shown(hero, out IDisposable undo, still: false);
        List<DoubleAnimationUsingKeyFrames> started = [];
        try
        {
            Assert.False(hero.LockIn(), "not while the state is not good");
            Ellipse ring = Part<Ellipse>(hero, "AEmblemRing");
            Assert.Equal(0, ring.ActualWidth);   // collapsed while paused, as in the app
            hero.Level = SummaryLevel.Good;   // and locked in at once, before any layout: as an app calls it the moment sharing connects
            BrandMotion.Started = (target, _, tween) =>
            {
                if (ReferenceEquals(target, ring) || ReferenceEquals(target, ring.RenderTransform)) { started.Add(tween); }
            };
            Assert.True(hero.LockIn());
            Assert.NotNull(ring.StrokeDashArray);
            Assert.All(started, tween => Assert.Equal(new Duration(BrandMotion.Signature), tween.Duration));
            Assert.All(started, tween => Assert.Equal(new RepeatBehavior(1), tween.RepeatBehavior));
            Assert.Equal(2, started.Count);   // drawn round, and turned into place
            Assert.True(Sta.Until(() => ring.StrokeDashArray is null), "it ends as the still, whole ring");
            Assert.Equal(0, ring.StrokeDashOffset);
        }
        finally
        {
            BrandMotion.Started = null;
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void LearnMoreIsLaidOutAtOnceAndItsTextUnfoldsThenFoldsAwayBeforeItIsCollapsed() => Sta.Run(() =>
    {
        Disclosure learn = new()
        {
            Header = "Learn more",
            Content = new TextBlock { Text = "What it does, in one line.", TextWrapping = TextWrapping.Wrap }
        };
        learn.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        Window window = Shown(learn, out IDisposable undo, still: false);
        try
        {
            FrameworkElement text = Part<FrameworkElement>(learn, "AContent");
            learn.IsExpanded = true;
            window.UpdateLayout();
            // laid out at once, at its full height, so it is scrolled into view and read at once
            Assert.True(text.IsVisible);
            Assert.True(text.ActualHeight > 0);
            Assert.IsType<LinearGradientBrush>(text.OpacityMask);
            Assert.True(Sta.Until(() => text.OpacityMask is null && text.Opacity == 1), "unfolded, it is drawn as it always is");
            DisclosureHeader header = Part<DisclosureHeader>(learn, "AHeader");
            Shape chevron = Part<Shape>(header, "AChevron");
            Assert.True(Sta.Until(() => ((RotateTransform)chevron.RenderTransform).Angle == 180), "its chevron turned over");
            learn.IsExpanded = false;
            Assert.True(text.IsVisible, "it folds away first");
            Assert.True(Sta.Until(() => !text.IsVisible), "then is collapsed");
            Assert.True(Sta.Until(() => ((RotateTransform)chevron.RenderTransform).Angle == 0));
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void LearnMoreOpensAndClosesAtOnceWhenWindowsAsksForStillness() => Sta.Run(() =>
    {
        Disclosure learn = new() { Header = "Learn more", Content = new TextBlock { Text = "What it does." } };
        learn.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        Window window = Shown(learn, out IDisposable undo, still: true);
        try
        {
            FrameworkElement text = Part<FrameworkElement>(learn, "AContent");
            learn.IsExpanded = true;
            Assert.Null(text.OpacityMask);
            Assert.Equal(1, text.Opacity);
            Assert.Equal(Visibility.Visible, text.Visibility);
            learn.IsExpanded = false;
            Assert.Equal(Visibility.Collapsed, text.Visibility);
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void TheProgressFillEasesToEachValueAndFollowsTheWindowAtOnce() => Sta.Run(() =>
    {
        ProgressBar bar = new() { Width = 200 };
        bar.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ProgressBar");
        Window window = Shown(bar, out IDisposable undo, still: false);
        try
        {
            FrameworkElement reach = Part<FrameworkElement>(bar, "AReach");
            bar.Value = 0.5;
            Assert.True(reach.HasAnimatedProperties, "it eases");
            Assert.True(Sta.Until(() => Math.Abs(reach.Width - 100) < 0.01), "to half the track");
            bar.Width = 300;   // the window resized: no lag behind it
            window.UpdateLayout();
            Assert.Equal(150, reach.Width, 1);
            // WPF's own part draws nothing
            Assert.Equal(Brushes.Transparent.Color, ((SolidColorBrush)Part<Border>(bar, "PART_Indicator").Background).Color);
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Fact]
    public void TheProgressFillLandsAtOnceWhenWindowsAsksForStillness() => Sta.Run(() =>
    {
        ProgressBar bar = new() { Width = 200 };
        bar.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ProgressBar");
        Window window = Shown(bar, out IDisposable undo, still: true);
        try
        {
            bar.Value = 0.25;
            Assert.Equal(50, Part<FrameworkElement>(bar, "AReach").Width, 2);
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AQuestionWindowsPageFadesInAndRisesAsItOpensUnlessWindowsAsksForStillness(bool still) => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still);
        ConfirmWindow confirm = new("Sample App",
            new ConfirmCopy("Go on?", "It changes nothing.", "", "Go on",
                "Keep it")) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = -5000 };
        BrandWindow.Prepare(confirm);
        try
        {
            confirm.Show();
            StackPanel page = Below<StackPanel>(confirm).First(p => BrandMotion.GetEnters(p));
            if (still)
            {
                Assert.False(page.HasAnimatedProperties);
                Assert.Equal(1, page.Opacity);
            }
            else
            {
                Assert.True(page.HasAnimatedProperties, "it fades in");
                TranslateTransform rise = Assert.IsType<TranslateTransform>(page.RenderTransform);
                Assert.True(Sta.Until(() => page.Opacity == 1 && rise.Y == 0), "and comes to rest in its place");
            }
        }
        finally { confirm.Close(); }
    });

    private static IEnumerable<T> Below<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) { yield return found; }
            foreach (T deeper in Below<T>(child)) { yield return deeper; }
        }
    }

    [Fact]
    public void ANewChangeStartsFromWhereTheDrawingIsAndTheOldOnesEndDoesNothing() => Sta.Run(() =>
    {
        // section 9.5: a motion never holds anything up; Learn more closed while it is still opening stays closed
        Disclosure learn = new() { Header = "Learn more", Content = new TextBlock { Text = "What it does." } };
        learn.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
        Window window = Shown(learn, out IDisposable undo, still: false);
        try
        {
            FrameworkElement text = Part<FrameworkElement>(learn, "AContent");
            learn.IsExpanded = true;
            learn.IsExpanded = false;
            Assert.True(Sta.Until(() => !text.IsVisible));
            _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(400));   // past where the opening would have ended
            Assert.False(text.IsVisible, "the opening's end did not show it again");
        }
        finally
        {
            window.Close();
            undo.Dispose();
        }
    });
}
