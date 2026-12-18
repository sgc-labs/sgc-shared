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

namespace Sgc.Shell;

/// <summary>
/// One hand-drawn pixel map of a tray mark: a square grid of characters, one per pixel, '.' for nothing. The text may be framed
/// with '|' at each end of a row, as the files beside an app's logo are.
/// </summary>
public sealed class TrayPixelMap
{
    private readonly string[] _rows;

    private TrayPixelMap(string[] rows) => (_rows, Size) = (rows, rows.Length);

    /// <summary>The width and the height, in pixels.</summary>
    public int Size { get; }

    /// <summary>The character at a pixel.</summary>
    public char At(int x, int y) => _rows[y][x];

    /// <summary>Reads a map; it must be square, at least 8 and at most 256 pixels, and nothing else.</summary>
    public static TrayPixelMap Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<string> rows = [];
        foreach (string raw in text.Split('\n'))
        {
            string row = raw.Trim().Trim('|');
            if (row.Length > 0) { rows.Add(row); }
        }
        if (rows.Count is < 8 or > 256) { throw new FormatException("A tray map is between 8 and 256 rows."); }
        if (rows.Any(r => r.Length != rows.Count)) { throw new FormatException("A tray map is as wide as it is high."); }
        return new TrayPixelMap([.. rows]);
    }
}

/// <summary>The maps of one look of a tray mark (for a dark taskbar, a light one, or high contrast) and the colour of each character.</summary>
public sealed class TrayMarkLook
{
    private readonly TrayPixelMap[] _maps;
    private readonly IReadOnlyDictionary<char, Color> _palette;

    /// <summary>Makes a look from at least one map and a palette that has a colour for every character the maps use.</summary>
    public TrayMarkLook(IEnumerable<TrayPixelMap> maps, IReadOnlyDictionary<char, Color> palette)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(palette);
        _maps = [.. maps.OrderBy(m => m.Size)];
        _palette = palette;
        if (_maps.Length == 0) { throw new ArgumentException("A look needs at least one map.", nameof(maps)); }
        foreach (TrayPixelMap map in _maps)
        {
            for (int y = 0; y < map.Size; y++)
            {
                for (int x = 0; x < map.Size; x++)
                {
                    char c = map.At(x, y);
                    if (c != '.' && !palette.ContainsKey(c)) { throw new ArgumentException($"The map has '{c}' and the palette has no colour for it.", nameof(palette)); }
                }
            }
        }
    }

    /// <summary>The sizes of the maps, smallest first.</summary>
    public IEnumerable<int> Sizes => _maps.Select(m => m.Size);

    /// <summary>The colour of a character (straight, not premultiplied: the surface of the gate is a tint with its own alpha).</summary>
    public Color ColourOf(char c) => _palette[c];

    /// <summary>
    /// Picks the map for <paramref name="size"/> pixels: the largest that divides it evenly (48 uses 24 doubled, not 16 tripled),
    /// else the nearest, the smaller on a tie. The painter gives each pixel the share of each map pixel it covers, so whole
    /// multiples keep hard edges and in-between sizes (28, 36) weight every map column the same.
    /// </summary>
    public TrayPixelMap MapFor(int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        return _maps
            .OrderBy(m => size % m.Size == 0 ? 0 : 1)
            .ThenBy(m => Math.Abs(size - m.Size))
            .ThenBy(m => m.Size)
            .First();
    }
}

/// <summary>The three looks of an app's tray mark: dark taskbar (the default), light taskbar, and high contrast.</summary>
/// <param name="HighContrast">One colour, which the painter takes from the system's text colour.</param>
public sealed record TrayMarkSet(TrayMarkLook Dark, TrayMarkLook Light, TrayMarkLook HighContrast);
