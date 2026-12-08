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
    /// Windows' Text size is what the person set on the PC the tests run on, so a test that draws a window would draw it at 150% there and
    /// expect 100%. Every test starts at 100%; a test of the setting says otherwise (<c>TextScale.Force</c>, or the serial "TextScale" collection).
    /// </summary>
    [ModuleInitializer]
    internal static void Init()
    {
        TextScale.Reader = () => 100;
        ScrollAccess.TestScreenOf = ScreenLimits.ScreenOf;   // the screen a window out of sight is on, and, with SGC_EMULATE_SMALL_SCREEN=1, the runner's (Sgc.TestSupport's ScreenLimits)
        ScreenLimits.MadeUpScreenInUse = () => ScrollAccess.MadeUpWorkAreaInUse;   // a window on a made-up screen can be as big as it
        Sgc.Shell.Design.BrandTheme.Reader = () => Sgc.Shell.Design.BrandMode.Light;   // and never on its theme: a window is drawn in the light set unless the test says otherwise
        Sgc.Shell.Design.BrandMotion.SessionReader = () => new(false, false);   // nor on whether it is locked or disconnected (tests run while nobody is at the PC): the breath runs unless the test locks it
        MotionPreference.HoldStill();   // nor on its animation setting: every change lands at once, and a test of motion asks for it (MotionPreference.Force)
        Sta.Prepare = XamlWarmUp.Run;   // runs before the first test body (not here: this thread holds the module's start-up lock), with the Text size already fixed
    }
}

/// <summary>Tests that change the one process-wide Text size reader run alone, never beside a test that draws a window.</summary>
[CollectionDefinition("TextScale", DisableParallelization = true)]
public sealed class TextScaleSerial;
