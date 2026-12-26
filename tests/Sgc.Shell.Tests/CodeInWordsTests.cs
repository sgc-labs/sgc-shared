// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary><see cref="Looks.CodeInWords"/> finds the code a screen reader would read out, and nothing else.</summary>
[Trait("Tier", "Window")]
public sealed class CodeInWordsTests
{
    // shows words of its own, so only the item's name can be code
    private const string Row =
        "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><TextBlock Text='A row' /></DataTemplate>";

    private static readonly TrayFigure[] s_figures = [new("Connections", "8")];

    private static List<string> FoundIn(UIElement content)
    {
        Window window = new() { Title = "Sample App", Content = content, Width = 300, Height = 300 };
        Looks.ShowOutOfSight(window);
        List<string> found = Looks.CodeInWords(window);
        window.Close();
        return found;
    }

    private static T Filled<T>(T list, object[] items) where T : ItemsControl
    {
        list.ItemTemplate = (DataTemplate)XamlReader.Parse(Row);
        list.ItemsSource = items;
        return list;
    }

    [Fact]
    public void ARecordInAListIsFound() => Sta.Run(() =>
    {
        const string record = "TrayFigure { Label = Connections, Value = 8 }";
        Assert.Contains(FoundIn(Filled(new ItemsControl(), s_figures)), f => f.Contains(record, StringComparison.Ordinal));
        Assert.Contains(FoundIn(Filled(new ListBox(), s_figures)), f => f.Contains(record, StringComparison.Ordinal));
    });

    [Fact]
    public void AClassWithoutWordsIsFound() => Sta.Run(() =>
        Assert.Contains(FoundIn(Filled(new ItemsControl(), [new ManualClock()])),
            f => f.Contains(typeof(ManualClock).FullName!, StringComparison.Ordinal)));

    [Fact]
    public void HelpTextAndStatusCount() => Sta.Run(() =>
    {
        Button help = new() { Content = "Start" }, status = new() { Content = "Stop" };
        AutomationProperties.SetHelpText(help, "{0} people");
        AutomationProperties.SetItemStatus(status, typeof(TrayFigure).FullName!);
        Assert.Equal(2, FoundIn(new StackPanel { Children = { help, status } }).Count);
    });

    [Fact]
    public void AListItsCardSpeaksForDoesNotCount() => Sta.Run(() =>
        Assert.Empty(FoundIn(new TrayCard { AppName = "Name of the app", State = "Helping 3 people now", Figures = s_figures })));

    [Fact]
    public void OrdinaryWordsAreLeftAlone() => Sta.Run(() =>
        Assert.Empty(FoundIn(new StackPanel
        {
            Children =
            {
                new TextBlock { Text = "Version 0.9.3 is at github.com, for .NET 11. It passed on 1.2 GB (8 people)." },
                Filled(new ItemsControl(), ["Connections", "Passed on"]),
            },
        })));
}
