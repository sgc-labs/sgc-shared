// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>What one run of the .NET command line said.</summary>
public sealed record DotnetResult(int ExitCode, string Output);

/// <summary>Runs the real <c>dotnet</c>, on the real projects, the way a release is made.</summary>
public static class Dotnet
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(6);

    /// <summary>The .NET command line this test run came from, else the user-level SDK the routine check uses.</summary>
    public static string Exe { get; } = Find();

    private static string Find()
    {
        string? host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (host is not null && File.Exists(host)) { return host; }
        string user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet", "dotnet.exe");
        return File.Exists(user) ? user : "dotnet";
    }

    /// <summary>The value of each named property as MSBuild evaluates it for the project (nothing is built).</summary>
    public static Dictionary<string, string> Evaluate(string project, bool releasePublish, params string[] names)
    {
        List<string> args = ["msbuild", Repo.File(project), "-nologo", "-p:Configuration=Release", "-getProperty:" + string.Join(',', names)];
        if (releasePublish) { args.Add("-p:ReleasePublish=true"); }
        DotnetResult result = Run(args);
        Assert.True(result.ExitCode == 0, result.Output);
        using JsonDocument json = JsonDocument.Parse(result.Output);
        return json.RootElement.GetProperty("Properties").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty, StringComparer.Ordinal);
    }

    public static DotnetResult Run(List<string> args)
    {
        ProcessStartInfo start = new(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Repo.Root };
        foreach (string a in args) { start.ArgumentList.Add(a); }
        // a nested build must not inherit the test run's own build settings
        foreach (string key in start.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || k.StartsWith("VSTEST", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Limit))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("dotnet did not finish in " + Limit);
        }
        process.WaitForExit();   // the output streams are complete after this
        return new DotnetResult(process.ExitCode, output.Result + errors.Result);
    }
}
