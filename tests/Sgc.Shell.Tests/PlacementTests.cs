// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;

namespace Sgc.Shell.Tests;

/// <summary>
/// A window reopens where the person last left it (<see cref="Placement"/>). The screens are made-up areas far from any real one, so no
/// window is seen and the answer does not depend on the PC the test runs on;
/// each test keeps its places in a file of its own under the temp folder, never the person's.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class PlacementTests : PlacementTestBase
{
    [Fact]
    public void AWindowReopensWhereItWasLeftAtItsDesignedSizeWhenNobodyChangedThat() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window first = desk.Open(MainWindow());
        AssertAt(first, 60, 60);   // nothing saved yet: the designed place
        Put(first, 700, 300);
        Window again = desk.Reopen(first, MainWindow());
        AssertAt(again, 700, 300);
        AssertSize(again, 480, 580);
        again.Close();
        Assert.DoesNotContain("width", Saved, StringComparison.Ordinal);
    });

    [Fact]
    public void ASizeThePersonGaveItComesBackToo() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window first = desk.Open(MainWindow());
        (first.Width, first.Height) = (700, 640);
        Put(first, 400, 200);
        Window again = desk.Reopen(first, MainWindow());
        AssertAt(again, 400, 200);
        AssertSize(again, 700, 640);
        again.Close();
    });

    [Fact]
    public void OpenedAndClosedAgainAndAgainItNeverCreeps() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        (w.Width, w.Height) = (650, 610);
        Put(w, 333, 222);
        w.Close();
        string saved = Saved;
        for (int i = 0; i < 4; i++)
        {
            desk.StartAgain();
            w = desk.Open(MainWindow());
            if (i % 2 == 1) { w.WindowState = WindowState.Minimized; }   // saved from the place it had before
            w.Close();
            Assert.Equal(saved, Saved);
        }
    });

    [Fact]
    public void WhenItsScreenIsGoneItOpensAtItsDesignedPlaceAndSize() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window first = desk.Open(MainWindow());
        (first.Width, first.Height) = (700, 640);
        Put(first, 400, 200);
        desk.Gone = true;
        Window again = desk.Reopen(first, MainWindow());
        AssertAt(again, 60, 60);
        AssertSize(again, 480, 580);
        again.Close();
    });

    [Fact]
    public void APlaceWindowsFindsOnNoScreenIsNotUsed() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(_ => Big);
        using IDisposable places = Placement.UseFile(PlacesFile);   // Windows itself is asked: no real screen is out there
        Window first = MainWindow();
        first.ShowActivated = false;
        first.Show();
        Put(first, 400, 200);
        first.Close();
        Window again = MainWindow();
        again.ShowActivated = false;
        again.Show();
        AssertAt(again, 60, 60);
        again.Close();
    });

    [Theory]
    [InlineData(-200, 100, 0, 100)]
    [InlineData(1700, 100, 1920 - 480, 100)]
    [InlineData(300, 900, 300, 1040 - 580)]
    [InlineData(300, -100, 300, 0)]
    public void LeftPartlyOffTheScreenItReopensWhollyOnIt(double left, double top, double backLeft, double backTop) => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window first = desk.Open(MainWindow());
        Put(first, left, top);
        AssertAt(first, left, top);
        Window again = desk.Reopen(first, MainWindow());
        // the edge a person sees meets the screen's, on the side it was pulled in from; the other way it is where it was left
        Rect seen = SeenFrame.Of(again);
        Assert.Equal(Big.Left + backLeft, left < 0 ? seen.Left : left > 480 ? seen.Right - 480 : again.Left, 1.0);
        Assert.Equal(Big.Top + backTop, top < 0 ? seen.Top : top > 460 ? seen.Bottom - 580 : again.Top, 1.0);
        again.Close();
    });

    // the usable area of a screen with nothing at its sides, and with a taskbar at its left, top, right and bottom
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(60, 0, 0, 0)]
    [InlineData(0, 48, 0, 0)]
    [InlineData(0, 0, 60, 0)]
    [InlineData(0, 0, 0, 48)]
    public void AWindowWhoseSeenEdgesMeetTheUsableAreasReopensExactlyThere(double left, double top, double right,
        double bottom) => Sta.Run(() =>
    {
        Rect usable = new(new Point(Big.Left + left, Big.Top + top), new Point(Big.Right - right, Big.Bottom - bottom));
        using Desk desk = new(PlacesFile, usable);
        Window w = desk.Open(MainWindow());
        foreach ((bool atRight, bool atBottom) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            Rect seen = SeenFrame.Of(w);
            w.Left += atRight ? usable.Right - seen.Right : usable.Left - seen.Left;
            w.Top += atBottom ? usable.Bottom - seen.Bottom : usable.Top - seen.Top;
            Looks.Settle(w);
            Rect before = SeenFrame.Of(w);
            Assert.Equal(atRight ? usable.Right : usable.Left, atRight ? before.Right : before.Left, 1.0);
            Assert.Equal(atBottom ? usable.Bottom : usable.Top, atBottom ? before.Bottom : before.Top, 1.0);
            w = desk.Reopen(w, MainWindow());
            Assert.Equal(before, SeenFrame.Of(w));
        }
        w.Close();
    });

    // until the invisible borders were allowed for, a window pulled into view had its own rectangle against the area's edge:
    // a place saved then is still a good one
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1920 - 480, 0)]
    [InlineData(0, 1040 - 580)]
    [InlineData(1920 - 480, 1040 - 580)]
    public void APlaceSavedWithItsWholeRectangleInsideTheAreaDoesNotJump(double left, double top) => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        Put(w, left, top);
        for (int i = 0; i < 3; i++)
        {
            (double, double) before = (w.Left, w.Top);
            w = desk.Reopen(w, MainWindow());
            Assert.Equal(before, (w.Left, w.Top));
        }
        AssertAt(w, left, top);
        AssertSize(w, 480, 580);
        w.Close();
    });

    [Fact]
    public void OnASmallerScreenItIsCutToItAndTheSizeThePersonGaveItIsKeptForABiggerOne() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window first = desk.Open(MainWindow());
        (first.Width, first.Height) = (1200, 900);
        Put(first, 100, 60);
        desk.Area = new Rect(Big.Left, Big.Top, 1000, 700);
        Window small = desk.Reopen(first, MainWindow());
        Rect seen = SeenFrame.Of(small);
        Assert.True(seen.Left >= Big.Left - 1 && seen.Top >= Big.Top - 1 && seen.Right <= Big.Left + 1001 && seen.Bottom <= Big.Top + 701,
            $"{seen} is not inside the small screen");
        AssertSize(small, 1000, 700);
        desk.Area = Big;
        Window big = desk.Reopen(small, MainWindow());
        AssertSize(big, 1200, 900);
        big.Close();
    });

    [Fact]
    public void ADesignedSizeThatASmallScreenCutIsNotSavedAsThePersons() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        desk.Area = new Rect(Big.Left, Big.Top, 900, 450);
        Window first = desk.Open(MainWindow());
        AssertSize(first, 480, 450);
        first.Close();
        Assert.DoesNotContain("width", Saved, StringComparison.Ordinal);
    });

    [Fact]
    public void ASizeThatASmallScreenCutComesBackWhileTheWindowIsOpenWhenItsScreenIsBigger() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        (w.Width, w.Height) = (1200, 900);
        Put(w, 100, 60);
        desk.Area = new Rect(Big.Left, Big.Top, 1000, 700);
        ScreenFollower.Of(w).Refit(force: false);
        Looks.Settle(w);
        AssertSize(w, 1000, 700);
        desk.Area = Big;
        ScreenFollower.Of(w).Refit(force: false);
        Looks.Settle(w);
        AssertSize(w, 1200, 900);
        w.Close();
    });

    [Fact]
    public void MadeOnAScreenTooSmallForItAndReopenedOnABiggerOneItHasItsDesignedSize() => Sta.Run(() =>
    {
        // the main screen, where WPF makes every window, is too short for the design; the window was left on the big second one
        Rect small = new(Big.Left - 3000, Big.Top, 900, 450);
        using (Desk desk = NewDesk())
        {
            Window first = desk.Open(MainWindow());
            Put(first, 700, 300);
            first.Close();
        }
        using IDisposable area = ScrollAccess.UseWorkArea(w => double.IsNaN(w.Left) || w.Left < Big.Left ? small : Big);
        double scale = 1;
        using IDisposable places = Placement.UseFile(PlacesFile, _ => new Placement.PixelRect(
            (int)Math.Round(Big.Left * scale), (int)Math.Round(Big.Top * scale), (int)Math.Round(Big.Right * scale),
            (int)Math.Round(Big.Bottom * scale)));
        Window again = MainWindow();
        (again.Left, again.Top) = (small.Left + 20, small.Top);
        again.ShowActivated = false;
        // its limits are the small screen's before it has a handle, as an app's main window's are
        ScreenFollower.Of(again).Refit(force: true);
        Assert.Equal(450, again.MaxHeight);
        scale = Scale();
        again.Show();
        Looks.Settle(again);
        AssertAt(again, 700, 300);
        AssertSize(again, 480, 580);
        again.Close();
        Assert.DoesNotContain("width", Saved, StringComparison.Ordinal);
    });

    private static double Scale()
    {
        Window probe = new()
        {
            Left = Big.Left,
            Top = Big.Top,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false,
            Width = 100,
            Height = 100
        };
        probe.Show();
        double scale = PresentationSource.FromVisual(probe)!.CompositionTarget.TransformToDevice.M11;
        probe.Close();
        return scale;
    }

    [Fact]
    public void ASizeGivenAtOneTextSizeIsRightAtAnother() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        double growth = TextScale.GrowthFor(1.5);
        Window first = desk.Open(MainWindow());
        (first.Width, first.Height) = (600, 620);
        Put(first, 100, 20);
        Window large;
        using (TextScale.Force(150))
        {
            large = desk.Reopen(first, MainWindow());
            AssertSize(large, 600 * growth, 620 * growth);
            large.Close();
        }
        desk.StartAgain();
        Window again = desk.Open(MainWindow());
        AssertSize(again, 600, 620);
        again.Close();
    });

    [NothingLeftOfMainScreenFact]
    public void AWindowsInvisibleBorderIsNotEnoughToBeOnAScreen() => Sta.Run(() =>
    {
        // the main screen's left edge, which is at 0
        Assert.Null(Placement.UsableAreaOf(new Placement.PixelRect(-480, 100, 8, 500)));
        Assert.NotNull(Placement.UsableAreaOf(new Placement.PixelRect(-400, 100, 80, 500)));
    });

    [Fact]
    public void AWindowOfAFixedSizeNeverTakesOne() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window first = desk.Open(MainWindow());
        (first.Width, first.Height) = (700, 640);
        Put(first, 400, 200);
        Window again = desk.Reopen(first, MainWindow(ResizeMode.NoResize));   // a later release made it one
        AssertAt(again, 400, 200);
        AssertSize(again, 480, 580);
        again.Close();
        Assert.DoesNotContain("width", Saved, StringComparison.Ordinal);
    });

    [Fact]
    public void ADialogCentredOnItsOwnerReopensWhereItWasLeftAndStaysAsTallAsItsContent() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window owner = desk.Open(MainWindow());
        Window first = desk.Open(Dialog(owner));
        double height = first.ActualHeight;
        Put(first, 900, 500);
        first.Close();
        Assert.DoesNotContain("width", Saved, StringComparison.Ordinal);
        desk.StartAgain();
        Window again = desk.Open(Dialog(owner));
        AssertAt(again, 900, 500);   // and not centred again by WPF
        AssertSize(again, 400, height);
        Assert.Equal(SizeToContent.Height, again.SizeToContent);
        again.SizeToContent = SizeToContent.Manual;   // the person sizes it, which has WPF stop fitting it to its content
        (again.Width, again.Height) = (620, 450);
        Looks.Settle(again);
        again.Close();
        desk.StartAgain();
        Window sized = desk.Open(Dialog(owner));
        AssertAt(sized, 900, 500);
        AssertSize(sized, 620, 450);
        sized.Close();
        owner.Close();
    });

    [Fact]
    public void EachWindowHasItsOwnPlaceAndOneLeftOpenIsSavedWhenItsOwnerCloses() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window owner = desk.Open(MainWindow());
        Window dialog = desk.Open(Dialog(owner));
        Put(dialog, 900, 500);
        Put(owner, 200, 100);
        owner.Close();   // takes the dialog with it
        desk.StartAgain();
        Window next = desk.Open(MainWindow());
        Window its = desk.Open(Dialog(next));
        AssertAt(next, 200, 100);
        AssertAt(its, 900, 500);
        its.Close();
        next.Close();
    });

    [TwoScreensFact]
    public void OnARealSecondScreenItReopensThereAtItsSizeWhateverTheMainScreensScale() => Sta.Run(() =>
    {
        // nothing made up: Windows' own screens and their own scales
        Rect work = TwoScreensFactAttribute.Second().Work;
        using IDisposable area = ScrollAccess.UseWorkArea(ScrollAccess.OnScreenWorkArea);
        (Point Place, Size Size) first = default;
        for (int i = 0; i < 3; i++)
        {
            using IDisposable places = Placement.UseFile(PlacesFile);
            Window w = MainWindow();
            (w.Left, w.Top) = (60, 60);   // designed for the main screen
            w.ShowActivated = false;
            w.Show();
            if (i == 0)
            {
                Assert.True(TwoScreensFactAttribute.PutAt(w, work.Left, work.Top + 70));
                Looks.Settle(w);
                (w.Width, w.Height) = (520, 480);
            }
            Looks.Settle(w);
            (Point, Size) now = (w.PointToScreen(new Point(0, 0)), new Size(w.ActualWidth, w.ActualHeight));
            if (i == 0) { first = now; }
            Assert.Equal(first, now);
            Assert.True(work.Contains(now.Item1), $"{now.Item1} is not on {work}");
            w.Close();
        }
    });

    [TwoScreensFact]
    public void LeftPastACornerOfARealSecondScreenItsSeenEdgesComeBackToThatCorner() => Sta.RunOnNewThread(() =>
    {
        TwoScreensFactAttribute.ScaleAsTheAppsDo();
        Rect work = TwoScreensFactAttribute.Second().Work;
        using IDisposable area = ScrollAccess.UseWorkArea(ScrollAccess.OnScreenWorkArea);
        using IDisposable places = Placement.UseFile(PlacesFile);
        Window w = Shown();
        foreach ((bool atRight, bool atBottom) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            // first well on that screen, for its scale
            Assert.True(TwoScreensFactAttribute.PutAt(w, work.Left + (work.Width / 2), work.Top + (work.Height / 4)));
            Looks.Settle(w);
            Rect whole = InPixels(w, new Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight));
            Assert.True(TwoScreensFactAttribute.PutAt(w, atRight ? work.Right - whole.Width + 90 : work.Left - 90,
                atBottom ? work.Bottom - whole.Height + 90 : work.Top - 90));
            for (int i = 0; i < 2; i++)   // from past the corner, and then from the place it came back to
            {
                w.Close();
                w = Shown();
                Rect seen = InPixels(w, SeenFrame.Of(w));
                Assert.Equal(atRight ? work.Right : work.Left, atRight ? seen.Right : seen.Left, 1.0);
                Assert.Equal(atBottom ? work.Bottom : work.Top, atBottom ? seen.Bottom : seen.Top, 1.0);
            }
        }
        w.Close();

        static Window Shown()
        {
            Window w = MainWindow();
            (w.Left, w.Top) = (60, 60);   // designed for the main screen
            w.ShowActivated = false;
            w.Show();
            Looks.Settle(w);
            return w;
        }

        static Rect InPixels(Window w, Rect rect)
        {
            double scale = PresentationSource.FromVisual(w)!.CompositionTarget.TransformToDevice.M11;
            rect.Scale(scale, scale);
            return rect;
        }
    });
}

/// <summary>A test that reads the main screen's left edge as the edge of all screens.
/// Skipped, with the reason, where a screen is left of the main one.</summary>
internal sealed class NothingLeftOfMainScreenFactAttribute : FactAttribute
{
    public NothingLeftOfMainScreenFactAttribute()
    {
        if (System.Windows.SystemParameters.VirtualScreenLeft < 0)
        {
            Skip = "needs nothing left of the main screen, and this PC has a screen there";
        }
    }
}
