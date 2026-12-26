// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.CompilerServices;
using Sgc.Shell;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>Before any test: the tests never depend on this PC's Windows settings.</summary>
internal static class TestInit
{
    /// <summary>
    /// Starts every test at 100% Text size so a window is not drawn at the test PC's setting (say 150%).
    /// Tests of the setting override it with <c>TextScale.Force</c> or the serial "TextScale" collection.
    /// </summary>
    [ModuleInitializer]
    internal static void Init()
    {
        TextScale.Reader = () => 100;
        // the screen a window out of sight is on, and, with SGC_EMULATE_SMALL_SCREEN=1, the runner's (Sgc.TestSupport's ScreenLimits)
        ScrollAccess.TestScreenOf = ScreenLimits.ScreenOf;
        ScreenLimits.MadeUpScreenInUse = () => ScrollAccess.MadeUpWorkAreaInUse;   // a window on a made-up screen can be as big as it
        // and never on its theme: a window is drawn in the light set unless the test says otherwise
        Sgc.Shell.Design.BrandTheme.Reader = () => Sgc.Shell.Design.BrandMode.Light;
        // nor on whether it is locked or disconnected (tests run while nobody is at the PC): a motion can be seen unless the test locks it
        Sgc.Shell.Design.BrandMotion.SessionReader = () => new(false, false);
        // nor on its animation setting: every change lands at once, and a test of motion asks for it (MotionPreference.Force)
        MotionPreference.HoldStill();
        // runs before the first test body (not here: this thread holds the module's start-up lock), with the Text size already fixed
        Sta.Prepare = XamlWarmUp.Run;
    }
}

/// <summary>Tests that change the one process-wide Text size reader run alone, never beside a test that draws a window.</summary>
[CollectionDefinition("TextScale", DisableParallelization = true)]
public sealed class TextScaleSerial;
