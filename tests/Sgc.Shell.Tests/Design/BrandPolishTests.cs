// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Details of the shared styles that a person with low vision, a big text size or Windows' high contrast meets: a quiet button still has an edge, the
/// keyboard ring is seen on the dark band, a big figure fits its tile, an opened "Learn more" is in view, and a menu's tick grows with its words.
/// </summary>
public sealed class BrandPolishTests
{
    private static Border Host(BrandMode mode, double width, params UIElement[] children)
    {
        Border host = new() { Width = width };
        BrandTheme.Use(host, mode);
        StackPanel panel = new();
        foreach (UIElement c in children) { _ = panel.Children.Add(c); }
        host.Child = panel;
        host.Measure(new Size(width, 800));
        host.Arrange(new Rect(0, 0, width, 800));
        host.UpdateLayout();
        return host;
    }

    private static string Dump(DependencyObject n, int depth = 0) =>
        new string(' ', depth * 2) + n.GetType().Name + "|" + string.Concat(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(n)).Select(i => Dump(VisualTreeHelper.GetChild(n, i), depth + 1)));

    private static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) { return found; }
            if (Find<T>(child) is { } deeper) { return deeper; }
        }
        return null;
    }

    // ---- a button with no fill still has an edge in high contrast ----

    [Theory]
    [InlineData("Brand.Style.Button.Quiet", BrandMode.Light, false)]
    [InlineData("Brand.Style.Button.Quiet", BrandMode.Dark, false)]
    [InlineData("Brand.Style.Button.Quiet", BrandMode.HighContrast, true)]
    [InlineData("Brand.Style.Button.QuietDanger", BrandMode.Light, false)]
    [InlineData("Brand.Style.Button.QuietDanger", BrandMode.HighContrast, true)]
    [InlineData("Brand.Style.Button.Header", BrandMode.Light, false)]
    [InlineData("Brand.Style.Button.Header", BrandMode.Dark, false)]
    [InlineData("Brand.Style.Button.Header", BrandMode.HighContrast, true)]
    public void AButtonWithNoFillHasNoEdgeInLightAndDarkAndWindowsTextColourEdgeInHighContrast(string style, BrandMode mode, bool edge) => Sta.Run(() =>
    {
        Button button = new() { Content = "Quiet" };
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        _ = Host(mode, 300, button);
        SolidColorBrush border = Assert.IsType<SolidColorBrush>(button.BorderBrush);
        if (edge) { Assert.Equal(SystemColors.WindowTextColor, border.Color); }
        else { Assert.Equal(Colors.Transparent, border.Color); }
    });

    [Fact]
    public void TheKeyboardRingOnTheDarkBandIsTheLightOneAndEveryOtherButtonKeepsItsOwn() => Sta.Run(() =>
    {
        Button header = new() { Content = "Settings" };
        header.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Header");
        Button quiet = new() { Content = "Quiet" };
        quiet.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Button.Quiet");
        Border host = Host(BrandMode.Light, 300, header, quiet);
        Assert.Same(host.FindResource("Brand.Style.FocusVisual.OnHeader"), header.FocusVisualStyle);
        Assert.NotSame(header.FocusVisualStyle, quiet.FocusVisualStyle);
    });

    // ---- a figure too big for its tile is drawn smaller ----

    [Theory]
    [InlineData("5", 100, false)]                    // a small figure is never made bigger or smaller
    [InlineData("1,234,567", 100, true)]             // a big one in a narrow tile at big text is made to fit
    public void AFigureThatIsTooBigForItsTileIsDrawnSmallerAndNeverCutOff(string figure, double tile, bool shrinks) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            StatTile stat = new() { Header = "Today", Content = figure, Detail = "connections" };
            stat.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Stat");
            Border host = Host(BrandMode.Light, tile + 36 + 2, stat);   // the tile's own padding and edge are 36 and 2 wide
            Viewbox box = Find<Viewbox>(stat) ?? throw new InvalidOperationException(Dump(stat));
            FrameworkElement text = (FrameworkElement)box.Child;
            Rect drawn = text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
            Assert.True(drawn.Right <= host.ActualWidth + 0.5, $"the figure ends at {drawn.Right}, past the tile's {host.ActualWidth}");
            double shown = drawn.Width / text.ActualWidth;
            if (shrinks) { Assert.True(shown < 0.95, $"the figure was not made smaller ({shown})"); }
            else { Assert.Equal(1.0, shown, 0.01); }
        }
    });

    // ---- an opened "Learn more" near the foot of a scrolling window is brought into view ----

    private sealed class Scrolling
    {
        internal Scrolling(bool reveal)
        {
            Expander = new Expander { Header = "Learn more", Content = new Border { Height = 160, Width = 100 } };
            Expander.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.Disclosure");
            if (!reveal) { ScrollAccess.SetRevealWhenOpened(Expander, false); }
            StackPanel panel = new();
            _ = panel.Children.Add(new Border { Height = 100, Width = 100 });
            _ = panel.Children.Add(Expander);
            Viewer = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 180 };
            Window = new Window { Content = Viewer, Width = 300, Height = 220, ShowInTaskbar = false };
            BrandTheme.Use(Window, BrandMode.Light);
            Looks.ShowOutOfSight(Window);
        }

        internal Window Window { get; }

        internal ScrollViewer Viewer { get; }

        internal Expander Expander { get; }
    }

    [Fact]
    public void ADisclosureOpenedFromTheKeyboardKeepsTheFocusOnItsHeaderAndTheHeaderInViewEvenWhenWhatOpenedIsTallerThanTheWindow() => Sta.Run(() =>
    {
        Scrolling s = new(reveal: true);
        s.Expander.Content = new Border { Height = 900, Width = 100 };   // taller than the view: the window can show only a part of it
        ((Border)((StackPanel)s.Viewer.Content).Children[0]).Height = 165;   // and the header is at the foot of the view, half out of it
        s.Window.UpdateLayout();
        DisclosureHeader header = FindHeader(s.Expander) ?? throw new InvalidOperationException("no header");
        Assert.True(header.Focus());
        Assert.True(header.IsKeyboardFocused);
        header.IsChecked = true;   // Enter or Space on the header
        Assert.True(Sta.Until(() => s.Viewer.VerticalOffset > 10), "the window did not scroll to what opened");
        s.Window.UpdateLayout();
        Assert.True(header.IsKeyboardFocused, "the focus moved away from the control the person pressed");
        Rect where = header.TransformToAncestor(s.Viewer).TransformBounds(new Rect(header.RenderSize));
        Assert.True(where.Top >= -0.5 && where.Bottom <= s.Viewer.ViewportHeight + 0.5, $"the header is at {where.Top} to {where.Bottom} in a view {s.Viewer.ViewportHeight} tall");
        s.Window.Close();
    });

    private static DisclosureHeader? FindHeader(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is DisclosureHeader found) { return found; }
            if (FindHeader(child) is { } deeper) { return deeper; }
        }
        return null;
    }

    [Fact]
    public void ADisclosureThatOpensBelowTheFoldIsScrolledIntoView() => Sta.Run(() =>
    {
        Scrolling s = new(reveal: true);
        Assert.True(ScrollAccess.GetRevealWhenOpened(s.Expander));   // the shared style asks for it
        Assert.Equal(0, s.Viewer.VerticalOffset);
        s.Expander.IsExpanded = true;
        Assert.True(Sta.Until(() => s.Viewer.VerticalOffset > 10), $"the offset is {s.Viewer.VerticalOffset}: what was opened is still below the fold");
        s.Window.Close();
    });

    [Fact]
    public void WithoutTheRevealTheSameDisclosureStaysBelowTheFoldSoTheTestAboveCanFail() => Sta.Run(() =>
    {
        Scrolling s = new(reveal: false);
        s.Expander.IsExpanded = true;
        Assert.False(Sta.Until(() => s.Viewer.VerticalOffset > 10, TimeSpan.FromMilliseconds(500)));
        s.Window.Close();
    });

    // ---- a menu's tick grows with its words ----

    [Theory]
    [InlineData(100, 13, 24)]
    [InlineData(225, 29.25, 54)]
    public void ATickInAMenuAndItsColumnGrowWithTheText(int percent, double size, double column) => Sta.Run(() =>
    {
        using (TextScale.Force(percent))
        {
            MenuItem item = new() { Header = "Start when I sign in", IsCheckable = true, IsChecked = true };
            item.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
            _ = Host(BrandMode.Light, 400, new Menu { Items = { item } });
            TextBlock tick = (TextBlock)item.Template.FindName("ATick", item);
            Assert.Equal(size, tick.FontSize, 0.01);
            Assert.Equal(column, ((FrameworkElement)tick.Parent).Width, 0.01);
            Assert.Equal(Visibility.Visible, tick.Visibility);
        }
    });
}
