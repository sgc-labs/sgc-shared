// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>A window's one action button wears the main look, unless the action removes something: then it is the quiet-danger one (<c>DESIGN_SYSTEM.md</c> section 5).</summary>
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

    [Fact]
    public void TheStyleKeysAreTheFamilysOwnAndRemovalNeverMapsToTheMainOne()
    {
        Assert.Equal("Brand.Style.Button.QuietDanger", ActionButton.StyleKey(true));
        Assert.Equal("Brand.Style.Button.Primary", ActionButton.StyleKey(false));
        Assert.NotEqual(ActionButton.MainStyleKey, ActionButton.RemovalStyleKey);
        Assert.Throws<ArgumentNullException>(() => ActionButton.Dress(null!, true));
    }
}
