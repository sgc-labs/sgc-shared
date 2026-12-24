// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sgc.TestSupport;

/// <summary>
/// The edge Windows draws round a window, for the pictures of a window's client area, which show none of it (sgc-labs/sgc-shared#178). The
/// left, right and bottom edges are drawn in the window's rim colour (<c>Brand.HeaderRim</c>: white in the high contrast stand-in), outside
/// the picture's own pixels, so nothing of the window is covered. The top is the title bar, which these pictures leave out. Built for .NET
/// 11 here and linked into the setup window's .NET Framework 4.8 runner (tests/Sgc.Setup.Net48Run), so both draw the edge alike.
/// </summary>
public static class WindowEdge
{
    /// <summary>The edge's thickness in device pixels at a display scale:
    /// one pixel at 100%, two at 150%, as Windows scales its frame.</summary>
    public static int Thickness(double scale) => Math.Max(1, (int)Math.Round(scale, MidpointRounding.AwayFromZero));

    /// <summary>A picture of a window's client area with its left, right and bottom edge added.</summary>
    /// <param name="client">The client area, as drawn.</param>
    /// <param name="rim">The edge's colour.</param>
    /// <param name="scale">The display scale the picture was drawn at: 1 for 100%, 1.5 for 150%.</param>
    public static BitmapSource Add(BitmapSource client, Color rim, double scale)
    {
        // not ThrowIfNull: this file is also built for .NET Framework 4.8
        BitmapSource picture = client ?? throw new ArgumentNullException(nameof(client));
        int edge = Thickness(scale), width = picture.PixelWidth + (2 * edge), height = picture.PixelHeight + edge;
        DrawingVisual page = new();
        using (DrawingContext dc = page.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(rim), null, new System.Windows.Rect(0, 0, width, height));
            // a device pixel is a unit of this 96 dpi picture
            dc.DrawImage(picture, new System.Windows.Rect(edge, 0, picture.PixelWidth, picture.PixelHeight));
        }
        // 96 dpi: one unit of the drawing above is one device pixel
        RenderTargetBitmap edged = new(width, height, 96, 96, PixelFormats.Pbgra32);
        edged.Render(page);
        edged.Freeze();
        return edged;
    }
}
