// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using System.Windows;
using Sgc.Shell;

namespace Sgc.Shell.Tests;

/// <summary>The warm-up that keeps the first reading of each window's XAML off parallel test threads (issue sgc-labs/Chappaai#206) covers every window there is.</summary>
public sealed class XamlWarmUpTests
{
    private static IEnumerable<Type> WindowsOf(Assembly assembly) =>
        assembly.GetTypes().Where(t => t is { IsAbstract: false, IsClass: true } && typeof(Window).IsAssignableFrom(t) && !t.IsNested);

    [Fact]
    public void EveryWindowTheAppsHaveWasBuiltOnceBeforeTheTestsStarted()
    {
        Sta.Run(() => { });   // the warm-up runs before the first body of any test
        Assembly[] apps = [typeof(ProgressWindow).Assembly];
        string[] expected = [.. apps.SelectMany(WindowsOf).Select(t => t.FullName!).Order(StringComparer.Ordinal)];
        string[] built = [.. XamlWarmUp.Covered.Select(t => t.FullName!).Order(StringComparer.Ordinal)];

        Assert.NotEmpty(expected);
        // a window added to an app without a line in XamlWarmUp.Run would bring the rare failure back, so it fails here with its name
        Assert.Equal(expected, built);
    }
}
