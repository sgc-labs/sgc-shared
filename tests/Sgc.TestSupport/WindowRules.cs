// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

namespace Sgc.TestSupport;

/// <summary>Two rules every window of the family keeps (DESIGN_SYSTEM.md section 5), for the tests of the library and of every app: it grows with the text size, and it has one main button at most.</summary>
public static class WindowRules
{
    /// <summary>The key of the family's window style, which makes a window grow with the text size.</summary>
    public const string WindowStyle = "Brand.Style.Window";

    /// <summary>The key of the filled button's style, the one a window's main button wears.</summary>
    public const string MainButtonStyle = "Brand.Style.Button.Primary";

    /// <summary>The windows in the .xaml files under <paramref name="source"/> that do not wear the family's window style, or that switch its growth off, by file name.</summary>
    /// <param name="source">A source folder; its bin and obj folders are left out.</param>
    /// <param name="looked">How many windows were looked at, so a test can tell a clean folder from an empty one.</param>
    public static IReadOnlyList<string> WindowsThatDoNotGrow(string source, out int looked)
    {
        List<string> off = [];
        looked = 0;
        foreach (string file in Directory.EnumerateFiles(source, "*.xaml", SearchOption.AllDirectories))
        {
            string[] folders = Path.GetRelativePath(source, file).Split(Path.DirectorySeparatorChar);
            if (folders.Contains("bin", StringComparer.OrdinalIgnoreCase) || folders.Contains("obj", StringComparer.OrdinalIgnoreCase)) { continue; }
            XElement? root = XDocument.Load(file).Root;
            if (root is null || root.Name.LocalName != "Window") { continue; }
            looked++;
            string style = (string?)root.Attribute("Style") ?? string.Empty;
            bool grows = root.Attributes().Where(a => a.Name.LocalName == "TextScale.Grows").All(a => string.Equals(a.Value, "True", StringComparison.OrdinalIgnoreCase));
            if (style != $"{{DynamicResource {WindowStyle}}}" || !grows) { off.Add(Path.GetFileName(file)); }
        }
        return off;
    }

    /// <summary>The buttons in view that wear the filled style, by what they say. A window has one at most; two compete, and neither leads.</summary>
    /// <param name="window">The window, shown and laid out in the state to look at.</param>
    public static IReadOnlyList<string> MainButtons(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.TryFindResource(MainButtonStyle) is not Style main)
        {
            throw new InvalidOperationException($"{MainButtonStyle} is not in reach of {window.GetType().Name}: the test did not give it the family's styles.");
        }
        return [.. Tree.Descendants<Button>(window).Where(b => b.IsVisible && Wears(b.Style, main)).Select(b => b.Content?.ToString() ?? b.Name)];
    }

    private static bool Wears(Style? style, Style wanted)
    {
        for (Style? s = style; s is not null; s = s.BasedOn) { if (ReferenceEquals(s, wanted)) { return true; } }
        return false;
    }
}
