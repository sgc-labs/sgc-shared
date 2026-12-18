// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;

namespace Sgc.Shell.Tests;

/// <summary>
/// Builds one of each window once, on one thread, before any test starts. WPF caches what it learns about each XAML type
/// (a Window's Title, a Grid's RowDefinitions) per process, and the first read of a type is not thread-safe. Tests build
/// windows on their own threads and xUnit runs classes in parallel, which failed with "The given key 'Title' was not present in the dictionary".
/// The app does not need this: it builds windows one at a time on its one UI thread.
/// </summary>
internal static class XamlWarmUp
{
    private static readonly List<Type> Built = [];

    /// <summary>The windows built so far, so a test can check that every window the apps have is among them.</summary>
    internal static IReadOnlyList<Type> Covered
    {
        get { lock (Built) { return [.. Built]; } }
    }

    /// <summary>
    /// Builds and closes each window; <see cref="Sta"/> calls it once, before the first test's body. A failure here is not caught: a window that cannot be built would fail its own tests, and
    /// the reason belongs at the top of the run, not hidden. Windows that are only built, not shown, are the ones that would look at
    /// the real PC the moment they appear.
    /// </summary>
    internal static void Run() => Sta.RunOnNewThread(() =>
    {
        Build(new ProgressWindow(), show: true);
        Build(new ConfirmWindow("Sample App", new ConfirmCopy("Sure?", string.Empty, string.Empty, "Yes", "No")), show: true);
    });

    private static void Build(Window window, bool show)
    {
        try
        {
            if (show)
            {
                Looks.UseFluent(window, Looks.Theme.Light);
                Looks.ShowOutOfSight(window);
            }
            lock (Built) { Built.Add(window.GetType()); }
        }
        finally
        {
            window.Close();
        }
    }
}
