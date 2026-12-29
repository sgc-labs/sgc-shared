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
/// Switches off the content of every open app window while a question is up over one. Windows disables those windows, but UI Automation
/// (screen readers, voice control) still reports their buttons as enabled and can press them.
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
    public static bool IsHeld(Window? window) => window is not null && Held.TryGetValue(window, out State? state) && state.Holds > 0;

    /// <summary>
    /// Switches off every visible app window until disposed, then puts them back, with the keyboard back in <paramref name="owner"/>. Call
    /// it before the new window is shown, or that one is switched off too. Holds nest per window and end in any order. If one window cannot
    /// be put back the others still are, and the first error is rethrown.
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

    /// <summary>Over its owner, or in the middle of the screen when that is in the tray. Too late once the window has a handle.</summary>
    internal static void StandOver(Window window, Window? owner)
    {
        if (owner is { IsVisible: true }) { window.Owner = owner; }
#if NET
        SecondWindow.Place(window, owner);
#else
        else { window.WindowStartupLocation = WindowStartupLocation.CenterScreen; }
#endif
    }

    /// <summary>The owner first, then every other visible window of the app.</summary>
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
            // a handler of the window's own threw: undone, and the count with it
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
                // Only the window the question came from: Focus() brings its window forward and would flash the main window.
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

        /// <summary>Tries every hold, then passes on the first failure unless <paramref name="quietly"/>.</summary>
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
