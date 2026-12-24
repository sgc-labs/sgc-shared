// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Xml;
using System.Xml.Linq;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>
/// A setup program's configuration (its <c>.exe.config</c>, or <c>src\Sgc.Setup\Setup.App.config</c> it is made from) names .NET Framework
/// 4 and no sku, so on a PC without 4.8 the program starts and its own check speaks; with a sku, .NET Framework shows its own message,
/// which waits for an answer even in a quiet run (src\Sgc.SetupProgram.props). The build refuses such a file too; this is the same rule for
/// the tests, the release tooling's included, to run on what was built.
/// </summary>
public static class SetupProgramConfig
{
    /// <summary>What is wrong with the configuration at this path, one line each;
    /// none when it names exactly one <c>supportedRuntime</c>, v4.0, with no sku.</summary>
    public static IReadOnlyList<string> Problems(string configPath)
    {
        if (!File.Exists(configPath)) { return [$"{configPath} is missing"]; }
        XDocument config;
        try { config = XDocument.Load(configPath); }
        catch (XmlException e) { return [$"{configPath} is not XML: {e.Message}"]; }
        XElement[] runtimes = [.. config.Root?.Elements("startup").Elements("supportedRuntime") ?? []];
        List<string> problems = [];
        if (config.Root?.Name.LocalName != "configuration") { problems.Add($"{configPath} is not a configuration"); }
        if (runtimes.Length != 1) { problems.Add($"{configPath} names {runtimes.Length} supportedRuntime, not one"); }
        foreach (XElement runtime in runtimes)
        {
            string? version = (string?)runtime.Attribute("version");
            if (version != "v4.0") { problems.Add($"{configPath} names the runtime '{version}', not v4.0"); }
            string? sku = (string?)runtime.Attribute("sku");
            if (sku is not null)
            {
                problems.Add($"{configPath} names the sku '{sku}': without that version, .NET Framework's own "
                    + "message would wait for an answer");
            }
        }
        return problems;
    }

    /// <summary>The configuration at this path names .NET Framework 4 (v4.0) and no sku,
    /// which is what lets a setup program start where 4.8 is missing.</summary>
    public static void AssertNamesDotNetFramework4AndNoSku(string configPath)
    {
        IReadOnlyList<string> problems = Problems(configPath);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>The configuration beside the built setup program at this path (its <c>.exe</c>,
    /// so its <c>.exe.config</c>) names .NET Framework 4 and no sku.</summary>
    public static void AssertBuiltProgramNamesDotNetFramework4AndNoSku(string exePath) =>
        AssertNamesDotNetFramework4AndNoSku(exePath + ".config");
}
