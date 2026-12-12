// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.CompilerServices;

namespace Sgc.Core.Tests;

/// <summary>Before any test: the library names no app, so the tests say whose sentences they read.</summary>
internal static class TestInit
{
    /// <summary>The app's name, and its speed limit's, that the sentences of the tests carry.</summary>
    [ModuleInitializer]
    internal static void Init()
    {
        AppIdentity.Name = "Sample App";
        AppIdentity.SpeedLimitName = "SgcLabs-SampleProxy";
    }
}
