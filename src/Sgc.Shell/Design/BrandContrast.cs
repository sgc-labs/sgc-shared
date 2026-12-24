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
using System.Windows.Media;

namespace Sgc.Shell.Design;

/// <summary>
/// A foreground token drawn on a background token, and the least contrast ratio it needs (WCAG 2.2): 4.5 to 1 for text,
/// 3 to 1 for shapes a person must see. Token names omit the <c>Brand.</c> prefix; <c>Use</c> says what the pairing is for.
/// <c>Under</c> is the surface seen through a background that is not opaque.
/// </summary>
public sealed record BrandPairing(string Foreground, string Background, double Minimum, string Use, string? Under = null);

/// <summary>
/// The design's colour pairings and their contrast check, in one place so the tests and the design document's generated table agree.
/// High contrast has no colours of its own: each token is one of Windows' colours, and the same pairings are tested on Windows' four contrast themes (<c>ContrastTableTests</c>).
/// </summary>
public static class BrandContrast
{
    /// <summary>The least ratio for text.</summary>
    public const double Text = 4.5;

    /// <summary>The least ratio for a shape a person must see (an edge, a state, a focus ring).</summary>
    public const double Shape = 3.0;

    /// <summary>Every pairing the design uses, for the light and the dark sets alike.</summary>
    public static IReadOnlyList<BrandPairing> Pairings { get; } =
    [
        new("Text", "Window", Text, "body text on the window"),
        new("Text", "Card", Text, "body text on a card"),
        new("Text", "Well", Text, "text in a sunken area"),
        new("TextSecondary", "Window", Text, "notes and units on the window"),
        new("TextSecondary", "Card", Text, "notes and units on a card"),
        new("TextSecondary", "Well", Text, "notes in a sunken area"),
        new("AccentText", "Window", Text, "quiet buttons and Learn more on the window"),
        new("AccentText", "Card", Text, "quiet buttons and Learn more on a card"),
        new("QuietEdge", "Window", Shape, "the outline of a quiet button on the window"),
        new("QuietEdge", "Card", Shape, "the outline of a quiet button on a card"),
        new("QuietEdge", "Well", Shape, "the outline of a quiet button in a sunken area"),
        new("DangerText", "Window", Text, "removal buttons on the window"),
        new("DangerText", "Card", Text, "removal buttons on a card"),
        new("OnAccent", "Accent", Text, "primary button label"),
        new("OnAccent", "AccentHover", Text, "primary button label, hovered"),
        new("OnAccent", "AccentPressed", Text, "primary button label, pressed"),
        new("HeaderText", "Header", Text, "the name in the brand header, and its links"),
        new("HeaderMuted", "Header", Text, "the edged header button's edge and the line under the version, on the band"),
        new("HeaderText", "HeaderHover", Text, "a header link, hovered"),
        new("HeaderText", "HeaderPressed", Text, "a header link, pressed"),
        new("HeaderMuted", "HeaderHover", Shape, "the edged header button, hovered"),
        new("HeaderMuted", "HeaderPressed", Shape, "the edged header button, pressed"),
        new("OnHeaderButton", "HeaderButtonHover", Text, "a title bar button and its keyboard ring over the band, hovered"),
        new("OnHeaderButton", "HeaderButtonPressed", Text, "a title bar button and its keyboard ring over the band, pressed or with its menu open"),
        new("HeaderInactive", "Header", Text, "a title bar button over the band while another window is in use"),
        new("TitleBarText", "TitleBar", Text, "the window's name and the buttons' signs in the title bar"),
        new("TitleBarText", "TitleBarSky", Text, "the same over the picture"),
        new("TitleBarMuted", "TitleBar", Text, "the window's name while another window is in use"),
        new("TitleBarMuted", "TitleBarSky", Text, "the same over the picture"),
        new("TitleBarInactive", "TitleBar", Text, "a title bar button while another window is in use"),
        new("TitleBarInactive", "TitleBarSky", Text, "the same over the picture"),
        new("OnTitleBarButton", "TitleBarButtonHover", Text, "a title bar button and its keyboard ring, hovered", "TitleBar"),
        new("OnTitleBarButton", "TitleBarButtonHover", Text, "the same over the picture, hovered", "TitleBarSky"),
        new("OnTitleBarButton", "TitleBarButtonPressed", Text, "a title bar button and its keyboard ring, pressed or with its menu open", "TitleBar"),
        new("OnTitleBarButton", "TitleBarButtonPressed", Text, "the same over the picture, pressed or with its menu open", "TitleBarSky"),
        new("OnTitleBarClose", "HeaderCloseHover", Text, "Close in the title bar, hovered"),
        new("OnTitleBarClose", "HeaderClosePressed", Text, "Close in the title bar, pressed"),
        new("AccentText", "Well", Text, "quiet buttons, Learn more and the info glyph, hovered"),
        new("DangerText", "Well", Text, "removal buttons, hovered"),
        new("Text", "Pressed", Text, "secondary button label, pressed"),
        new("AccentText", "Pressed", Text, "quiet button label, pressed"),
        new("DangerText", "Pressed", Text, "removal button label, pressed"),
        new("Accent", "Window", Shape, "primary button, switch and the progress bar's fill on the window"),
        new("Accent", "Card", Shape, "primary button, switch and the progress bar's fill on a card"),
        new("AccentHover", "Window", Shape, "primary button on the window, hovered"),
        new("AccentHover", "Card", Shape, "primary button on a card, hovered"),
        new("AccentPressed", "Window", Shape, "primary button on the window, pressed"),
        new("AccentPressed", "Card", Shape, "primary button on a card, pressed"),
        new("BorderControl", "Window", Shape, "edge of a control on the window"),
        new("BorderControl", "Card", Shape, "edge of a control on a card, and the ring on a menu's marked row"),
        new("BorderControl", "Well", Shape, "edge of a control in a sunken area, and the ring on a menu's marked row"),
        new("Focus", "Window", Shape, "keyboard focus ring on the window"),
        new("Focus", "Card", Shape, "keyboard focus ring on a card"),
        new("FocusOnHeader", "Header", Shape, "keyboard focus ring on the dark band (Settings and About)"),
        new("FocusOnTitleBar", "TitleBar", Shape, "keyboard focus ring in the title bar"),
        new("FocusOnTitleBar", "TitleBarSky", Shape, "the same over the picture"),
        new("Good", "Window", Shape, "working shape on the window"),
        new("Good", "Card", Shape, "working shape on a card"),
        new("Paused", "Window", Shape, "not helping shape on the window"),
        new("Paused", "Card", Shape, "not helping shape on a card"),
        new("Warning", "Window", Shape, "warning shape on the window"),
        new("Warning", "Card", Shape, "warning shape on a card"),
        new("Problem", "Window", Shape, "not working shape on the window"),
        new("Problem", "Card", Shape, "not working shape on a card"),
        new("GoodOnHeader", "Header", Shape, "working shape on the dark band (an app's About)"),
        new("PausedOnHeader", "Header", Shape, "not helping shape on the dark band (an app's About)"),
        new("WarningOnHeader", "Header", Shape, "warning shape on the dark band (an app's About)"),
        new("ProblemOnHeader", "Header", Shape, "not working shape on the dark band (an app's About)"),
        new("KnobOn", "Accent", Shape, "switch knob when on"),
        new("KnobOn", "TextDisabled", Shape, "switch knob when on and greyed out, on its grey track"),
        new("KnobOff", "Well", Shape, "switch knob when off, in a sunken area"),
        new("KnobOff", "Card", Shape, "switch knob when off, on a card"),
        new("Blue", "Header", Shape, "the hairline's blue end on the header"),
        new("Orange", "Header", Shape, "the hairline's orange end on the header"),
        new("Blue", "Window", Shape, "the working emblem's ring on the window"),
        new("PictureRingDark", "PictureSky", Shape, "the picture's dark ring on its sky (the lit one is a gradient in dark: RingPictureTests measures it as drawn)"),
        new("PictureRingDark", "Window", Shape, "the picture's dark ring on the near ground"),
        new("ChartUse", "Card", Shape, "the history charts' bars on a card"),
        new("ChartUse", "Window", Shape, "the history charts' bars on the window"),
        new("ChartLimit", "Card", Shape, "the history chart's allowance line on a card"),
        new("ChartLimit", "Window", Shape, "the history chart's allowance line on the window"),
        new("ChartSecond", "Card", Shape, "the live graph's upload line on a card"),
        new("ChartSecond", "Window", Shape, "the live graph's upload line on the window"),
    ];

