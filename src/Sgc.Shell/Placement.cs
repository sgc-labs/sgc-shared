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
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Sgc.Core;

namespace Sgc.Shell;

/// <summary>
/// Makes a window reopen where the person left it (DESIGN_SYSTEM.md, section 5). Set <c>shell:Placement.Remembers="settings"</c> in XAML
/// beside <c>TextScale.Grows</c>, and call <see cref="Use"/> once at startup.
/// </summary>
/// <remarks>
/// Saved when the window is asked to close, on a background thread, so that a slow disk never holds it. The size is kept only if the person
/// changed it, so that a redesigned window opens at its new size, and at 100% text, so that screen scale and text size do not skew it.
/// <para>A window opened over another (<see cref="SecondWindow"/>) keeps only its size.</para>
/// </remarks>
public static class Placement
{
    /// <summary>The name a window is remembered under in its app, such as "settings".</summary>
    public static readonly DependencyProperty RemembersProperty = DependencyProperty.RegisterAttached(
        "Remembers", typeof(string), typeof(Placement), new PropertyMetadata(null, OnRemembersChanged));

    /// <summary>Far longer than a small file takes, but a stuck disk does not hold the app open.</summary>
    private static readonly TimeSpan EndWait = TimeSpan.FromSeconds(3);

    private static PlaceStore? s_store;
    private static bool s_waitsAtEnd;

    [ThreadStatic]
    private static PlaceStore? s_testStore;

    [ThreadStatic]
    private static Func<PixelRect, PixelRect?>? s_testScreens;

    public static void SetRemembers(DependencyObject element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(RemembersProperty, value);
    }

    /// <summary>The name the window is remembered under, or null.</summary>
    public static string? GetRemembers(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (string?)element.GetValue(RemembersProperty);
    }

    /// <summary>Called once, before the app's first window is made. With no local data folder nothing is remembered.</summary>
    /// <param name="app">The name its setup is given too (<c>SetupFacts.WindowPlacesApp</c>), which deletes the file on removal.</param>
    public static void Use(string app)
    {
        s_store = WindowPlacesFile.PathFor(app) is { } path ? new PlaceStore(path) : null;
        if (s_waitsAtEnd) { return; }
        s_waitsAtEnd = true;
        // the writes run on background threads, which end with the app
        AppDomain.CurrentDomain.ProcessExit += (_, _) => s_store?.Finish(EndWait);
    }

    /// <summary>For tests and the gallery: saves to <paramref name="path"/> on this thread until disposed.</summary>
    /// <param name="screens">Stands in for <see cref="UsableAreaOf"/>.</param>
    internal static IDisposable UseFile(string path, Func<PixelRect, PixelRect?>? screens = null)
    {
        (PlaceStore? store, Func<PixelRect, PixelRect?>? before) = (s_testStore, s_testScreens);
        (s_testStore, s_testScreens) = (new PlaceStore(path), screens);
        return new Undo(() =>
        {
            _ = s_testStore?.Finish(EndWait);   // as the app's end does
            (s_testStore, s_testScreens) = (store, before);
        });
    }

    /// <summary>For tests: waits for the places taken so far to be written, as the app's end does. True when they were.</summary>
    internal static bool FinishSaving() => Store?.Finish(EndWait) ?? true;

    private static PlaceStore? Store => s_testStore ?? s_store;

    /// <summary>Saves nothing more in this run: a file written as the app ends could land after a removal has taken it away.</summary>
    internal static void StopSaving() => Store?.Stop(EndWait);

    /// <summary>For tests: whether a window that closes now saves its place.</summary>
    internal static bool Saves => Store is { Stopped: false };

