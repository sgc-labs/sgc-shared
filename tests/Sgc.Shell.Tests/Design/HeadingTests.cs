// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace Sgc.Shell.Tests.Design;

/// <summary>
/// <see cref="Heading.LevelProperty"/>: one way to make a heading that builds for .NET 11 and .NET Framework 4.8. On .NET 11, which these
/// tests run on, it must set Narrator's heading level exactly as <c>AutomationProperties.HeadingLevel</c> did,
/// so every window keeps its headings.
/// </summary>
[Trait("Tier", "Window")]
public sealed class HeadingTests
{
    private static readonly string[] SharedProjects = ["Sgc.Shell", "Sgc.Setup"];

    [Fact]
    public void EachLevelSetsTheSameHeadingLevelForScreenReaders() => Sta.Run(() =>
    {
        TextBlock text = new();
        Assert.Equal(0, Heading.GetLevel(text));
        Assert.Equal(AutomationHeadingLevel.None, AutomationProperties.GetHeadingLevel(text));
        for (int level = 1; level <= 9; level++)
        {
            Heading.SetLevel(text, level);
            Assert.Equal(level, Heading.GetLevel(text));
            Assert.Equal(Enum.Parse<AutomationHeadingLevel>("Level" + level), AutomationProperties.GetHeadingLevel(text));
        }
        Heading.SetLevel(text, 0);
        Assert.Equal(AutomationHeadingLevel.None, AutomationProperties.GetHeadingLevel(text));
    });

    [Fact]
    public void ALevelOutsideOneToNineIsRefused() => Sta.Run(() =>
    {
        TextBlock text = new();
        _ = Assert.Throws<ArgumentException>(() => Heading.SetLevel(text, 10));
        _ = Assert.Throws<ArgumentException>(() => Heading.SetLevel(text, -1));
        Assert.Equal(AutomationHeadingLevel.None, AutomationProperties.GetHeadingLevel(text));
    });

    [Fact]
    public void XamlSetsItAsAnAttachedProperty() => Sta.Run(() =>
    {
        const string Xaml =
            "<TextBlock xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" "
            + "xmlns:d=\"clr-namespace:Sgc.Shell.Design;assembly=Sgc.Shell\" d:Heading.Level=\"2\" />";
        TextBlock text = (TextBlock)System.Windows.Markup.XamlReader.Parse(Xaml);
        Assert.Equal(AutomationHeadingLevel.Level2, AutomationProperties.GetHeadingLevel(text));
    });

    [Fact]
    public void NoSharedXamlSetsTheHeadingLevelDirectly()
    {
        // AutomationProperties.HeadingLevel does not exist on .NET Framework 4.8,
        // so a shared file that set it would stop the setup window building
        string[] direct = [.. SharedProjects
            .SelectMany(p => Repo.SourceFiles(Repo.Src(p), ".xaml"))
            .Where(f => File.ReadAllText(f).Contains("AutomationProperties.HeadingLevel", StringComparison.Ordinal))
            .Select(Path.GetFileName)!];
        Assert.Empty(direct);
    }
}
