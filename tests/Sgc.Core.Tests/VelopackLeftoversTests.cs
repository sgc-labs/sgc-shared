// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core.Tests;

/// <summary>
/// What a per-machine Velopack release leaves in a person's profile when it is opened: only that exact layout is removed, never
/// anything else, never through a link, never recursively. Each test works in a folder of its own under the temp folder. No test carries
/// Velopack's binary, so the check of Update.exe's version information is given: it says yes to a file whose text is "velopack".
/// </summary>
public sealed class VelopackLeftoversTests : IDisposable
{
    private const string Id = "TestApp";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sgc-velopack-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    public VelopackLeftoversTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        // links first, so the recursive delete of the test's folder never goes through one
        foreach (string link in Directory.EnumerateFileSystemEntries(_root, "*", SearchOption.AllDirectories)
            .Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
            .ToList())
        {
            if (Directory.Exists(link)) { Directory.Delete(link); } else { File.Delete(link); }
        }
        Directory.Delete(_root, recursive: true);
    }

    private string Folder => Path.Combine(_root, Id);
    private string Update => Path.Combine(Folder, "Update.exe");
    private string Packages => Path.Combine(Folder, "packages");
    private string Velopack => Path.Combine(_root, "velopack");
    private string Log => Path.Combine(Velopack, "velopack_" + Id + ".log");

    private static bool StandIn(string path) => File.ReadAllText(path) == "velopack";

    private void MakeLeftovers(string update = "velopack", bool packages = true, bool log = true)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Update, update);
        if (packages) { Directory.CreateDirectory(Packages); }
        if (log)
        {
            Directory.CreateDirectory(Velopack);
            File.WriteAllText(Log, "a log");
        }
    }

    private IReadOnlyList<string> Remove() => VelopackLeftovers.RemoveFrom(_root, Id, _log.Add, StandIn);

    [Fact]
    public void TheExactLayoutIsRemoved()
    {
        MakeLeftovers();
        IReadOnlyList<string> removed = Remove();
        Assert.Equal([Update, Packages, Folder, Log, Velopack], removed);
        Assert.False(Directory.Exists(Folder));
        Assert.False(Directory.Exists(Velopack));
        Assert.True(Directory.Exists(_root));   // the profile folder itself is never touched
    }

    [Fact]
    public void TheFolderWithoutItsPackagesFolderIsRemovedToo()
    {
        MakeLeftovers(packages: false, log: false);
        Assert.Equal([Update, Folder], Remove());
    }

    [Fact]
    public void AnUpdateExeThatIsNotVelopacksKeepsTheFolderWhole()
    {
        MakeLeftovers(update: "some other program");
        Remove();
        Assert.True(File.Exists(Update));
        Assert.True(Directory.Exists(Packages));
        Assert.False(File.Exists(Log));   // the log is Velopack's by its name and place
    }

    [Fact]
    public void WhatAnEndedRunLeftIsFinishedLater()
    {
        // an earlier run removed Update.exe and then was ended, or could not remove packages: the next run removes the rest
        Directory.CreateDirectory(Packages);
        Assert.Equal([Packages, Folder], Remove());
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void AnEmptyAppFolderIsRemoved()
    {
        Directory.CreateDirectory(Folder);
        Assert.Equal([Folder], Remove());
        Assert.True(Directory.Exists(_root));
    }

    [Theory]
    [InlineData("packages\\PuddleJumper-0.8.0-full.nupkg")]
    [InlineData("data.json")]
    public void WithoutUpdateExeAnythingMoreStillKeepsTheFolderWhole(string extra)
    {
        string path = Path.Combine(Folder, extra);
        Directory.CreateDirectory(Packages);
        File.WriteAllText(path, "the person's");
        Assert.Empty(Remove());
        Assert.True(File.Exists(path));
        Assert.True(Directory.Exists(Packages));
    }

    [Fact]
    public void WithoutUpdateExeALinkedPackagesFolderIsNeverFollowed()
    {
        Directory.CreateDirectory(Folder);
        string target = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(target);
        Assert.True(Junction(Packages, target));
        Assert.Empty(Remove());
        Assert.True(Directory.Exists(Packages));
        Assert.True(Directory.Exists(target));
    }

    [Fact]
    public void AnotherFolderOfTheSameNameElsewhereIsNeverLookedAt()
    {
        // only the app's own folder in the profile folder: an empty folder of that name one level down stays
        string nested = Path.Combine(_root, "Other", Id);
        Directory.CreateDirectory(nested);
        Assert.Empty(Remove());
        Assert.True(Directory.Exists(nested));
    }

    [Theory]
    [InlineData("data.json")]
    [InlineData("packages\\PuddleJumper-0.8.0-full.nupkg")]
    [InlineData("current\\app.exe")]
    [InlineData("Update.exe.bak")]
    public void AnythingMoreInTheFolderKeepsItWhole(string extra)
    {
        MakeLeftovers(log: false);
        string path = Path.Combine(Folder, extra);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "the person's");
        Assert.Empty(Remove());
        Assert.True(File.Exists(path));
        Assert.True(File.Exists(Update));
    }

    [Fact]
    public void AFolderNamedUpdateExeIsLeft()
    {
        Directory.CreateDirectory(Update);
        Assert.Empty(Remove());
        Assert.True(Directory.Exists(Update));
    }

    [Fact]
    public void TheSharedVelopackFolderStaysWhenAnotherAppUsesIt()
    {
        Directory.CreateDirectory(Velopack);
        File.WriteAllText(Log, "ours");
        string theirs = Path.Combine(Velopack, "velopack_OtherApp.log");
        File.WriteAllText(theirs, "theirs");
        Assert.Equal([Log], Remove());
        Assert.True(File.Exists(theirs));
    }

    [Fact]
    public void NothingThereIsNothingDone()
    {
        Assert.Empty(Remove());
        Assert.Empty(VelopackLeftovers.RemoveFrom(Path.Combine(_root, "no such folder"), Id, _log.Add, StandIn));
    }

    [Fact]
    public void ALinkedFolderIsNeverFollowed()
    {
        // the app's folder is a junction to somewhere else: what is there stays, and so does the junction
        string target = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(Path.Combine(target, "packages"));
        File.WriteAllText(Path.Combine(target, "Update.exe"), "velopack");
        Assert.True(Junction(Folder, target));
        Assert.Empty(Remove());
        Assert.True(File.Exists(Path.Combine(target, "Update.exe")));
        Assert.True(Directory.Exists(Path.Combine(target, "packages")));
        Assert.True(Directory.Exists(Folder));
        Assert.Contains(_log, l => l.Contains("is a link", StringComparison.Ordinal));
    }

    [Fact]
    public void ALinkedPackagesFolderIsNeverFollowed()
    {
        MakeLeftovers(packages: false, log: false);
        string target = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(target);
        Assert.True(Junction(Packages, target));
        Assert.Empty(Remove());
        Assert.True(File.Exists(Update));
        Assert.True(Directory.Exists(target));
    }

    [Fact]
    public void ALinkedVelopackFolderIsNeverFollowed()
    {
        string target = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "velopack_" + Id + ".log"), "x");
        Assert.True(Junction(Velopack, target));
        Assert.Empty(Remove());
        Assert.True(File.Exists(Path.Combine(target, "velopack_" + Id + ".log")));
        Assert.True(Directory.Exists(Velopack));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a\\b")]
    [InlineData("a/b")]
    [InlineData("..\\Windows")]
    [InlineData("C:")]
    [InlineData("app.")]
    [InlineData("app name")]
    [InlineData(null)]
    public void OnlyAPlainAppIdNamesAFolder(string? id)
    {
        Assert.False(VelopackLeftovers.IsPlainName(id));
        Assert.Empty(VelopackLeftovers.RemoveFrom(_root, id!, _log.Add, _ => true));
    }

    [Theory]
    [InlineData("PuddleJumper")]
    [InlineData("Some.App-2_x")]
    public void APlainAppIdIsAccepted(string id) => Assert.True(VelopackLeftovers.IsPlainName(id));

    [Fact]
    public void ARelativeProfileFolderIsRefused() => Assert.Empty(VelopackLeftovers.RemoveFrom("relative", Id, _log.Add, _ => true));

    [Fact]
    public void OnlyVelopacksVersionInformationCounts()
    {
        // a file with no version information, and a program whose product is another's
        string plain = Path.Combine(_root, "plain.exe");
        File.WriteAllText(plain, "x");
        Assert.False(VelopackLeftovers.IsVelopack(plain));
        Assert.False(VelopackLeftovers.IsVelopack(Path.Combine(Environment.SystemDirectory, "cmd.exe")));
        Assert.False(VelopackLeftovers.IsVelopack(Path.Combine(_root, "missing.exe")));
    }

    [Fact]
    public void ThisPersonsOwnRunNeverThrows() =>
        _ = VelopackLeftovers.RemoveForThisPerson("SgcNoSuchApp" + Guid.NewGuid().ToString("N"), _log.Add);

    // a directory junction (needs no special right, unlike a symbolic link), made by Windows' own mklink
    private static bool Junction(string link, string target)
    {
        using Process p = Process.Start(new ProcessStartInfo("cmd.exe",
            $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode == 0 && Directory.Exists(link);
    }
}
