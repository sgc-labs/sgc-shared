// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>The open ring of a line in a list that is still being checked.</summary>
[Trait("Tier", "Window")]
public sealed class CheckingMarkTests
{
    [Fact]
    public void AnOpenRingStandsInTheShapesPlaceWhileChecking() => Sta.Run(() =>
    {
        foreach (BrandMode mode in PartSheet.Modes)
        {
            StackPanel row = new() { Orientation = Orientation.Horizontal };
            foreach (SummaryLevel level in Enum.GetValues<SummaryLevel>())
            {
                StateMark mark = new() { Level = level, Checking = true, Margin = new Thickness(8) };
                mark.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.StateMark");
                _ = row.Children.Add(mark);
            }
            StateMark paused = new() { Margin = new Thickness(8) };
            paused.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.StateMark");
            _ = row.Children.Add(paused);
            using PartSheet sheet = new(row, mode, 240);
            _ = sheet.Draw("checking-mark", 1.5);
            foreach (StateMark mark in row.Children.OfType<StateMark>().Where(m => m.Checking))
            {
                Shape shown = Assert.Single(PartSheet.Every(mark).OfType<Shape>(), s => s.Visibility == Visibility.Visible);
                Assert.Equal("AChecking", shown.Name);
                Assert.Equal(paused.RenderSize, mark.RenderSize);   // the words beside it do not move when the answer comes
                mark.Checking = false;
                Looks.Settle(sheet.Window);
                Assert.NotEqual("AChecking",
                    Assert.Single(PartSheet.Every(mark).OfType<Shape>(), s => s.Visibility == Visibility.Visible).Name);
            }
        }
    });
}
