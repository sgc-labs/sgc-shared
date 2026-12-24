// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sgc.Shell.Tests.Design;
using Sgc.TestSupport;
using PixelRect = Sgc.Shell.Placement.PixelRect;

namespace Sgc.Shell.Tests;

/// <summary>The card on pointing covers no icon: not its own, and not the ones beside it.</summary>
[Trait("Tier", "Window")]
public sealed class TrayCardPlaceTests
{
    [Theory]
    [InlineData("bottom", 1.0)]
    [InlineData("bottom", 1.5)]
    [InlineData("bottom", 2.25)]
    [InlineData("top", 1.0)]
    [InlineData("top", 1.5)]
    [InlineData("top", 2.25)]
    [InlineData("left", 1.0)]
    [InlineData("left", 1.5)]
    [InlineData("left", 2.25)]
    [InlineData("right", 1.0)]
    [InlineData("right", 1.5)]
    [InlineData("right", 2.25)]
    [InlineData("hidden icons", 1.0)]
    [InlineData("hidden icons", 1.5)]
    [InlineData("hidden icons", 2.25)]
    public void TheCardStandsClearOfTheWholeBarAndNearTheIcon(string where, double scale)
    {
        PixelRect screen = new(0, 0, 1920, 1080);
        int thick = Of(48);
        PixelRect bar = where switch
        {
            "bottom" => new(0, 1080 - thick, 1920, 1080),
            "top" => new(0, 0, 1920, thick),
            "left" => new(0, 0, Of(62), 1080),
            "right" => new(1920 - Of(62), 0, 1920, 1080),
            _ => new(1920 - Of(260), 1080 - thick - Of(100), 1920 - Of(130), 1080 - thick - Of(12)),
        };
        PixelRect area = where switch
        {
            "top" => screen with { Top = bar.Bottom },
            "left" => screen with { Left = bar.Right },
            "right" => screen with { Right = bar.Left },
            _ => screen with { Bottom = 1080 - thick },
        };
        PixelRect icon = where switch
        {
            "bottom" or "top" => new PixelRect(0, 0, Of(24), Of(40)).CentredIn(bar with { Left = 1920 - Of(200) }),
            "left" or "right" => new PixelRect(0, 0, Of(40), Of(24)).CentredIn(bar with { Top = 1080 - Of(200) }),
            _ => new(bar.Left + Of(4), bar.Bottom - Of(44), bar.Left + Of(44), bar.Bottom - Of(4)),   // the lower row
        };

        PixelRect at = TrayCardPlace.Beside(new Size(Of(280), Of(130)), icon, bar, area, Of(8));

        Assert.Equal(at, at.PulledInto(area));
        int across = Math.Max(bar.Left - at.Right, at.Left - bar.Right);
        int down = Math.Max(bar.Top - at.Bottom, at.Top - bar.Bottom);
        Assert.Equal(Of(8), Math.Max(across, down));
        Assert.True(at.Left < icon.Right && at.Right > icon.Left || at.Top < icon.Bottom && at.Bottom > icon.Top,
            $"the card is at {at}, the icon at {icon}");

        int Of(int size) => (int)Math.Round(size * scale);
    }

    [Fact]
    public void ABarThatLeavesNoRoomStillLeavesTheIconFree()
    {
        PixelRect screen = new(0, 0, 800, 600);
        PixelRect icon = new(700, 560, 724, 600);
        PixelRect at = TrayCardPlace.Beside(new Size(280, 130), icon, screen, screen, 8);
        Assert.Equal(icon.Top - 8, at.Bottom);
    }

    [Fact]
    public void WindowsShowsTheCardWhereItWasPut() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Border face = new() { Width = 280, Height = 70, Background = Brushes.Gray };
        ToolTip card = new() { Style = null, OverridesDefaultStyle = true, Content = face };
        card.Template = new ControlTemplate(typeof(ToolTip)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        PixelRect area = Placement.NearestArea(new(0, 0, 100, 100))!.Value;
        PixelRect bar = area with { Top = area.Bottom - 48 };
        PixelRect icon = new(area.Right - 60, area.Bottom - 44, area.Right - 36, area.Bottom - 4);
        TrayCardPlace.Put(card, icon, bar, area);
        card.IsOpen = true;
        try
        {
            Assert.True(Sta.Until(() => PresentationSource.FromVisual(face) is not null));
            Point first = face.PointToScreen(default);
            Point last = face.PointToScreen(new Point(face.ActualWidth, face.ActualHeight));
            double gap = 8 * VisualTreeHelper.GetDpi(face).DpiScaleY;
            Assert.InRange(last.Y, bar.Top - gap - 1, bar.Top - gap + 1);
            Assert.InRange(last.X, area.Right - 1, area.Right + 1);
            Assert.True(first.X < icon.Left);
        }
        finally { card.IsOpen = false; }
    });

    [Fact]
    public void AnIconWindowsDoesNotKnowLeavesTheCardAtThePointer() => Sta.Run(() =>
    {
        ToolTip card = new() { Placement = PlacementMode.Custom };
        TrayCardPlace.ClearOf(Guid.NewGuid(), card);
        Assert.Equal(PlacementMode.Mouse, card.Placement);
    });
}
