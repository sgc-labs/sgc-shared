// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// A picture of a real window is its client area and nothing more (sgc-labs/sgc-shared#57): a window with Windows' frame lays its content out inside the frame,
/// so a picture the size of the whole window had a strip of backdrop at the right and the bottom.
/// </summary>
public sealed class LooksPictureTests
{
    [Fact]
    public void APictureOfAFramedWindowIsItsContentToTheEdges() => Sta.Run(() =>
    {
        Color fill = Color.FromRgb(0x20, 0x80, 0x40), back = Color.FromRgb(0xF0, 0x00, 0xF0);
        Window window = new() { Width = 300, Height = 200, Content = new Border { Background = new SolidColorBrush(fill) }, ShowInTaskbar = false };
        Looks.ShowOutOfSight(window);
        try
        {
            Looks.Pixels pixels = new(Looks.Picture(window, 1, back));
            Assert.True(pixels.Width < 300 && pixels.Height < 200, $"the picture is {pixels.Width} x {pixels.Height}: the frame is not in it");
            Assert.Equal(fill, pixels.At(pixels.Width - 1, pixels.Height - 1));
            Assert.Equal(fill, pixels.At(0, 0));
        }
        finally
        {
            window.Close();
        }
    });
}
