// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Sgc.Shell.Tests.FollowedWindows;

namespace Sgc.Shell.Tests;

/// <summary><see cref="ScreenFollower"/> and a maximised window: it fills the screen it is on.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class ScreenFollowerMaximisedTests
{
    /// <summary>The window's page reaches every edge of its inside, to the pixel.</summary>
    private static void AssertFilled(Window w, Border page, string when)
    {
        _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(300));   // Windows' messages, and what they posted
        w.UpdateLayout();
        Assert.True(NativeMethods.GetClientRect(HandleOf(w), out Client inside));
        Point corner = page.PointToScreen(new Point(page.ActualWidth, page.ActualHeight)), start = page.PointToScreen(new Point(0, 0));
        string seen =
            $"{when}: page {corner - start}, inside {inside.Right} x {inside.Bottom}, at {VisualTreeHelper.GetDpi(w).DpiScaleX:P0}";
        Assert.True(inside.Right > 0
            && Math.Abs(inside.Right - (corner.X - start.X)) <= 1.01
            && Math.Abs(inside.Bottom - (corner.Y - start.Y)) <= 1.01, seen);
    }

    [HiddenDesktopFact]
    public void AMaximisedWindowIsFilledToItsEdgesOnEveryScreenAndHeldToItsScreenAgainAfterwards() => Sta.Run(() =>
    {
        foreach (bool second in (bool[])(new TwoScreensFactAttribute().Skip is null ? [false, true] : [false]))
        {
            string on = second ? "second screen" : "main screen";
            (Window w, Border page) = Resizable();
            w.Show();
            try
            {
                if (second)
                {
                    Rect work = TwoScreensFactAttribute.Second().Work;
                    Assert.True(TwoScreensFactAttribute.PutAt(w, work.X + 100, work.Y + 100));
                }
                AssertFilled(w, page, $"{on}, opened");
                Size before = new(w.ActualWidth, w.ActualHeight);
                w.WindowState = WindowState.Maximized;
                AssertFilled(w, page, $"{on}, maximised");
                w.WindowState = WindowState.Minimized;
                w.WindowState = WindowState.Maximized;
                AssertFilled(w, page, $"{on}, minimised and back");
                w.WindowState = WindowState.Normal;
                AssertFilled(w, page, $"{on}, restored");
                Assert.Equal(before, new Size(w.ActualWidth, w.ActualHeight));
                Rect area = ScrollAccess.WorkAreaOf(w);
                Assert.Equal((area.Width, area.Height), (w.MaxWidth, w.MaxHeight));
            }
            finally { w.Close(); }
        }
    });

    [HiddenDesktopFact]
    public void AWindowThatOpensMaximisedIsFilledToo() => Sta.Run(() =>
    {
        (Window w, Border page) = Resizable(WindowState.Maximized);   // as one that was maximised when it was last closed
        w.ShowActivated = true;   // WPF opens no maximised window without it
        w.Show();
        try
        {
            AssertFilled(w, page, "opened maximised");
            using (TextScale.Force(225)) { AssertFilled(w, page, "text at 225%"); }
        }
        finally { w.Close(); }
    });

    [HiddenDesktopFact(RealScreen = true)]
    public void AMaximisedWindowIsAsLargeAsWindowsMakesOne() => Sta.Run(() =>
    {
        // beside a window that nothing holds; also with the whole screen as the usable area,
        // as where the taskbar hides itself (Windows' own area stays the PC's)
        Rect screen = new(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        (Point Start, Point Foot) plain = Maximised(held: false);
        Assert.Equal(plain, Maximised(held: true));
        using (ScrollAccess.UseWorkArea(_ => screen)) { Assert.Equal(plain, Maximised(held: true)); }

        static (Point Start, Point Foot) Maximised(bool held)
        {
            (Window w, Border page) = Resizable(held: held);
            w.Show();
            try
            {
                w.WindowState = WindowState.Maximized;
                AssertFilled(w, page, held ? "held, maximised" : "not held, maximised");
                return (page.PointToScreen(new Point(0, 0)), page.PointToScreen(new Point(page.ActualWidth, page.ActualHeight)));
            }
            finally { w.Close(); }
        }
    });

    [Fact]
    public void AMaximumTheWindowWasDesignedWithIsNeverRaisedByABiggerScreen() => Sta.Run(() =>
    {
        using IDisposable area = ScrollAccess.UseWorkArea(ScreenOf);
        Window w = Designed(Big.Left, Big.Top, maxHeight: 500);
        ScrollAccess.FitToScreen(w);
        w.Show();
        Assert.Equal(500, w.MaxHeight);
        w.Left = Small.Left;
        w.UpdateLayout();
        Assert.Equal(500, w.MaxHeight);   // the small screen is 582 tall
        w.MaxHeight = 400;   // and one the window's own code sets later is its own from then on
        w.Left = Big.Left;
        w.UpdateLayout();
        Assert.Equal(400, w.MaxHeight);
        w.MaxHeight = 700;   // more than the small screen has: the screen holds it, once it is on it
        w.Left = Small.Left;
        w.UpdateLayout();
        Assert.Equal(Small.Height, w.MaxHeight, 3);
        w.Close();
    });
}
