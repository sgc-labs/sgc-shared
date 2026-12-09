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
using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sgc.Setup.Tests;
using Sgc.Shell.Design;

namespace Sgc.Setup.Net48Run;

/// <summary>
/// Runs the family's setup window on .NET Framework 4.8, the framework the setup programs ship on: it loads the family's look, makes the window, shows every screen
/// of every job in the light, dark and high contrast sets, and draws each at 100% and 150%.
/// <para>
/// <c>Sgc.Setup.Net48Run [--app &lt;setup program&gt; &lt;words type&gt;] [--out &lt;folder&gt;]</c>. With <c>--app</c> the words, name and mark are the app's own: the
/// static <c>Facts</c> property of that type in that setup program (its .NET Framework 4.8 build); otherwise the sample app's. With <c>--out</c> each screen is written
/// there as <c>setup-{step}-{job}-{set}.png</c> and <c>…-150.png</c>. Exit code: 0 every screen drew, 1 one did not (the reason on the error output), 2 a wrong command line.
/// </para>
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string? folder = null;
        SetupFacts facts = SampleSetup.Facts;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) { folder = args[++i]; }
                else if (args[i] == "--app" && i + 2 < args.Length) { facts = AppFacts(args[i + 1], args[i + 2]); i += 2; }
                else
                {
                    Console.Error.WriteLine("Use: Sgc.Setup.Net48Run [--app <setup program> <words type>] [--out <folder>]");
                    return 2;
                }
            }
            return Draw(facts, folder);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    private static SetupFacts AppFacts(string program, string type)
    {
        Type words = Assembly.LoadFrom(program).GetType(type, throwOnError: true)!;
        PropertyInfo property = words.GetProperty("Facts", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{type} in {program} has no static Facts property.");
        return (SetupFacts)property.GetValue(null)!;
    }

    private static int Draw(SetupFacts facts, string? folder)
    {
        string framework = RuntimeInformation.FrameworkDescription;
        Console.WriteLine(framework);
        if (!framework.StartsWith(".NET Framework 4.8", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("This runs on .NET Framework 4.8 only, the framework the setup programs ship on.");
            return 1;
        }
        Application app = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml") });
        int drawn = 0;
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })
        {
            _ = BrandTheme.Swap(app.Resources, mode);
            foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens)
            {
                if (refusal == SetupRefusal.RemoveEarlier && facts.Words.RemoveEarlier is null) { continue; }   // only an app with an earlier installer has this screen
                SetupWindow w = new(facts) { ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
                try
                {
                    w.Present(SetupScreens.For(step, job, refusal, facts.Words, 1603));
                    if (step == SetupStep.Working) { w.Progress(40); w.Step(facts.Words.Working[job].Line); }
                    w.Show();
                    w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);   // loaded, laid out and drawn once
                    string name = ("setup-" + step + "-" + (refusal == SetupRefusal.None ? job.ToString() : refusal.ToString()) + "-" + Slug(mode)).ToLowerInvariant();
                    Check(w, name);
                    BitmapSource at100 = Picture(w, 1), at150 = Picture(w, 1.5);
                    if (at150.PixelWidth < at100.PixelWidth * 1.45) { throw new InvalidOperationException($"{name}: the 150% picture is not drawn larger."); }
                    if (folder is not null)
                    {
                        Save(at100, Path.Combine(folder, name + ".png"));
                        Save(at150, Path.Combine(folder, name + "-150.png"));
                    }
                    drawn++;
                }
                finally
                {
                    w.MayClose = true;
                    w.Close();
                }
            }
        }
        Console.WriteLine("drew " + drawn.ToString(CultureInfo.InvariantCulture) + " screens");
        return 0;
    }

    // the screen is on show as it should be: the band, the statement, and its primary button with the page's words when it has one
    private static void Check(SetupWindow w, string name)
    {
        FrameworkElement hero = (FrameworkElement)w.FindName("AHero"), header = (FrameworkElement)w.FindName("AHeader");
        if (hero.ActualHeight <= 0 || header.ActualHeight <= 0) { throw new InvalidOperationException($"{name}: the band or the statement is not laid out."); }
        if (w.Screen.Primary != SetupButton.None)
        {
            Button primary = (Button)w.FindName("APrimary");
            if (primary.Visibility != Visibility.Visible || primary.ActualWidth <= 0 || primary.Content is not string { Length: > 0 })
            {
                throw new InvalidOperationException($"{name}: the primary button is not on show with its words.");
            }
        }
    }

    // the window's client area as it is drawn, at a display scale
    private static RenderTargetBitmap Picture(Window window, double scale)
    {
        UIElement root = (UIElement)VisualTreeHelper.GetChild(window, 0);
        Size size = root.RenderSize;
        RenderTargetBitmap bitmap = new((int)Math.Floor(size.Width * scale), (int)Math.Floor(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(window);
        bitmap.Freeze();
        return bitmap;
    }

    private static string Slug(BrandMode mode) => mode switch { BrandMode.Light => "light", BrandMode.Dark => "dark", _ => "high-contrast" };

    private static void Save(BitmapSource picture, string path)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(path);
        png.Save(file);
    }
}
