// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;

namespace Sgc.Shell.Tests;

/// <summary>A window left maximised or minimised (<see cref="Placement"/>): it reopens in sight, and its size before that is
/// kept.</summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
[Trait("Tier", "Window")]
public sealed class PlacementMaximisedTests : PlacementTestBase
{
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
}
