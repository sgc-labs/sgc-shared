// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The picture at the top of a window: what each state shows, in every set, scale and text size,
/// and that it moves once and only where it may.</summary>
[Trait("Tier", "Window")]
[Collection("TextScale")]
public sealed class RingPictureTests
{
    /// <summary>What the stand-in craft is filled with: a colour nothing else in the picture has, so its pixels can be counted.</summary>
    private static readonly Color s_flying = Color.FromRgb(0xC0, 0x20, 0xC0), s_parked = Color.FromRgb(0x20, 0xA0, 0x60);

    private static readonly RingState[] s_states =
        [RingState.Off, RingState.Filling, RingState.Whole, RingState.Lit, RingState.On];
    private static readonly double[] s_early = [0.05, 0.2, 0.4];
    private static readonly bool[] s_both = [true, false];

    /// <summary>The whole journey, from the ground through the ring, in seconds.</summary>
    private const double Journey = 4.2;

    private static bool Flies(RingState state) => state is RingState.Lit or RingState.On;

    /// <summary>A made-up shape, no app's: a dart about 100 long.</summary>
    private static GeometryDrawing Dart(CraftLook look) => new GeometryDrawing(
        look.Mode == BrandMode.HighContrast ? look.Ink : new SolidColorBrush(look.Flying ? s_flying : s_parked), null,
        Geometry.Parse("M 50,0 L -50,-36 L -30,0 L -50,36 Z"));

    private static RingPicture Picture(RingState state, double height = 160)
    {
        RingPicture picture = new() { Craft = Dart, Height = height, Fill = 0.5 };
        picture.Put(state);
        return picture;
    }

