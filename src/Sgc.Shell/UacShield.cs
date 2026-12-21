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
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sgc.Shell;

/// <summary>
/// The Windows UAC shield (the stock "security shield" icon, SIID_SHIELD = 77 of SHSTOCKICONID), which Windows' own guideline puts on a button whose task
/// asks for permission straight away: "If all paths of a wizard and page flow require elevation, display the UAC shield at the task's entry point"
/// (Microsoft Learn, "User Account Control", Windows UX guidelines). A button wears it when pressing it always makes Windows ask: the setup's job button, a
/// question's "yes" that ends in the permission prompt (<see cref="ConfirmCopy.AsksForPermission"/>), a footer action that does so (<see cref="ActionButton.Dress"/>).
/// It is the system's own picture, so it follows Windows' theme, and it is read at each screen's own size, so no screen is shown a small picture stretched:
/// <c>SHGetStockIconInfo</c> with <c>SHGSI_ICONLOCATION</c> says which file and icon Windows uses for the shield, and <c>SHDefExtractIconW</c> reads that icon at the
/// size asked for (both Microsoft Learn, shellapi.h and shlobj_core.h; Windows Vista and Windows XP and later).
/// </summary>
public static class UacShield
{
    private const int StockIdShield = 77;
    private const uint IconLocation = 0x0;   // SHGSI_ICONLOCATION: the file and the icon's place in it, and no icon handle
    private const int MaxPath = 260;

    /// <summary>The side of the shield in device-independent pixels: 16 at 100%, the size of a small icon, which does not grow with text size.</summary>
    public const double Side = 16;

    private static readonly Dictionary<int, ImageSource?> s_read = [];
    private static readonly object s_lock = new();
    private static (string File, int Index)? s_where;
    private static bool s_located;

    /// <summary>The shield at 100% (16 by 16), or null when Windows will not give it (a button then has no shield, and nothing else changes).</summary>
    public static ImageSource? Picture => PictureAt(1.0);

    /// <summary>
    /// The shield read at the device pixels of a screen at <paramref name="scale"/> (1 for 100%, 1.5 for 150%): <see cref="Side"/> times the scale, rounded, so drawn
    /// <see cref="Side"/> wide it is shown pixel for pixel. Frozen, so any thread may draw it; read once per size. Null when Windows will not give it.
    /// </summary>
    public static ImageSource? PictureAt(double scale)
    {
        int pixels = PixelsAt(scale);
        lock (s_lock)
        {
            if (s_read.TryGetValue(pixels, out ImageSource? known)) { return known; }
            ImageSource? read;
            try { read = Read(pixels); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or ArgumentException or COMException or Win32Exception) { read = null; }
            s_read[pixels] = read;
            return read;
        }
    }

    /// <summary>The shield's side in device pixels on a screen at <paramref name="scale"/>: 16 at 100%, 20 at 125%, 24 at 150%, 32 at 200%.</summary>
    public static int PixelsAt(double scale) => Math.Max(1, (int)Math.Round(Side * (scale > 0 && scale < 64 ? scale : 1.0), MidpointRounding.AwayFromZero));

    /// <summary>
    /// The content template of a button that wears the shield: the shield (<see cref="UacShieldMark"/>), 16 by 16 and eight pixels before the label, which is still
    /// the button's content and its spoken name. A template belongs to the thread that made it, so each button gets its own. Null when Windows gives no shield.
    /// </summary>
    public static DataTemplate? CreateLabelTemplate()
    {
        if (Picture is null) { return null; }
        FrameworkElementFactory mark = new(typeof(UacShieldMark));
        mark.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
        mark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        FrameworkElementFactory label = new(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new Binding());
        label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        FrameworkElementFactory row = new(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        row.AppendChild(mark);
        row.AppendChild(label);
        return new DataTemplate { VisualTree = row };
    }

    private static (string File, int Index)? Where()
    {
        if (s_located) { return s_where; }
        s_located = true;
        StockIconInfo info = new() { Size = (uint)Marshal.SizeOf<StockIconInfo>() };
        if (NativeMethods.SHGetStockIconInfo(StockIdShield, IconLocation, ref info) == 0 && !string.IsNullOrEmpty(info.Path)) { s_where = (info.Path, info.IconIndex); }
        return s_where;
    }

    private static BitmapSource? Read(int pixels)
    {
        if (Where() is not { } where) { return null; }
        // the size asked for is in the low word; no small icon is asked for. S_FALSE (1) means the file has no such icon.
        if (NativeMethods.SHDefExtractIconW(where.File, where.Index, 0, out IntPtr icon, IntPtr.Zero, (uint)pixels) != 0 || icon == IntPtr.Zero) { return null; }
        try
        {
            BitmapSource picture = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();   // the icon is destroyed below; the picture has its own copy of the pixels
            return picture;
        }
        finally { _ = NativeMethods.DestroyIcon(icon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StockIconInfo
    {
        public uint Size;
        public IntPtr Icon;
        public int SysImageIndex;
        public int IconIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)]
        public string Path;
    }

    private static class NativeMethods
    {
        [DllImport("shell32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int SHGetStockIconInfo(int id, uint flags, ref StockIconInfo info);

        [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int SHDefExtractIconW(string file, int index, uint flags, out IntPtr large, IntPtr small, uint sizes);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr icon);
    }
}

/// <summary>
/// The UAC shield as drawn on a button (<see cref="UacShield.CreateLabelTemplate"/>): <see cref="UacShield.Side"/> by <see cref="UacShield.Side"/>, drawn from the picture
/// Windows gives at the device pixels of the screen it is on, and drawn again from the right picture when the window moves to a screen at another scale.
/// </summary>
public sealed class UacShieldMark : FrameworkElement
{
    /// <summary>A shield 16 by 16, kept on whole device pixels.</summary>
    public UacShieldMark()
    {
        Width = UacShield.Side;
        Height = UacShield.Side;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        Focusable = false;
    }

    /// <summary>The picture this mark draws at its present scale, or null when Windows gives no shield.</summary>
    public ImageSource? Shown => UacShield.PictureAt(VisualTreeHelper.GetDpi(this).DpiScaleX);

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (Shown is { } picture) { drawingContext.DrawImage(picture, new Rect(0, 0, UacShield.Side, UacShield.Side)); }
    }
}
