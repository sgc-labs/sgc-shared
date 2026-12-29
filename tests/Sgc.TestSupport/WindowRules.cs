// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml.Linq;

namespace Sgc.TestSupport;

/// <summary>Rules every window and menu of the family keeps (DESIGN_SYSTEM.md sections 5 and 12), for the tests of the library and of every
/// app: a window grows with the text size and has one main button at most, and a menu's entries each have a letter of their own.</summary>
public static class WindowRules
{
    /// <summary>The key of the family's window style, which makes a window grow with the text size.</summary>
    public const string WindowStyle = "Brand.Style.Window";

    /// <summary>The key of the filled button's style, the one a window's main button wears.</summary>
    public const string MainButtonStyle = "Brand.Style.Button.Primary";

    /// <summary>The windows in the .xaml files under <paramref name="source"/> that do not wear the family's window style, or that switch
    /// its growth off, by file name.</summary>
    /// <param name="source">A source folder; its bin and obj folders are left out.</param>
    /// <param name="looked">How many windows were looked at, so a test can tell a clean folder from an empty one.</param>
    public static IReadOnlyList<string> WindowsThatDoNotGrow(string source, out int looked)
    {
        List<string> off = [];
        looked = 0;
        foreach (string file in Repo.SourceFiles(source, ".xaml"))
        {
            XElement? root = XDocument.Load(file).Root;
            if (root is null || root.Name.LocalName != "Window") { continue; }
            looked++;
            string style = (string?)root.Attribute("Style") ?? string.Empty;
            bool grows = root.Attributes()
                .Where(a => a.Name.LocalName == "TextScale.Grows")
                .All(a => string.Equals(a.Value, "True", StringComparison.OrdinalIgnoreCase));
            if (style != $"{{DynamicResource {WindowStyle}}}" || !grows) { off.Add(Path.GetFileName(file)); }
        }
        return off;
    }

    /// <summary>The key of the link button's style.</summary>
    public const string LinkStyle = "Brand.Style.Button.Link";

    /// <summary>
    /// The files under <paramref name="source"/> that name the link button's style outside the places a link is allowed in
    /// (DESIGN_SYSTEM.md section 6), by file name. The notice strip and the state line bring their own links,
    /// so an app names the style in About only.
    /// </summary>
    /// <param name="source">A source folder; its bin and obj folders are left out.</param>
    /// <param name="places">The files that may name it.</param>
    public static IReadOnlyList<string> LinksElsewhere(string source, params string[] places) =>
        [.. Repo.SourceFiles(source, ".xaml").Concat(Repo.SourceFiles(source, ".cs"))
            .Where(file => !places.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)
                && File.ReadAllText(file).Contains(LinkStyle, StringComparison.Ordinal))
            .Select(file => Path.GetFileName(file))];

    /// <summary>The buttons in view that wear the filled style, by what they say.
    /// A window has one at most; two compete, and neither leads.</summary>
    /// <param name="window">The window, shown and laid out in the state to look at.</param>
    public static IReadOnlyList<string> MainButtons(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.TryFindResource(MainButtonStyle) is not Style main)
        {
            throw new InvalidOperationException($"{MainButtonStyle} is not in reach of {window.GetType().Name}: the test did "
                + "not give it the family's styles.");
        }
        return [.. Tree.Descendants<Button>(window)
            .Where(b => b.IsVisible && Wears(b.Style, main))
            .Select(b => b.Content?.ToString() ?? b.Name)];
    }

    /// <summary>
    /// The info glyphs whose note does not open right under their own row, empty when each does: a glyph without a note, a note that is
    /// not below its glyph, and one with something else between the two (DESIGN_SYSTEM.md section 6). Leaves every note as it was.
    /// </summary>
    /// <param name="window">The window, shown and laid out in the state to look at.</param>
    /// <param name="glyphs">Every InfoGlyphButton in view with the row it stands in (at large text a row takes two lines) and its Note,
    /// or null when it has none.</param>
    public static IReadOnlyList<string> NotesAwayFromTheirRow(Window window,
        IEnumerable<(ToggleButton Glyph, FrameworkElement Row, FrameworkElement? Note)> glyphs)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(glyphs);
        List<string> faults = [];
        foreach ((ToggleButton glyph, FrameworkElement row, FrameworkElement? note) in glyphs)
        {
            if (note is null) { faults.Add($"{glyph.Name}: no note"); continue; }
            bool? was = glyph.IsChecked;
            glyph.IsChecked = true;
            Looks.Settle(window);
            double foot = Place(row).Bottom, top = Place(note).Top;
            FrameworkElement? between = Tree.Descendants<FrameworkElement>(window).FirstOrDefault(e => e.IsVisible && e.ActualHeight > 0
                && e is Control or TextBlock { Text.Length: > 0 } && !note.IsAncestorOf(e)
                && Place(e).Top is double at && at >= foot - 0.5 && at < top - 0.5);
            if (!note.IsVisible) { faults.Add($"{glyph.Name}: its note does not show"); }
            else if (top < foot - 0.5) { faults.Add($"{glyph.Name}: its note is not below it"); }
            else if (between is not null)
            {
                faults.Add($"{glyph.Name}: {(between as TextBlock)?.Text ?? between.GetType().Name} stands before its note");
            }
            glyph.IsChecked = was;
            Looks.Settle(window);
        }
        return faults;

        Rect Place(FrameworkElement part) => part.TransformToAncestor(window).TransformBounds(new Rect(part.RenderSize));
    }

    /// <summary>What is wrong with a tray menu's access keys, empty when every entry has a letter and no letter is used twice.</summary>
    /// <param name="menu">The menu, with the entries of the state to look at. An entry marks its letter with an underscore before it
    /// ("_Settings").</param>
    public static IReadOnlyList<string> AccessKeyFaults(ContextMenu menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        List<string> faults = [];
        Dictionary<char, string> taken = [];
        foreach (string label in menu.Items.OfType<MenuItem>().Select(i => i.Header?.ToString() ?? ""))
        {
            char letter = char.ToUpperInvariant(new AccessText { Text = label }.AccessKey);
            if (letter == default) { faults.Add($"{label}: no letter"); }
            else if (!taken.TryAdd(letter, label)) { faults.Add($"{label}: {letter} is already {taken[letter]}'s"); }
        }
        return faults;
    }

    private static bool Wears(Style? style, Style wanted)
    {
        for (Style? s = style; s is not null; s = s.BasedOn) { if (ReferenceEquals(s, wanted)) { return true; } }
        return false;
    }
}
