// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A window's one action button wears the main look, unless the action removes something:
/// then it is the quiet-danger one (<c>DESIGN_SYSTEM.md</c> section 5).</summary>
[Trait("Tier", "Window")]
public sealed class ActionButtonTests
{
    private static Border Host(BrandMode mode, Button button)
    {
        Border host = new() { Width = 300 };
        BrandTheme.Use(host, mode);
        host.Child = button;
        host.Measure(new Size(300, 200));
        host.Arrange(new Rect(0, 0, 300, 200));
        host.UpdateLayout();
        return host;
    }

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AnActionThatRemovesIsNeverTheFilledMainButtonAndOtherActionsAre(BrandMode mode) => Sta.Run(() =>
    {
        Button action = new() { Content = "Remove sharing…" };
        ActionButton.Dress(action, removes: true);
        Border host = Host(mode, action);
        Assert.Same(host.FindResource("Brand.Style.Button.QuietDanger"), action.Style);
        Assert.NotSame(host.FindResource("Brand.Style.Button.Primary"), action.Style);
        ActionButton.Dress(action, removes: false);   // the action changes while the window is open: the look follows it
        host.UpdateLayout();
        Assert.Same(host.FindResource("Brand.Style.Button.Primary"), action.Style);
        ActionButton.Dress(action, removes: true);
        host.UpdateLayout();
        Assert.Same(host.FindResource("Brand.Style.Button.QuietDanger"), action.Style);
    });

    [Theory]
    [InlineData(BrandMode.Light)]
    [InlineData(BrandMode.Dark)]
    [InlineData(BrandMode.HighContrast)]
    public void AnActionThatGivesWayIsTheSecondaryButtonAndTheOneItGivesWayToIsTheMainOne(BrandMode mode) => Sta.Run(() =>
    {
        Button action = new() { Content = "Pause sharing" };
        Button update = new() { Content = "Update…" };
        StackPanel row = new();
        row.Children.Add(update);
        row.Children.Add(action);
        Border host = new() { Width = 300 };
        BrandTheme.Use(host, mode);
        host.Child = row;
        ActionButton.Dress(action, removes: false, givesWay: true);
        ActionButton.Lead(update, leads: true);
        host.UpdateLayout();
        Assert.Same(host.FindResource("Brand.Style.Button.Secondary"), action.Style);
        Assert.Same(host.FindResource("Brand.Style.Button.Primary"), update.Style);
        ActionButton.Dress(action, removes: false, givesWay: false);   // the update went: the action is the main button again
        ActionButton.Lead(update, leads: false);
        host.UpdateLayout();
        Assert.Same(host.FindResource("Brand.Style.Button.Primary"), action.Style);
        Assert.Same(host.FindResource("Brand.Style.Button.Secondary"), update.Style);
        ActionButton.Dress(action, removes: true, givesWay: true);     // a removal keeps its own look either way
        host.UpdateLayout();
        Assert.Same(host.FindResource("Brand.Style.Button.QuietDanger"), action.Style);
    });

    [Fact]
    public void TheStyleKeysAreTheFamilysOwnAndRemovalNeverMapsToTheMainOne()
    {
        Assert.Equal("Brand.Style.Button.QuietDanger", ActionButton.StyleKey(true));
        Assert.Equal("Brand.Style.Button.Primary", ActionButton.StyleKey(false));
        Assert.Equal("Brand.Style.Button.Secondary", ActionButton.StyleKey(false, givesWay: true));
        Assert.Equal("Brand.Style.Button.QuietDanger", ActionButton.StyleKey(true, givesWay: true));
        Assert.Equal("Brand.Style.Button.Primary", ActionButton.StyleKey(false, givesWay: false));
        Assert.NotEqual(ActionButton.MainStyleKey, ActionButton.RemovalStyleKey);
        Assert.NotEqual(ActionButton.MainStyleKey, ActionButton.GivesWayStyleKey);
        Assert.Throws<ArgumentNullException>(() => ActionButton.Dress(null!, true));
        Assert.Throws<ArgumentNullException>(() => ActionButton.Dress(null!, false, true));
        Assert.Throws<ArgumentNullException>(() => ActionButton.Lead(null!, true));
    }
}
