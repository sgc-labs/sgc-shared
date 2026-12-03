// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Sgc.TestSupport;

/// <summary>What Windows reads from a built program's manifest (the SDK embeds src\app.manifest as the program's own resource, as plain text), checked per program.</summary>
public static partial class ProgramManifest
{
    private static XElement ManifestOf(string exe)
    {
        string text = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(exe));
        foreach (Match m in AssemblyElement().Matches(text))
        {
            if (m.Value.Contains("windowsSettings", StringComparison.Ordinal)) { return XDocument.Parse(m.Value).Root!; }
        }
        throw new InvalidDataException(exe + " has no manifest that says anything about DPI");
    }

    [GeneratedRegex(@"<assembly[\s\S]*?</assembly>")]
    private static partial Regex AssemblyElement();

    /// <summary>The program draws sharply on every screen: it says, in itself, that it is per-monitor DPI aware (version 2).</summary>
    public static void AssertDeclaresPerMonitorDpiAwarenessVersionTwo(string project)
    {
        XElement manifest = ManifestOf(BuiltOutput.Exe(project));
        XNamespace old = "http://schemas.microsoft.com/SMI/2005/WindowsSettings", current = "http://schemas.microsoft.com/SMI/2016/WindowsSettings";
        XElement[] settings = [.. manifest.Descendants().Where(e => e.Name.LocalName == "windowsSettings")];
        Assert.Single(settings);
        Assert.Equal("PerMonitorV2", settings[0].Element(current + "dpiAwareness")?.Value);
        Assert.Equal("true/pm", settings[0].Element(old + "dpiAware")?.Value);   // a version of Windows that knows only the first form is per-monitor aware too
    }

    /// <summary>The program runs as the user who starts it, on Windows 10 and 11.</summary>
    public static void AssertRunsAsTheUserWhoStartsIt(string project)
    {
        XElement manifest = ManifestOf(BuiltOutput.Exe(project));
        XElement level = manifest.Descendants().Single(e => e.Name.LocalName == "requestedExecutionLevel");
        Assert.Equal("asInvoker", level.Attribute("level")?.Value);
        Assert.Equal("false", level.Attribute("uiAccess")?.Value);
        Assert.Contains(manifest.Descendants(), e => e.Name.LocalName == "supportedOS" && e.Attribute("Id")?.Value == "{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}");   // Windows 10 and 11
    }

    /// <summary>One text, so the programs' manifests cannot drift apart: the project names the shared file, and keeps no copy of its own.</summary>
    public static void AssertUsesTheSharedManifestFile(string project)
    {
        string src = Path.Combine(Repo.Root, "src");
        Assert.True(File.Exists(Path.Combine(src, "app.manifest")));
        XDocument csproj = XDocument.Load(Path.Combine(src, project, project + ".csproj"));
        Assert.Equal(@"..\app.manifest", csproj.Descendants("ApplicationManifest").Single().Value);
        Assert.False(File.Exists(Path.Combine(src, project, "app.manifest")), project + " keeps its own copy of the manifest");
    }
}
