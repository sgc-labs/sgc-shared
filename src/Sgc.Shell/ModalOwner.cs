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
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Input;

namespace Sgc.Shell;

/// <summary>
/// Switches off the WPF content of every open app window while a question (or another window shown over it and waited for) is up. Windows
/// disables those windows, but UI Automation (screen readers, voice control) still reports their buttons as enabled and can press them,
/// e.g. Settings' Cancel under its own question. A window can check <see cref="IsHeld"/> so it does not close beneath a question.
/// </summary>
public static class ModalOwner
{
    private sealed class State
    {
        internal int Holds;
        internal bool WasEnabled;
        // what the content's own IsEnabled was set to before it was switched off (nothing, usually)
        internal object? Local = DependencyProperty.UnsetValue;
        internal IInputElement? Focus;
        internal bool RestoreFocus;   // a hold was taken from this window itself, not only because it is open under another
    }

    private static readonly ConditionalWeakTable<Window, State> Held = new();

    /// <summary>Whether a question, or a window waited for, is up over <paramref name="window"/> now.</summary>
    /// <param name="window">The window.</param>
    public static bool IsHeld(Window? window) => window is not null && Held.TryGetValue(window, out State? state) && state.Holds > 0;

    /// <summary>
    /// Switches off the content of <paramref name="owner"/> and every other visible app window until the result is disposed, then puts it
    /// back, with keyboard focus back in the owner where it still can be. The window about to be shown is not visible yet, so it is never
    /// held. A null owner does nothing. Holds nest per window: a window comes back when its last hold is disposed, in any order. If putting
    /// one window back throws, the others are still put back before the first error is rethrown; if a hold fails part-way, the windows
    /// already held are released.
    /// </summary>
    public static IDisposable Hold(Window? owner)
    {
        if (owner is null) { return Nothing.Instance; }
        owner.VerifyAccess();   // the application's windows are only read from their own thread
        List<Release> holds = [];
        try
        {
            foreach (Window window in Family(owner))
            {
                if (HoldOne(window, isOwner: window == owner) is { } release) { holds.Add(release); }
            }
        }
        catch
        {
            Everything.DisposeAll(holds, quietly: true);   // what was taken is given back; it is the failure to take that is told
            throw;
        }
        return new Everything(holds);
    }

    /// <summary>
    /// Puts a window that is about to show over its owner, or in the middle of the screen when that is not on show (it is in the tray).
    /// Once the window has a handle it is too late: WPF has chosen the place by then.
    /// </summary>
    internal static void StandOver(Window window, Window? owner)
    {
        if (owner is { IsVisible: true }) { window.Owner = owner; }
#if NET
        SecondWindow.Place(window, owner);
#else
        else { window.WindowStartupLocation = WindowStartupLocation.CenterScreen; }
#endif
    }

    /// <summary>
    /// The owner, every visible window under the window at the top of its owners (the main window, usually), and any other visible window
    /// of the application.
    /// </summary>
    internal static List<Window> Family(Window owner)
    {
        Window top = owner;
        while (top.Owner is { } above) { top = above; }
        List<Window> family = [owner];
        void Add(Window window)
        {
            if (window.IsVisible && !family.Contains(window)) { family.Add(window); }
        }
        void AddWithOwned(Window window)
        {
            Add(window);
            foreach (Window owned in window.OwnedWindows) { AddWithOwned(owned); }
        }
        AddWithOwned(top);
        if (Application.Current is { } app)
        {
            foreach (Window window in app.Windows) { Add(window); }   // a window that belongs to no one is switched off under a dialog too
        }
        return family;
    }

    private static Release? HoldOne(Window window, bool isOwner)
    {
        if (window.Content is not UIElement content) { return null; }
        State state = Held.GetOrCreateValue(window);
        bool first = state.Holds++ == 0;
        if (first)
        {
            state.WasEnabled = content.IsEnabled;
            state.Local = content.ReadLocalValue(UIElement.IsEnabledProperty);
            state.Focus = FocusManager.GetFocusedElement(window);   // a disabled control loses the keyboard; it is given back after
        }
        state.RestoreFocus |= isOwner;
        Release release = new(window, content, state);
        if (!first) { return release; }
        try { content.IsEnabled = false; }
        catch
        {
            // a handler of the window's own threw: what was done is undone, and the count with it
            Everything.DisposeAll([release], quietly: true);
            throw;
        }
        return release;
    }

    private sealed class Release(Window window, UIElement content, State state) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) { return; }
            _done = true;
            if (--state.Holds > 0) { return; }   // counted down first: whatever happens next, the window is no longer held
            IInputElement? focus = state.Focus;
            bool restore = state.RestoreFocus && state.WasEnabled;
            object? local = state.Local;
            state.Focus = null;
            state.Local = DependencyProperty.UnsetValue;
            state.RestoreFocus = false;
            try
            {
                // cleared when it had no value of its own: it may have been off only because the window above it was
                if (ReferenceEquals(local, DependencyProperty.UnsetValue))
                {
                    content.ClearValue(UIElement.IsEnabledProperty);
                }
                else { content.SetValue(UIElement.IsEnabledProperty, local); }
            }
            finally
            {
                // Only the window the question came from gets the keyboard back: Focus() brings its window forward, which would flash the
                // main window to the front on every close.
                if (restore && focus is UIElement { IsVisible: true, IsEnabled: true } element && window.IsVisible)
                {
                    if (window.IsActive) { _ = element.Focus(); } else { FocusManager.SetFocusedElement(window, element); }
                }
            }
        }
    }

    /// <summary>Everything one <see cref="Hold"/> switched off, put back together (the last held is the first given back).</summary>
    private sealed class Everything(List<Release> releases) : IDisposable
    {
        public void Dispose() => DisposeAll(releases, quietly: false);

        /// <summary>
        /// Gives every hold back, each one tried whatever became of the others; then the first failure is passed on (or dropped, when
        /// <paramref name="quietly"/>).
        /// </summary>
        internal static void DisposeAll(List<Release> releases, bool quietly)
        {
            ExceptionDispatchInfo? first = null;
            for (int i = releases.Count - 1; i >= 0; i--)
            {
#pragma warning disable CA1031 // every release is attempted, and the first failure is passed on after the last
                try { releases[i].Dispose(); }
                catch (Exception e) { first ??= ExceptionDispatchInfo.Capture(e); }
#pragma warning restore CA1031
            }
            if (!quietly) { first?.Throw(); }
        }
    }

    private sealed class Nothing : IDisposable
    {
        internal static readonly Nothing Instance = new();

        public void Dispose()
        {
        }
    }
}
