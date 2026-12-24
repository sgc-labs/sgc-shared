// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>That the tests leave nothing behind in the user's profile, also when a run is stopped.</summary>
public sealed class TestFolderTests
{
    private const string Ended = "0123456789ab", GoingOn = "ba9876543210";

    [Fact]
    public void EveryTestFolderIsInTheOneSharedFolder()
    {
        string path;
        using (TestFolder folder = new())
        {
            path = folder.Path;
            _ = folder.MakeFile("file");
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sgc-tests"),
                Path.GetDirectoryName(path));
        }
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public void FoldersOfARunThatWasStoppedAreRemovedAndThoseOfOneThatGoesOnAreNot()
    {
        using TestFolder shared = new();
        string left = shared.MakeDirectory(Ended + "-1", "inside"), live = shared.MakeDirectory(GoingOn + "-1"),
            other = shared.MakeDirectory("something else");
        File.WriteAllText(Path.Combine(left, "setup.exe"), "x");
        File.SetAttributes(Path.Combine(left, "setup.exe"), FileAttributes.ReadOnly);
        using (TestFolder.MarkRunning(shared.Path, GoingOn))
        {
            TestFolder.RemoveLeftovers(shared.Path);
            Assert.False(Directory.Exists(shared.Combine(Ended + "-1")));
            Assert.True(Directory.Exists(live));
        }
        Assert.Empty(Directory.GetFiles(shared.Path));   // Windows took the file with the run
        TestFolder.RemoveLeftovers(shared.Path);
        Assert.False(Directory.Exists(live));
        Assert.True(Directory.Exists(other));   // not a test's
    }

    [Fact]
    public void ARunThatEndedWithThePcIsNotTakenForOneThatGoesOn()
    {
        using TestFolder shared = new();
        string left = shared.MakeDirectory(Ended + "-7");
        _ = shared.MakeFile(Ended + ".running");
        TestFolder.RemoveLeftovers(shared.Path);
        Assert.False(Directory.Exists(left));
        Assert.Empty(Directory.GetFiles(shared.Path));
    }

    [Fact]
    public void ALinkInALeftoverIsRemovedAsALink()
    {
        using TestFolder shared = new();
        using TestFolder elsewhere = new();
        string kept = elsewhere.MakeFile("kept"), inside = shared.MakeDirectory(Ended + "-1"), itself = shared.Combine(Ended + "-2");
        Host.MakeJunction(Path.Combine(inside, "link"), elsewhere.Path);
        Host.MakeJunction(itself, elsewhere.Path);
        TestFolder.RemoveLeftovers(shared.Path);
        Assert.False(Directory.Exists(inside));
        Assert.False(Directory.Exists(itself));
        Assert.True(File.Exists(kept));
    }

    [Fact]
    public void ALeftoverStillInUseIsLeftForAnotherTimeAndStopsNothing()
    {
        using TestFolder shared = new();
        string held = shared.MakeDirectory(Ended + "-1"), free = shared.MakeDirectory(Ended + "-2");
        using (new FileStream(Path.Combine(held, "held"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            TestFolder.RemoveLeftovers(shared.Path);
            Assert.True(Directory.Exists(held));
            Assert.False(Directory.Exists(free));
        }
        TestFolder.RemoveLeftovers(shared.Path);
        Assert.False(Directory.Exists(held));
    }
}
