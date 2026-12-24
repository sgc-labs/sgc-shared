// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// A window reopens where the person last left it (<see cref="Placement"/>). The screens are made-up areas far from any real one, so no
/// window is seen and the answer does not depend on the PC the test runs on;
/// each test keeps its places in a file of its own under the temp folder, never the person's.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class PlacementTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sgc-placement-" + Guid.NewGuid().ToString("N"));

    private string PlacesFile => Path.Combine(_folder, "windows.json");

    /// <summary>The file once every place taken so far is written: the writes run on a background thread.</summary>
    private string Saved => Finished() ? File.ReadAllText(PlacesFile) : throw new TimeoutException("the places were not written");

    private bool IsSaved => Finished() && File.Exists(PlacesFile);

    private static bool Finished() => Placement.FinishSaving();

    public void Dispose()
    {
        if (Directory.Exists(_folder)) { Directory.Delete(_folder, recursive: true); }
    }

    /// <summary>One made-up screen, for the window's limits (in its units) and for the
    /// lookup of a saved place (in device pixels).</summary>
    private sealed class Desk : IDisposable
    {
        private readonly string _path;
        private readonly IDisposable _area;
        private IDisposable _places;
        private double _scale = double.NaN;

        internal Desk(string path, Rect area)
        {
            _path = path;
            Area = area;
            _area = ScrollAccess.UseWorkArea(_ => Area);
            _places = Placement.UseFile(path, On);
        }

        internal Rect Area { get; set; }

        internal bool Gone { get; set; }

        private Placement.PixelRect? On(Placement.PixelRect place)
        {
            if (Gone) { return null; }
            Placement.PixelRect all = new((int)Math.Round(Area.Left * _scale), (int)Math.Round(Area.Top * _scale),
                (int)Math.Round(Area.Right * _scale), (int)Math.Round(Area.Bottom * _scale));
            bool touches = place.Left < all.Right && place.Right > all.Left && place.Top < all.Bottom && place.Bottom > all.Top;
            return touches ? all : null;
        }

        /// <summary>Shows a window as the app does.</summary>
        internal Window Open(Window window)
        {
            window.SourceInitialized += (_, _) => _scale = PresentationSource.FromVisual(window)!.CompositionTarget.TransformToDevice.M11;
            window.ShowActivated = false;
            window.Show();
            Looks.Settle(window);
            return window;
        }

        /// <summary>The app is started again: the places are read from the file.</summary>
        internal void StartAgain()
        {
            _places.Dispose();
            _places = Placement.UseFile(_path, On);
        }

        /// <summary>Closes a window, starts the app again and shows the next.</summary>
        internal Window Reopen(Window old, Window next)
        {
            old.Close();
            StartAgain();
            return Open(next);
        }

        public void Dispose()
        {
            _places.Dispose();
            _area.Dispose();
        }
    }

    private static readonly Rect Big = new(-10000, -10000, 1920, 1040);

    private Desk NewDesk() => new(PlacesFile, Big);

    /// <summary>A window like the main one, designed to open 60 in from the screen's top left.</summary>
    private static Window MainWindow(ResizeMode mode = ResizeMode.CanResize)
    {
        Window w = new()
        {
            Content = new Grid(),
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            ResizeMode = mode,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 60,
            Top = Big.Top + 60,
        };
        TextScale.SetGrows(w, true);
        Placement.SetRemembers(w, "main");
        return w;
    }

    private static void Put(Window w, double left, double top)
    {
        (w.Left, w.Top) = (Big.Left + left, Big.Top + top);
        Looks.Settle(w);
    }

    private static void AssertAt(Window w, double left, double top)
    {
        Assert.Equal(Big.Left + left, w.Left, 1.0);
        Assert.Equal(Big.Top + top, w.Top, 1.0);
    }

    private static void AssertSize(Window w, double width, double height)
    {
        Assert.Equal(width, w.ActualWidth, 1.0);
        Assert.Equal(height, w.ActualHeight, 1.0);
    }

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

    [HiddenDesktopFact]
    public void LeftMaximisedItReopensMaximisedAndGoesBackToTheSizeItHadBefore() => Sta.Run(() =>
    {
        // the main screen itself, on a desktop nobody sees: Windows brings the place a maximised window goes back to onto a real screen,
        // so a made-up one far away cannot show this
        Rect work = SystemParameters.WorkArea;
        using IDisposable area = ScrollAccess.UseWorkArea(_ => work);
        for (int i = 0; i < 3; i++)
        {
            using IDisposable places = Placement.UseFile(PlacesFile);
            Window w = MainWindow();
            (w.Left, w.Top) = (work.Left + 10, work.Top + 10);
            w.ShowActivated = false;
            w.Show();
            Looks.Settle(w);
            if (i == 0)
            {
                (w.Left, w.Top, w.Width, w.Height) = (work.Left + 60, work.Top + 40, 500, 400);
                Looks.Settle(w);
            }
            else
            {
                Assert.Equal(WindowState.Maximized, w.WindowState);
                w.WindowState = WindowState.Normal;
                Looks.Settle(w);
                Assert.Equal(work.Left + 60, w.Left, 1.0);
                Assert.Equal(work.Top + 40, w.Top, 1.0);
                AssertSize(w, 500, 400);
            }
            w.WindowState = WindowState.Maximized;
            Looks.Settle(w);
            w.Close();
        }
    });

    /// <summary>Shows a window on the main screen of the desktop nobody sees, at 100% text unless told otherwise.</summary>
    private static Window OnTheHiddenDesktop(Window w, Rect work)
    {
        (w.Left, w.Top) = (work.Left + 10, work.Top + 10);
        w.ShowActivated = false;
        w.Show();
        Looks.Settle(w);
        return w;
    }

    /// <summary>Maximises as the person does, with the window's own button:
    /// WPF hears that one differently from its WindowState being set.</summary>
    private static void MaximiseByHand(Window w)
    {
        const int SysCommand = 0x0112, Maximise = 0xF030;
        _ = SendMessage(new System.Windows.Interop.WindowInteropHelper(w).Handle, SysCommand, Maximise, 0);
        Looks.Settle(w);
        Assert.Equal(WindowState.Maximized, w.WindowState);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [HiddenDesktopFact]
    public void TheWholeScreensSizeIsNeverTakenAsThePersonsWhenTheTextSizeChangesWhileItIsMaximised() => Sta.Run(() =>
    {
        Rect work = SystemParameters.WorkArea;
        using IDisposable area = ScrollAccess.UseWorkArea(_ => work);
        using (Placement.UseFile(PlacesFile))
        {
            Window first = OnTheHiddenDesktop(MainWindow(), work);
            (first.Width, first.Height) = (500, 400);
            Looks.Settle(first);
            first.WindowState = WindowState.Maximized;
            Looks.Settle(first);
            first.Close();
        }
        using IDisposable places = Placement.UseFile(PlacesFile);
        Window again = OnTheHiddenDesktop(MainWindow(), work);
        Assert.Equal(WindowState.Maximized, again.WindowState);
        using (TextScale.Force(125)) { Looks.Settle(again); }
        Looks.Settle(again);
        Assert.Equal(WindowState.Maximized, again.WindowState);
        again.WindowState = WindowState.Normal;
        Looks.Settle(again);
        AssertSize(again, 500, 400);
        MaximiseByHand(again);
        using (TextScale.Force(125)) { Looks.Settle(again); }
        Looks.Settle(again);
        again.WindowState = WindowState.Normal;
        Looks.Settle(again);
        AssertSize(again, 500, 400);
        again.Close();
        Assert.Contains("500", Saved, StringComparison.Ordinal);
    });

    [HiddenDesktopFact]
    public void ADialogAsTallAsItsContentStaysThatAfterItWasMaximised() => Sta.Run(() =>
    {
        Rect work = SystemParameters.WorkArea;
        using IDisposable area = ScrollAccess.UseWorkArea(_ => work);
        Window owner = OnTheHiddenDesktop(new Window { Width = 300, Height = 200, WindowStartupLocation = WindowStartupLocation.Manual },
            work);
        double height;
        using (Placement.UseFile(PlacesFile))
        {
            Window first = OnTheHiddenDesktop(Dialog(owner), work);
            height = first.ActualHeight;
            MaximiseByHand(first);
            first.WindowState = WindowState.Normal;
            Looks.Settle(first);
            AssertSize(first, 400, height);
            ((Border)first.Content).Height = 340;
            Looks.Settle(first);
            AssertSize(first, 400, height + 40);   // its content decides again
            MaximiseByHand(first);
            first.Close();
            Assert.DoesNotContain("width", Saved, StringComparison.Ordinal);
        }
        using IDisposable places = Placement.UseFile(PlacesFile);
        Window again = OnTheHiddenDesktop(Dialog(owner), work);
        Assert.Equal(WindowState.Maximized, again.WindowState);
        again.WindowState = WindowState.Normal;
        Looks.Settle(again);
        AssertSize(again, 400, height);
        again.Close();
        Assert.DoesNotContain("width", Saved, StringComparison.Ordinal);
        owner.Close();
    });

    [HiddenDesktopFact]
    public void MinimisedFromItsMaximumItReopensMaximised() => Sta.Run(() =>
    {
        Rect work = SystemParameters.WorkArea;
        using IDisposable area = ScrollAccess.UseWorkArea(_ => work);
        using (Placement.UseFile(PlacesFile))
        {
            Window first = OnTheHiddenDesktop(MainWindow(), work);
            MaximiseByHand(first);
            first.WindowState = WindowState.Minimized;
            Looks.Settle(first);
            first.Close();
        }
        using IDisposable places = Placement.UseFile(PlacesFile);
        Window again = OnTheHiddenDesktop(MainWindow(), work);
        Assert.Equal(WindowState.Maximized, again.WindowState);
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
    public void LeftMinimisedItReopensInSight() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window first = desk.Open(MainWindow());
        Put(first, 400, 200);
        first.WindowState = WindowState.Minimized;
        Window again = desk.Reopen(first, MainWindow());
        Assert.Equal(WindowState.Normal, again.WindowState);
        AssertAt(again, 400, 200);
        again.Close();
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

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":\"1\",\"windows\":{}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":7}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":{\"left\":1}}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":{\"left\":1e99,\"top\":0,\"right\":9,\"bottom\":9,\"maximized\":false}}}")]
    [InlineData("{\"version\":1,\"windows\":{\"main\":{\"left\":-14000,\"top\":-14000,\"right\":-14000,"
        + "\"bottom\":-14000,\"maximized\":false}}}")]
    [InlineData("{\"version\":2,\"windows\":{\"main\":{\"left\":-9500,\"top\":-9500,\"right\":-9000,"
        + "\"bottom\":-9000,\"maximized\":false}}}")]
    public void AFileThatIsDamagedOrOfAnotherVersionIsAsNoneAndTheNextCloseReplacesIt(string content) => Sta.Run(() =>
    {
        _ = Directory.CreateDirectory(_folder);
        File.WriteAllText(PlacesFile, content);
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        AssertAt(w, 60, 60);
        Put(w, 400, 200);
        Window again = desk.Reopen(w, MainWindow());
        AssertAt(again, 400, 200);
        again.Close();
        Assert.True(Finished());
        Assert.False(File.Exists(WindowPlacesFile.Unfinished(PlacesFile)));
    });

    [Fact]
    public void AFileThatCannotBeWrittenIsNoMatterToTheWindow() => Sta.Run(() =>
    {
        _ = Directory.CreateDirectory(PlacesFile);   // a folder stands where the file would
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        Put(w, 400, 200);
        bool quit = false;
        w.Closing += (_, e) =>
        {
            if (quit) { return; }
            e.Cancel = true;   // to the tray
            w.Hide();
        };
        w.Close();
        Assert.True(Finished());
        Assert.True(Directory.Exists(PlacesFile));
        Directory.Delete(PlacesFile);
        quit = true;
        w.Close();   // where it was: the place that was not written is written now
        Assert.Contains("main", Saved, StringComparison.Ordinal);
    });

    /// <summary>A dialog like Settings: as tall as its content and centred on its owner.</summary>
    private static Window Dialog(Window owner)
    {
        Window w = new()
        {
            Owner = owner,
            Content = new Border { Height = 300 },
            Width = 400,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.CanResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        TextScale.SetGrows(w, true);
        Placement.SetRemembers(w, "settings");
        return w;
    }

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

    [Fact]
    public void ACloseThatOnlyHidesTheWindowSavesItsPlaceToo() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        bool quit = false;
        w.Closing += (_, e) =>
        {
            if (quit) { return; }
            e.Cancel = true;   // to the tray
            w.Hide();
        };
        Put(w, 400, 200);
        w.Close();
        Assert.True(IsSaved);
        string saved = Saved;
        quit = true;
        w.Close();   // and the app's end, with the window hidden, leaves that place as it is
        Assert.Equal(saved, Saved);
    });

    [Fact]
    public void OnceTheAppsSetupAskedItToCloseNoWindowSavesItsPlace() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        Window w = desk.Open(MainWindow());
        Window settings = desk.Open(new Window
        {
            Content = new Grid(),
            Width = 300,
            Height = 200,
            Owner = w,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 100,
            Top = Big.Top + 100
        });
        Placement.SetRemembers(settings, "settings");
        Put(w, 400, 200);
        Placement.StopSaving();
        w.Close();   // with the window it owns
        Assert.False(IsSaved);   // setup may be removing the app: nothing written behind it
        desk.StartAgain();
        Assert.True(Placement.Saves);   // the next run saves again
    });

    [Fact]
    public void AWindowThatWasNeverShownSavesNothing() => Sta.Run(() =>
    {
        using Desk desk = NewDesk();
        MainWindow().Close();
        Assert.False(IsSaved);
    });

    private static Placement.Place PlaceAt(int left) => new(new Placement.PixelRect(left, 100, left + 480, 680), null, Maximized: false);

    /// <summary>A store whose writes say when they start, wait for <paramref name="go"/> and are recorded, with the thread each ran
    /// on.</summary>
    private Placement.PlaceStore HeldStore(ManualResetEventSlim started, ManualResetEventSlim go,
        List<(string Text, int Thread)> writes) => new(PlacesFile, (path, text) =>
    {
        started.Set();
        Assert.True(go.Wait(TimeSpan.FromSeconds(30)));
        lock (writes) { writes.Add((System.Text.Encoding.UTF8.GetString(text), Environment.CurrentManagedThreadId)); }
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, text);
    });

    [Fact]
    public void APlaceIsWrittenOffTheWindowsThreadAndAHideDoesNotWaitForTheDisk() => Sta.Run(() =>
    {
        using ManualResetEventSlim started = new(false), go = new(false);
        List<(string Text, int Thread)> writes = [];
        Placement.PlaceStore store = HeldStore(started, go, writes);
        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        store.Keep("main", PlaceAt(400));   // the disk is held: a write on this thread would not return
        took.Stop();
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(5), $"keeping a place took {took.Elapsed}");
        Assert.False(File.Exists(PlacesFile));
        go.Set();
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        (string text, int thread) = Assert.Single(writes);
        Assert.NotEqual(Environment.CurrentManagedThreadId, thread);
        Assert.Contains("400", text, StringComparison.Ordinal);
        Assert.Equal(PlaceAt(400), new Placement.PlaceStore(PlacesFile).Find("main"));
    });

    [Fact]
    public void TwoQuickHidesLeaveTheNewerPlace() => Sta.Run(() =>
    {
        using ManualResetEventSlim started = new(false), go = new(false);
        List<(string Text, int Thread)> writes = [];
        Placement.PlaceStore store = HeldStore(started, go, writes);
        store.Keep("main", PlaceAt(100));
        Assert.True(started.Wait(TimeSpan.FromSeconds(30)));   // its write is under way, and held
        store.Keep("main", PlaceAt(200));   // waits behind it
        store.Keep("main", PlaceAt(300));   // takes that one's turn
        go.Set();
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        Assert.Equal(PlaceAt(300), new Placement.PlaceStore(PlacesFile).Find("main"));
        Assert.Equal(2, writes.Count);   // the middle one is never written
        Assert.Contains("\"left\": 100", writes[0].Text, StringComparison.Ordinal);
        Assert.Contains("\"left\": 300", writes[1].Text, StringComparison.Ordinal);
    });

    [Fact]
    public void OnceStoppedAPlaceStillWaitingIsNotWritten() => Sta.Run(() =>
    {
        using ManualResetEventSlim started = new(false), go = new(false);
        List<(string Text, int Thread)> writes = [];
        Placement.PlaceStore store = HeldStore(started, go, writes);
        store.Keep("main", PlaceAt(100));
        Assert.True(started.Wait(TimeSpan.FromSeconds(30)));
        store.Keep("main", PlaceAt(200));   // still waiting when setup asks the app to close
        _ = Task.Run(() =>
        {
            Thread.Sleep(200);
            go.Set();
        });
        store.Stop(TimeSpan.FromSeconds(30));   // waits for the write under way
        store.Keep("main", PlaceAt(300));
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        (string text, _) = Assert.Single(writes);   // the one that was under way
        Assert.Contains("\"left\": 100", text, StringComparison.Ordinal);
    });

    [Fact]
    public void AWriteThatFailsIsTriedAgainAtTheNextKeepOfTheSamePlace() => Sta.Run(() =>
    {
        bool fail = true;
        int tries = 0;
        Placement.PlaceStore store = new(PlacesFile, (path, text) =>
        {
            tries++;
            if (fail) { throw new IOException("the disk is full"); }
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, text);
        });
        store.Keep("main", PlaceAt(400));
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        fail = false;
        store.Keep("main", PlaceAt(400));
        Assert.True(store.Finish(TimeSpan.FromSeconds(30)));
        Assert.Equal(2, tries);
        Assert.Equal(PlaceAt(400), new Placement.PlaceStore(PlacesFile).Find("main"));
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