    private static void OnRemembersChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Window window || e.OldValue is not null || e.NewValue is null) { return; }
        window.SourceInitialized += (_, _) => Restore(window);
        window.Closing += (_, _) => SaveWithOwned(window);
    }

    private static void Restore(Window window)
    {
        if (GetRemembers(window) is not { } key || Store?.Find(key) is not { } place || SecondWindow.Places(window)) { return; }
        if ((s_testScreens ?? UsableAreaOf)(place.Bounds) is not { } area) { return; }   // the screen it was on is gone: the designed place
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (!NativeMethods.GetWindowRect(handle, out PixelRect made)) { return; }
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        // Into the middle of that screen first, for its scale and its limits: near an edge it could be mostly on another screen.
        MoveTo(handle, made.CentredIn(area));
        if (place.Size is { } size) { TextScale.Reopen(window, size); }
        ToItsPlace(handle, place, area);
        if (place.Maximized && window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    private static void ToItsPlace(IntPtr handle, Place place, PixelRect area)
    {
        if (NativeMethods.GetWindowRect(handle, out PixelRect now))
        {
            MoveTo(handle, now.At(place.Bounds.Left, place.Bounds.Top).PulledInto(WithBorders(area, HiddenBorder.Of(handle))));
        }
    }

    /// <summary>After the title bar made a window lower: the higher one may have been pulled up from the screen's edge.</summary>
    internal static void PutBack(Window window)
    {
        if (SecondWindow.PutBack(window)) { return; }
        if (window.WindowState != WindowState.Normal || GetRemembers(window) is not { } key || Store?.Find(key) is not { } place)
        {
            return;
        }
        if ((s_testScreens ?? UsableAreaOf)(place.Bounds) is { } area) { ToItsPlace(new WindowInteropHelper(window).Handle, place, area); }
    }

    /// <summary>A window's rectangle, or null when there is no such window.</summary>
    internal static PixelRect? RectOf(IntPtr handle) => NativeMethods.GetWindowRect(handle, out PixelRect now) ? now : null;

    /// <summary>The size the person gave a window, in its own units at 100% text, or null.</summary>
    internal static Size? SizeOf(Window window) => GetRemembers(window) is { } key ? Store?.Find(key)?.Size : null;

    /// <summary>The usable area of the screen a rectangle is on, or null when it is on none.</summary>
    internal static PixelRect? AreaOf(PixelRect place) => (s_testScreens ?? UsableAreaOf)(place);

    /// <summary>Where a window's own rectangle may be while all a person sees of it is in the area.</summary>
    internal static PixelRect WithBorders(PixelRect area, HiddenBorder border) =>
        new(area.Left - border.Left, area.Top - border.Top, area.Right + border.Right, area.Bottom + border.Bottom);

    /// <summary>With the windows it owns: Windows takes them away without asking them to close.</summary>
    private static void SaveWithOwned(Window window)
    {
        Save(window);
        foreach (Window owned in window.OwnedWindows) { SaveWithOwned(owned); }
    }

    private static void Save(Window window)
    {
        if (GetRemembers(window) is not { } key || Store is not { Stopped: false } store || BoundsOf(window) is not { } bounds) { return; }
        bool maximized = window.WindowState == WindowState.Maximized
            || (window.WindowState == WindowState.Minimized && ScreenFollower.Of(window).WasMaximised);
        store.Keep(key, new Place(bounds, TextScale.ChosenSize(window), maximized));
    }

    /// <summary>
    /// Where the window is (a snapped one as snapped), or was before it was maximised or minimised, in device pixels. In the second case
    /// from RestoreBounds, not Windows' WINDOWPLACEMENT, whose workspace coordinates would make a window creep when the taskbar is at the
    /// top.
    /// </summary>
    private static PixelRect? BoundsOf(Window window)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) { return null; }
        if (window.WindowState == WindowState.Normal)
        {
            return NativeMethods.GetWindowRect(handle, out PixelRect now) && now.IsSane ? now : null;
        }
        Rect before = window.RestoreBounds;
        if (before.IsEmpty || PresentationSource.FromVisual(window)?.CompositionTarget is not { } target) { return null; }
        Point topLeft = target.TransformToDevice.Transform(before.TopLeft);
        Point bottomRight = target.TransformToDevice.Transform(before.BottomRight);
        PixelRect found = new((int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y), (int)Math.Round(bottomRight.X),
            (int)Math.Round(bottomRight.Y));
        return found.IsSane ? found : null;
    }

    internal static void MoveTo(IntPtr handle, PixelRect place)
    {
        const uint NoSize = 0x1, NoZOrder = 0x4, NoActivate = 0x10;
        _ = NativeMethods.SetWindowPos(handle, IntPtr.Zero, place.Left, place.Top, 0, 0, NoSize | NoZOrder | NoActivate);
    }

    /// <summary>
    /// The usable area of the screen that holds most of a rectangle, or null when too little of it can be seen: a window's invisible border
    /// reaches onto the next screen when the window is against an edge.
    /// </summary>
    internal static PixelRect? UsableAreaOf(PixelRect place)
    {
        const int Seen = 32;   // device pixels: wider than that border at any scale
        IntPtr monitor = NativeMethods.MonitorFromRect(ref place, 0);   // 0: MONITOR_DEFAULTTONULL
        MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info)) { return null; }
        int across = Math.Min(place.Right, info.Monitor.Right) - Math.Max(place.Left, info.Monitor.Left);
        int down = Math.Min(place.Bottom, info.Monitor.Bottom) - Math.Max(place.Top, info.Monitor.Top);
        return across >= Seen && down >= Seen ? Free(info) : null;
    }

    /// <summary>The usable area of the screen nearest to a rectangle, however little of it is on one.</summary>
    internal static PixelRect? NearestArea(PixelRect place)
    {
        MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        // 2: MONITOR_DEFAULTTONEAREST
        return NativeMethods.GetMonitorInfo(NativeMethods.MonitorFromRect(ref place, 2), ref info) ? Free(info) : null;
    }

    /// <summary>Leaves out the room a hidden taskbar needs: a window flush with that edge would keep it from coming out.</summary>
    private static PixelRect Free(MonitorInfo info)
    {
        HiddenTaskbar.Box free = HiddenTaskbar.Clear(info.Monitor, info.Work);
        return new(free.Left, free.Top, free.Right, free.Bottom);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>A rectangle on the screens, in device pixels (Windows' RECT).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
    {
        private const int Far = 1_000_000;   // no screen is this far away: a number beyond it is damage

        internal bool IsSane => Right > Left && Bottom > Top && Left > -Far && Top > -Far && Right < Far && Bottom < Far;

        internal PixelRect At(int left, int top) => new(left, top, left + (Right - Left), top + (Bottom - Top));

        internal PixelRect CentredIn(PixelRect area) =>
            At((area.Left + area.Right - (Right - Left)) / 2, (area.Top + area.Bottom - (Bottom - Top)) / 2);

        /// <summary>Moved wholly into the area, or to its top left when it is bigger.</summary>
        internal PixelRect PulledInto(PixelRect area)
        {
            int left = Math.Max(area.Left, Math.Min(Left, area.Right - (Right - Left)));
            int top = Math.Max(area.Top, Math.Min(Top, area.Bottom - (Bottom - Top)));
            return At(left, top);
        }
    }

    /// <summary>Where a window was left: its normal rectangle in device pixels, and the size the person gave it at 100% text.</summary>
    internal readonly record struct Place(PixelRect Bounds, Size? Size, bool Maximized);

    /// <summary>
    /// The places of an app's windows, in one small file; one that is missing, damaged or of another version holds none. A single
    /// background writer takes only the newest text, so two quick saves never leave the older place behind.
    /// </summary>
    internal sealed class PlaceStore
    {
        private const int Version = 1;
        private const int MostBytes = 65536;

        private readonly string _path;
        private readonly Action<string, byte[]> _write;
        private readonly object _gate = new();
        private readonly Dictionary<string, Place> _places;   // under _gate, as are the fields below
        private byte[]? _next;                                 // the newest text not yet taken by the writer
        private bool _writing;                                 // the writer is running; it takes _next before it ends
        private Task _writer = Task.CompletedTask;
        private bool _unsaved;                                 // the last write failed: the next close tries again, wherever the window is
        private bool _stopped;

        /// <param name="write">For tests: stands in for <see cref="WriteFile"/>, on the writer's thread.</param>
        internal PlaceStore(string path, Action<string, byte[]>? write = null)
        {
            _path = path;
            _write = write ?? WriteFile;
            _places = Read(path);
        }

        internal bool Stopped
        {
            get { lock (_gate) { return _stopped; } }
        }

        internal Place? Find(string key)
        {
            lock (_gate) { return _places.TryGetValue(key, out Place place) ? place : null; }
        }

        internal void Keep(string key, Place place)
        {
            lock (_gate)
            {
                if (_stopped || (!_unsaved && _places.TryGetValue(key, out Place had) && had == place)) { return; }
                _places[key] = place;
                _next = Written();
                if (_writing) { return; }   // the writer takes it once the write under way ends
                _writing = true;
                _writer = Task.Run(WriteNewest);
            }
        }

        /// <summary>Drops what is waiting, and waits up to <paramref name="most"/> for a write already under way.</summary>
        internal void Stop(TimeSpan most)
        {
            lock (_gate) { (_stopped, _next) = (true, null); }
            _ = Finish(most);
        }

        /// <summary>True when every place kept so far was written, or has failed, within <paramref name="most"/>.</summary>
        internal bool Finish(TimeSpan most)
        {
            Task writer;
            lock (_gate) { writer = _writer; }
            return writer.Wait(most);   // WriteNewest never throws
        }

        private void WriteNewest()
        {
            while (true)
            {
                byte[] text;
                lock (_gate)
                {
                    if (_next is null || _stopped)
                    {
                        (_next, _writing) = (null, false);
                        return;
                    }
                    (text, _next) = (_next, null);
                }
                bool written;
                try
                {
                    _write(_path, text);
                    written = true;
                }
                catch (Exception)
                {
                    // the window opens at its designed place next time: nothing to end the app for
                    written = false;
                }
                lock (_gate) { _unsaved = !written; }
            }
        }

        private static void WriteFile(string path, byte[] text)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string unfinished = WindowPlacesFile.Unfinished(path);
            File.WriteAllBytes(unfinished, text);
            File.Move(unfinished, path, overwrite: true);
        }

        private byte[] Written()
        {
            using MemoryStream to = new();
            using (Utf8JsonWriter json = new(to, new JsonWriterOptions { Indented = true }))
            {
                json.WriteStartObject();
                json.WriteNumber("version", Version);
                json.WriteStartObject("windows");
                foreach ((string key, Place place) in _places)
                {
                    json.WriteStartObject(key);
                    json.WriteNumber("left", place.Bounds.Left);
                    json.WriteNumber("top", place.Bounds.Top);
                    json.WriteNumber("right", place.Bounds.Right);
                    json.WriteNumber("bottom", place.Bounds.Bottom);
                    if (place.Size is { } size)
                    {
                        json.WriteNumber("width", size.Width);
                        json.WriteNumber("height", size.Height);
                    }
                    json.WriteBoolean("maximized", place.Maximized);
                    json.WriteEndObject();
                }
                json.WriteEndObject();
                json.WriteEndObject();
            }
            return to.ToArray();
        }

        private static Dictionary<string, Place> Read(string path)
        {
            Dictionary<string, Place> places = new(StringComparer.Ordinal);
            try
            {
                FileInfo file = new(path);
                if (!file.Exists || file.Length > MostBytes) { return places; }
                using JsonDocument json = JsonDocument.Parse(File.ReadAllBytes(path));
                if (json.RootElement.GetProperty("version").GetInt32() != Version) { return places; }
                foreach (JsonProperty each in json.RootElement.GetProperty("windows").EnumerateObject())
                {
                    JsonElement place = each.Value;
                    PixelRect bounds = new(
                        place.GetProperty("left").GetInt32(), place.GetProperty("top").GetInt32(), place.GetProperty("right").GetInt32(),
                        place.GetProperty("bottom").GetInt32());
                    if (bounds.IsSane)
                    {
                        places[each.Name] = new Place(bounds, SizeIn(place), place.GetProperty("maximized").GetBoolean());
                    }
                }
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException
                or IOException or UnauthorizedAccessException)
            {
                places.Clear();
            }
            return places;
        }

        private static Size? SizeIn(JsonElement place)
        {
            if (!place.TryGetProperty("width", out JsonElement width) || !place.TryGetProperty("height", out JsonElement height))
            {
                return null;
            }
            (double w, double h) = (width.GetDouble(), height.GetDouble());
            return w is > 0 and < 100_000 && h is > 0 and < 100_000 ? new Size(w, h) : null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public HiddenTaskbar.Box Monitor;
        public HiddenTaskbar.Box Work;
        public uint Flags;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr MonitorFromRect(ref PixelRect rect, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr window, out PixelRect rect);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
