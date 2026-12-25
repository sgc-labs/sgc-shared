// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Sgc.Setup.Tests;

/// <summary>The setup window can be activated again before Windows' permission prompt closes. No prompt is opened here.</summary>
[Trait("Tier", "Window")]
public sealed class WindowsQuestionTests
{
    private readonly List<string> _said = [];
    private readonly List<bool> _away = [];

    [Fact]
    public void BehindTheQuestionsDesktopTheWindowIsEnabledAndNothingListensOnceItsOwnIsBack() => WithADisabledWindow(window =>
    {
        bool onShow = true;
        WindowsQuestion question = new(window, _away.Add, _said.Add, () => onShow);
        question.Look();
        Assert.False(IsWindowEnabled(window));   // a prompt on this desktop: a press could reach the window
        Assert.True(question.Listens);
        onShow = false;
        question.Look();
        Assert.True(IsWindowEnabled(window));
        Assert.Equal([true], _away);
        onShow = true;
        question.Look();
        Assert.False(question.Listens);
        Assert.Equal([true, false], _away);
        Assert.Single(_said);
    });

    [Fact]
    public void APromptThatIsThereAlreadyIsSeenAtOnce() => WithADisabledWindow(window =>
    {
        WindowsQuestion question = new(window, _away.Add, _said.Add, () => false);
        Assert.True(IsWindowEnabled(window));
        question.End();   // the answer came before the switch back
        Assert.False(question.Listens);
        Assert.Equal([true, false], _away);
    });

    [Fact]
    public void ItActsOnlyOnceForOnePrompt() => WithADisabledWindow(window =>
    {
        WindowsQuestion question = new(window, _away.Add, _said.Add, () => false);
        _ = EnableWindow(window, false);
        question.Look();
        Assert.False(IsWindowEnabled(window));
        question.End();
    });

    [Fact]
    public void AfterTheAnswerAnotherDesktopChangesNothing() => WithADisabledWindow(window =>
    {
        bool onShow = true;
        WindowsQuestion question = new(window, _away.Add, _said.Add, () => onShow);
        question.End();
        onShow = false;   // Ctrl+Alt+Del, or the lock screen
        question.Look();
        Assert.False(question.Listens);
        Assert.False(IsWindowEnabled(window));
        Assert.Empty(_away);
        Assert.Empty(_said);
    });

    private static void WithADisabledWindow(Action<IntPtr> test) => Sta.Run(() =>
    {
        using HwndSource source = new(new HwndSourceParameters("Sample") { WindowStyle = 0 });   // never shown
        _ = EnableWindow(source.Handle, false);
        test(source.Handle);
    });

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnableWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool on);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr window);
}
