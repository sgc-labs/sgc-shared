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
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media.Imaging;

namespace Sgc.Setup.Tests;

/// <summary>The setup window on each of its pages, made for a test and never seen.</summary>
internal static class SetupWindows
{
    // the sample app's words and mark, and the list of screens, are SampleSetup's:
    // the .NET Framework 4.8 run of this window uses the same (Net48RunTests)
    internal static SetupWords Words => SampleSetup.Words;

    internal static SetupFacts Facts => SampleSetup.Facts;

    /// <summary>Every screen the window can show: each step of each job, and every refusal.</summary>
    public static TheoryData<SetupStep, SetupJob, SetupRefusal> Screens()
    {
        TheoryData<SetupStep, SetupJob, SetupRefusal> all = [];
        foreach ((SetupStep step, SetupJob job, SetupRefusal refusal) in SampleSetup.Screens) { all.Add(step, job, refusal); }
        return all;
    }

    internal static SetupWindow Shown(SetupStep step, SetupJob job, SetupRefusal refusal)
    {
        SetupWindow w = new(Facts);
        // a newer version installed is drawn with its program there, so the page offers to open it as the real setup does
        w.Present(SetupScreens.For(step, job, refusal, Words, 1603, programThere: refusal == SetupRefusal.NewerInstalled));
        if (step == SetupStep.Working)
        {
            w.Progress(40);
            w.Step(Words.Working[job].Line);
        }
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        return w;
    }

    // the same, with a fact on the last page, as an app's own words may have
    internal static SetupWindow ShownWithFacts(SetupStep step, SetupJob job)
    {
        SetupWindow w = new(Facts);
        SetupWords words = Words with { Done = Words.Done.ToDictionary(page => page.Key,
            page => page.Value with { Facts = ["Its files are back in place."] }) };
        w.Present(SetupScreens.For(step, job, SetupRefusal.None, words));
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        return w;
    }

    // where an element is in the window's client area
    internal static Rect Box(SetupWindow w, FrameworkElement e) => e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));

    // every name a screen reader can walk to from here
    internal static List<string> Walked(AutomationPeer peer)
    {
        List<string> names = [peer.GetName()];
        foreach (AutomationPeer child in peer.GetChildren() ?? []) { names.AddRange(Walked(child)); }
        return names;
    }

    internal static SetupWindow ShownBegun(SetupStep step, SetupJob job, bool programThere)
    {
        SetupWindow w = new(Facts);
        w.Present(SetupScreens.For(step, job, SetupRefusal.None, Words, 1603, begun: true, programThere: programThere));
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        return w;
    }

    internal static void Save(BitmapSource picture, string path)
    {
        _ = Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(path);
        png.Save(file);
    }
}
