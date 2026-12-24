// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.CompilerServices;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Setup.Tests;

/// <summary>Before any test: a test that draws the setup window never depends on this PC's
/// Windows settings (as Sgc.Shell.Tests' own TestInit).</summary>
internal static class TestInit
{
    [ModuleInitializer]
    internal static void Init()
    {
        TextScale.Reader = () => 100;   // 100% text unless a test says otherwise (TextScale.Force, in the serial "TextScale" collection)
        // a window out of sight is held to a roomy screen of its own, not the small real one
        ScrollAccess.TestScreenOf = ScreenLimits.ScreenOf;
        ScreenLimits.MadeUpScreenInUse = () => ScrollAccess.MadeUpWorkAreaInUse;
        BrandTheme.Reader = () => BrandMode.Light;   // the light set unless a test says otherwise
        BrandMotion.SessionReader = () => new(false, false);   // as if somebody is at the PC: nothing is held back for a locked session
        MotionPreference.HoldStill();   // every change lands at once
    }
}

/// <summary>Tests that change the one process-wide Text size reader or theme reader run alone,
/// never beside a test that draws a window.</summary>
[CollectionDefinition("TextScale", DisableParallelization = true)]
public sealed class TextScaleSerial;
