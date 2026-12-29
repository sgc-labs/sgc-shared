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
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sgc.Shell;

/// <summary>
/// The Windows UAC shield (SIID_SHIELD), which Windows' guideline puts on a button whose task asks for permission straight away (Microsoft
/// Learn, "User Account Control", Windows UX guidelines). A button wears it when pressing it always makes Windows ask.
/// <para>It is the system's own picture, read at each screen's own size, so none is stretched: <c>SHGetStockIconInfo</c> with
/// <c>SHGSI_ICONLOCATION</c> says which file and icon Windows uses, and <c>SHDefExtractIconW</c> reads that icon at the size asked
/// for.</para>
/// </summary>
public static class UacShield
{
    private const int StockIdShield = 77;
    private const uint IconLocation = 0x0;   // SHGSI_ICONLOCATION: the file and the icon's place in it, and no icon handle
    private const int MaxPath = 260;

    /// <summary>
    /// The side of the shield in device-independent pixels: 16 at 100%, the size of a small icon, which does not grow with text size unless
    /// the app asks for it (<see cref="GrowsWithText"/>).
    /// </summary>
    public const double Side = 16;

    /// <summary>
    /// Whether the shields of this app grow with Windows' Text size, to <see cref="MostGrowth"/>. Off unless the app sets it, before its
    /// first window.
    /// </summary>
    public static bool GrowsWithText { get; set; }

    /// <summary>The most a shield grows then: as much as the mark in the title bar.</summary>
    internal const double MostGrowth = Design.WindowBar.MostGrowth;

    private static readonly Dictionary<int, ImageSource?> s_read = [];
    private static readonly Dictionary<(int Side, int Grow), BitmapSource> s_edges = [];
    private static readonly object s_lock = new();
    private static (string File, int Index)? s_where;
    private static bool s_located;

    /// <summary>The shield at 100% (16 by 16), or null when Windows will not give it; a button then has no shield.</summary>
    public static ImageSource? Picture => PictureAt(1.0);

    /// <summary>
    /// The shield read at the device pixels of a screen at <paramref name="scale"/> (1.5 for 150%), so drawn <see cref="Side"/> wide it is
    /// shown pixel for pixel. Frozen, so any thread may draw it; read once per size. Null when Windows will not give it.
    /// </summary>
    public static ImageSource? PictureAt(double scale)
    {
        int pixels = PixelsAt(scale);
        lock (s_lock)
        {
            if (s_read.TryGetValue(pixels, out ImageSource? known)) { return known; }
            ImageSource? read;
            try { read = Read(pixels); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException
                or ArgumentException or COMException or Win32Exception)
            {
                read = null;
            }
            s_read[pixels] = read;
            return read;
        }
    }

    /// <summary>
    /// The shield's side in device pixels on a screen at <paramref name="scale"/>: 16 at 100%, 20 at 125%, 24 at 150%, 32 at 200%.
    /// </summary>
    public static int PixelsAt(double scale) => Math.Max(1, (int)Math.Round(Side * Usable(scale), MidpointRounding.AwayFromZero));

