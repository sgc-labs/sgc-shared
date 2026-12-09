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
using System.Diagnostics;
using System.IO;

namespace Sgc.Setup.Tests;

/// <summary>
/// The setup window runs on .NET Framework 4.8, the framework the setup programs ship on (sgc-labs/PuddleJumper#130): Sgc.Setup.Net48Run, built from the same
/// sources for 4.8, loads the family's look, shows every screen of every job in every set and draws each at 100% and 150%. The rest of this project's tests run
/// the .NET 11 build; this is the one that runs the build that ships.
/// </summary>
public sealed class Net48RunTests
{
    [Fact]
    public async Task TheSetupWindowRunsOnDotNetFramework48AndShowsEveryScreenInEverySet()
    {
        string[] built = [.. Directory.EnumerateFiles(Repo.File("tests/Sgc.Setup.Net48Run/bin"), "Sgc.Setup.Net48Run.exe", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)];
        Assert.True(built.Length > 0, "Sgc.Setup.Net48Run is not built: build the solution (tests\\check.ps1 does)");
        string folder = Path.Combine(Path.GetTempPath(), "sgc-net48-run-" + Guid.NewGuid().ToString("N"));
        try
        {
            ProcessStartInfo start = new(built[0]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add("--out");
            start.ArgumentList.Add(folder);
            using Process run = Process.Start(start)!;
            Task<string> output = run.StandardOutput.ReadToEndAsync(), errors = run.StandardError.ReadToEndAsync();
            using CancellationTokenSource limit = new(TimeSpan.FromMinutes(3));
            try { await run.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException)
            {
                run.Kill();
                Assert.Fail("the 4.8 run did not end in 3 minutes");
            }
            string said = await output + await errors;
            Assert.True(run.ExitCode == 0, $"the 4.8 run ended with {run.ExitCode}: {said}");
            Assert.StartsWith(".NET Framework 4.8", said, StringComparison.Ordinal);
            int screens = SampleSetup.Screens.Count * 3;
            Assert.Contains($"drew {screens} screens", said, StringComparison.Ordinal);
            Assert.Equal(screens * 2, Directory.GetFiles(folder, "*.png").Length);   // each at 100% and 150%
        }
        finally
        {
            if (Directory.Exists(folder)) { Directory.Delete(folder, recursive: true); }
        }
    }
}
