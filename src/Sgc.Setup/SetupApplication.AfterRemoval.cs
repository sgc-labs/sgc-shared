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
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Sgc.Core;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup;

/// <summary>After a removal with an administrator's rights: a second setup, as the person, for what is theirs.</summary>
public sealed partial class SetupApplication
{
    private volatile bool _second;   // this run is the second setup
    private volatile bool _secondWanted, _secondUp;   // the removal should have a second setup; it has started
    private volatile bool _leavesFiles;   // the removal ended well, and nobody was asked about files that may be there
    private IDisposable? _removedSign;   // held until this program ends

    /// <summary>Starts the setup file as the person signed in. A test's stand-in.</summary>
    internal Func<string, ShellStartResult> StartSecond { get; set; } =
        file => UnelevatedShell.ThroughDesktop(file, SecondSetup.Switch, Environment.SystemDirectory);

    /// <summary>The setup file Windows keeps for the removal, by the bundle's provider key. A test's stand-in.</summary>
    internal Func<string, string?> RegisteredFile { get; set; } = SecondSetup.Registered;

    /// <summary>Whether this process has more than the person's own rights. A test's stand-in.</summary>
    internal Func<bool> MoreThanThePerson { get; set; } = VelopackLeftovers.IsMoreThanThePerson;

    /// <summary>How long the second setup waits for the removal to end well. A test's stand-in.</summary>
    internal TimeSpan WaitForTheRemoval { get; set; } = SecondSetup.EndLimit;

    private static readonly TimeSpan SeenLimit = TimeSpan.FromSeconds(2);   // for a sign that is looked for every 50 ms

    private string ProviderKey => engine.GetVariableString("WixBundleProviderKey");

    private static bool Until(Func<bool> itIs, TimeSpan limit)
    {
        Stopwatch passed = Stopwatch.StartNew();
        return SecondSetup.Until(itIs, limit, () => passed.Elapsed, () => Thread.Sleep(50));
    }

    /// <inheritdoc />
    protected override void OnUnregisterBegin(UnregisterBeginEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        base.OnUnregisterBegin(args);
        bool entryGoes = args.RegistrationType == RegistrationType.None;
#pragma warning disable CA1031   // whatever goes wrong here: the removal itself goes on
        try { AskForTheSecond(entryGoes); }
        catch (Exception e) when (e is not OutOfMemoryException) { TryLog("the setup could not be started again: " + e); }
#pragma warning restore CA1031
    }

    private void AskForTheSecond(bool entryGoes)
    {
        RemovalRun run = new()
        {
            EntryGoes = entryGoes,
            Job = _job,
            WithQuestions = !_quiet && !_passive && !_noScreens && !_withoutWindow,
            ForAnUpdate = _command?.Relation is RelationType.Upgrade,
            Administrator = MoreThanThePerson(),
            OtherVersion = _older || _newer,
            System = SecondSetup.IsSystem(),
        };
        if (!SecondSetup.IsWanted(run)) { return; }
        _secondWanted = true;
        string key = ProviderKey;
        string? file = SecondSetup.KeptFile(RegisteredFile(key), engine.GetVariableString("WixBundleSourceProcessPath"),
            SecondSetup.PackageCache);
        if (file is null)
        {
            TryLog("not started again as the person: this run is not from the file Windows keeps");
            return;
        }
        ShellStartResult start = StartSecond(file);
        SetupSigns signs = new(key);
        // it reads itself from the file as it starts, and the engine takes the file away next
        _secondUp = start.Started && Until(() => signs.Sees(SetupSign.Up), SecondSetup.StartLimit);
        TryLog($"started again as the person: {start.Outcome}, up {_secondUp}");
    }

    /// <summary>Whether the second setup's window is on the screen, so that this one may go. Not when it had nothing to ask.</summary>
    private bool SecondTookOver()
    {
        _leavesFiles = _secondWanted;
        if (!_secondUp) { return false; }
        SetupSigns signs = new(ProviderKey);
        _removedSign = signs.Give(SetupSign.Removed);
        bool shown = false, nothing = false;
        _ = Until(() => (shown = signs.Sees(SetupSign.OnScreen)) || (nothing = signs.Sees(SetupSign.NothingToAsk))
            || !signs.Sees(SetupSign.Up), SecondSetup.StartLimit);
        TryLog($"the second setup's window is on the screen: {shown}; it has nothing to ask: {nothing}");
        _leavesFiles = !shown && !nothing;
        if (!shown) { _removedSign?.Dispose(); }   // this window stays, so no second one comes up any more
        return shown;
    }

