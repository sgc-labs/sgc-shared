// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell.Tests;

/// <summary>
/// The windows the lines are drawn in (<see cref="EdgeLines"/>): they take nothing from the window in hand, and none stays behind.
/// </summary>
[Trait("Tier", "Window")]
public sealed partial class WindowSnapWindowTests
{
    /// <summary>Every line's window on this thread, one that is fading out too.</summary>
    private static HwndSource[] LineWindows() =>
        [.. PresentationSource.CurrentSources.OfType<HwndSource>().Where(s => s.CheckAccess() && !s.IsDisposed && s.RootVisual is Border)];

    private static void AssertNoneStays()
    {
        DateTime end = DateTime.UtcNow.AddSeconds(5);
        while (LineWindows().Length > 0 && DateTime.UtcNow < end) { Pump(20); }
        Assert.Empty(LineWindows());
    }

    private static void Pump(int milliseconds)
    {
        DispatcherFrame frame = new();
        DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>What Windows tells a window that has come onto a screen of another scale: the scale, and a place it suggests.</summary>
    private static void ChangeScale(HwndSource source, int dpi, PixelRect suggested)
    {
        const int DpiChanged = 0x02E0;
        _ = NativeMethods.SendMessageW(source.Handle, DpiChanged, dpi | (dpi << 16), ref suggested);
    }

    /// <summary>Shows the lines of a window near another, and has each told of a screen of another scale and then of its own.</summary>
    private static void OntoAnotherScaleAndBack(Desk desk, Window dragged, Action<HwndSource> afterEach)
    {
        PixelRect at = Frame(desk.Open(Area.Left + 600, Area.Top + 300));
        Drag(dragged, at.Right + 6, at.Top + 5, inHand: () =>
        {
            Tell(dragged, Moving);
            _ = Assert.Single(LineWindows());
            foreach (HwndSource line in LineWindows())
            {
                Assert.True(NativeMethods.GetWindowRect(line.Handle, out PixelRect before));
                int now = (int)Math.Round(96 * line.CompositionTarget!.TransformToDevice.M11);
                foreach (int dpi in (int[])[now * 2, now])
                {
                    ChangeScale(line, dpi, new PixelRect(before.Left + 3, before.Top + 3, before.Left + 60, before.Top + 90));
                    Pump(20);
                    Assert.True(NativeMethods.GetWindowRect(line.Handle, out PixelRect after));
                    Assert.Equal(before, after);
                    afterEach(line);
                }
            }
        });
        AssertNoneStays();
    }

    [Fact]
    public void ALineKeepsItsPlaceOnAScreenOfAnotherScaleAndLetsClicksThrough() => Sta.Run(() =>
    {
        const int Wanted = 0x80000 | 0x20 | 0x8000000 | 0x80;   // layered, clicks go through it, never active, not in the taskbar
        using Desk desk = new();
        OntoAnotherScaleAndBack(desk, desk.Open(Area.Left + 1800, Area.Top + 900, 425, 429),
            line => Assert.Equal(Wanted, LineNative.GetWindowLongW(line.Handle, -20) & Wanted));
    });

    [HiddenDesktopFact]
    public void ALineLeavesTheFocusWhereItIsAlsoOnAScreenOfAnotherScale() => Sta.Run(() =>
    {
        Assert.True(HiddenDesktop.IsHere, "windows are made active only on the hidden desktop");
        using Desk desk = new();
        TextBox box = new();
        Window dragged = desk.Open(Area.Left + 1800, Area.Top + 900, 425, 429, window: new Window { Content = box });
        _ = LineNative.SetActiveWindow(HandleOf(dragged));
        _ = box.Focus();
        (IntPtr active, IntPtr focus) = (LineNative.GetActiveWindow(), LineNative.GetFocus());
        Assert.Equal(HandleOf(dragged), active);
        int lost = 0;
        dragged.Deactivated += (_, _) => lost++;
        OntoAnotherScaleAndBack(desk, dragged, _ => AssertKept());
        AssertKept();

        void AssertKept() => Assert.Equal((active, focus, 0), (LineNative.GetActiveWindow(), LineNative.GetFocus(), lost));
    });

    /// <summary>In Windows' own move loop, which moves the PC's pointer: Enter, Esc, and Alt pressed on the way.</summary>
    [HiddenDesktopFact(MovesPointer = true)]
    public void InWindowsOwnMoveTheLinesComeAndNoneStaysHoweverItEnds() => Sta.Run(() =>
    {
        const int LeftArrow = 0x25, Return = 0x0D, Escape = 0x1B;
        Assert.True(HiddenDesktop.IsHere, "a real move loop runs only on the hidden desktop");
        using IDisposable fades = MotionPreference.Force(still: false);
        using Desk desk = new(realScreen: true);
        Rect work = SystemParameters.WorkArea;
        Window window = desk.Open(300, 300);
        double scale = PresentationSource.FromVisual(window)!.CompositionTarget!.TransformToDevice.M11;
        foreach (int ending in (int[])[Return, Escape, AltKey])
        {
            PutFrame(window, (int)Math.Round((work.Left + WindowSnap.Reach + 4) * scale), 300);
            List<int> seen = [];
            DispatcherTimer look = new() { Interval = TimeSpan.FromMilliseconds(50) };
            look.Tick += (_, _) => seen.Add(WindowSnap.LinesOf(window).Count());
            look.Start();
            MoveLoop(window, ending == AltKey ? [LeftArrow, AltKey, WithAlt + LeftArrow, WithAlt + Return] : [LeftArrow, ending]);
            look.Stop();
            Assert.Contains(1, seen);
            if (ending == AltKey) { Assert.Equal(0, seen[^1]); }   // gone before the window was let go of
            AssertNoneStays();
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoLineStaysWhenTheWindowClosesOrHidesInTheMiddleOfAMove(bool hides) => Sta.Run(() =>
    {
        using Desk desk = new();
        Window window = desk.Open(Area.Left + 600, Area.Top + 300);
        Tell(window, EnterSizeMove);
        PutFrame(window, Area.Left + 6, Area.Top + 300);
        Tell(window, Moving);
        _ = Assert.Single(LineWindows());
        if (!hides) { window.Close(); }
        else
        {
            window.Hide();
            Assert.Empty(LineWindows());
            Tell(window, Moving);
        }
        Assert.Empty(LineWindows());
    });

    /// <summary>Every look at every side of the screen, far and near. Set SGC_LOOKS_DIR to look at the pictures.</summary>
    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void EverySideHasItsLightAndIsDrawnForTheGallery(BrandMode mode) => Sta.Run(() =>
    {
        string? dir = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } d ? d : null;
        using IDisposable look = BrandTheme.Force(mode);
        Color page = mode == BrandMode.Light ? Colors.White : mode == BrandMode.Dark ? Color.FromRgb(0x10, 0x15, 0x22) : Colors.Black;
        foreach (WindowSnap.Side side in Enum.GetValues<WindowSnap.Side>())
        {
            foreach (int away in (int[])[18, 10, 3])
            {
                using Desk desk = new();
                Window window = desk.Open(Area.Left + 600, Area.Top + 300, 300, 240, ResizeMode.CanMinimize,
                    window: Demo("In your hand", $"{side}, {away} away", mode));
                double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
                PixelRect frame = Frame(window);
                int gap = (int)(away * scale), wide = frame.Right - frame.Left, high = frame.Bottom - frame.Top;
                (int left, int top) = side switch
                {
                    WindowSnap.Side.Left => (Area.Left + gap, frame.Top),
                    WindowSnap.Side.Right => (Area.Right - gap - wide, frame.Top),
                    WindowSnap.Side.Top => (frame.Left, Area.Top + gap),
                    _ => (frame.Left, Area.Bottom - gap - high),
                };
                Drag(window, left, top, inHand: () =>
                {
                    Tell(window, Moving);
                    Assert.NotEmpty(LineWindows());
                    if (dir is null) { return; }
                    PngBitmapEncoder png = new();
                    png.Frames.Add(BitmapFrame.Create(Together([window], scale, page)));
                    using FileStream file = File.Create(Path.Join(dir, $"light-{side}-{away}-{mode}.png".ToLowerInvariant()));
                    png.Save(file);
                });
            }
        }
    });

    private static class LineNative
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr SetActiveWindow(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern IntPtr GetFocus();

        [DllImport("user32.dll", ExactSpelling = true)]
        internal static extern int GetWindowLongW(IntPtr window, int index);
    }
}
