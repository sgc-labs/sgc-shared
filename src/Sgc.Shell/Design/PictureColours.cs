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

namespace Sgc.Shell.Design;

/// <summary>The colours <see cref="RingPicture"/> draws with, picked from the set its window uses.</summary>
internal sealed class PictureColours
{
    // Read once for each set and frozen, so any thread may draw with them. A read that fails is not kept.
    private static readonly Lazy<ResourceDictionary> s_file = new(Read, LazyThreadSafetyMode.PublicationOnly);

    private PictureColours(BrandMode mode, Brush page, Brush ink)
    {
        Mode = mode;
        Page = page;
        Ink = ink;
        bool high = mode == BrandMode.HighContrast;
        ResourceDictionary? set = high ? null : SetOf(mode);
        Brush Pick(string name, Brush own) => set is null ? own : (Brush)set[KeyOf(name)];
        Sky = Pick("Sky", page);
        FarGround = Pick("FarGround", page);
        Star = Pick("Star", page);
        RingLit = Pick("RingLit", ink);
        RingDark = Pick("RingDark", ink);
        InsideLit = Pick("InsideLit", page);
        InsideDark = Pick("InsideDark", page);
        EdgeLit = Pick("EdgeLit", page);
        EdgeDark = Pick("EdgeDark", page);
        Glow = Pick("Glow", page);
        Bloom = Pick("Bloom", page);
        Runner = Pick("Runner", ink);
        Path = Pick("Path", ink);
    }

    internal BrandMode Mode { get; }

    internal bool High => Mode == BrandMode.HighContrast;

    /// <summary>The window's own page, which the near ground is part of.</summary>
    internal Brush Page { get; }

    /// <summary>The window's text colour: every line of the picture in high contrast.</summary>
    internal Brush Ink { get; }

    internal Brush Sky { get; }

    internal Brush FarGround { get; }

    internal Brush Star { get; }

    internal Brush RingLit { get; }

    internal Brush RingDark { get; }

    internal Brush InsideLit { get; }

    internal Brush InsideDark { get; }

    internal Brush EdgeLit { get; }

    internal Brush EdgeDark { get; }

    internal Brush Glow { get; }

    internal Brush Bloom { get; }

    internal Brush Runner { get; }

    internal Brush Path { get; }

    /// <summary>The light set or the dark one, as the file has it.</summary>
    internal static ResourceDictionary SetOf(BrandMode mode) => (ResourceDictionary)s_file.Value[mode == BrandMode.Dark ? "Dark" : "Light"];

    /// <summary>
    /// The colours for <paramref name="element"/>, from the token set it stands in: a window's border has a width only in the high contrast set, and
    /// light text means the dark one.
    /// </summary>
    internal static PictureColours For(FrameworkElement element, Brush? page, Brush? ink)
    {
        page ??= SystemColors.WindowBrush;
        ink ??= SystemColors.WindowTextBrush;
        bool high = Contrast.IsHigh || (element.TryFindResource("Brand.WindowEdge") is Thickness edge && edge.Top > 0);
        bool dark = ink is SolidColorBrush text && page is SolidColorBrush paper && Bright(text.Color) > Bright(paper.Color);
        return new PictureColours(high ? BrandMode.HighContrast : dark ? BrandMode.Dark : BrandMode.Light, page, ink);
    }

    private static int Bright(Color c) => c.R + c.G + c.B;

    private static string KeyOf(string name) => "Brand.Picture." + name;

    private static ResourceDictionary Read()
    {
        _ = Application.Current;   // makes the pack: address work in a program with no Application of its own (a test)
        ResourceDictionary file = new() { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/BrandPicture.xaml", UriKind.Absolute) };
        foreach (ResourceDictionary set in file.Values)
        {
            foreach (object value in set.Values) { ((Freezable)value).Freeze(); }
        }
        return file;
    }
}
