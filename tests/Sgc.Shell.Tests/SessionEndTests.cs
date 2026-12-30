// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>Windows asks whether the session may end, and a cancelled shutdown leaves the app running.</summary>
[Trait("Tier", "Window")]
public sealed class SessionEndTests
{
    private const int Question = 0x0011, Ending = 0x0016;   // WM_QUERYENDSESSION, WM_ENDSESSION

    /// <summary>WPF gives Windows a 0 once Cancel is set, which would stop the shutdown: the answer has to be there before.</summary>
    [Fact]
    public void WindowsHearsYesAlthoughWpfIsToldToStay() => Sta.Run(() =>
    {
        int saved = 0;
        bool stays = false;
        using SessionEnd session = new(() => saved++, () => Assert.Fail("the session goes on"));
        using HwndSource asked = new(new HwndSourceParameters("asked", 0, 0));
        asked.AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message == Question) { (stays, handled) = (session.Asked(), true); }
            return 0;
        });
        nint window = asked.Handle, answer = 0;
        Task<nint> sent = Task.Run(() => SendMessageTimeoutW(window, Question, 0, 0, 0, 30_000, out answer));
        Assert.True(Sta.Until(() => sent.IsCompleted));
        Assert.NotEqual(0, sent.Result);
        Assert.Equal((1, true, 1), ((int)answer, stays, saved));
    });

    [Fact]
    public void WithNoQuestionWpfGoesOnAsItDoes() => Sta.Run(() =>
    {
        int saved = 0;
        using SessionEnd session = new(() => saved++, static () => { });
        Assert.False(session.Asked());
        Assert.Equal(1, saved);
    });

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 0)]   // cancelled
    public void TheAppEndsOnlyWithTheSession(int ends, int expected) => Sta.Run(() =>
    {
        int ended = 0;
        SessionEnd? session = null;
        session = new SessionEnd(static () => { }, () =>
        {
            ended++;
            session!.Dispose();   // as an app that ends does
        });
        List<nint> windows = [];
        _ = EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            windows.Add(window);
            return true;
        }, 0);
        // Windows tells every window at the top level
        foreach (nint window in windows) { _ = SendMessageTimeoutW(window, Ending, ends, 0, 0, 30_000, out _); }
        Assert.Equal(expected, ended);
        session.Dispose();
    });

    private delegate bool EachWindow(nint window, nint value);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumThreadWindows(uint thread, EachWindow each, nint value);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SendMessageTimeoutW(nint window, int message, nint w, nint l, uint flags, uint milliseconds, out nint result);
}