    /// <summary>
    /// The tokens the styles draw as an edge or a line that no pairing checks, and why: an edge that only decorates, or belongs to a control that is off, is not
    /// asked for 3 to 1 by WCAG 2.2 (1.4.11, non-text contrast), and nothing a person needs is told by these alone. A test fails when a style draws a line in a
    /// token that is neither here nor the drawn side of a pairing.
    /// </summary>
    public static IReadOnlyDictionary<string, string> UncheckedLines { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Border"] = "the edge of a card, a stat tile, the footer bar, a divider, a menu separator and the hero's disc, which are decoration (the cards also differ by their "
            + "surface and shadow, and what they hold is told by its words). A stat tile whose figure is "
            + "cut takes the keyboard, but only to show the whole figure in a tooltip; pressing it does nothing, and while it has the keyboard the focus ring "
            + "(Focus, checked on the window and on a card) marks it",
        ["TitleBarLine"] = "the line under the title bar while the page under it is scrolled, which is decoration: the scroll bar tells it",
        ["BorderDisabled"] = "the edge of a button or number box that is off, which WCAG exempts (Windows' disabled colour in high contrast, as its text)",
        ["Hairline"] = "a gradient: its two ends are checked as Blue and Orange",
        ["Ring"] = "clear in the light and dark sets; Windows' text colour in high contrast, whose pairs are Windows' own",
        ["RingDisabled"] = "the edge of a quiet button that is off, which WCAG exempts: clear in the light and dark sets, Windows' disabled colour in high contrast",
        ["TextDisabled"] = "the edge of a disabled switch and of a disabled edged button on the dark band, which WCAG exempts",
    };

    /// <summary>The colour seen where one that may be see-through lies on an opaque one.</summary>
    /// <param name="top">The upper colour.</param>
    /// <param name="under">The opaque colour under it.</param>
    public static Color Over(Color top, Color under)
    {
        byte Mix(byte a, byte b) => (byte)Math.Round(((a * top.A) + (b * (255 - top.A))) / 255.0);
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    /// <summary>The WCAG contrast ratio of two opaque colours, 1 to 21.</summary>
    /// <param name="a">One colour.</param>
    /// <param name="b">The other.</param>
    public static double Ratio(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
    }
}
