// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.TestSupport;
using Xunit;

namespace Sgc.Shell.Tests;

/// <summary>WPF's drawing engine is not taken down between two window tests.</summary>
[Trait("Tier", "Window")]
public class DrawingEngineTests
{
    [Fact]
    public void TheEngineStaysWhenAWindowTestEnds()
    {
        Dispatcher? drew = null;
        Sta.Run(() =>
        {
            _ = RenderCapability.Tier;
            drew = Dispatcher.CurrentDispatcher;
            Assert.Contains(drew, ThreadsWpfCounts());
        });
        Dispatcher[] left = ThreadsWpfCounts();
        Assert.DoesNotContain(drew, left);
        Assert.Contains(DrawingEngine.Hold(), left);
    }

    // WPF has no public way to ask: its own list of the threads that draw. The engine goes when the last one leaves it
    private static Dispatcher[] ThreadsWpfCounts()
    {
        Type system = typeof(RenderCapability).Assembly.GetType("System.Windows.Media.MediaSystem", throwOnError: true)!;
        FieldInfo contexts = system.GetField("_mediaContexts", BindingFlags.NonPublic | BindingFlags.Static)!;
        return [.. ((ArrayList)contexts.GetValue(null)!).ToArray().OfType<DispatcherObject>().Select(c => c.Dispatcher)];
    }
}
