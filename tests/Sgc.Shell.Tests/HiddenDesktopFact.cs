// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.TestSupport;

namespace Sgc.Shell.Tests;

/// <summary>
/// A test that runs only on the hidden desktop: Windows' keyboard move loop puts the pointer on the moved window,
/// which on the visible desktop would take the user's mouse. Skipped when <see cref="HiddenDesktop.VisibleVariable"/>
/// asks for the tests in view, so the run reports it as not run instead of passed.
/// </summary>
internal sealed class HiddenDesktopFactAttribute : FactAttribute
{
    public HiddenDesktopFactAttribute()
    {
        if (!HiddenDesktop.Wanted) { Skip = $"runs only on the hidden desktop, and {HiddenDesktop.VisibleVariable}=1 asked for the tests in view"; }
    }
}
