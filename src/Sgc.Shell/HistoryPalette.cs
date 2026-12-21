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
using Sgc.Shell.Design;

namespace Sgc.Shell;

/// <summary>
/// Colours for the History charts, from the family's tokens (DESIGN_SYSTEM section 2.1): the card the charts sit on, the text, and the two chart
/// colours <c>ChartUse</c> and <c>ChartLimit</c>. The window's text colour says which set: light text means the dark set, so the charts follow light
/// and dark themes. Blue marks use and yellow the allowance, a pair that stays distinct for red-green colour blindness. In high contrast every
/// colour is Windows' own, with no blending or tinting, and amounts are also drawn as heights, not shade alone.
/// </summary>
public sealed class HistoryPalette
{
    /// <summary>How far each calendar shade (1 to 4) is blended from the surface toward the blue; shade 0 is the surface itself.</summary>
    private static readonly double[] s_blend = [0.0, 0.12, 0.24, 0.36, 0.48];

    /// <summary>The light and dark sets' colours, read once from their token files (colours, not brushes, so any thread may use them).
    /// A read that fails is not kept: the next use reads again (publication-only, which caches no exception).</summary>
    private static readonly Lazy<Set> s_light = new(() => Set.Read(BrandMode.Light), LazyThreadSafetyMode.PublicationOnly),
        s_dark = new(() => Set.Read(BrandMode.Dark), LazyThreadSafetyMode.PublicationOnly);

    private HistoryPalette(bool dark, bool high, Color surface, Color text, Color use, Color limit, Color otherText)
    {
        Dark = dark;
        High = high;
        Surface = surface;
        Text = text;
        Use = use;
        Limit = limit;
        _otherText = otherText;
        var shades = new Color[s_blend.Length];
        for (int i = 0; i < shades.Length; i++) { shades[i] = high ? surface : Blend(surface, use, s_blend[i]); }
        Shades = shades;
    }

    /// <summary>The other set's text colour: what numbers are drawn in on a shade the text colour does not read on.</summary>
    private readonly Color _otherText;

    /// <summary>True for a dark theme (light text).</summary>
    public bool Dark { get; }

    /// <summary>True for a high contrast theme.</summary>
    public bool High { get; }

    /// <summary>The card's colour, what the charts are drawn on (<c>Card</c>).</summary>
    public Color Surface { get; }

    /// <summary>The text and line colour (<c>Text</c>).</summary>
    public Color Text { get; }

    /// <summary>The bars: blue (<c>ChartUse</c>).</summary>
    public Color Use { get; }

    /// <summary>The allowance line: yellow, or the text colour in high contrast (a dashed line there) (<c>ChartLimit</c>).</summary>
    public Color Limit { get; }

    /// <summary>The five calendar shades, 0 (nothing used) to 4 (near the month's busiest day).</summary>
    public IReadOnlyList<Color> Shades { get; }

    /// <summary>
    /// Picks the token set from the window's text colour: light text means the dark set; missing or see-through text counts as dark text.
    /// With <paramref name="high"/> (high contrast), uses Windows' own colours, as the high contrast set does.
    /// </summary>
    public static HistoryPalette Resolve(Color? text, bool high)
    {
        if (high)
        {
            return new HistoryPalette(false, true, SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.WindowTextColor, SystemColors.WindowTextColor);
        }
        bool dark = text is Color t && t.A > 0 && Luminance(t) > 0.5;
        Set own = dark ? s_dark.Value : s_light.Value, other = dark ? s_light.Value : s_dark.Value;
        return new HistoryPalette(dark, false, own.Card, own.Text, own.Use, own.Limit, other.Text);
    }

    /// <summary>The colour for a brush, or null when the brush is not one plain colour.</summary>
    /// <param name="brush">The window's text brush.</param>
    public static Color? ColorOf(Brush? brush) => brush is SolidColorBrush b ? b.Color : null;

    /// <summary>The colour of the calendar shade for a band (0 to 4; others are held to that range).</summary>
    /// <param name="band">The day's shade.</param>
    public Color Shade(int band) => Shades[Math.Clamp(band, 0, Shades.Count - 1)];

    /// <summary>The colour numbers and marks are drawn in on a cell: whichever of the text colour and the other set's text colour reads better on it.</summary>
    /// <param name="background">The cell's colour.</param>
    public Color TextOn(Color background)
    {
        if (High) { return Text; }
        return Ratio(Text, background) >= Ratio(_otherText, background) ? Text : _otherText;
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

    /// <summary>One token set's colours for the charts.</summary>
    private readonly record struct Set(Color Card, Color Text, Color Use, Color Limit)
    {
        internal static Set Read(BrandMode mode)
        {
            ResourceDictionary tokens = BrandTheme.Tokens(mode);
            Color Token(string name) => ((SolidColorBrush)tokens["Brand." + name]).Color;
            return new Set(Token("Card"), Token("Text"), Token("ChartUse"), Token("ChartLimit"));
        }
    }
}
