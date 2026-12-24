// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Runtime.InteropServices;
using Sgc.Setup;

namespace Sgc.Setup.Tests;

public sealed class PendingRestartTests
{
    private const string Folder = @"C:\Program Files\App";
    private const string Program = @"C:\Program Files\App\App.exe";

    private static readonly PendingMove Deletion = new(@"*1\??\" + Program, "");
    private static readonly PendingMove Replacement = new(@"*1\??\C:\Program Files\App\TBD1.tmp", @"!\??\C:\PROGRAM FILES\App\App.exe");

    [Theory]
    [InlineData(@"\??\C:\Program Files\App\App.exe")]
    [InlineData(@"*1\??\C:\Program Files\App\App.exe")]
    [InlineData(@"\??\C:\Program Files\Other\..\App\App.exe")]
    public void AFileOfTheAppWaits(string name) =>
        Assert.Equal([Program], PendingRestart.WaitingIn([new(name, "")], Folder));

    [Theory]
    [InlineData(@"\??\C:\Program Files\App 2\App.exe")]
    [InlineData(@"\??\C:\Program Files\Application\App.exe")]
    [InlineData(@"\??\C:\Program Files\App\..\Other\App.exe")]
    [InlineData(@"\??\C:\Program Files\App")]
    [InlineData(@"\??\C:\Windows\Temp\Program Files\App\App.exe")]
    [InlineData(@"\??\D:\Program Files\App\App.exe")]
    [InlineData(@"\??\UNC\server\Program Files\App\App.exe")]
    [InlineData(@"\??\")]
    [InlineData("")]
    public void AnythingElseIsNotTheApps(string name)
    {
        PendingMove[] list = [new(name, "")];
        Assert.Empty(PendingRestart.WaitingIn(list, Folder));
        Assert.Empty(PendingRestart.GoneAfter(list, Folder));
        Assert.False(PendingRestart.AnyUnclear(list, Folder));
    }

    [Fact]
    public void AFileOnItsWayIntoTheFolderWaits() =>
        Assert.Equal([@"C:\Temp\new.tmp"], PendingRestart.WaitingIn([new(@"\??\C:\Temp\new.tmp", @"!\??\" + Program)], Folder));

    [Fact]
    public void AFileOfTheAppIsFoundAmongOtherPrograms()
    {
        PendingMove other = new(@"\??\C:\Temp\a.tmp", "");
        Assert.Equal([Program], PendingRestart.WaitingIn([other, Deletion, other], Folder));
    }

    [Fact]
    public void AClosingBackslashOnTheFolderMakesNoDifference() =>
        Assert.Equal([Program], PendingRestart.WaitingIn([Deletion], Folder + @"\"));

    [Fact]
    public void ADeletedFileIsGone() =>
        Assert.Equal([Program], PendingRestart.GoneAfter([Deletion], Folder));

    [Fact]
    public void AFileDeletedTwiceIsGoneOnce() =>
        Assert.Equal([Program], PendingRestart.GoneAfter([Deletion, Deletion], Folder));

    [Fact]
    public void AFileThatIsMovedAwayIsGone() =>
        Assert.Equal([Program], PendingRestart.GoneAfter([Deletion with { To = @"\??\C:\Temp\old.tmp" }], Folder));

    [Fact]
    public void AFileThatIsReplacedAfterItsDeletionStays() =>
        Assert.Empty(PendingRestart.GoneAfter([Deletion, Replacement], Folder));

    [Fact]
    public void AFileThatIsDeletedAfterItsReplacementIsGone() =>
        Assert.Equal([Program], PendingRestart.GoneAfter([Replacement, Deletion], Folder));

    [Fact]
    public void AReplacementForAnotherFileHelpsNothing()
    {
        PendingMove other = Replacement with { To = @"!\??\C:\Program Files\App\Other.dll" };
        Assert.Equal([Program], PendingRestart.GoneAfter([Deletion, other], Folder));
    }

    [Theory]
    [InlineData(@"\??\C:\Program Files\App\TBD1.tmp")]
    [InlineData(@"\??\C:\Program Files\App\1a2b.RBF")]
    public void WhatWindowsInstallerLeftIsNoLoss(string name) =>
        Assert.Empty(PendingRestart.GoneAfter([new(name, "")], Folder));

    [Theory]
    [InlineData("\\??\\C:\\Program Files\\App\\a\0b")]
    [InlineData(@"C:\PROGRAM FILES\App\App.exe")]
    [InlineData(@"\??\GLOBALROOT\C:\Program Files\App\App.exe")]
    public void ANameOfTheFolderThatCannotBeReadIsUnclear(string name)
    {
        Assert.True(PendingRestart.AnyUnclear([new(name, "")], Folder));
        Assert.True(PendingRestart.AnyUnclear([new(@"\??\C:\Temp\a.tmp", name)], Folder));
    }

    [Fact]
    public void AShortNameIsTheSameFile()
    {
        string folder = Directory.CreateTempSubdirectory("a longer name than eight ").FullName;
        try
        {
            string file = Path.Combine(folder, "a longer file name.exe");
            File.WriteAllText(file, "");
            Assert.Equal([file], PendingRestart.GoneAfter([new(@"\??\" + ShortNameOf(file), "")], folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void TheRegistrysLinesAreReadInPairs() =>
        Assert.Equal([new("a", ""), new("b", "c")], PendingRestart.InPairs(["a", "", "b", "c"]));

    [Fact]
    public void ALastLineWithoutANewNameIsADeletion() =>
        Assert.Equal([new("a", "b"), new("c", "")], PendingRestart.InPairs(["a", "b", "c"]));

    [Fact]
    public void AnEmptyListIsNothing()
    {
        Assert.Empty(PendingRestart.InPairs([]));
        Assert.Empty(PendingRestart.WaitingIn([], Folder));
        Assert.Empty(PendingRestart.GoneAfter([], Folder));
        Assert.False(PendingRestart.AnyUnclear([], Folder));
    }

    [Fact]
    public void ThisPcCanBeRead()
    {
        string folder = @"C:\Program Files\No such app " + Guid.NewGuid();
        Assert.False(PendingRestart.WaitsForFilesIn(folder));
        Assert.False(PendingRestart.LosesFilesIn(folder));
    }

    // the name itself on a drive that keeps no short names
    private static string ShortNameOf(string path)
    {
        char[] name = new char[1024];
        int length = GetShortPathName(path, name, name.Length);
        return length == 0 ? path : new string(name, 0, length);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
    private static extern int GetShortPathName(string path, char[] name, int size);
}
