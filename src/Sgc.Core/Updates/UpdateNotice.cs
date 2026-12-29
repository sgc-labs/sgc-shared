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
using System.Globalization;
using System.Runtime.InteropServices;

namespace Sgc.Core;

/// <summary>
/// An app's update of itself in words: what each step says, its links, and what a press does. A download and a setup start only from
/// <see cref="Press"/>. Used on one thread, the window's.
/// </summary>
public sealed class UpdateNotice : INotice, IDisposable
{
    /// <summary>
    /// For this long after the links change a press is not taken: the second half of a double-click on Update would land on Cancel, which
    /// takes its place. It is the double-click time set in Windows, and never under Windows' own, 500 ms (Microsoft Learn,
    /// SetDoubleClickTime).
    /// </summary>
    public static TimeSpan SettleTime => SettleFor(NativeMethods.GetDoubleClickTime());

    internal static TimeSpan SettleFor(uint doubleClick) => TimeSpan.FromMilliseconds(Math.Max(500, doubleClick));

    private const string PageDidNotOpen = "The download page did not open.";
    private const string OpensPage = "Opens the download page in your browser.";
    private readonly AppUpdate _update;
    private readonly Func<Task<bool>> _openPage;
    private readonly TimeProvider _clock;
    private long _settling;
    private bool _opening, _done;

    /// <summary>Starts following an update.</summary>
    /// <param name="update">The app's update of itself.</param>
    /// <param name="openPage">Opens the app's download page off this thread, since Windows can take ten seconds. False when it did not
    /// open.</param>
    public UpdateNotice(AppUpdate update, Func<Task<bool>> openPage)
        : this(update, openPage, TimeProvider.System)
    {
    }

    /// <summary>The same with the clock <see cref="SettleTime"/> is read from.</summary>
    internal UpdateNotice(AppUpdate update, Func<Task<bool>> openPage, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(openPage);
        ArgumentNullException.ThrowIfNull(clock);
        (_update, _openPage, _clock) = (update, openPage, clock);
        _settling = clock.GetTimestamp();   // not the time of day, which can be set back
        Words = Say(update);
        update.Changed += OnChanged;
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public NoticeWords? Words { get; private set; }

    /// <inheritdoc />
    public void Press(NoticeLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (_clock.GetElapsedTime(_settling) < SettleTime) { return; }
        if (link == Words?.First) { GoOn(); }
        else if (link == Words?.Second) { StepBack(); }
    }

    /// <summary>Stops following; the update goes on without it.</summary>
    public void Dispose()
    {
        _done = true;
        _update.Changed -= OnChanged;
    }

    /// <summary>A size as File Explorer and the download page show it: 1,048,576 bytes to the MB, never "0 MB".</summary>
    internal static string Megabytes(long bytes) => Math.Max(1, (bytes + (1 << 19)) >> 20).ToString(CultureInfo.InvariantCulture);

    private static NoticeWords? Say(AppUpdate update)
    {
        if (!update.Wanted) { return null; }
        string version = $"version {update.Version?.Text}", capital = $"Version {update.Version?.Text}";
        NoticeLink later = new("Later", version), again = new("Try again", version),
            page = new("Download page", version, OpensPage) { Outside = true };
        return update.Step switch
        {
            UpdateStep.Found => new($"{capital} is out ({Megabytes(update.Size)}\u00A0MB).",
                new("Update", version, "Downloads it, then opens setup."), later) { CanWait = true },
            UpdateStep.PageOnly => new($"{capital} is out.", page, later) { CanWait = true },
            UpdateStep.Downloading => new($"Downloading {version}…{Percent(update.Percent)}", null,
                new("Cancel", "the download")) { News = $"Downloading {version}…", Progress = update.Percent / 100.0 },
            UpdateStep.Ready => new($"{capital} is ready to install.", new("Install", version, "Opens setup."), later),
            UpdateStep.SetupStarting => new("Opening setup…"),
            UpdateStep.SetupOpen => new("The setup window is open."),
            UpdateStep.Stopped => new("The download stopped.", again, later),
            UpdateStep.FailedCheck => new("Update not installed. It failed a check.", again, later),
            UpdateStep.NoSpace => new("Not enough space on this PC.", again, later),
            UpdateStep.NotStarted => new("The update did not start.", page, later),
            _ => null,
        };
    }

    // nothing until some of it has come, so the first thing a screen reader hears has no number in it
    private static string Percent(int percent) => percent > 0 ? $" {percent.ToString(CultureInfo.InvariantCulture)}%" : string.Empty;

    private void OnChanged(object? sender, EventArgs e)
    {
        Put(Say(_update));
    }

    private void Put(NoticeWords? now)
    {
        NoticeWords? before = Words;
        if (now == before) { return; }
        if (now?.News != before?.News || now?.First != before?.First || now?.Second != before?.Second)
        {
            _settling = _clock.GetTimestamp();
        }
        Words = now;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async void GoOn()
    {
        try
        {
            switch (_update.Step)
            {
                case UpdateStep.NotStarted or UpdateStep.PageOnly:
                    await OpenPageAsync();
                    break;
                case UpdateStep.Ready:
                    await _update.InstallAsync();
                    break;
                default:
                    await _update.UpdateAsync();
                    break;
            }
        }
        catch (OperationCanceledException) { }   // the app is closing
        // the update tells its own failures; one in a listener must not end the app
        catch (Exception e) when (e is not OutOfMemoryException) { Trace.TraceWarning("The update's notice: " + e.GetType().Name); }
    }

    private async Task OpenPageAsync()
    {
        if (_opening) { return; }
        _opening = true;
        NoticeWords? now = Say(_update);
        bool opened;
        try { opened = await _openPage(); }
        catch (Exception e) when (e is not OutOfMemoryException) { opened = false; }
        finally { _opening = false; }
        if (_done || Say(_update) != now) { return; }   // it says something newer by now
        if (!opened)
        {
            int again = Words is { Text: PageDidNotOpen } before ? before.Again + 1 : 0;
            now = now is null ? null : now with { Text = PageDidNotOpen, News = PageDidNotOpen, Again = again };
        }
        Put(now);
    }

    private void StepBack()
    {
        if (_update.Step == UpdateStep.Downloading) { _update.Cancel(); }
        else { _update.Later(); }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetDoubleClickTime();
    }
}
