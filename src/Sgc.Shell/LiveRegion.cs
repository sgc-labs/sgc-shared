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
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Sgc.Shell;

/// <summary>
/// Announces text changes to a screen reader. WPF's <c>AutomationProperties.LiveSetting</c> marks a live region but never raises the change
/// itself. Set every status or error text that changes while the person looks elsewhere through here.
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
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            return;
        }
        Send(element, new AutomationEventArgs(AutomationElementIdentifiers.LiveRegionChangedEvent));
    }

#if NET   // 4.8 has no such event to build with; the setup window has no use for one
    /// <summary>
    /// Tells a screen reader of something done whose words stand nowhere in the window, so that there is no text for <see cref="Announce"/>
    /// to have read.
    /// </summary>
    /// <param name="element">What it was done with.</param>
    /// <param name="words">What to say.</param>
    /// <param name="activity">The kind of news: a newer one of the same kind takes the place of one not yet said.</param>
    internal static void Tell(UIElement element, string words, string activity)
    {
        const AutomationNotificationKind Done = AutomationNotificationKind.ActionCompleted;
        const AutomationNotificationProcessing Newest = AutomationNotificationProcessing.MostRecent;
        if (AutomationPeer.ListenerExists(AutomationEvents.Notification))
        {
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseNotificationEvent(Done, Newest, words, activity);
            return;
        }
        Send(element, new NotificationEventArgs(Done, Newest, words, activity));
    }
#endif

    /// <summary>
    /// Hands an event straight to Windows, which knows who listens. WPF sends only what its own list of listeners holds, and a window can
    /// open with a screen reader running and not have it on that list: it then says nothing for as long as it is open. An event this
    /// Windows does not have (a notification, before Windows 10 version 1709) is not sent.
    /// </summary>
    internal static void Send(UIElement element, AutomationEventArgs what)
    {
        if (what.EventId is null
            || !AutomationInteropProvider.ClientsAreListening
            || UIElementAutomationPeer.CreatePeerForElement(element) is not { } peer)
        {
            return;
        }
        if (new Reach(element).ProviderOf(peer) is { } provider)
        {
            AutomationInteropProvider.RaiseAutomationEvent(what.EventId, provider, what);
        }
    }

    /// <summary>Only a peer may ask WPF for what stands for another peer in Windows.</summary>
    private sealed class Reach(UIElement owner) : UIElementAutomationPeer(owner)
    {
        internal IRawElementProviderSimple? ProviderOf(AutomationPeer peer) => ProviderFromPeer(peer.EventsSource ?? peer);
    }

    /// <summary>Announces a window's own words once, after it has opened and a screen reader is listening: at once they would be cut short by the window's title and its button.</summary>
    /// <param name="window">The window that opens.</param>
    /// <param name="element">What is announced: a live region in it.</param>
    public static void AnnounceOnOpening(System.Windows.Window window, UIElement element)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(element);
        window.Loaded += (_, _) => WhenOpened(element, heard => { if (heard) { Announce(element); } });
    }

    /// <summary>
    /// Waits for a screen reader to be listening to a window that has just opened, then runs <paramref name="then"/> once. A new program
    /// has no listener for its first moments, and a screen reader drops what it is saying when a new window comes to the front, so the
    /// first look is after <see cref="OpeningStep"/>. After <see cref="OpeningTrust"/> it is enough that Windows has a listener, whether
    /// WPF knows of it or not. Gives up after <see cref="OpeningLimit"/>, and at once when the element is no longer on show.
    /// </summary>
    /// <param name="element">What will be announced.</param>
    /// <param name="then">Told whether somebody listens. False: nobody does, or the element is gone, so there is nothing to
    /// announce.</param>
    public static void WhenOpened(UIElement element, Action<bool> then)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(then);
        TimeSpan waited = TimeSpan.Zero;
        DispatcherTimer timer = new(DispatcherPriority.Background, element.Dispatcher) { Interval = OpeningStep };
        timer.Tick += (_, _) =>
        {
            waited += OpeningStep;
            bool heard = WpfKnowsOne || (waited >= OpeningTrust && AutomationInteropProvider.ClientsAreListening);
            if (element.IsVisible && !heard && waited < OpeningLimit) { return; }
            timer.Stop();
            then(heard && element.IsVisible);
        };
        timer.Start();
    }

    /// <summary>Whether a screen reader (or a test) hears an announcement made now.</summary>
    internal static bool SomebodyListens => WpfKnowsOne || AutomationInteropProvider.ClientsAreListening;

    private static bool WpfKnowsOne => s_observer is not null || AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged);

    /// <summary>How often <see cref="WhenOpened"/> looks for a listener, and how long it waits before the first look.</summary>
    internal static readonly TimeSpan OpeningStep = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long <see cref="WhenOpened"/> waits for WPF to know of a listener before it takes Windows' word for one. Windows counts any
    /// program that uses UI Automation, so a screen reader that comes later than this misses the opening; waiting longer keeps the opening
    /// from one that WPF has lost.
    /// </summary>
    internal static readonly TimeSpan OpeningTrust = TimeSpan.FromSeconds(3);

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