    /// <summary>The last page of a removal that left the person's files without a question.</summary>
    private SetupScreen WithWhatStays(SetupScreen last, bool restart)
    {
        if (last is not { Step: SetupStep.Done, Job: SetupJob.Remove } || _facts.Removal?.Afterwards is not { } words) { return last; }
        // nobody is asked before the restart, whose own words keep their place
        if (restart && _secondWanted) { return last with { Page = last.Page with { Facts = [.. last.Page.Facts, words.NotAsked] } }; }
        return _leavesFiles ? last with { Page = last.Page with { Line = words.NotAsked } } : last;
    }

    // Nothing is looked for or changed on the PC but the person's own files
    private void RunSecond()
    {
        _exit = 0;
        _job = SetupJob.Remove;
        if (_quiet || _passive)
        {
            Log("the second setup: started without a window, so it ends");
            return;
        }
        string key = ProviderKey;
        SetupSigns signs = new(key);
        using IDisposable? up = signs.Give(SetupSign.Up);
        if (!Until(() => signs.Sees(SetupSign.Removed) && RegisteredFile(key) is null, WaitForTheRemoval))
        {
            Log("the second setup: the removal did not end well, so it ends");
            return;
        }
        // after the wait: the removal is told at once that this one is up, and later that it has gone without asking
        if (MoreThanThePerson())
        {
            Log("the second setup: not with the person's own rights, so it ends");
            return;
        }
        if (_facts.EarlierVelopackAppId is { } velopackId) { _ = VelopackLeftovers.RemoveForThisPerson(velopackId, TryLog); }
        if (_facts.WindowPlacesApp is { } places) { RemovePlaces(places, TryLog); }
        if (_facts.AfterRemoval is { } after) { _ = AfterRemoval(after, goes: false); }
        bool? some = _facts.Removal?.Afterwards is null ? false : SomeAreLeft();
        if (some is null) { return; }
        if (some == false)
        {
            Log("the second setup: nothing to ask");
            using IDisposable? nothing = signs.Give(SetupSign.NothingToAsk);
            _ = Until(() => !signs.Sees(SetupSign.Removed), SeenLimit);
            return;
        }
        if (!signs.Sees(SetupSign.Removed))
        {
            Log("the second setup: the removal's window waited no longer, so it ends");
            return;
        }
        _secondSigns = signs;
        Thread ui = new(GuardedWindowThread) { Name = "Setup window", IsBackground = false };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        _uiReady.Task.Wait();
        if (_window is null) { CloseWindow(); }   // it could not be made: everything is kept
        ui.Join();
        _deletion?.Wait();   // the window can go before the work has ended
        _onScreen?.Dispose();
    }

    private SetupSigns? _secondSigns;
    private IDisposable? _onScreen;
    private Task? _deletion;

    // on the window's thread, before it is shown
    private void PresentQuestion(SetupWindow window)
    {
        window.Present(SetupScreens.AskAfterwards(_facts.Removal!.Afterwards!));
        // Windows gives a program about 5 seconds to answer that the person signs out
        Application.Current.SessionEnding += (_, _) => _ = _deletion?.Wait(TimeSpan.FromSeconds(4));
        window.ContentRendered += (_, _) =>
        {
            _onScreen ??= _secondSigns?.Give(SetupSign.OnScreen);
            _ = ComeForward(window);
            Fault?.Invoke("asked");
        };
    }

    // null when the app could not look: that proves nothing
    private bool? SomeAreLeft()
    {
#pragma warning disable CA1031   // whatever the app's look does wrong
        try { return _facts.Removal?.KeptLine() is not null; }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryLog("could not look for what is left of the person's files: " + e);
            return null;
        }
#pragma warning restore CA1031
    }

    private void PressedInSecond(SetupButton button)
    {
        if (_deletion is { IsCompleted: false }) { return; }
        if (button is not (SetupButton.Delete or SetupButton.TryAgain) || _facts.AfterRemoval is not { } after || _ui is not { } ui)
        {
            CloseWindow();
            return;
        }
        if (_window is { } window)
        {
            window.Waiting(true);
            window.MayClose = false;   // until the page says what became of them
        }
        _deletion = Task.Run(() =>
        {
            bool worked = AfterRemoval(after, goes: true);
            _ = ui.BeginInvoke(() =>
            {
                bool left = !worked || SomeAreLeft() != false;
                TryLog($"the person had their files deleted; some are left: {left}");
                _window?.Waiting(false);
                _window?.Present(SetupScreens.Afterwards(_facts.Removal!.Afterwards!, left));
                Fault?.Invoke("answered");
            });
        });
    }
}
