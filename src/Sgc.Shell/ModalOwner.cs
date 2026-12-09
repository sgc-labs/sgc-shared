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
/// What a window under a question (or under a window that is shown over it and waited for) does while it is up (issue sgc-labs/Chappaai#311). Windows disables the owner of a dialog, but UI Automation (a screen reader, a
/// voice control) still reports the owner's buttons as enabled and presses them: Settings' Cancel pressed under its own question closed Settings, the question was left without a window under it, and the
/// main window then never opened Settings again. So the owner's content is switched off in WPF too, for as long as the question is up: nothing in it is enabled, so nothing can be invoked, and a screen reader
/// is told so. The window can also be asked whether it is under a question (<see cref="IsHeld"/>), so that it does not close beneath it. It is not only the owner: Windows switches off every window of a
/// program under a dialog, so every window that is open under the question is held with it (issue sgc-labs/Chappaai#325).
/// </summary>
public static class ModalOwner
{
    private sealed class State
    {
        internal int Holds;
        internal bool WasEnabled;
        internal object? Local = DependencyProperty.UnsetValue;   // what the content's own IsEnabled was set to before it was switched off (nothing, usually)
        internal IInputElement? Focus;
        internal bool RestoreFocus;   // a hold was taken from this window itself, not only because it is open under another
    }

    private static readonly ConditionalWeakTable<Window, State> Held = new();

    /// <summary>Whether a question, or a window waited for, is up over <paramref name="window"/> now.</summary>
    /// <param name="window">The window.</param>
    public static bool IsHeld(Window? window) => window is not null && Held.TryGetValue(window, out State? state) && state.Holds > 0;

    /// <summary>
    /// Switches the content of <paramref name="owner"/>, and of every other window of the app that is open under the same question, off until the returned object is disposed, which puts all of it back as it
    /// was (and the keyboard where it was in the owner, when that is still somewhere it can be). Windows disables every window of a program under a dialog, not only its owner, and a screen reader reaches all of them:
    /// with Settings open and About shown over the main window, Settings' Cancel would otherwise close Settings under About. So the windows held are the owner's whole family (the window at the top of its
    /// owners, every window shown under that one, and any other visible window of the application), not only the owner. The window about to be shown is not visible yet, so it is never held.
    /// Nothing happens for no owner. Holds nest, each window counting its own: a window comes back when the last hold on it is disposed, in whatever order they are. If putting one window back fails (a handler
    /// of its own throws), every other is still put back before the first failure is passed on; if a hold fails part-way, the ones already taken are undone.
    /// </summary>
    /// <param name="owner">The window under the question, or null.</param>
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

    /// <summary>The owner, every visible window under the window at the top of its owners (the main window, usually), and any other visible window of the application.</summary>
    private static List<Window> Family(Window owner)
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
            Everything.DisposeAll([release], quietly: true);   // a handler of the window's own threw: what was done is undone, and the count with it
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
                // exactly what it was: no value of its own again when it had none (it may have been off only because the window above it was), else the one it had
                if (ReferenceEquals(local, DependencyProperty.UnsetValue)) { content.ClearValue(UIElement.IsEnabledProperty); } else { content.SetValue(UIElement.IsEnabledProperty, local); }
            }
            finally
            {
                // The keyboard goes back only in the window the question was asked from: a control's Focus() brings its window forward, so doing it for the others would make the main window (and a
                // screen reader) take the front for a moment on every close. Another window keeps its own focus in itself, and gets the keyboard when it is next brought forward.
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

        /// <summary>Gives every hold back, each one tried whatever became of the others; then the first failure is passed on (or dropped, when <paramref name="quietly"/>).</summary>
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