    /// <summary>Holds a change at one moment, so what is drawn then can be looked at.</summary>
    private static void Hold(RingPicture picture, double at)
    {
        picture.BeginAnimation(RingPicture.ProgressProperty, null);
        picture.SetValue(RingPicture.ProgressProperty, at);
        picture.UpdateLayout();
    }

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void EachStateShowsItsRingAndItsCraftInEverySetAndScale(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        double grown = text >= 150 ? 1.5 : 1;
        foreach (BrandMode mode in PartSheet.Modes)
        {
            foreach (RingState state in s_states)
            {
                using PartSheet sheet = new(Picture(state), mode, 420);
                foreach (double scale in PartSheet.Scales)
                {
                    Looks.Pixels pixels = sheet.Draw($"ring-{state.ToString().ToLowerInvariant()}-text{text}", scale);
                    string where = $"{mode}, {state}, {text}%, {scale}";
                    // the ring's end nearest the top, on its rim: 60 degrees round from flat, up and to the left of its middle
                    double reach = Math.Min(40 * grown, 160 * 0.30), cx = 104 * grown, cy = 160 * 0.55;
                    Color rim = pixels.At((int)((cx - (reach * 0.5)) * scale), (int)((cy - (reach * 0.866)) * scale));
                    Color sky = pixels.At((int)(8 * scale), (int)(8 * scale));
                    Assert.True(Looks.Ratio(rim, sky) >= 3,
                        $"{where}: the ring does not stand out from the sky ({Looks.Ratio(rim, sky):0.0} to 1)");
                    if (mode == BrandMode.HighContrast) { continue; }
                    Assert.True(pixels.Count(Flies(state) ? s_flying : s_parked) > 60 * scale, $"{where}: the craft is not there");
                    Assert.True(pixels.Count(Flies(state) ? s_parked : s_flying) == 0, $"{where}: the other craft is there too");
                }
            }
        }
    });

    [Fact]
    public void HighContrastUsesOnlyTheWindowsTwoColours() => Sta.Run(() =>
    {
        foreach (RingState state in s_states)
        {
            using PartSheet sheet = new(Picture(state), BrandMode.HighContrast, 420);
            Looks.Pixels pixels = sheet.Draw("ring-two-colours", 1);
            Color page = sheet.Colour("Brand.Window"), ink = sheet.Colour("Brand.Text");
            for (int y = 0; y < pixels.Height; y++)
            {
                for (int x = 0; x < pixels.Width; x++)
                {
                    Color c = pixels.At(x, y);
                    Assert.True(Between(c.R, page.R, ink.R) && Between(c.G, page.G, ink.G) && Between(c.B, page.B, ink.B),
                        $"{state}: {c} at {x}, {y}");
                }
            }
            Assert.True(pixels.NotBackground(page, 0, 0, pixels.Width, pixels.Height) > 100, $"{state}: nothing is drawn");
        }
        static bool Between(byte c, byte a, byte b) => c >= Math.Min(a, b) - 1 && c <= Math.Max(a, b) + 1;
    });

    /// <summary>The ground is the page the words stand on: the picture's lowest row is the page's colour all the way across,
    /// whatever the window's size.</summary>
    [Fact]
    public void ThePictureEndsInThePageAtEverySize() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            foreach ((double width, double height) in new[] { (420.0, 52.0), (420, 160), (900, 80), (900, 312) })
            {
                using PartSheet sheet = new(Picture(RingState.On, height), mode, width);
                Looks.Pixels pixels = sheet.Draw($"ring-{width:0}x{height:0}", 1);
                Color page = sheet.Colour("Brand.Window");
                Assert.True(pixels.NotBackground(page, 0, pixels.Height - 1, pixels.Width, pixels.Height) == 0,
                    $"{mode}, {width} by {height}: the picture has a lower edge");
            }
        }
    });

    /// <summary>For the first person helped the craft flies through the ring;
    /// whoever comes later only fades in, as every other change does.</summary>
    [Fact]
    public void OnlyTheFirstChangeToOnIsTheSignatureMoment() => Sta.Run(() =>
    {
        using IDisposable motion = MotionPreference.Force(still: false);
        TimeSpan first = Took(signature: true), later = Took(signature: false);
        Assert.True(first > later + TimeSpan.FromMilliseconds(400), $"{first} and {later}");

        static TimeSpan Took(bool signature)
        {
            RingPicture picture = Picture(RingState.Lit);
            using PartSheet sheet = new(picture, BrandMode.Light, 420);
            picture.Signature = signature;
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            picture.State = RingState.On;
            Assert.True(picture.Moving);
            Assert.True(Sta.Until(() => !picture.Moving));
            return clock.Elapsed;
        }
    });

    /// <summary>In high contrast nothing but the ring's own line is drawn from its middle to its rim.</summary>
    [Fact]
    public void NoLineCutsTheRingInHighContrast() => Sta.Run(() =>
    {
        using PartSheet lit = new(Picture(RingState.Lit), BrandMode.HighContrast, 420);
        Color[] before = Box(lit.Draw("ring-uncut", 1));
        using PartSheet on = new(Picture(RingState.On), BrandMode.HighContrast, 420);
        Assert.Equal(before, Box(on.Draw("ring-uncut", 1)));
        // a box well within the ring, about its middle
        static Color[] Box(Looks.Pixels p) => [.. from x in Enumerable.Range(98, 12) from y in Enumerable.Range(76, 24) select p.At(x, y)];
    });

    [Fact]
    public void ItAsksForItsLeastAndFillsWhatItIsGiven() => Sta.Run(() =>
    {
        Grid grid = new();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MaxHeight = 160 });
        RingPicture picture = new() { Least = 60 };
        _ = grid.Children.Add(picture);
        using PartSheet sheet = new(grid, BrandMode.Light, 420);
        Assert.Equal(60, picture.ActualHeight, 1.0);
        sheet.Window.SizeToContent = SizeToContent.Manual;
        sheet.Window.Height = 120;
        sheet.Window.UpdateLayout();
        Assert.Equal(120, picture.ActualHeight, 1.0);
        sheet.Window.Height = 400;
        sheet.Window.UpdateLayout();
        Assert.Equal(160, picture.ActualHeight, 1.0);
    });

    [Fact]
    public void AReaderTheKeyboardAndThePointerPassItBy() => Sta.Run(() =>
    {
        using PartSheet sheet = new(Picture(RingState.On), BrandMode.Light, 420);
        Assert.DoesNotContain(Looks.ControlView(sheet.Window), p => p.GetClassName().Contains("Ring", StringComparison.Ordinal));
        Assert.Empty(Looks.TabStops(sheet.Window).OfType<RingPicture>());
        Assert.Null(sheet.Window.InputHitTest(new Point(104, 60)) as RingPicture);
    });

    /// <summary>One change is one even run of the clock, as long as its part of the journey or a quarter of a second, never repeated;
    /// before a change and after it nothing runs.</summary>
    [Fact]
    public void AChangeMovesOnceAndThenNothingRuns() => Sta.Run(() =>
    {
        using IDisposable moving = MotionPreference.Force(false);
        RingPicture picture = Picture(RingState.Off);
        using PartSheet sheet = new(picture, BrandMode.Dark, 420);
        Looks.Settle(sheet.Window);
        List<TimeSpan> started = [];
        BrandMotion.Started = (target, property, tween) =>
        {
            if (!ReferenceEquals(target, picture)) { return; }
            Assert.Same(RingPicture.ProgressProperty, property);
            Assert.Equal(1, tween.RepeatBehavior.Count);
            started.Add(tween.Duration.TimeSpan);
        };
        try
        {
            Assert.False(picture.HasAnimatedProperties);
            picture.State = RingState.On;
            Assert.True(picture.Moving);
            WaitTill(sheet.Window, () => !picture.Moving);
            Assert.False(picture.HasAnimatedProperties);
            picture.State = RingState.Off;
            WaitTill(sheet.Window, () => !picture.Moving);
            picture.State = RingState.Lit;
            WaitTill(sheet.Window, () => !picture.Moving);
            Assert.False(picture.HasAnimatedProperties);
        }
        finally { BrandMotion.Started = null; }
        Assert.Equal([TimeSpan.FromSeconds(Journey), BrandMotion.Normal, TimeSpan.FromSeconds(2)], started);
    });

    [Fact]
    public void NothingMovesWithAnimationsOffOrWhenItIsPut() => Sta.Run(() =>
    {
        int started = 0;
        foreach (bool still in s_both)
        {
            using IDisposable motion = MotionPreference.Force(still);
            RingPicture picture = Picture(RingState.Off);
            using PartSheet sheet = new(picture, BrandMode.Light, 420);
            Looks.Settle(sheet.Window);
            BrandMotion.Started = (target, _, _) => { if (ReferenceEquals(target, picture)) { started++; } };
            try
            {
                if (still) { picture.State = RingState.On; } else { picture.Put(RingState.On); }
                Assert.False(picture.Moving);
                Assert.False(picture.HasAnimatedProperties);
                Assert.True(sheet.Draw("ring-at-once", 1).Count(s_flying) > 60, "the new picture is not there at once");
            }
            finally { BrandMotion.Started = null; }
        }
        Assert.Equal(0, started);
    });

    /// <summary>A state put while a change is on its way takes its place:
    /// the change that was cut short does not come back at its end.</summary>
    [Fact]
    public void AStatePutDuringAChangeStays() => Sta.Run(() =>
    {
        using IDisposable moving = MotionPreference.Force(false);
        RingPicture picture = Picture(RingState.Off);
        using PartSheet sheet = new(picture, BrandMode.Light, 420);
        Looks.Settle(sheet.Window);
        foreach (RingState put in new[] { RingState.Off, RingState.On })
        {
            picture.State = RingState.On;
            Assert.True(picture.Moving);
            picture.Put(put);
            Assert.False(picture.Moving);
            DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(Journey + 0.2);
            while (DateTime.UtcNow < end)
            {
                Looks.Settle(sheet.Window);
                Thread.Sleep(10);
            }
            Assert.Equal(put, picture.State);
            Assert.False(picture.Moving || picture.HasAnimatedProperties);
            Looks.Pixels pixels = sheet.Draw("ring-put", 1);
            Assert.True(pixels.Count(put == RingState.On ? s_flying : s_parked) > 60
                && pixels.Count(put == RingState.On ? s_parked : s_flying) == 0, $"{put} is not what is drawn");
        }
    });

    /// <summary>The moments of the way up and the way down: the ring closes and lights, the craft lifts off, and only then goes through,
    /// from left to right.</summary>
    [Fact]
    public void TheMomentsOfAChangeFollowOneAnother() => Sta.Run(() =>
    {
        using IDisposable moving = MotionPreference.Force(false);
        foreach (BrandMode mode in PartSheet.Modes)
        {
            RingPicture picture = Picture(RingState.Off);
            using PartSheet sheet = new(picture, mode, 420);
            Looks.Settle(sheet.Window);
            picture.State = RingState.On;
            Looks.Pixels closes = At(0.1), waits = At(2.0), through = At(Journey - 0.1);
            picture.Put(RingState.On);
            picture.State = RingState.Off;
            Hold(picture, 0.5);
            Looks.Pixels down = sheet.Draw("ring-down-50", 1);
            if (mode == BrandMode.HighContrast) { continue; }
            Assert.True(closes.Count(s_parked) > 60 && closes.Count(s_flying) == 0, $"{mode}: the craft leaves before the ring is lit");
            Assert.NotEqual(closes.At(124, 123), waits.At(124, 123));   // the ring's lower end, dark and then lit
            Assert.True(waits.Count(s_parked) == 0 && Middle(waits) is > 20 and < 70, $"{mode}: the craft does not wait left of the ring");
            Assert.True(Middle(through) > 140, $"{mode}: the craft has not gone through");
            Assert.True(down.Count(s_parked) == 0 && down.NotBackground(down.At(8, 137), 30, 137, 58, 150) > 0,
                $"{mode}: half way back shows neither craft");

            Looks.Pixels At(double seconds)
            {
                Hold(picture, seconds / Journey);
                return sheet.Draw(FormattableString.Invariant($"ring-up-{seconds * 100:000}"), 1);
            }
        }

        static double Middle(Looks.Pixels p) => (from x in Enumerable.Range(0, p.Width)
                                                 from y in Enumerable.Range(0, p.Height)
                                                 where p.At(x, y) == s_flying
                                                 select (double)x).DefaultIfEmpty(-1).Average();
    });

    /// <summary>The craft leaves a trail behind it only while it moves: none while it waits, none once it has come to rest, whatever the
    /// text size.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void TheCraftHasATrailBehindItOnlyWhileItMoves(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        using IDisposable moving = MotionPreference.Force(false);
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark })
        {
            RingPicture picture = Picture(RingState.Lit);
            using PartSheet sheet = new(picture, mode, 420);
            sheet.Window.Resources["Brand.PictureTrail"] = Brushes.Lime;   // a colour nothing else in the picture has
            Looks.Settle(sheet.Window);
            Assert.Equal((0, 0), Trail(picture, sheet));
            picture.State = RingState.On;
            Hold(picture, 0.01);
            Assert.Equal((0, 0), Trail(picture, sheet));
            Hold(picture, 0.45);
            (int behind, int ahead) = Trail(picture, sheet);
            Assert.True(behind > 20 && ahead == 0, $"{mode}: {behind} behind it and {ahead} ahead");
            sheet.Window.Resources.Remove("Brand.PictureTrail");
            _ = sheet.Draw($"ring-trail-text{text}", 1);   // as a person sees it
            picture.Put(RingState.On);
            Assert.Equal((0, 0), Trail(picture, sheet));
        }

        static (int Behind, int Ahead) Trail(RingPicture picture, PartSheet sheet)
        {
            picture.UpdateLayout();
            Looks.Pixels pixels = sheet.Draw("ring-trail-lime", 1);
            List<int> craft = [], green = [];
            for (int y = 0; y < pixels.Height; y++)
            {
                for (int x = 0; x < pixels.Width; x++)
                {
                    Color c = pixels.At(x, y);
                    if (c == s_flying) { craft.Add(x); }
                    else if (c.G > c.R + 40 && c.G > c.B + 40) { green.Add(x); }
                }
            }
            double middle = craft.Average();
            return (green.Count(x => x < middle), green.Count(x => x > middle));
        }
    });

    /// <summary>Somebody comes while the craft is still on its way up: it goes on from there, with no jump and no second start.</summary>
    [Fact]
    public void AStepFurtherWhileItIsOnItsWayCarriesOnFromThere() => Sta.Run(() =>
    {
        using IDisposable moving = MotionPreference.Force(false);
        RingPicture picture = Picture(RingState.Filling);
        using PartSheet sheet = new(picture, BrandMode.Dark, 420);
        Looks.Settle(sheet.Window);
        picture.State = RingState.Lit;
        Hold(picture, 0.7);
        Color[] before = All(sheet.Draw("ring-further", 1));
        picture.State = RingState.On;
        Hold(picture, 0);
        Assert.Equal(before, All(sheet.Draw("ring-further", 1)));
        static Color[] All(Looks.Pixels p) =>
            [.. from y in Enumerable.Range(0, p.Height) from x in Enumerable.Range(0, p.Width) select p.At(x, y)];
    });

    /// <summary>The ring fills clockwise from its top as far as it is told, and eases there as a progress bar does.</summary>
    [Fact]
    public void TheRingFillsAsFarAsItIsTold() => Sta.Run(() =>
    {
        foreach (bool still in s_both)
        {
            using IDisposable motion = MotionPreference.Force(still);
            RingPicture picture = Picture(RingState.Filling);
            using PartSheet sheet = new(picture, BrandMode.Light, 420);
            Color lit = sheet.Colour("Brand.PictureRingLit");
            int last = -1;
            foreach (double part in new[] { 0, 0.25, 0.5, 0.75, 1 })
            {
                picture.Fill = part;
                if (still) { Assert.False(picture.HasAnimatedProperties); }
                WaitTill(sheet.Window, () => (double)picture.GetValue(RingPicture.FilledProperty) == part);
                Looks.Pixels pixels = sheet.Draw($"ring-filled-{part * 100:000}", 1);
                int now = pixels.Count(lit);
                Assert.True(now > last, $"{part}: {now} pixels are lit, and {last} were before");
                last = now;
                if (part == 0.5) { Assert.True(Right(pixels, lit) > 3 * Left(pixels, lit), "it does not fill clockwise"); }
            }
        }

        // of the line through the ring's two ends: 60 degrees from flat, through its middle
        static int Right(Looks.Pixels p, Color c) => Side(p, c, 1);
        static int Left(Looks.Pixels p, Color c) => Side(p, c, -1);
        static int Side(Looks.Pixels p, Color c, int side) => (from x in Enumerable.Range(40, 130)
                                                               from y in Enumerable.Range(20, 130)
                                                               where p.At(x, y) == c && side * (((x - 104) * 0.866) - ((y - 88) * 0.5)) > 1
                                                               select x).Count();
    });

    /// <summary>While nobody knows how long it takes, one slow run fills the ring and never closes it;
    /// where nothing may move it stands part filled.</summary>
    [Fact]
    public void WhereNobodyKnowsHowLongItTakesTheRingNeverCloses() => Sta.Run(() =>
    {
        foreach (bool still in s_both)
        {
            using IDisposable motion = MotionPreference.Force(still);
            RingPicture picture = new() { Craft = Dart, Height = 160 };
            using PartSheet sheet = new(picture, BrandMode.Dark, 420);
            Looks.Settle(sheet.Window);
            List<(TimeSpan Lasts, int? Frames, double To)> fills = [];
            BrandMotion.Started = (target, property, tween) =>
            {
                if (!ReferenceEquals(target, picture) || property != RingPicture.FilledProperty) { return; }
                int? frames = System.Windows.Media.Animation.Timeline.GetDesiredFrameRate(tween);
                fills.Add((tween.Duration.TimeSpan, frames, tween.KeyFrames[^1].Value));
            };
            try
            {
                picture.State = RingState.Filling;
                Assert.InRange(RingPicture.NeverFuller, 0.5, 0.95);
                if (still)
                {
                    Assert.Empty(fills);
                    Assert.Equal(RingPicture.StandsAt, (double)picture.GetValue(RingPicture.FilledProperty));
                }
                else
                {
                    Assert.Equal([(BrandMotion.Waiting, 20, RingPicture.NeverFuller)], fills);
                    WaitTill(sheet.Window, () => (double)picture.GetValue(RingPicture.FilledProperty) > 0);
                    picture.State = RingState.Lit;
                    WaitTill(sheet.Window, () => !picture.Moving);
                }
            }
            finally { BrandMotion.Started = null; }
            Assert.False(picture.HasAnimatedProperties);
        }
    });

    [Fact]
    public void ReadyToOnKeepsTheRingLit() => Sta.Run(() =>
    {
        using IDisposable moving = MotionPreference.Force(false);
        RingPicture picture = Picture(RingState.Lit);
        using PartSheet sheet = new(picture, BrandMode.Dark, 420);
        Looks.Settle(sheet.Window);
        Color lit = sheet.Draw("ring-ready", 1).At(84, 53);
        picture.State = RingState.On;
        foreach (double moment in s_early)
        {
            Hold(picture, moment);
            Assert.Equal(lit, sheet.Draw("ring-ready", 1).At(84, 53));
        }
    });

    [Fact]
    public void TheCraftIsAskedForOnceForEachLookAndAgainForANewTheme() => Sta.Run(() =>
    {
        List<CraftLook> asked = [];
        RingPicture picture = new() { Height = 120, Craft = look =>
        {
            asked.Add(look);
            return Dart(look);
        } };
        using PartSheet sheet = new(picture, BrandMode.Light, 420);
        picture.InvalidateVisual();
        sheet.Window.UpdateLayout();
        Assert.Equal([BrandMode.Light], asked.Select(a => a.Mode));
        sheet.Window.Resources.MergedDictionaries.Clear();
        BrandTheme.Use(sheet.Window, BrandMode.Dark);
        sheet.Window.UpdateLayout();
        Assert.Equal([BrandMode.Light, BrandMode.Dark], asked.Select(a => a.Mode));
        Assert.All(asked, a => Assert.False(a.Flying));
    });

    private static void WaitTill(Window window, Func<bool> done)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(20);
        while (!done() && DateTime.UtcNow < end)
        {
            Looks.Settle(window);
            Thread.Sleep(10);
        }
        Assert.True(done(), "the movement did not end");
    }
}
