// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.Shell.Tests.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>The library's own windows keep the rules of <see cref="WindowRules"/>, and the checks find a window or a menu that does
/// not.</summary>
[Trait("Tier", "Window")]
[Trait("Screen", "Size")]
public class WindowRulesTests
{
    [Fact]
    public void EveryWindowOfTheLibraryGrowsWithTheText()
    {
        IReadOnlyList<string> off = WindowRules.WindowsThatDoNotGrow(Path.Join(Repo.Library, "src"), out int looked);
        Assert.True(looked >= 3, $"only {looked} windows found");   // the setup window, the question and the progress window
        Assert.Empty(off);
    }

    [Fact]
    public void TheFamilysWindowStyleGrowsWithTheText() => Sta.Run(() =>
    {
        ConfirmWindow w = ConfirmWindow.Notice("Sample App", "It was not removed", "Open it to check.", null);
        Assert.True(TextScale.GetGrows(w));
        w.Close();
    });

    [Fact]
    public void AWindowThatDoesNotGrowIsFound()
    {
        string folder = Path.Join(Path.GetTempPath(), "sgc-window-rules-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(Path.Join(folder, "obj"));
        try
        {
            const string Head =
                "<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:shell='clr-namespace:Sgc.Shell'";
            const string Family = " Style='{DynamicResource Brand.Style.Window}'";
            File.WriteAllText(Path.Join(folder, "Good.xaml"), Head + Family + "/>");
            File.WriteAllText(Path.Join(folder, "Said.xaml"), Head + Family + " shell:TextScale.Grows='True'/>");
            File.WriteAllText(Path.Join(folder, "Bare.xaml"), Head + "/>");
            File.WriteAllText(Path.Join(folder, "Off.xaml"), Head + Family + " shell:TextScale.Grows='False'/>");
            File.WriteAllText(Path.Join(folder, "obj", "Built.xaml"), Head + "/>");
            Assert.Equal(["Bare.xaml", "Off.xaml"], WindowRules.WindowsThatDoNotGrow(folder, out int looked).Order(StringComparer.Ordinal));
            Assert.Equal(4, looked);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void LinksStandOnlyWhereTheFamilyAllowsThemAndOneElsewhereIsFound()
    {
        // the style; the state line; the notice; setup's links
        string[] places = ["BrandStyles.xaml", "BrandParts.xaml", "NoticeLine.cs", "SetupWindow.xaml"];
        string source = Path.Join(Repo.Library, "src");
        Assert.Empty(WindowRules.LinksElsewhere(source, places));
        Assert.Equal(places.Order(StringComparer.Ordinal), WindowRules.LinksElsewhere(source).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AQuestionANoticeAndTheProgressWindowHaveOneMainButtonAtMostInEveryState() => Sta.Run(() =>
    {
        ConfirmCopy asks = new("Update it?", "It takes a minute.", string.Empty, "Update", "Not now");
        (string Name, Func<ConfirmWindow> Make)[] windows =
        [
            ("a question", () => new("Sample App", asks)),
            ("a question whose yes leads", () => new("Sample App", asks with { GoesAheadIsMain = true })),
            ("a question that removes", () => new("Sample App", asks with { Removes = true })),
            ("a notice", () => ConfirmWindow.Notice("Sample App", "It was not removed", "Open it to check.", null)),
            ("a notice with a fix",
                () => ConfirmWindow.Notice("Sample App", "It was not removed",
                    "Remove it from Windows' list of apps.", "Open installed apps")),
        ];
        foreach ((string name, Func<ConfirmWindow> make) in windows)
        {
            ConfirmWindow w = make();
            Looks.ShowOutOfSight(w);
            Assert.True(WindowRules.MainButtons(w).Count == 1, $"{name}: {string.Join(", ", WindowRules.MainButtons(w))}");
            w.Close();
        }
        (string Name, int Main, Action<ProgressWindow> Put)[] states =
        [
            ("working", 0, w => w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"))),
            ("done", 1, w => w.End(new ElevatedResult(true, null, false))),
            ("not finished", 1, w => w.End(new ElevatedResult(false, ElevatedRunner.PutBack, true))),
            ("not finished, with a fix", 1,
                w => w.End(new ElevatedResult(false, "It did not work.", true),
                    new ElevatedFix(ElevatedFixKind.GetInstaller, "https://example.test/"), _ => { })),
        ];
        foreach ((string name, int main, Action<ProgressWindow> put) in states)
        {
            ProgressWindow w = new("Sample App");
            Looks.ShowOutOfSight(w);
            put(w);
            w.UpdateLayout();
            Assert.True(WindowRules.MainButtons(w).Count == main, $"{name}: {string.Join(", ", WindowRules.MainButtons(w))}");
            w.Close();
        }
    });

    [Fact]
    public void TwoFilledButtonsInViewAreBothNamedAndOneOutOfViewIsNot() => Sta.Run(() =>
    {
        ConfirmWindow w = ConfirmWindow.Notice("Sample App", "It was not removed",
            "Remove it from Windows' list of apps.", "Open installed apps");
        Looks.ShowOutOfSight(w);
        w.ANo.SetResourceReference(FrameworkElement.StyleProperty, WindowRules.MainButtonStyle);
        w.UpdateLayout();
        Assert.Equal(["Close", "Open installed apps"], WindowRules.MainButtons(w).Order(StringComparer.Ordinal));
        w.ANo.Visibility = Visibility.Collapsed;
        Assert.Equal(["Open installed apps"], WindowRules.MainButtons(w));
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void ANoteAwayFromItsRowIsFound(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        TextBlock between = new() { Text = "Up to 1.6 GB a day." };
        TextBlock note = new() { Text = "Unused data does not carry over.", TextWrapping = TextWrapping.Wrap };
        InfoGlyphButton glyph = new() { Name = "AInfo", HorizontalAlignment = HorizontalAlignment.Right };
        glyph.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.InfoGlyph");
        // the box is too wide to stand beside the words, so the row takes two lines
        Grid words = new() { Children = { new TextBlock { Text = "Spread it" }, glyph } };
        EdgeRow row = new() { Children = { words, new TextBox { Width = 360 } } };
        StackPanel column = new() { Children = { row, between, note } };
        using PartSheet sheet = new(column, BrandMode.Light, 420);
        Assert.Equal(["AInfo: no note"], Faults());
        glyph.Note = note;
        Assert.Equal(["AInfo: Up to 1.6 GB a day. stands before its note"], Faults());
        Assert.False(glyph.IsChecked);
        column.Children.Remove(between);
        column.Children.Add(between);
        Assert.Empty(Faults());
        column.Children.Remove(note);
        column.Children.Insert(0, note);
        Assert.Equal(["AInfo: its note is not below it"], Faults());

        IReadOnlyList<string> Faults()
        {
            Looks.Settle(sheet.Window);
            return WindowRules.NotesAwayFromTheirRow(sheet.Window, [(glyph, row, glyph.Note)]);
        }
    });

    [Fact]
    public void EachLetterIsUsedOnceInAMenuAndEveryEntryHasOne() => Sta.Run(() =>
    {
        Assert.Empty(WindowRules.AccessKeyFaults(Menu("_Open", "_Stop sharing", "S_ettings", "_About", "_Close")));
        Assert.Equal(["_settings: S is already _Stop sharing's", "About: no letter"],
            WindowRules.AccessKeyFaults(Menu("_Stop sharing", "_settings", "About")));
    });

    private static ContextMenu Menu(params string[] labels)
    {
        ContextMenu menu = new();
        foreach (string label in labels)
        {
            _ = menu.Items.Add(new MenuItem { Header = label });
            _ = menu.Items.Add(new Separator());   // no entry, so it needs no letter
        }
        return menu;
    }
}
