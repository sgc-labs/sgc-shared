// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A screen reader that Windows has and WPF has lost from its list still hears what a window announces.</summary>
public sealed class UnlistedReaderTests
{
    [Fact]
    [Trait("Tier", "Window")]
    public void HearsAChangeOfTextAndOfState() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TextBlock line = new() { Text = "Waiting" };
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        StatusHero hero = new() { Level = SummaryLevel.Paused, Headline = "Stopped", Line = "Start when you are ready." };
        Window window = new() { Title = "Sample App", Content = new StackPanel { Children = { hero, line } }, Width = 300, Height = 300 };
        Looks.ShowOutOfSight(window);
        using (UnlistedReader reader = new(window))
        {
            LiveRegion.Say(line, "The file is saved.");
            Assert.Contains("The file is saved.", reader.Hear(TimeSpan.FromSeconds(8)));
            hero.Headline = "Sharing";
            Assert.True(Sta.Until(() => reader.Hear(TimeSpan.Zero).Any(said => said.StartsWith("Sharing", StringComparison.Ordinal))));
            bool? opened = null;
            LiveRegion.WhenOpened(hero, heard => opened = heard);
            Assert.True(Sta.Until(() => opened is not null, LiveRegion.OpeningTrust + LiveRegion.OpeningTrust),
                "an opening waited for WPF to know of the reader");
            Assert.True(opened);
            Assert.False(reader.Listed, "WPF knew of the reader: this proved nothing");
        }
        window.Close();
    });

    /// <summary>Windows 10 before version 1709 has no notification event, and WPF's id for it is then null.</summary>
    [Fact]
    [Trait("Tier", "Window")]
    public void AnEventThisWindowsDoesNotHaveIsNotSent() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Button button = new() { Content = "Start" };
        Window window = new() { Title = "Sample App", Content = button, Width = 300, Height = 300 };
        Looks.ShowOutOfSight(window);
        using (UnlistedReader reader = new(window))
        {
            LiveRegion.Send(button, new AutomationEventArgs(null!));
            LiveRegion.Announce(button);
            Assert.Contains("Start", reader.Hear(TimeSpan.FromSeconds(8)));   // somebody listened all the while
        }
        window.Close();
    });
}
