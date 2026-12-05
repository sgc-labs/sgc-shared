// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// A test that runs only on the tests' hidden desktop (sgc-labs/Chappaai#287): Windows' own keyboard move loop puts the pointer on the window it moves, which on the desktop in view would take
/// the mouse of whoever is at the PC. Skipped, with the reason, when the tests are asked to run in view (<see cref="HiddenDesktop.VisibleVariable"/>), so a run in view reports it
/// as not run instead of passing it.
/// </summary>
internal sealed class HiddenDesktopFactAttribute : FactAttribute
{
    public HiddenDesktopFactAttribute()
    {
        if (!HiddenDesktop.Wanted) { Skip = $"runs only on the hidden desktop, and {HiddenDesktop.VisibleVariable}=1 asked for the tests in view"; }
    }
}
