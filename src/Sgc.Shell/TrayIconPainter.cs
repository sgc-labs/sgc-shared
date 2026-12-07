// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>
/// A tray app's own mark with a small health badge at the bottom right. The mark is the app's hand-drawn pixel map for the size
/// Windows shows (16, 20, 24 or 32 pixels at 100%, 125%, 150% and 200% scaling), written pixel for pixel so no edge is blurred by
/// Windows shrinking a larger picture; the badge is drawn smoothly on top, on a white disc (the system's window colour in high
/// contrast) so it can be told from the mark on a dark or a light taskbar. The badge's colour is never the only signal: each level
/// has its own shape, and the tooltip says the same in words.
/// </summary>
public static class TrayIconPainter
{
    /// <summary>The badge's centre on a 16 pixel grid (both ways); the mark's maps leave this corner empty.</summary>
    internal const double BadgeCentre = 12.0;

    /// <summary>The white disc's radius on the same grid: clear of every mark pixel in the maps at every size they are drawn.</summary>
    internal const double DiscRadius = 4.4;

    private const double ShapeRadius = 3.1;
    private const double RingWidth = 1.6;   // wide enough to read as one solid line at 16 pixels, not a thin grey blur (sgc-labs/PuddleJumper#103), in every look
    private const int Samples = 8;

    /// <summary>The colour of the badge's mark for a level.</summary>
    public static Color DotColour(SummaryLevel level) => level switch
    {
        SummaryLevel.Good => Color.FromRgb(0x2E, 0x9E, 0x5B),
        SummaryLevel.Warning => Color.FromRgb(0xE0, 0x9A, 0x10),
        SummaryLevel.Problem => Color.FromRgb(0xD0, 0x3B, 0x3B),
        _ => Color.FromRgb(0x5F, 0x5F, 0x5F),   // dark enough on the white disc (over 6 to 1) for a light taskbar, where the disc does not stand out (sgc-labs/PuddleJumper#103)
    };

    /// <summary>
    /// The icon for a level and a look, as a frozen picture of <see cref="TrayLook.Size"/> pixels square. Each level has its own
    /// shape as well as its own colour, so the states can be told apart without seeing colour: a filled circle for working, a
    /// ring for paused, a triangle for a warning, a diamond for a problem.
    /// </summary>
    public static BitmapSource Render(TrayMarkSet marks, SummaryLevel level, TrayLook look)
    {
        ArgumentNullException.ThrowIfNull(marks);
        int size = look.Size;
        if (size is < 8 or > 256) { throw new ArgumentOutOfRangeException(nameof(look), "The icon is between 8 and 256 pixels."); }
        TrayMarkLook set = look.HighContrast ? marks.HighContrast : look.LightTaskbar ? marks.Light : marks.Dark;
        float[] px = new float[size * size * 4];   // premultiplied red, green, blue, alpha, each 0 to 1

        TrayPixelMap map = set.MapFor(size);
        for (int y = 0; y < size; y++)
        {
            int sy = (int)((y + 0.5) * map.Size / size);
            for (int x = 0; x < size; x++)
            {
                char c = map.At((int)((x + 0.5) * map.Size / size), sy);
                if (c == '.') { continue; }
                Over(px, (y * size + x) * 4, look.HighContrast ? look.Text : set.ColourOf(c), 1f);
            }
        }

        Color disc = look.HighContrast ? look.Window : Colors.White;
        Color ink = look.HighContrast ? look.Text : DotColour(level);
        double scale = 16.0 / size;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int hitsDisc = 0;
                int hitsShape = 0;
                for (int j = 0; j < Samples; j++)
                {
                    for (int i = 0; i < Samples; i++)
                    {
                        double gx = (x + ((i + 0.5) / Samples)) * scale - BadgeCentre;
                        double gy = (y + ((j + 0.5) / Samples)) * scale - BadgeCentre;
                        if ((gx * gx) + (gy * gy) <= DiscRadius * DiscRadius) { hitsDisc++; }
                        if (InShape(level, gx, gy, RingWidth)) { hitsShape++; }
                    }
                }
                int at = (y * size + x) * 4;
                if (hitsDisc > 0) { Over(px, at, disc, hitsDisc / (float)(Samples * Samples)); }
                if (hitsShape > 0) { Over(px, at, ink, hitsShape / (float)(Samples * Samples)); }
            }
        }

        byte[] bytes = new byte[px.Length];
        for (int i = 0; i < px.Length; i += 4)
        {
            // WPF's Pbgra32 is blue, green, red, alpha; the red, green and blue are already multiplied by the alpha
            bytes[i] = ToByte(px[i + 2]);
            bytes[i + 1] = ToByte(px[i + 1]);
            bytes[i + 2] = ToByte(px[i]);
            bytes[i + 3] = ToByte(px[i + 3]);
        }
        BitmapSource picture = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, bytes, size * 4);
        picture.Freeze();
        return picture;
    }

    /// <summary>
    /// The same picture as a Windows icon. The tray library cannot take a bitmap drawn in memory (it crashed the app at start),
    /// nor one with no file address, so the icon is handed over whole. It owns its handle; make a few, once.
    /// </summary>
    public static System.Drawing.Icon RenderIcon(TrayMarkSet marks, SummaryLevel level, TrayLook look)
    {
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(Render(marks, level, look)));
        using MemoryStream stream = new();
        encoder.Save(stream);
        stream.Position = 0;
        using System.Drawing.Bitmap bitmap = new(stream);
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using System.Drawing.Icon borrowed = System.Drawing.Icon.FromHandle(handle);
            return (System.Drawing.Icon)borrowed.Clone();   // a copy that owns its own handle, so the one above can go
        }
        finally
        {
            _ = NativeMethods.DestroyIcon(handle);
        }
    }

    /// <summary>Whether a point (in 16 pixel grid units from the badge's centre) is inside the mark of a level.</summary>
    private static bool InShape(SummaryLevel level, double x, double y, double ringWidth)
    {
        const double r = ShapeRadius;
        double d2 = (x * x) + (y * y);
        switch (level)
        {
            case SummaryLevel.Good:
                return d2 <= r * r;
            case SummaryLevel.Paused:
                double inner = r - ringWidth;
                return d2 <= r * r && d2 >= inner * inner;
            case SummaryLevel.Warning:
                // a triangle with its apex up: the apex at -r, the base at 0.8 r, the sides straight between
                if (y < -r || y > 0.8 * r) { return false; }
                double half = r * ((y + r) / (1.8 * r));
                return Math.Abs(x) <= half;
            default:
                return Math.Abs(x) + Math.Abs(y) <= r;
        }
    }

    /// <summary>Lays a colour over a pixel, <paramref name="cover"/> of it (0 to 1), on top of what is there.</summary>
    private static void Over(float[] px, int at, Color colour, float cover)
    {
        float a = colour.A / 255f * cover;
        float keep = 1 - a;
        px[at] = (colour.R / 255f * a) + (px[at] * keep);
        px[at + 1] = (colour.G / 255f * a) + (px[at + 1] * keep);
        px[at + 2] = (colour.B / 255f * a) + (px[at + 2] * keep);
        px[at + 3] = a + (px[at + 3] * keep);
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)Math.Round(v * 255f), 0, 255);

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr handle);
    }
}
