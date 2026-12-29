// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;

namespace Sgc.Core.Tests;

/// <summary>
/// Tests the window-places file. Removing it with the app deletes only the file, any unfinished save,
/// and its two folders if empty, never through a link. Each test uses its own temp folder.
/// </summary>
public sealed class WindowPlacesFileTests : IDisposable
{
    private const string App = "Sample App";
    private readonly string _root = Path.Join(Path.GetTempPath(), "sgc-places-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    [Fact]
    public void TheAppsFolderIsTheOneThePlacesAreIn()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(Path.GetDirectoryName(WindowPlacesFile.PathIn(local, App)), WindowPlacesFile.FolderFor(App));
    }

    public WindowPlacesFileTests() => Directory.CreateDirectory(_root);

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

    private string Family => Path.Join(_root, "SGC Labs");
    private string Folder => Path.Join(Family, App);
    private string Places => WindowPlacesFile.PathIn(_root, App);

    private void Make()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Places, "{}");
        File.WriteAllText(WindowPlacesFile.Unfinished(Places), "{");
    }

    [Fact]
    public void TheFileIsInTheAppsFolderUnderTheFamilys() => Assert.Equal(Path.Join(Folder, "windows.json"), Places);

    [Fact]
    public void TheFileAnUnfinishedSaveAndTheEmptyFoldersAreRemoved()
    {
        Make();
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.False(Directory.Exists(Family));
        Assert.True(Directory.Exists(_root));   // the profile folder itself is never touched
        Assert.Equal(2, _log.Count);
    }

    [Fact]
    public void WhatAnUpdateLeftGoesToo()
    {
        Make();
        string updates = Path.Join(Folder, "Updates"), room = Path.Join(updates, new string('a', 32));
        Directory.CreateDirectory(room);
        File.WriteAllText(Path.Join(updates, "busy"), "");
        File.WriteAllText(Path.Join(room, "SampleSetup-1.2.3.exe"), "x");
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.False(Directory.Exists(Family));
    }

    [Fact]
    public void InTheUpdatesFolderOnlyWhatAnUpdateNamesGoes()
    {
        Make();
        string updates = Path.Join(Folder, "Updates"), room = Path.Join(updates, new string('b', 32)),
            theirs = Path.Join(updates, "theirs");
        Directory.CreateDirectory(room);
        Directory.CreateDirectory(theirs);
        string[] stay = [Path.Join(room, "notes.txt"), Path.Join(theirs, "SampleSetup-1.2.3.exe")];
        foreach (string each in stay) { File.WriteAllText(each, "x"); }
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.All(stay, each => Assert.True(File.Exists(each)));
        Assert.False(File.Exists(Places));
    }

    [Fact]
    public void ASetupStillRunningKeepsOnlyItsOwnFolder()
    {
        Make();
        string[] rooms = [.. "abc".Select(c => Path.Join(Folder, "Updates", new string(c, 32)))];
        foreach (string room in rooms)
        {
            Directory.CreateDirectory(room);
            File.WriteAllText(Path.Join(room, "SampleSetup-1.2.3.exe"), "x");
        }
        using (new FileStream(Path.Join(rooms[1], "SampleSetup-1.2.3.exe"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        }
        Assert.Equal([false, true, false], rooms.Select(Directory.Exists));
        Assert.False(File.Exists(Places));
    }

    [Fact]
    public void ALinkedUpdatesFolderIsNeverFollowed()
    {
        Make();
        string elsewhere = Path.Join(_root, "elsewhere"), room = Path.Join(elsewhere, new string('c', 32));
        Directory.CreateDirectory(room);
        string kept = Path.Join(room, "SampleSetup-1.2.3.exe");
        File.WriteAllText(kept, "x");
        Assert.True(Junction(Path.Join(Folder, "Updates"), elsewhere));
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.True(File.Exists(kept));
        Directory.Delete(Path.Join(Folder, "Updates"));   // the link only
    }

    [Fact]
    public void ALinkedDownloadFolderIsNeverFollowed()
    {
        Make();
        string elsewhere = Path.Join(_root, "elsewhere"), kept = Path.Join(elsewhere, "SampleSetup-1.2.3.exe"),
            updates = Path.Join(Folder, "Updates");
        Directory.CreateDirectory(elsewhere);
        Directory.CreateDirectory(updates);
        File.WriteAllText(kept, "x");
        Assert.True(Junction(Path.Join(updates, new string('d', 32)), elsewhere));
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.True(File.Exists(kept));
    }

    [SymlinkFact]
    public void ALinkedSetupFileIsNeverFollowed()
    {
        Make();
        string kept = Path.Join(_root, "kept.exe"), room = Path.Join(Folder, "Updates", new string('e', 32)),
            link = Path.Join(room, "SampleSetup-1.2.3.exe");
        Directory.CreateDirectory(room);
        File.WriteAllText(kept, "x");
        File.CreateSymbolicLink(link, kept);
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.True(File.Exists(kept));
        Assert.True(File.Exists(link));   // not one an update makes
    }

    [Fact]
    public void AnythingElseInTheFoldersStaysAndSoDoTheyThen()
    {
        Make();
        string other = Path.Join(Folder, "notes.txt");
        File.WriteAllText(other, "theirs");
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.False(File.Exists(Places));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void AnotherAppsPlacesStay()
    {
        Make();
        string other = WindowPlacesFile.PathIn(_root, "Other App");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, "{}");
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.False(Directory.Exists(Folder));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void NothingThereIsNothingDone()
    {
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        WindowPlacesFile.RemoveFrom(Path.Join(_root, "no such folder"), App, _log.Add);
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALinkedFolderIsNeverFollowed(bool family)
    {
        string target = Path.Join(_root, "elsewhere");
        string there = family ? Path.Join(target, App) : target;
        Directory.CreateDirectory(there);
        File.WriteAllText(Path.Join(there, "windows.json"), "{}");
        if (!family) { Directory.CreateDirectory(Family); }
        Assert.True(Junction(family ? Family : Folder, target));
        WindowPlacesFile.RemoveFrom(_root, App, _log.Add);
        Assert.True(File.Exists(Path.Join(there, "windows.json")));
        Assert.True(Directory.Exists(Folder));
        Assert.Contains("is a link", Assert.Single(_log), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("..{0}Windows")]
    [InlineData("C:")]
    [InlineData("app.")]
    [InlineData(" app")]
    [InlineData(null)]
    public void OnlyAPlainNameNamesAFolder(string? app)
    {
        app = app?.Replace("{0}", Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => WindowPlacesFile.PathIn(_root, app!));
        WindowPlacesFile.RemoveFrom(_root, app!, _log.Add);   // and the removal, which never throws, does nothing
        Assert.Contains("stopped", Assert.Single(_log), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("relative")]
    [InlineData("")]
    [InlineData("C:relative")]
    [InlineData("{0}rooted")]
    public void ARelativeProfileFolderIsRefused(string folder)
    {
        folder = folder.Replace("{0}", Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => WindowPlacesFile.PathIn(folder, App));   // never a file under the current folder or drive
        WindowPlacesFile.RemoveFrom(folder, App, _log.Add);
        Assert.Contains("no profile folder", Assert.Single(_log), StringComparison.Ordinal);
    }

    [Fact]
    public void ThisPersonsFileIsUnderAFullPath()
    {
        string? file = WindowPlacesFile.PathFor(App);
        Assert.NotNull(file);   // a test run has a profile
        Assert.True(Path.IsPathFullyQualified(file));
        Assert.Throws<ArgumentException>(() => WindowPlacesFile.PathFor(".."));
    }

    [Fact]
    public void ThisPersonsOwnRunForAnAppWithNoFileRemovesNothing()
    {
        WindowPlacesFile.RemoveForThisPerson("SgcNoSuchApp" + Guid.NewGuid().ToString("N"), _log.Add);
        // nothing said, or only that a run with more rights does not look
        Assert.All(_log, line => Assert.Contains("not looked for", line, StringComparison.Ordinal));
    }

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
