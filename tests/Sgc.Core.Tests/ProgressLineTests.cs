// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>The family's one rule for a line about what is happening now.</summary>
public sealed class ProgressLineTests
{
    [Theory]
    [InlineData("Installing files", "Installing files…")]
    [InlineData("Installing files…", "Installing files…")]
    [InlineData("Installing files...", "Installing files…")]
    [InlineData("Installing files ", "Installing files…")]
    [InlineData("", "")]
    public void AProgressLineEndsInOneEllipsis(string words, string shown) => Assert.Equal(shown, ProgressLine.Ongoing(words));

    [Fact]
    public void EveryStepTheProgressWindowShowsEndsInAnEllipsis()
    {
        ElevatedProgressModel m = new();
        Assert.EndsWith(ProgressLine.Ellipsis, m.OnShow, StringComparison.Ordinal);
        m.Step(new ElevatedProgress(1, 2, "Stopping the service"));
        Assert.Equal("Stopping the service…", m.OnShow);
        m.End(new ElevatedResult(true, null, false));
        Assert.Equal(ElevatedProgressModel.DoneSentence, m.OnShow);   // an outcome keeps its full stop
    }
}
