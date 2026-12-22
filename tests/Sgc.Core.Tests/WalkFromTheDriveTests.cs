// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;

namespace Sgc.Core.Tests;

/// <summary>A path is opened from the drive root down, and each folder is checked before anything in it is opened.</summary>
public sealed class WalkFromTheDriveTests
{
    private const string MissingName = "is-not-there";

    /// <summary>A junction whose target has nothing in it: only an open that went through it can find that out.</summary>
    private static string ThroughALink(TestFolder folder)
    {
        Host.MakeJunction(folder.Combine("link"), folder.MakeDirectory("target"));
        return folder.Combine("link", MissingName);
    }

    [Fact]
    public void ALinkAboveIsRefusedBeforeAnythingBeyondItIsLookedFor()
    {
        using TestFolder folder = new();
        string path = ThroughALink(folder);
        foreach (bool directory in new[] { true, false })
        {
            string message = Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(path, directory)).Message;
            Assert.Contains("a link above it", message, StringComparison.Ordinal);
            Assert.DoesNotContain(folder.Combine("target"), message, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("a link above it", AdminOnly.Check(path), StringComparison.Ordinal);
        Assert.Contains("a link above it", AdminOnly.CheckTree(path), StringComparison.Ordinal);
    }

    [Fact]
    public void TheFolderHoldingALinkIsCheckedBeforeTheLinkIsReached()
    {
        // The test folder belongs to this account, so a check from the top never gets as far as the link in it.
        using TestFolder folder = new();
        string path = ThroughALink(folder);
        foreach (string? reason in new[] { AdminOnly.CheckChain(path), AdminOnly.CheckParentChain(path), AdminOnly.CheckInstall(path), Assert.Throws<UnsafePathException>(() => AdminOnly.OpenChecked(path, directory: false)).Message })
        {
            Assert.NotNull(reason);
            Assert.DoesNotContain("link", reason, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(MissingName, reason, StringComparison.Ordinal);
            Assert.True(reason.Contains(" is owned by ", StringComparison.Ordinal) || reason.Contains(" can be changed by ", StringComparison.Ordinal), reason);
        }
    }

    [Fact]
    public void EachFolderAboveIsSeenOnceFromTheDriveDownAndTheLastNameIsNot()
    {
        using TestFolder folder = new();
        string path = folder.MakeDirectory("one", "two");
        List<string> expected = [];
        for (string? above = Path.GetDirectoryName(path); above is not null; above = Path.GetDirectoryName(above)) { expected.Insert(0, above); }
        List<string> seen = [];
        using SafeNode node = SafeFs.OpenFromDrive(path, null, SafeAccess.None, false, (_, at) => { seen.Add(at); return null; });
        Assert.Equal(expected, seen);
        Assert.True(node.IsDirectory);
    }

    [Fact]
    public void AReasonEndsTheWalkBeforeTheNextNameIsOpened()
    {
        using TestFolder folder = new();
        string stop = folder.MakeDirectory("one");
        List<string> seen = [];
        string message = Assert.Throws<UnsafePathException>(() => SafeFs.OpenFromDrive(Path.Combine(stop, MissingName, "more"), null, SafeAccess.None, false, (_, at) =>
        {
            seen.Add(at);
            return at == stop ? "stop here" : null;
        })).Message;
        Assert.Equal("stop here", message);
        Assert.Equal(stop, seen[^1]);
    }

    [Fact]
    public void ANameWithATildeIsNotLookedUpOnDiskToSpellThePath()
    {
        using TestFolder folder = new();
        folder.MakeDirectory("target", "a long folder name");
        Host.MakeJunction(folder.Combine("link"), folder.Combine("target"));
        string spelled = Host.ShortPath(folder.Combine("target", "a long folder name"));
        string path = folder.Combine("link", Path.GetFileName(spelled));
        Assert.Equal(path, SafeFs.FullPath(path));
        Assert.Contains("a link above it", Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(path, directory: true)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\a\..\b", @"C:\b")]
    [InlineData(@"C:\..\..\b\.\c", @"C:\b\c")]
    [InlineData("C:/a/b", @"C:\a\b")]
    [InlineData(@"C:\a~1\b", @"C:\a~1\b")]
    [InlineData(@"\\server\share\a~1", @"\\server\share\a~1")]
    public void TheFullFormComesFromTheTextAlone(string path, string expected) => Assert.Equal(expected, SafeFs.FullPath(path));

    [Fact]
    public void APathThroughAFileIsNotThere()
    {
        using TestFolder folder = new();
        string path = Path.Combine(folder.MakeFile("a.txt"), "inside");
        IOException e = Assert.ThrowsAny<IOException>(() => SafeFs.OpenRoot(path, directory: false));
        Assert.True(SafeFs.IsNotThere(e));
    }

    [Fact]
    public void AFolderThisAccountMayReadOpensBelowOneItMayNot()
    {
        // As %ProgramData%\SGC Labs is: administrators and SYSTEM only, with a folder in it that a person may read.
        using TestFolder folder = new();
        string inner = folder.MakeDirectory("closed", "open");
        DirectoryInfo closed = new(folder.Combine("closed"));
        using (SafeNode node = SafeFs.OpenRoot(inner, directory: true, SafeAccess.SetSecurity))
        {
            SafeFs.SetSecurity(node, SafeFs.FromSddl($"O:{Host.CurrentUserSid}G:{Host.CurrentUserSid}D:P(A;OICI;FA;;;{Host.CurrentUserSid})"));
        }
        DirectorySecurity before = closed.GetAccessControl(AccessControlSections.Access);
        DirectorySecurity shut = new();
        shut.SetSecurityDescriptorSddlForm("D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)", AccessControlSections.Access);
        closed.SetAccessControl(shut);
        try
        {
            using SafeNode node = SafeFs.OpenRoot(inner, directory: true);
            Assert.True(node.IsDirectory);
        }
        finally
        {
            before.SetAccessRuleProtection(false, false);
            closed.SetAccessControl(before);
        }
    }

    [Fact]
    public void WhatWasCheckedComesBackOpen()
    {
        string file = Path.Combine(Environment.SystemDirectory, "drivers");
        Assert.Null(AdminOnly.CheckChain(file));
        using SafeNode node = AdminOnly.OpenChecked(file, directory: true);
        using SafeNode same = SafeFs.OpenRoot(file, directory: true);
        Assert.Equal(same.FileId, node.FileId);
        Assert.Throws<UnsafePathException>(() => AdminOnly.OpenChecked(file, directory: false).Dispose());
    }
}
