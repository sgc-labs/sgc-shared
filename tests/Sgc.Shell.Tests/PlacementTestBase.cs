// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Sgc.Shell.Tests;

/// <summary>A desk of made-up screens far from any real one, so that no window is seen, and a file of its own for the places of each test,
/// never the person's.</summary>
public abstract class PlacementTestBase : IDisposable
{
    private protected readonly string _folder = Path.Combine(Path.GetTempPath(), "sgc-placement-" + Guid.NewGuid().ToString("N"));

    private protected string PlacesFile => Path.Combine(_folder, "windows.json");

    /// <summary>The file once every place taken so far is written: the writes run on a background thread.</summary>
    private protected string Saved => Finished() ? File.ReadAllText(PlacesFile) : throw new TimeoutException("the places were not written");

    private protected static bool Finished() => Placement.FinishSaving();

    public void Dispose()
    {
        if (Directory.Exists(_folder)) { Directory.Delete(_folder, recursive: true); }
        GC.SuppressFinalize(this);
    }

    /// <summary>One made-up screen, for the window's limits (in its units) and for the
    /// lookup of a saved place (in device pixels).</summary>
    private protected sealed class Desk : IDisposable
    {
        private readonly string _path;
        private readonly IDisposable _area;
        private IDisposable _places;
        private double _scale = double.NaN;

        internal Desk(string path, Rect area)
        {
            _path = path;
            Area = area;
            _area = ScrollAccess.UseWorkArea(_ => Area);
            _places = Placement.UseFile(path, On);
        }

        internal Rect Area { get; set; }

        internal bool Gone { get; set; }

        private Placement.PixelRect? On(Placement.PixelRect place)
        {
            if (Gone) { return null; }
            Placement.PixelRect all = new((int)Math.Round(Area.Left * _scale), (int)Math.Round(Area.Top * _scale),
                (int)Math.Round(Area.Right * _scale), (int)Math.Round(Area.Bottom * _scale));
            bool touches = place.Left < all.Right && place.Right > all.Left && place.Top < all.Bottom && place.Bottom > all.Top;
            return touches ? all : null;
        }

        /// <summary>Shows a window as the app does.</summary>
        internal Window Open(Window window)
        {
            window.SourceInitialized += (_, _) => _scale = PresentationSource.FromVisual(window)!.CompositionTarget.TransformToDevice.M11;
            window.ShowActivated = false;
            window.Show();
            Looks.Settle(window);
            return window;
        }

        /// <summary>The app is started again: the places are read from the file.</summary>
        internal void StartAgain()
        {
            _places.Dispose();
            _places = Placement.UseFile(_path, On);
        }

        /// <summary>Closes a window, starts the app again and shows the next.</summary>
        internal Window Reopen(Window old, Window next)
        {
            old.Close();
            StartAgain();
            return Open(next);
        }

        public void Dispose()
        {
            _places.Dispose();
            _area.Dispose();
        }
    }

    private protected static readonly Rect Big = new(-10000, -10000, 1920, 1040);

    private protected Desk NewDesk() => new(PlacesFile, Big);

    /// <summary>A window like the main one, designed to open 60 in from the screen's top left.</summary>
    private protected static Window MainWindow(ResizeMode mode = ResizeMode.CanResize)
    {
        Window w = new()
        {
            Content = new Grid(),
            Width = 480,
            Height = 580,
            MinWidth = 380,
            MinHeight = 360,
            ResizeMode = mode,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = Big.Left + 60,
            Top = Big.Top + 60,
        };
        TextScale.SetGrows(w, true);
        Placement.SetRemembers(w, "main");
        return w;
    }

    private protected static void Put(Window w, double left, double top)
    {
        (w.Left, w.Top) = (Big.Left + left, Big.Top + top);
        Looks.Settle(w);
    }

    private protected static void AssertAt(Window w, double left, double top)
    {
        Assert.Equal(Big.Left + left, w.Left, 1.0);
        Assert.Equal(Big.Top + top, w.Top, 1.0);
    }

    private protected static void AssertSize(Window w, double width, double height)
    {
        Assert.Equal(width, w.ActualWidth, 1.0);
        Assert.Equal(height, w.ActualHeight, 1.0);
    }

    /// <summary>A dialog like Settings: as tall as its content and centred on its owner.</summary>
    private protected static Window Dialog(Window owner)
    {
        Window w = new()
        {
            Owner = owner,
            Content = new Border { Height = 300 },
            Width = 400,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.CanResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        TextScale.SetGrows(w, true);
        Placement.SetRemembers(w, "settings");
        return w;
    }
}