    /// <summary>
    /// Whether a button's shield wears a keyline: a thin outline round the shield's own shape, in the colour of the button's label. The
    /// primary button's style sets it, since the shield's blue half is lost on the accent fill, and in high contrast every button's style
    /// does. Inherited, so the shield inside the button's label template reads it.
    /// </summary>
    public static readonly DependencyProperty EdgedProperty = DependencyProperty.RegisterAttached(
        "Edged", typeof(bool), typeof(UacShield),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether the shields inside <paramref name="element"/> wear a keyline.</summary>
    public static bool GetEdged(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(EdgedProperty);
    }

    /// <summary>Sets whether the shields inside <paramref name="element"/> wear a keyline.</summary>
    public static void SetEdged(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(EdgedProperty, value);
    }

    /// <summary>
    /// The keyline's width in device pixels on a screen at <paramref name="scale"/>: one at 100%, two at 150% and 200%, so it looks about
    /// one pixel wide at any scale.
    /// </summary>
    public static int EdgePixelsAt(double scale) => Math.Max(1, (int)Math.Round(Usable(scale), MidpointRounding.AwayFromZero));

    /// <summary>
    /// The keyline's shape at <paramref name="scale"/>: the shield's own shape grown by <see cref="EdgePixelsAt"/> device pixels on every
    /// side, on a square that much bigger. White, so only its alpha counts: it is a mask over the label's colour. Frozen; read once per
    /// size; null when Windows gives no shield.
    /// </summary>
    public static BitmapSource? EdgeAt(double scale)
    {
        if (PictureAt(scale) is not BitmapSource shield) { return null; }
        int grow = EdgePixelsAt(scale);
        lock (s_lock)
        {
            if (s_edges.TryGetValue((shield.PixelWidth, grow), out BitmapSource? known)) { return known; }
            BitmapSource edge = Grown(shield, grow);
            s_edges[(shield.PixelWidth, grow)] = edge;
            return edge;
        }
    }

    private static double Usable(double scale) => scale > 0 && scale < 64 ? scale : 1.0;

    private static BitmapSource Grown(BitmapSource shield, int grow)
    {
        int side = shield.PixelWidth, height = shield.PixelHeight;
        byte[] source = new byte[side * height * 4];
        new FormatConvertedBitmap(shield, PixelFormats.Bgra32, null, 0).CopyPixels(source, side * 4, 0);
        int outSide = side + (2 * grow), outHeight = height + (2 * grow);
        byte[] grown = new byte[outSide * outHeight * 4];
        for (int y = 0; y < outHeight; y++)
        {
            for (int x = 0; x < outSide; x++)
            {
                byte alpha = 0;
                for (int dy = -grow; dy <= grow; dy++)
                {
                    for (int dx = -grow; dx <= grow; dx++)
                    {
                        // a round pen: a corner further than the width (and a half) is left out
                        if ((dx * dx) + (dy * dy) > (grow * grow) + grow) { continue; }
                        int sx = x - grow + dx, sy = y - grow + dy;
                        if (sx < 0 || sy < 0 || sx >= side || sy >= height) { continue; }
                        alpha = Math.Max(alpha, source[(((sy * side) + sx) * 4) + 3]);
                    }
                }
                int i = ((y * outSide) + x) * 4;
                grown[i] = grown[i + 1] = grown[i + 2] = 255;
                grown[i + 3] = alpha;
            }
        }
        BitmapSource edge = BitmapSource.Create(outSide, outHeight, 96, 96, PixelFormats.Bgra32, null, grown, outSide * 4);
        edge.Freeze();
        return edge;
    }

    /// <summary>
    /// The content template of a button that wears the shield: the shield (<see cref="UacShieldMark"/>), eight pixels before the label,
    /// which is still the button's content and its spoken name. A template belongs to the thread that made it, so each button gets its own.
    /// Null when Windows gives no shield.
    /// </summary>
    public static DataTemplate? CreateLabelTemplate() => CreateLabelTemplate(accessKey: false);

    /// <summary>
    /// The same template, with the label's first letter as its access key where it is asked for
    /// (<see cref="ActionButton.CreateAccessKeyLabel"/>).
    /// </summary>
    internal static DataTemplate? CreateLabelTemplate(bool accessKey)
    {
        if (Picture is null) { return null; }
        FrameworkElementFactory mark = new(typeof(UacShieldMark));
        mark.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
        mark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        FrameworkElementFactory label = accessKey ? ActionButton.CreateAccessKeyLabel() : new(typeof(TextBlock));
        if (!accessKey) { label.SetBinding(TextBlock.TextProperty, new Binding()); }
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
        if (NativeMethods.SHGetStockIconInfo(StockIdShield, IconLocation, ref info) == 0 && !string.IsNullOrEmpty(info.Path))
        {
            s_where = (info.Path, info.IconIndex);
        }
        return s_where;
    }

    private static BitmapSource? Read(int pixels)
    {
        if (Where() is not { } where) { return null; }
        // the size asked for is in the low word; no small icon is asked for. S_FALSE (1) means the file has no such icon.
        if (NativeMethods.SHDefExtractIconW(where.File, where.Index, 0, out IntPtr icon, IntPtr.Zero, (uint)pixels) != 0
            || icon == IntPtr.Zero)
        {
            return null;
        }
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
/// The UAC shield as drawn on a button (<see cref="UacShield.CreateLabelTemplate"/>), from the picture Windows gives at the device pixels
/// of the screen it is on, and drawn again when the window moves to a screen at another scale. Where the button asks for it
/// (<see cref="UacShield.EdgedProperty"/>) the keyline is drawn first, just outside its square.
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
        if (!UacShield.GrowsWithText) { return; }
        TextScale.SetZoomLimit(this, UacShield.MostGrowth);
        TextScale.SetZoom(this, true);
    }

    // what the mark is drawn bigger by, for the text
    private double Growth => LayoutTransform is ScaleTransform grown ? grown.ScaleX : 1;

    private double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX * Growth;

    /// <summary>The colour of the button's label, inherited from the button: the keyline's colour.</summary>
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(UacShieldMark),
        new FrameworkPropertyMetadata(SystemColors.ControlTextBrush,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The colour of the button's label, which the keyline is drawn in.</summary>
    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The picture this mark draws at its present scale, or null when Windows gives no shield.</summary>
    public ImageSource? Shown => UacShield.PictureAt(Scale);

    /// <summary>The keyline's colour when this mark wears one (its button asks for it and Windows gives a shield), or null.</summary>
    public Brush? Edge => UacShield.GetEdged(this) && Shown is not null ? Foreground : null;

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == LayoutTransformProperty) { InvalidateVisual(); }   // another text size asks for another picture
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        double scale = Scale;
        if (UacShield.PictureAt(scale) is not { } picture) { return; }
        double side = UacShield.PixelsAt(scale) / scale;   // whole device pixels at a text size between two as well
        if (Edge is { } edge && UacShield.EdgeAt(scale) is { } shape)
        {
            // the grown shape as a mask over the label's colour, on the same device pixels as the shield
            double grow = UacShield.EdgePixelsAt(scale) / scale;
            Rect around = new(-grow, -grow, side + (2 * grow), side + (2 * grow));
            drawingContext.PushOpacityMask(new ImageBrush(shape));
            drawingContext.DrawRectangle(edge, null, around);
            drawingContext.Pop();
        }
        drawingContext.DrawImage(picture, new Rect(0, 0, side, side));
    }
}
