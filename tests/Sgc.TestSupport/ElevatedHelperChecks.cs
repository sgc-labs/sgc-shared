// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Reflection.PortableExecutable;
using System.Text;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// The real elevated helper of an app, as built (docs/elevated-helper.md), run by that app's own tests: a program with no console and no window, and
/// started by anything but its app, in a folder others can change, or without administrator rights, it does nothing and says nothing.
/// </summary>
public static class ElevatedHelperChecks
{
    /// <summary>The helper is a graphical program, so Windows shows no console for it.</summary>
    public static void AssertIsAGraphicalProgram(string helper)
    {
        using FileStream file = File.OpenRead(BuiltOutput.Exe(helper));
        using PEReader pe = new(file);
        Assert.Equal(Subsystem.WindowsGui, pe.PEHeaders.PEHeader!.Subsystem);
    }

    /// <summary>The helper's manifest asks for no more than the user has.</summary>
    public static void AssertManifestAsksForNoMoreThanTheUserHas(string helper)
    {
        string text = Encoding.UTF8.GetString(File.ReadAllBytes(BuiltOutput.Exe(helper)));
        Assert.Contains("requestedExecutionLevel level=\"asInvoker\" uiAccess=\"false\"", text, StringComparison.Ordinal);
    }

    /// <summary>A helper started by anything but its app does nothing and says nothing.</summary>
    public static async Task AssertDoesNothingAndSaysNothingWhenStartedByAnythingButItsApp(string helper)
    {
        // Not administrator, and in the build folder (which others can change): either alone is enough to refuse.
        foreach (string[] args in new[]
        {
            Array.Empty<string>(),
            ["--pipe", Guid.NewGuid().ToString("N"), "--op", "snowflake-setup"],
            ["--pipe", @"..\..\evil", "--op", "snowflake-setup"],
            ["--run", "cmd /c format c:"],
            ["--remove-for-uninstall"],   // what Windows Installer starts the helper with for a removal (issue sgc-labs/Chappaai#222): from a build folder, and not as the system or an administrator, it does nothing either
            ["--remove-for-uninstall", "--pipe", Guid.NewGuid().ToString("N")],
        })
        {
            ProcessStartInfo start = new(BuiltOutput.Exe(helper)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string a in args) { start.ArgumentList.Add(a); }
            using Process process = Process.Start(start)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> errors = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(20000), "the helper did not end by itself");
            Assert.Equal(2, process.ExitCode);   // ElevatedHost.Refused
            Assert.Equal(string.Empty, await output + await errors);
        }
    }

    /// <summary>The support log (issue sgc-labs/Chappaai#180): a helper that refuses to run leaves no log and no folder for one.</summary>
    public static void AssertARefusingHelperLeavesNoSupportFolderBesideItself(string helper)
    {
        string folder = BuiltOutput.Folder(helper);
        string exe = Path.Combine(folder, helper + ".exe");
        Assert.True(File.Exists(exe), $"{exe} was not built");
        string support = Path.Combine(folder, "support");
        Assert.False(Directory.Exists(support), "a support folder was already there before the run");
        foreach (string[] args in new[] { Array.Empty<string>(), ["--pipe", Guid.NewGuid().ToString("N"), "--op", "snowflake-setup"], ["--remove-for-uninstall"] })
        {
            ProcessStartInfo start = new(exe) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string a in args) { start.ArgumentList.Add(a); }
            using Process process = Process.Start(start)!;
            Assert.True(process.WaitForExit(20000), "the helper did not end by itself");
            Assert.Equal(2, process.ExitCode);
            Assert.False(Directory.Exists(support), "a helper that refused to run made a support folder");   // refused: not administrator, and the build folder is the person's
        }
    }
}
