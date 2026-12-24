// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// A test that runs only on the hidden desktop: in view its windows would be in the way of the person at the PC. Skipped when
/// <see cref="HiddenDesktop.VisibleVariable"/> asks for the tests in view, so the run reports it as not run instead of passed.
/// </summary>
internal sealed class HiddenDesktopFactAttribute : FactAttribute
{
    public HiddenDesktopFactAttribute()
    {
        if (!HiddenDesktop.Wanted)
        {
            Skip = $"runs only on the hidden desktop, and {HiddenDesktop.VisibleVariable}=1 asked for the tests in view";
        }
    }

    /// <summary>The environment variable that, set to 1, lets the tests run that move the PC's own pointer.
    /// It is for a test machine, never for a PC somebody uses.</summary>
    public const string PointerVariable = "SGC_MOVES_POINTER";

    /// <summary>The test moves the PC's own pointer: the hidden desktop has none of its own,
    /// so a person's mouse would jump, and their moving it would spoil the test.</summary>
    public bool MovesPointer
    {
        get;
        init
        {
            field = value;
            if (value && Environment.GetEnvironmentVariable(PointerVariable) != "1")
            {
                Skip ??= $"moves the PC's own pointer: runs only on a test machine, where {PointerVariable}=1";
            }
        }
    }

    /// <summary>The test also needs Windows' real screen, as <see cref="RealScreenFactAttribute"/> does: the emulated small one cannot
    /// change the size Windows maximises a window to.</summary>
    public bool RealScreen
    {
        get;
        init
        {
            field = value;
            if (value) { Skip ??= new RealScreenFactAttribute().Skip; }
        }
    }
}
