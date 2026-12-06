// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sgc.Shell.Design;

/// <summary>
/// Colours a window's own title bar the brand's dark surface, so it and the <see cref="BrandHeader"/> under it read as one band (Windows 11, build
/// 22000 and later; on anything older, or in high contrast, nothing changes and the title bar is Windows' own). The title bar keeps Windows' buttons,
/// keyboard handling and screen reader behaviour: only its colours are set.
/// </summary>
public static class BrandTitleBar
{
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;
    private const int ColorDefault = -1;
    private const int FirstBuildWithCaptionColours = 22000;

    /// <summary>The title bar's colour, as the brand surface <c>#1E2227</c> in the order Windows wants (blue, green, red).</summary>
    internal const int Surface = 0x27221E;

    /// <summary>The title text's colour, <c>#F2F4F6</c>.</summary>
    internal const int Text = 0xF6F4F2;

    /// <summary>The window's edge, <c>#2B3037</c>.</summary>
    internal const int Edge = 0x37302B;

    /// <summary>Whether this Windows can colour a title bar.</summary>
    public static bool IsSupported => s_supported ?? Environment.OSVersion.Version.Build >= FirstBuildWithCaptionColours;

    /// <summary>For the tests: whether this Windows is taken to colour a title bar, whatever the build, and who is told each attribute set (on this thread).</summary>
    [ThreadStatic]
    private static bool? s_supported;

    [ThreadStatic]
    private static List<(IntPtr Window, int Attribute, int Value, int Result)>? s_set;

    /// <summary>Records every title bar attribute set on this thread, and takes the title bar as colourable on any build, until the returned object is disposed.</summary>
    internal static IDisposable Watch(List<(IntPtr Window, int Attribute, int Value, int Result)> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        (bool? supported, List<(IntPtr, int, int, int)>? set) = (s_supported, s_set);
        (s_supported, s_set) = (true, into);
        return new Undo(() => (s_supported, s_set) = (supported, set));
    }

    /// <summary>For the tests: takes this Windows as one that cannot colour a title bar (Windows 10), on this thread, until the returned object is disposed.</summary>
    internal static IDisposable PretendOlderWindows()
    {
        bool? supported = s_supported;
        s_supported = false;
        return new Undo(() => s_supported = supported);
    }

    internal const int AttributeUseImmersiveDarkMode = UseImmersiveDarkMode;

    internal const int AttributeBorderColor = BorderColor;

    internal const int AttributeCaptionColor = CaptionColor;

    internal const int AttributeTextColor = TextColor;

    /// <summary>The colour Windows is told to use for "its own" (high contrast).</summary>
    internal const int Default = ColorDefault;

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>Colours the window's title bar now (or as soon as it has a handle). It does this once: a window that stays open while high contrast is switched on or off calls it again (About and the progress window do).</summary>
    /// <param name="window">The window.</param>
    /// <param name="mode">The set the window wears: high contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">True when the window's own <see cref="BrandHeader"/> already says the name, so the title bar's text is drawn in the bar's colour (the window keeps its Title for the taskbar and screen readers).
    /// In high contrast, where Windows draws the title bar and its title, the band leaves its name out instead, and shows it again when the brand's bar comes back.</param>
    public static void Apply(Window window, BrandMode mode, bool hideTitle = false) => Apply(window, () => mode, hideTitle);

    /// <summary>
    /// Colours the window's title bar in the set <paramref name="mode"/> gives at the moment it is coloured: now, or when the window gets its handle. A window made in one
    /// set and shown after Windows switched high contrast on or off is coloured in the set Windows asks for when it is shown, not the one it was made in (sgc-labs/Chappaai#241).
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="mode">What gives the set the window wears: high contrast gets Windows' own title bar.</param>
    /// <param name="hideTitle">As in the other overload.</param>
    public static void Apply(Window window, Func<BrandMode> mode, bool hideTitle = false)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(mode);
        if (!IsSupported) { return; }
        void Set()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) { return; }
            bool brand = mode() != BrandMode.HighContrast;
            _ = Dwm(handle, UseImmersiveDarkMode, brand ? 1 : 0);
            _ = Dwm(handle, CaptionColor, brand ? Surface : ColorDefault);
            _ = Dwm(handle, TextColor, brand ? (hideTitle ? Surface : Text) : ColorDefault);
            _ = Dwm(handle, BorderColor, brand ? Edge : ColorDefault);
            if (hideTitle) { window.SetValue(WindowsSaysNameProperty, !brand); }
        }
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) { Set(); }
        else { window.SourceInitialized += (_, _) => Set(); }
    }

    /// <summary>
    /// True on a window that asked to hide its title while its title bar is Windows' own (high contrast), where Windows shows the title, which is the name. It is
    /// inherited, so every <see cref="BrandHeader"/> in the window leaves its name out, one added later or made by a template too, until the brand's bar comes back
    /// (sgc-shared#1, as sgc-labs/Chappaai#249 did before Windows 11). The window keeps its Title for the taskbar and screen readers.
    /// </summary>
    internal static readonly DependencyProperty WindowsSaysNameProperty = DependencyProperty.RegisterAttached(
        "WindowsSaysName", typeof(bool), typeof(BrandTitleBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, (d, _) => (d as BrandHeader)?.CoerceValue(BrandHeader.ShowNameProperty)));

    /// <summary>Whether Windows' own title bar already shows the name of the window <paramref name="element"/> is in.</summary>
    internal static bool GetWindowsSaysName(DependencyObject element) => (bool)element.GetValue(WindowsSaysNameProperty);

    private static int Dwm(IntPtr window, int attribute, int value)
    {
        int asked = value;
        int result = NativeMethods.DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));
        s_set?.Add((window, attribute, asked, result));
        return result;
    }

    private static class NativeMethods
    {
        [DllImport("dwmapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
