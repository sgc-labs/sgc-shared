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
using Sgc.Shell;
using static Sgc.Setup.Tests.SetupWindows;

namespace Sgc.Setup.Tests;

/// <summary>The setup window at large text and on small screens: its buttons stay in view and its page scrolls.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
[Trait("Tier", "Window")]
public sealed class SetupWindowSizeTests
{
    [Theory]
    [InlineData(SetupStep.Ready, SetupJob.Install)]
    [InlineData(SetupStep.Ready, SetupJob.Repair)]
    [InlineData(SetupStep.Working, SetupJob.Update)]
    [InlineData(SetupStep.Failed, SetupJob.Remove)]
    public void AtTheLargestTextTheFooterStaysInViewAndThePageScrolls(SetupStep step, SetupJob job) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            SetupWindow w = Shown(step, job, SetupRefusal.None);
            try
            {
                w.AMore.IsOpen = true;
                Looks.Settle(w);
                Size client = Looks.ClientSize(w);
                Rect primary = Box(w, w.APrimary);
                Assert.True(primary.Bottom <= client.Height + 0.5,
                    $"{step} {job} at 225%: the footer is out of the window ({primary}, client {client})");
                // the screen it is on: out of sight, the roomy one in either run
                Assert.True(w.ActualHeight <= (ScreenLimits.ScreenOf(w) ?? ScreenLimits.RoomyScreen).Height + 0.5,
                     $"{step} {job} at 225%: the window is taller than its screen");
                Assert.True(w.AScroll.ExtentHeight <= w.AScroll.ViewportHeight + 0.5
                    || w.AScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible,
                    $"{step} {job} at 225%: the page is longer than its room and cannot be scrolled");
            }
            finally
            {
                w.MayClose = true;
                w.Close();
            }
        }
    });

    [Fact]
    public void OnASmallScreenTheWindowKeepsToItThePageScrollsByKeyboardAndTheButtonsStayInView() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 330));   // a small screen at high scaling
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.AMore.IsOpen = true;
            Looks.Settle(w);
            Assert.True(w.ActualHeight <= 330.5, $"{w.ActualHeight} tall on a screen 330 tall");
            Assert.True(w.AScroll.ScrollableHeight > 0);
            Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);   // Tab reaches the page, then the arrow and Page keys scroll it
            Rect words = Box(w, w.AParagraphs), page = Box(w, w.AScroll);
            // the bar lies in the margin: nothing moves sideways, and the picture is the whole page's width
            Assert.Equal((28, 28), (words.Left - page.Left, page.Right - words.Right));
            Assert.Equal(page.Width, w.APicture.ActualWidth);
            Assert.True(Box(w, w.APrimary).Bottom <= Looks.ClientSize(w).Height + 0.5);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpeningAFoldLeavesThePageAtItsTop(bool options) => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 330));
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            if (options) { w.AOptions.IsOpen = true; }
            else { w.AMore.IsOpen = true; }
            Looks.Settle(w);
            Assert.Equal(0, w.AScroll.VerticalOffset);
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    [Fact]
    public void TheWheelOverAnyPartOfThePageScrollsIt() => Sta.Run(() =>
    {
        // small enough that the page scrolls
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 330));
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.AMore.IsOpen = true;
            Looks.Settle(w);
            Assert.True(w.AScroll.ScrollableHeight > 0);
            // the statement, a fact, the margin beside it and the Learn more:
            // what is under each point is what Windows gives the wheel to, and the page must move
            Point[] points = [Centre(w, w.AHero), Centre(w, w.AFacts), new(6, Centre(w, w.AFacts).Y), Centre(w, w.AMore)];
            foreach (Point at in points)
            {
                w.AScroll.ScrollToTop();
                Looks.Settle(w);
                if (w.InputHitTest(at) is not { } under)   // over words it is their run, not an element
                {
                    Assert.Fail($"nothing at {at} takes the mouse");
                    return;
                }
                under.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0,
                    -120) { RoutedEvent = UIElement.MouseWheelEvent });
                Looks.Settle(w);
                Assert.True(w.AScroll.VerticalOffset > 0, $"the wheel over {under.GetType().Name} at {at} did not scroll the page");
            }
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });

    // the middle of an element, in the window's coordinates, kept inside the part of the page that is in view
    private static Point Centre(SetupWindow w, FrameworkElement e)
    {
        Rect box = Box(w, e);
        Rect view = Box(w, w.AScroll);
        return new Point(box.Left + (box.Width / 2), Math.Clamp(box.Top + Math.Min(box.Height / 2, 10), view.Top + 1, view.Bottom - 1));
    }

    [Fact]
    public void AtTheBiggestTextInANarrowWindowTheFooterButtonsWrapAndNeverTouch() => Sta.Run(() =>
    {
        using IDisposable text = TextScale.Force(225);
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Repair, SetupRefusal.None);   // three buttons: remove, cancel, repair
        try
        {
            w.Width = 420;
            Looks.Settle(w);
            Assert.IsType<EdgeRow>(w.APrimary.Parent);
            Rect[] boxes = [.. new[] { w.ADanger, w.ASecondary, w.APrimary }.Where(b => b.IsVisible).Select(b => Box(w, b))];
            Assert.Equal(3, boxes.Length);
            Assert.True(boxes.Select(b => b.Top).Distinct().Count() > 1, "the buttons did not wrap in a narrow window");
            for (int i = 0; i < boxes.Length; i++)
            {
                for (int j = i + 1; j < boxes.Length; j++)
                {
                    Rect a = boxes[i], b = boxes[j];
                    double across = Math.Max(b.Left - a.Right, a.Left - b.Right), down = Math.Max(b.Top - a.Bottom, a.Top - b.Bottom);
                    Assert.True(across >= 7.5 || down >= 7.5, $"two footer buttons are closer than 8 px: {a} and {b}");
                }
            }
            Rect row = Box(w, (FrameworkElement)w.APrimary.Parent);
            Assert.True(boxes.All(b => b.Left >= row.Left - 0.5 && b.Right <= row.Right + 0.5), "a button runs off the footer");
            Assert.Equal(boxes.Max(b => b.Right), Box(w, w.APrimary).Right, 1);   // the primary one is still at the end
        }
        finally
        {
            w.MayClose = true;
            w.Close();
        }
    });
}
