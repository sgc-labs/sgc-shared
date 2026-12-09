// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Windows;
using System.Windows.Media;

namespace Sgc.Shell;

/// <summary>
/// The colours of the History charts (issues sgc-labs/MALP#8 and sgc-labs/MALP#4), worked out from the window's own text colour so they follow the light and
/// dark themes without the chart asking which one is on. One blue for use and one yellow for the allowance: a pair that stays apart
/// for people with red-green colour blindness, as the "Colour-blind safe" choice in the script's graph colours (issue sgc-labs/Chappaai#46). In a high
/// contrast theme nothing is blended or tinted: every colour is Windows' own, and the amount is also drawn as a height, never by
/// shade alone.
/// </summary>
public sealed class HistoryPalette
{
    /// <summary>How far each calendar shade (1 to 4) is blended from the surface toward the blue; shade 0 is the surface itself.</summary>
    private static readonly double[] s_blend = [0.0, 0.12, 0.24, 0.36, 0.48];

    private HistoryPalette(bool dark, bool high, Color surface, Color text, Color use, Color limit)
    {
        Dark = dark;
        High = high;
        Surface = surface;
        Text = text;
        Use = use;
        Limit = limit;
        var shades = new Color[s_blend.Length];
        for (int i = 0; i < shades.Length; i++) { shades[i] = high ? surface : Blend(surface, use, s_blend[i]); }
        Shades = shades;
    }

    /// <summary>True for a dark theme (light text).</summary>
    public bool Dark { get; }

    /// <summary>True for a high contrast theme.</summary>
    public bool High { get; }

    /// <summary>The window's colour, what the charts are drawn on.</summary>
    public Color Surface { get; }

    /// <summary>The text and line colour.</summary>
    public Color Text { get; }

    /// <summary>The bars: blue.</summary>
    public Color Use { get; }

    /// <summary>The allowance line: yellow, or the text colour in high contrast (a dashed line there).</summary>
    public Color Limit { get; }

    /// <summary>The five calendar shades, 0 (nothing used) to 4 (near the month's busiest day).</summary>
    public IReadOnlyList<Color> Shades { get; }

    /// <summary>
    /// The colours for the text colour given. A light text colour means a dark theme. With <paramref name="high"/>, Windows' own colours.
    /// </summary>
    /// <param name="text">The window's text colour; a missing or see-through one counts as dark text.</param>
    /// <param name="high">True in a high contrast theme.</param>
    public static HistoryPalette Resolve(Color? text, bool high)
    {
        if (high)
        {
            return new HistoryPalette(false, true, SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.WindowTextColor);
        }
        bool dark = text is Color t && t.A > 0 && Luminance(t) > 0.5;
        return dark
            ? new HistoryPalette(true, false, Color.FromRgb(0x20, 0x20, 0x20), Color.FromRgb(0xF3, 0xF3, 0xF3), Color.FromRgb(0x3D, 0x8B, 0xFF), Color.FromRgb(0xF2, 0xC2, 0x30))
            : new HistoryPalette(false, false, Color.FromRgb(0xF3, 0xF3, 0xF3), Color.FromRgb(0x1A, 0x1A, 0x1A), Color.FromRgb(0x1F, 0x5F, 0xBF), Color.FromRgb(0x9A, 0x70, 0x00));
    }

    /// <summary>The colour for a brush, or null when the brush is not one plain colour.</summary>
    /// <param name="brush">The window's text brush.</param>
    public static Color? ColorOf(Brush? brush) => brush is SolidColorBrush b ? b.Color : null;

    /// <summary>The colour of the calendar shade for a band (0 to 4; others are held to that range).</summary>
    /// <param name="band">The day's shade.</param>
    public Color Shade(int band) => Shades[Math.Clamp(band, 0, Shades.Count - 1)];

    /// <summary>The colour numbers and marks are drawn in on a cell: whichever of the text colour and its opposite reads better on it.</summary>
    /// <param name="background">The cell's colour.</param>
    public Color TextOn(Color background)
    {
        if (High) { return Text; }
        Color other = Dark ? Color.FromRgb(0, 0, 0) : Color.FromRgb(255, 255, 255);
        return Ratio(Text, background) >= Ratio(other, background) ? Text : other;
    }

    /// <summary>The contrast ratio of two colours as WCAG states it: 1 (none) to 21 (black on white).</summary>
    /// <param name="a">One colour.</param>
    /// <param name="b">The other.</param>
    public static double Ratio(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>The colour <paramref name="amount"/> (0 to 1) of the way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    /// <param name="from">The colour at 0.</param>
    /// <param name="to">The colour at 1.</param>
    /// <param name="amount">How far.</param>
    public static Color Blend(Color from, Color to, double amount)
    {
        double t = Math.Clamp(amount, 0, 1);
        static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromRgb(Mix(from.R, to.R, t), Mix(from.G, to.G, t), Mix(from.B, to.B, t));
    }

    /// <summary>The relative luminance of a colour (0 black, 1 white), as WCAG states it.</summary>
    /// <param name="c">The colour.</param>
    public static double Luminance(Color c)
    {
        static double Lin(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
}
