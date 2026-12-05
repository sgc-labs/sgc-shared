// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace Sgc.Shell.Tests;

/// <summary>The one manifest file the apps' programs share (issue sgc-labs/Chappaai#195): it is the library's, so it is checked here, and each app checks it names the file.</summary>
public sealed class SharedManifestTests
{
    [Fact]
    public void TheSharedManifestFileIsThere() => Assert.True(File.Exists(Repo.File("src/app.manifest")));
}
