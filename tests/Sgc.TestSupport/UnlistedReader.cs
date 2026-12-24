// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Sgc.TestSupport;

/// <summary>
/// A UI Automation client that listens for announcements from a window, as a screen reader does, and that WPF has then lost from its list
/// of listeners (<see cref="AutomationPeer.ListenerExists"/> says no) while Windows still has it. Compiled into the .NET Framework 4.8
/// runner as well.
/// </summary>
public sealed class UnlistedReader : IDisposable
{
    private readonly ConcurrentQueue<string> _heard = new();
    private readonly AutomationEventHandler _told;
    private readonly AutomationElement _root;

    /// <summary>Starts to listen to a window on show, on this thread, and takes itself off WPF's list.
    /// What was said until then is forgotten.</summary>
    public UnlistedReader(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        _told = (sender, _) => _heard.Enqueue(((AutomationElement)sender).Current.Name);
        // on a thread of its own, since the client asks the window's
        Task<AutomationElement> listening = Task.Run(() =>
        {
            AutomationElement root = AutomationElement.FromHandle(handle);
            Automation.AddAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent, root, TreeScope.Subtree, _told);
            return root;
        });
        Wait(() => listening.IsCompleted && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged), TimeSpan.FromSeconds(20));
        _root = listening.GetAwaiter().GetResult();
        MethodInfo remove = typeof(AutomationPeer).Assembly.GetType("MS.Internal.Automation.EventMap", throwOnError: true)!
            .GetMethod("RemoveEvent", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        for (int i = 0; i < 1000 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged); i++)
        {
            _ = remove.Invoke(null, [AutomationElementIdentifiers.LiveRegionChangedEvent.Id]);
        }
        Listed = AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged);
        // what came by WPF's list before it was off it proves nothing
        Wait(() => false, TimeSpan.FromMilliseconds(500));
        while (_heard.TryDequeue(out _)) { }
    }

    /// <summary>Whether WPF knew of a listener after all, when last looked.</summary>
    public bool Listed { get; private set; }

    /// <summary>What was heard, each thing once: a client in the program it listens to is handed one event more than once.
    /// Waits for the first, then a second more.</summary>
    public string[] Hear(TimeSpan limit)
    {
        Wait(() => !_heard.IsEmpty, limit);
        Wait(() => false, TimeSpan.FromSeconds(1));
        Listed |= AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged);
        return [.. _heard.Distinct()];
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Task leaving = Task.Run(() => Automation.RemoveAutomationEventHandler(AutomationElementIdentifiers.LiveRegionChangedEvent,
            _root, _told));
        Wait(() => leaving.IsCompleted, TimeSpan.FromSeconds(20));
    }

    private static void Wait(Func<bool> until, TimeSpan limit)
    {
        DateTime end = DateTime.UtcNow + limit;
        while (!until() && DateTime.UtcNow < end)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(10);
        }
    }
}
