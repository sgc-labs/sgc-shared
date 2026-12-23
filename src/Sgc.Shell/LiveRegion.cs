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
using System.Windows.Threading;

namespace Sgc.Shell;

/// <summary>
/// Announces text changes to a screen reader. WPF's <c>AutomationProperties.LiveSetting</c> marks a live region
/// but never raises the change itself, so a person who cannot see the window would miss it.
/// Set every status or error text that changes while the person looks elsewhere through here.
/// </summary>
public static class LiveRegion
{
    /// <summary>For the tests: told each time a change is announced, on the thread that announces it.</summary>
    [ThreadStatic]
    private static Action<UIElement>? s_observer;

    /// <summary>Sets a text block's text and announces it if it changed. The block should have a LiveSetting.</summary>
    /// <param name="always">Announce even if the text is unchanged, such as a repeated error.</param>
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

    /// <summary>
    /// Waits for a screen reader to be listening to a window that has just opened, then runs <paramref name="then"/> once. A new program has no listener for its
    /// first moments, so what it announces as it opens is lost; and a screen reader drops what it is saying when a new window comes to the front, so the first look is
    /// after <see cref="OpeningStep"/>. Gives up after <see cref="OpeningLimit"/>, and at once when the element is no longer on show.
    /// </summary>
    /// <param name="element">What will be announced.</param>
    /// <param name="then">Told whether somebody listens. False: nobody does, or the element is gone, so there is nothing to announce.</param>
    internal static void WhenOpened(UIElement element, Action<bool> then)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(then);
        int left = (int)(OpeningLimit.Ticks / OpeningStep.Ticks);
        DispatcherTimer timer = new(DispatcherPriority.Background, element.Dispatcher) { Interval = OpeningStep };
        timer.Tick += (_, _) =>
        {
            bool heard = s_observer is not null || AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged);
            if (element.IsVisible && !heard && --left > 0) { return; }
            timer.Stop();
            then(heard && element.IsVisible);
        };
        timer.Start();
    }

    /// <summary>How often <see cref="WhenOpened"/> looks for a listener, and how long it waits before the first look.</summary>
    internal static readonly TimeSpan OpeningStep = TimeSpan.FromMilliseconds(500);

    /// <summary>How long <see cref="WhenOpened"/> waits for a listener. Later than this, an opening is no longer news.</summary>
    internal static readonly TimeSpan OpeningLimit = TimeSpan.FromSeconds(10);

    /// <summary>Records what is announced on this thread until the returned object is disposed.</summary>
    internal static IDisposable Watch(List<UIElement> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        return Watch(into.Add);
    }

    /// <summary>Tells of each announcement on this thread, as it is made, until the returned object is disposed.</summary>
    internal static IDisposable Watch(Action<UIElement> told)
    {
        ArgumentNullException.ThrowIfNull(told);
        Action<UIElement>? before = s_observer;
        s_observer = told;
        return new Undo(() => s_observer = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
