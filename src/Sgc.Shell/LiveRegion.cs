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
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Sgc.Shell;

/// <summary>
/// Tells a screen reader that a line of text changed. WPF marks an element as a live region with
/// <c>AutomationProperties.LiveSetting</c> but never raises the change by itself when its text changes, so a person who cannot see
/// the window would not hear that something went wrong. Every sentence that appears or changes while the person is looking at
/// something else (a status, an error) is set through here.
/// </summary>
public static class LiveRegion
{
    /// <summary>For the tests: told each time a change is announced, on the thread that announces it.</summary>
    [ThreadStatic]
    private static Action<UIElement>? s_observer;

    /// <summary>Sets what a text block says and, when that is a change, tells a screen reader (the block should have a LiveSetting).</summary>
    /// <param name="block">The text block.</param>
    /// <param name="text">What it should say.</param>
    /// <param name="always">Announce even when the text is the same as before (an error that happens again).</param>
    public static void Say(TextBlock block, string text, bool always = false)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(text);
        bool changed = !string.Equals(block.Text, text, StringComparison.Ordinal);
        block.Text = text;
        if (changed || always) { Announce(block); }
    }

    /// <summary>The same for a read-only box, which a person can select and copy from.</summary>
    /// <param name="box">The box.</param>
    /// <param name="text">What it should say.</param>
    /// <param name="always">Announce even when the text is the same as before.</param>
    public static void Say(TextBox box, string text, bool always = false)
    {
        ArgumentNullException.ThrowIfNull(box);
        ArgumentNullException.ThrowIfNull(text);
        bool changed = !string.Equals(box.Text, text, StringComparison.Ordinal);
        box.Text = text;
        if (changed || always) { Announce(box); }
    }

    /// <summary>Raises the live-region change for an element, if a screen reader (or other automation client) is listening.</summary>
    /// <param name="element">The element whose text changed.</param>
    public static void Announce(UIElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        s_observer?.Invoke(element);
        if (!AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) { return; }
        UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Records what is announced on this thread until the returned object is disposed.</summary>
    internal static IDisposable Watch(List<UIElement> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        Action<UIElement>? before = s_observer;
        s_observer = into.Add;
        return new Undo(() => s_observer = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
