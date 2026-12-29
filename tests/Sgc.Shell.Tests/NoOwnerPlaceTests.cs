// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Sgc.Core;

namespace Sgc.Shell.Tests;

/// <summary>A question, a notice or a run with no window of the app behind it stands in the middle of the screen.</summary>
[Trait("Tier", "Window")]
public sealed class NoOwnerPlaceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AQuestionAndANoticeStandInTheMiddle(bool notice) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Vector? off = null;
        // the question waits for an answer, so it is looked at from inside its own wait
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            ConfirmWindow asked = PresentationSource.CurrentSources.OfType<HwndSource>()
                .Where(source => source.Dispatcher == Dispatcher.CurrentDispatcher).Select(source => source.RootVisual)
                .OfType<ConfirmWindow>().Single();
            off = OffTheMiddle(asked);
            asked.Close();
        });
        if (notice) { ConfirmWindow.Tell("Sample App", null, "It was not opened."); }
        else { _ = ConfirmWindow.Ask("Sample App", null, new ConfirmCopy("Sure?", "It is.", string.Empty, "Yes", "No")); }
        AssertInTheMiddle(off);
    });

    [Fact]
    public void ARunsWindowStandsInTheMiddle() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Func<string?, ProgressWindow> real = ElevatedFlow.MakeWindow;
        ProgressWindow? made = null;
        Vector? off = null;
        try
        {
            ElevatedFlow.MakeWindow = name => made = real(name);
            Task<ElevatedOutcome> flow = ElevatedFlow.RunAsync(null, async (_, _) =>
            {
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                off = OffTheMiddle(made!);
                return new ElevatedOutcome(new ElevatedResult(true, null, false), Declined: false);
            }, CancellationToken.None, "Sample App");
            Assert.True(Sta.Until(() => flow.IsCompleted));
        }
        finally
        {
            ElevatedFlow.MakeWindow = real;
            made?.Close();
        }
        AssertInTheMiddle(off);
    });

    private static Vector OffTheMiddle(Window window)
    {
        Rect screen = Assert.IsType<Rect>(ScrollAccess.OnScreenWorkArea(window));
        Rect seen = SeenFrame.Of(window);
        return new Vector(seen.Left + (seen.Width / 2) - (screen.Left + (screen.Width / 2)),
            seen.Top + (seen.Height / 2) - (screen.Top + (screen.Height / 2)));
    }

    private static void AssertInTheMiddle(Vector? off)
    {
        Vector by = Assert.IsType<Vector>(off);
        Assert.True(Math.Abs(by.X) <= 1.5 && Math.Abs(by.Y) <= 1.5, $"it stands {by.X:0.#} and {by.Y:0.#} off the middle");
    }
}
