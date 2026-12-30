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
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.Shell;
using Sgc.Shell.Design;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup;

/// <summary>What the window's buttons and links do, and what is opened as the person signed in.</summary>
public sealed partial class SetupApplication
{
    /// <summary>For the tests, on the window's thread.</summary>
    internal void PressLink(SetupLink link) => OpenPage(link);

    private void OnPressed(SetupButton button)
    {
        if (_second)
        {
            PressedInSecond(button);
            return;
        }
        switch (button)
        {
            case SetupButton.Go:
                SetupPicks? wanted = _window?.Picks;
                bool removeToo = _window?.RemovalPicked == true;
                Guarded(() => Begin(wanted, removeToo));   // Burn refusing the plan ends the run, never leaves it on Working
                break;
            case SetupButton.TryAgain:
                Guarded(TryAgain);
                break;
            case SetupButton.AskRemove:
                LookAgain();
                _job = SetupJob.Remove;
                _window?.OfferRemoval(WhatMayStay());
                _window?.Present(SetupScreens.For(SetupStep.Ready, _job, SetupRefusal.None, _facts.Words));
                break;
            case SetupButton.Cancel:
                CancelOrClose();
                break;
            // the window's process is elevated when the setup .exe ran as administrator
            case SetupButton.Open:
                OpenThenClose(ProgramFile, _facts.AppName);
                break;
            case SetupButton.OpenAppsList:
                OpenThenClose(AppsListPage, _facts.Words.SettingsName);
                break;
            case SetupButton.OpenWindowsUpdate:
                OpenThenClose(WindowsUpdates.SettingsPage, _facts.Words.SettingsName);
                break;
            default:
                CloseWindow();
                break;
        }
    }

    // the window stays, and shows the address when Windows would not open it
    private void OpenPage(SetupLink link)
    {
        if (_facts.PageOf(link) is not { Length: > 0 } page || _window is not { } window || _ui is not { } ui) { return; }
        window.PageOpening(true);
        _ = Task.Run(() =>
        {
            Sgc.Core.ShellStartResult result = Opened(page);
            _ = ui.BeginInvoke(() =>
            {
                if (_window is not { } w) { return; }
                w.PageOpening(false);
                w.PageAnswered(link, result.Outcome);
            });
        });
    }

    // Microsoft Learn, "Launch the Windows Settings app": the earlier install is removed there
    private const string AppsListPage = "ms-settings:appsfeatures";

    // A window that closed when nothing opened would leave the person waiting for nothing. stays: the page is one to read, such as why the
    // update failed
    private void OpenThenClose(string target, string name, bool stays = false)
    {
        if (_window is not { } window || _ui is not { } ui)
        {
            CloseWindow();
            return;
        }
        window.Waiting(true);
        _ = Task.Run(() =>
        {
            Sgc.Core.ShellStartResult result = Opened(target);
            _ = ui.BeginInvoke(() =>
            {
                if (_window is not { } w) { return; }   // closed while it waited
                if (stays)
                {
                    // with no answer in time it may still open
                    bool refused = result.Outcome is not (Sgc.Core.ShellStartOutcome.Started or Sgc.Core.ShellStartOutcome.TimedOut);
                    if (refused) { w.Present(SetupScreens.NotOpenedAgain(w.Screen, name, _facts.Words)); }
                    w.Waiting(false);
                    Fault?.Invoke("opened-again");
                    return;
                }
                if (result.Started)
                {
                    CloseWindow();
                    return;
                }
                w.Present(SetupScreens.NotOpened(w.Screen, name, result.Outcome == Sgc.Core.ShellStartOutcome.TimedOut, _facts.Words));
                w.Waiting(false);
                Fault?.Invoke("not-opened");
            });
        });
    }

    // never throws
    private Sgc.Core.ShellStartResult Opened(string target)
    {
        Sgc.Core.ShellStartResult result;
#pragma warning disable CA1031   // a stand-in that fails is a start that did not happen, never an exception on a thread nobody waits on
        try { result = OpenAsThePerson(target); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            result = new(Sgc.Core.ShellStartOutcome.Refused, $"did not start {target}: {e.GetType().Name}: {e.Message}");
        }
#pragma warning restore CA1031
        TryLog($"open as the person signed in: {result.Outcome}: {result.Detail}");
        return result;
    }
}
