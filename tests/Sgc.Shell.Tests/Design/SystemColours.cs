// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Media;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// Simulates Windows changing its colours while the app is open. Tests cannot change the PC's colours, so this edits
/// the copy WPF's <c>SystemColors</c> keeps and makes WPF drop it, as its message handler does on a colour change.
/// It uses WPF private members, so if WPF renames them, tests fail here with a clear message.
/// Tests run one at a time (<c>NoParallelTests.cs</c>), so nothing else reads the copy meanwhile; <see cref="Release"/> restores it.
/// </summary>
internal static class SystemColours
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;

    private static readonly Type Colours = typeof(SystemColors);
    private static (Color[] Colours, bool[] Valid)? s_saved;

    private static T Member<T>(string name) where T : class =>
        (Colours.GetField(name, Private)?.GetValue(null) as T)
        ?? throw new InvalidOperationException($"WPF no longer has SystemColors.{name}: update the test helper SystemColours.");

    private static int Slot(string name)
    {
        Type slots = Colours.GetNestedType("CacheSlot", BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("WPF no longer has SystemColors.CacheSlot: update the test helper SystemColours.");
        return (int)Enum.Parse(slots, name);
    }

    /// <summary>Makes WPF's copy of Windows' colours hold these, as if Windows had them, until <see cref="Release"/>.</summary>
    /// <param name="window">The window colour.</param>
    /// <param name="text">The window text colour.</param>
    /// <param name="highlight">The highlight colour.</param>
    internal static void Hold(Color window, Color text, Color highlight)
    {
        Color[] colours = Member<Color[]>("_colorCache");
        BitArray valid = Member<BitArray>("_colorCacheValid");
        s_saved ??= ((Color[])colours.Clone(), [.. valid.Cast<bool>()]);
        foreach ((string name, Color colour) in new[] { ("Window", window), ("WindowText", text), ("Highlight", highlight) })
        {
            colours[Slot(name)] = colour;
            valid[Slot(name)] = true;
        }
        WpfReadsThemeAgain(keep: true);   // drop what was built from the old copy (WPF keeps what it looked up), keeping this copy
    }

    /// <summary>Sets one more <paramref name="slot"/> (GrayText, HotTrack, HighlightText) in WPF's copy, as <see cref="Hold"/> does for
    /// three. Call <see cref="Hold"/> first so the copy is saved.</summary>
    internal static void HoldOther(string slot, Color colour)
    {
        Color[] colours = Member<Color[]>("_colorCache");
        BitArray valid = Member<BitArray>("_colorCacheValid");
        colours[Slot(slot)] = colour;
        valid[Slot(slot)] = true;
        WpfReadsThemeAgain(keep: true);
    }

    /// <summary>What WPF does when Windows says its colours changed:
    /// it drops its copy and what it built from it, and reads the colours again.</summary>
    internal static void WpfReadsThemeAgain() => WpfReadsThemeAgain(keep: false);

    private static void WpfReadsThemeAgain(bool keep)
    {
        Color[] colours = Member<Color[]>("_colorCache");
        BitArray valid = Member<BitArray>("_colorCacheValid");
        (Color, bool)[] held = [.. Enumerable.Range(0, colours.Length).Select(i => (colours[i], valid[i]))];
        Type resources = typeof(SystemColors).Assembly.GetType("System.Windows.SystemResources")
            ?? throw new InvalidOperationException("WPF no longer has SystemResources: update the test helper SystemColours.");
        MethodInfo invalidate = resources.GetMethod("InvalidateResources", Private, [typeof(bool)])
            ?? throw new InvalidOperationException("WPF no longer has SystemResources.InvalidateResources(bool): update "
                + "the test helper SystemColours.");
        MethodInfo forget = Colours.GetMethod("InvalidateCache", Private, Type.EmptyTypes)
            ?? throw new InvalidOperationException("WPF no longer has SystemColors.InvalidateCache(): update "
                + "the test helper SystemColours.");
        _ = forget.Invoke(null, null);
        _ = invalidate.Invoke(null, [true]);
        if (!keep) { return; }
        colours = Member<Color[]>("_colorCache");   // read again: WPF may have made new ones
        valid = Member<BitArray>("_colorCacheValid");
        for (int i = 0; i < colours.Length; i++)
        {
            colours[i] = held[i].Item1;
            valid[i] = held[i].Item2;
        }
    }

    /// <summary>Puts WPF's copy of Windows' colours back as it was before the test, and has WPF read them from Windows again.</summary>
    internal static void Release()
    {
        if (s_saved is { } saved)
        {
            Color[] colours = Member<Color[]>("_colorCache");
            BitArray valid = Member<BitArray>("_colorCacheValid");
            for (int i = 0; i < colours.Length; i++)
            {
                colours[i] = saved.Colours[i];
                valid[i] = saved.Valid[i];
            }
            s_saved = null;
        }
        WpfReadsThemeAgain();
    }
}
