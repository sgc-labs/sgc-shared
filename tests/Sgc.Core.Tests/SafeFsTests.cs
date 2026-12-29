// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Text;

namespace Sgc.Core.Tests;

/// <summary>ChappaaiSafeFs: handle-based work that never follows a link. Every test works in a folder of its own.</summary>
public sealed class SafeFsTests
{
    private static string OwnerSddl(string inherit, string rights = "FA")
    {
        string sid = Host.CurrentUserSid;
        return $"O:{sid}G:{sid}D:P(A;{inherit};{rights};;;{sid})";
    }

    [Fact]
    public void AFolderAndAFileOpenAsWhatTheyAre()
    {
        using TestFolder folder = new();
        string file = folder.MakeFile("a.txt");
        using SafeNode directory = SafeFs.OpenRoot(folder.Path, directory: true);
        using SafeNode node = SafeFs.OpenRoot(file, directory: false);
        Assert.True(directory.IsDirectory);
        Assert.False(node.IsDirectory);
        Assert.Equal(1u, node.LinkCount);
        Assert.NotEqual(directory.FileId, node.FileId);
    }

    [Fact]
    public void ADriveRootOpens()
    {
        using SafeNode root = SafeFs.OpenRoot(Path.GetPathRoot(Environment.SystemDirectory)!, directory: true);
        Assert.True(root.IsDirectory);
    }

    /// <summary>A program that holds a folder keeps others from listing it, never from seeing whose it is.</summary>
    [Fact]
    public void AHeldFoldersPermissionsCanStillBeRead()
    {
        using TestFolder folder = new();
        using SafeNode held = SafeFs.OpenFromDrive(folder.Path, true, SafeAccess.None, 0, null);
        Assert.ThrowsAny<IOException>(() => SafeFs.OpenRoot(folder.Path, directory: true));
        using SafeNode node = SafeFs.OpenRootForPermissions(folder.Path);
        Assert.NotEmpty(SafeFs.GetSecurity(node));
        string file = folder.Combine("file");
        File.WriteAllText(file, "x");
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenRootForPermissions(file));
    }

    [Fact]
    public void ASecondOpenOfTheSameFolderHasTheSameId()
    {
        using TestFolder folder = new();
        using SafeNode first = SafeFs.OpenRoot(folder.Path, directory: true);
        using SafeNode second = SafeFs.OpenRoot(folder.Path + "\\", directory: true);
        Assert.Equal(first.FileId, second.FileId);
    }

    [Fact]
    public void TheWrongKindIsRefused()
    {
        using TestFolder folder = new();
        string file = folder.MakeFile("a.txt");
        Assert.Contains("not a folder",
            Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(file, directory: true)).Message, StringComparison.Ordinal);
        Assert.Contains("a folder, not a file",
            Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(folder.Path, directory: false)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingPathIsAnOrdinaryIoFailureNotARefusal()
    {
        using TestFolder folder = new();
        IOException e = Assert.ThrowsAny<IOException>(() => SafeFs.OpenRoot(folder.Combine("missing"), directory: true));
        Assert.IsNotType<UnsafePathException>(e);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0x103, 0)]                        // STATUS_PENDING and the like say that it went well
    [InlineData(0x108, 0)]
    [InlineData(unchecked((int)0xC0000043), 32)]  // STATUS_SHARING_VIOLATION
    [InlineData(unchecked((int)0xC0000120), 995)] // STATUS_CANCELLED
    [InlineData(unchecked((int)0x80000005), 234)] // a warning is no success
    public void AChangeThatWentWellIsNotTakenForAFailure(int status, int error) => Assert.Equal(error, SafeFs.ErrorOf(status));

    [Fact]
    public void ADriveThatIsNotThereIsNotThere()
    {
        char[] free = [.. Enumerable.Range('D', 'Z' - 'D' + 1)
            .Select(c => (char)c)
            .Except(DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])))];
        Assert.NotEmpty(free);
        IOException e = Assert.Throws<IOException>(() => SafeFs.OpenRoot($@"{free[^1]}:\folder", directory: true));
        // ERROR_PATH_NOT_FOUND, as CreateFileW says it
        Assert.Equal(3, Assert.IsType<System.ComponentModel.Win32Exception>(e.InnerException).NativeErrorCode);
        Assert.True(SafeFs.IsNotThere(e));
    }

    [Theory]
    [InlineData("folder")]
    [InlineData(@"C:folder")]
    [InlineData(@"\folder")]
    public void APathThatIsNotAFullPathIsRefusedNotResolvedAgainstTheCurrentFolder(string path)
    {
        Assert.Throws<ArgumentException>(() => SafeFs.OpenRoot(path, directory: true));
    }

    [Fact]
    public void AShortNameIsTheSameFolderNotADifferentOne()
    {
        // A short name is another name for the same entry, not a link, so both paths reach the same folder.
        // Where the drive makes no short names the two paths are one.
        using TestFolder folder = new();
        string shortPath = Host.ShortPath(folder.Path);
        using SafeNode viaLong = SafeFs.OpenRoot(folder.Path, directory: true);
        using SafeNode viaShort = SafeFs.OpenRoot(shortPath, directory: true);
        Assert.Equal(viaLong.FileId, viaShort.FileId);
        Assert.Equal(folder.Path, SafeFs.RealPath(viaShort), ignoreCase: true);   // what tells a caller which one it is
    }

    [Theory]
    [InlineData(@"C:\Program Files\App", @"C:\", "program files|APP", true)]
    [InlineData(@"C:\Program Files\App", @"C:\", "PROGRA~1|App", true)]   // the short form Windows makes
    [InlineData(@"C:\Program Files\App", @"C:\", "PROGRAM|App", false)]   // a short form somebody gave it
    [InlineData(@"C:\Program Files\App", @"C:\", "PROGRA~1", false)]
    [InlineData(@"C:\Program Files\App", @"C:\", "PROGRA~1|App|inside", false)]
    [InlineData(@"C:\Elsewhere\App", @"C:\", "Program Files|App", false)]
    [InlineData(@"D:\Program Files\App", @"C:\", "PROGRA~1|App", false)]
    [InlineData(@"\\?\Volume{0}\App", @"C:\", "App", false)]   // a volume with no letter
    [InlineData(@"C:\", @"C:\", "", true)]
    [InlineData(null, @"C:\", "App", false)]
    public void WhatWasOpenedMustBeWhatWasAskedForNameByName(string? real, string drive, string names, bool same) =>
        Assert.Equal(same, SafeFs.IsSamePlace(real, drive, names.Split('|', StringSplitOptions.RemoveEmptyEntries)));

    [Fact]
    public void OnlyNetworkNamesAreNotLocal()
    {
        Assert.Null(SafeFs.NotLocalReason(Environment.SystemDirectory));
        Assert.Contains("not on a local drive", SafeFs.NotLocalReason(@"\\server\share\x"), StringComparison.Ordinal);
        Assert.Contains("not on a local drive", SafeFs.NotLocalReason(@"\\?\C:\Windows"), StringComparison.Ordinal);
    }

    [Fact]
    public void APathOffTheLocalDrivesIsRefused()
    {
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(@"\\server\share\x", directory: true));
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(@"\\?\C:\Windows", directory: true));
    }

    [Fact]
    public void AJunctionIsRefusedAsARoot()
    {
        using TestFolder folder = new();
        Host.MakeJunction(folder.Combine("link"), folder.MakeDirectory("target"));
        Assert.Contains("is a link",
            Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(folder.Combine("link"), directory: true)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AJunctionAboveTheRootIsRefused()
    {
        using TestFolder folder = new();
        string target = folder.MakeDirectory("target", "inner");
        Host.MakeJunction(folder.Combine("link"), folder.Combine("target"));
        string viaLink = Path.Join(folder.Combine("link"), "inner");
        Assert.True(Directory.Exists(viaLink));
        Assert.Contains("a link above it",
            Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(viaLink, directory: true)).Message, StringComparison.Ordinal);
        using SafeNode direct = SafeFs.OpenRoot(target, directory: true);   // the real path is fine
    }

    [SymlinkFact]
    public void SymbolicLinksAreRefusedAsRoots()
    {
        using TestFolder folder = new();
        File.CreateSymbolicLink(folder.Combine("filelink"), folder.MakeFile("target.txt"));
        Directory.CreateSymbolicLink(folder.Combine("dirlink"), folder.MakeDirectory("target"));
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(folder.Combine("filelink"), directory: false));
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(folder.Combine("dirlink"), directory: true));
    }

    [Fact]
    public void AFileWithAnotherNameIsRefusedUnderEitherName()
    {
        using TestFolder folder = new();
        string original = folder.MakeFile("a.txt");
        Host.MakeHardLink(folder.Combine("b.txt"), original);
        Assert.Contains("hard-linked",
            Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(original, directory: false)).Message, StringComparison.Ordinal);
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(folder.Combine("b.txt"), directory: false));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(@"a\b")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData(@"..\x")]
    public void ANameThatIsNotOnePlainNameIsRefused(string name)
    {
        using TestFolder folder = new();
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.Throws<ArgumentException>(() => SafeFs.OpenChild(parent, name, directory: true));
        Assert.Throws<ArgumentException>(() => SafeFs.CreateChild(parent, name, directory: false, null));
        Assert.Throws<ArgumentException>(() => SafeFs.DeleteChild(parent, name));
    }

    [Fact]
    public void AChildOpensByNameWithoutRegardToCase()
    {
        using TestFolder folder = new();
        folder.MakeDirectory("Inner");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using SafeNode child = SafeFs.OpenChild(parent, "inner", directory: true);
        Assert.True(child.IsDirectory);
    }

    [Fact]
    public void AJunctionChildIsRefusedAndAMissingOneIsAnIoFailure()
    {
        using TestFolder folder = new();
        Host.MakeJunction(folder.Combine("link"), folder.MakeDirectory("target"));
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenChild(parent, "link", directory: true));
        Assert.ThrowsAny<IOException>(() => SafeFs.OpenChild(parent, "link", directory: false));
        Assert.IsNotType<UnsafePathException>(Assert.ThrowsAny<IOException>(() => SafeFs.OpenChild(parent, "missing", directory: true)));
    }

    [Fact]
    public void AFileWhereAFolderIsWantedAndTheReverseAreRefusedForChildren()
    {
        using TestFolder folder = new();
        folder.MakeFile("a.txt");
        folder.MakeDirectory("d");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.ThrowsAny<IOException>(() => SafeFs.OpenChild(parent, "a.txt", directory: true));
        Assert.ThrowsAny<IOException>(() => SafeFs.OpenChild(parent, "d", directory: false));
    }

    [Fact]
    public void AHeldFileCanBeReadButNotChangedDeletedOrRenamedAndGivesItsPath()
    {
        using TestFolder folder = new();
        string path = folder.MakeFile("held.txt", "text");
        using SafeNode root = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeNode held = SafeFs.HoldChild(root, "held.txt", directory: false))
        {
            Assert.Equal(path, SafeFs.RealPath(held));
            Assert.Equal("text", File.ReadAllText(path));
            Assert.ThrowsAny<IOException>(() => File.WriteAllText(path, "other"));
            Assert.ThrowsAny<IOException>(() => File.Delete(path));
            Assert.ThrowsAny<IOException>(() => File.Move(path, folder.Combine("moved.txt")));
        }
        File.Delete(path);
    }

    [Fact]
    public void AFileOpenForWritingCannotBeHeld()
    {
        using TestFolder folder = new();
        string path = folder.MakeFile("busy.txt", "text");
        using SafeNode root = SafeFs.OpenRoot(folder.Path, directory: true);
        using FileStream writer = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        Assert.ThrowsAny<IOException>(() => SafeFs.HoldChild(root, "busy.txt", directory: false).Dispose());
    }

    [Fact]
    public void AHeldFolderCannotBeRenamedYetFilesAreStillMadeInItAndALinkIsRefused()
    {
        using TestFolder folder = new();
        string room = folder.MakeDirectory("room");
        Host.MakeJunction(folder.Combine("link"), room);
        using SafeNode root = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeFs.HoldChild(root, "room", directory: true))
        {
            Assert.True(Record.Exception(() => Directory.Move(room,
                folder.Combine("moved"))) is IOException or UnauthorizedAccessException);
            File.WriteAllText(Path.Join(room, "new.txt"), "text");
        }
        Assert.Throws<UnsafePathException>(() => SafeFs.HoldChild(root, "link", directory: true));
    }

    [Fact]
    public void ACreatedChildIsNewAndTheNameCannotBeCreatedTwice()
    {
        using TestFolder folder = new();
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeNode made = SafeFs.CreateChild(parent, "d", directory: true, null)) { Assert.True(made.IsDirectory); }
        using (SafeNode made = SafeFs.CreateChild(parent, "f.txt", directory: false, null)) { Assert.False(made.IsDirectory); }
        Assert.True(Directory.Exists(folder.Combine("d")));
        Assert.True(File.Exists(folder.Combine("f.txt")));
        Assert.ThrowsAny<IOException>(() => SafeFs.CreateChild(parent, "d", directory: true, null));
        Assert.ThrowsAny<IOException>(() => SafeFs.CreateChild(parent, "F.TXT", directory: false, null));
    }

    [Fact]
    public void ACreatedChildGetsTheGivenPermissionsAtCreation()
    {
        using TestFolder folder = new();
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        string sddl = OwnerSddl("OICI");
        using SafeNode made = SafeFs.CreateChild(parent, "d", directory: true, SafeFs.FromSddl(sddl));
        Assert.Equal(SafeFs.ToSddl(SafeFs.FromSddl(sddl)), SafeFs.ToSddl(SafeFs.GetSecurity(made)));
    }

    [Fact]
    public void ListingShowsFoldersFilesAndLinksWithoutFollowingThem()
    {
        using TestFolder folder = new();
        folder.MakeFile("a.txt");
        folder.MakeDirectory("d");
        Host.MakeJunction(folder.Combine("link"), folder.MakeDirectory("elsewhere"));
        using SafeNode node = SafeFs.OpenRoot(folder.Path, directory: true);
        IReadOnlyList<SafeEntry> entries = SafeFs.ListChildren(node);
        Assert.Contains(new SafeEntry("a.txt", false, false), entries);
        Assert.Contains(new SafeEntry("d", true, false), entries);
        Assert.Contains(new SafeEntry("link", true, true), entries);
        Assert.Contains(new SafeEntry("elsewhere", true, false), entries);
        Assert.Equal(4, entries.Count);
    }

    [Fact]
    public void ListingAnEmptyFolderAndAFileBothBehave()
    {
        using TestFolder folder = new();
        string file = folder.MakeFile("a.txt");
        using SafeNode node = SafeFs.OpenRoot(folder.MakeDirectory("empty"), directory: true);
        Assert.Empty(SafeFs.ListChildren(node));
        using SafeNode fileNode = SafeFs.OpenRoot(file, directory: false);
        Assert.Throws<ArgumentException>(() => SafeFs.ListChildren(fileNode));
    }

    [Fact]
    public void ALargeFolderListsEveryName()
    {
        using TestFolder folder = new();
        for (int i = 0; i < 700; i++)
        {
            File.WriteAllText(folder.Combine("a-long-enough-file-name-to-fill-the-buffer-" + i + ".txt"), "x");
        }
        using SafeNode node = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.Equal(700, SafeFs.ListChildren(node).Count);
    }

    [Fact]
    public void DeletingATreeDeletesALinkInsideAsALinkAndNeverItsTarget()
    {
        using TestFolder folder = new();
        string outside = folder.MakeDirectory("outside");
        string precious = folder.MakeFile(@"outside\precious.txt");
        string tree = folder.MakeDirectory("tree");
        folder.MakeFile(@"tree\a.txt");
        string readOnly = folder.MakeFile(@"tree\sub\ro.txt");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        Host.MakeJunction(folder.Combine("tree", "link"), outside);
        using (SafeNode root = SafeFs.OpenRoot(tree, directory: true, SafeAccess.Delete))
        {
            SafeFs.DeleteTree(root, includeSelf: true);
        }
        Assert.False(Directory.Exists(tree));
        Assert.True(File.Exists(precious));
    }

    [Fact]
    public void DeletingAChildDeletesThatNameOnly()
    {
        using TestFolder folder = new();
        folder.MakeFile("a.txt");
        folder.MakeFile("b.txt");
        using (SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true))
        {
            SafeFs.DeleteChild(parent, "a.txt");
        }
        Assert.False(File.Exists(folder.Combine("a.txt")));
        Assert.True(File.Exists(folder.Combine("b.txt")));
    }

    [Fact]
    public void RenamingAChildMovesItToTheNewNameAndReplacesOneThereOnlyWhenAsked()
    {
        using TestFolder folder = new();
        folder.MakeFile("a.txt", "first");
        folder.MakeFile("b.txt", "second");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.Throws<IOException>(() => SafeFs.RenameChild(parent, "a.txt", "b.txt", replace: false));   // never over a file by accident
        Assert.Equal("first", File.ReadAllText(folder.Combine("a.txt")));
        Assert.Equal("second", File.ReadAllText(folder.Combine("b.txt")));
        SafeFs.RenameChild(parent, "a.txt", "b.txt", replace: true);
        Assert.False(File.Exists(folder.Combine("a.txt")));
        Assert.Equal("first", File.ReadAllText(folder.Combine("b.txt")));
        SafeFs.RenameChild(parent, "b.txt", "c.txt", replace: false);
        Assert.Equal("first", File.ReadAllText(folder.Combine("c.txt")));
        Assert.False(File.Exists(folder.Combine("b.txt")));
    }

    // FILE_RENAME_INFORMATION is a flag, a handle, a length and the name (Microsoft Learn):
    // the handle starts at its own size, 8 in a 64-bit process and 4 in a 32-bit one.
    [Theory]
    [InlineData("b", true)]
    [InlineData("a longer name.txt", false)]
    public void WhatWindowsIsGivenForARenameIsLaidOutAsThisProcessLaysItOut(string to, bool replace)
    {
        int handle = IntPtr.Size;
        byte[] given = SafeFs.RenameInformation(0x1234, to, replace);
        Assert.Equal(handle, (int)Marshal.OffsetOf<SafeFs.NativeMethods.FileRenameInformation>("RootDirectory"));
        Assert.Equal(replace ? 1u : 0u, BitConverter.ToUInt32(given, 0));
        Assert.Equal(0x1234, handle == 8 ? BitConverter.ToInt64(given, 8) : BitConverter.ToInt32(given, 4));
        Assert.Equal(to.Length * 2, BitConverter.ToInt32(given, 2 * handle));
        Assert.Equal(to, System.Text.Encoding.Unicode.GetString(given, (2 * handle) + 4, to.Length * 2));
        Assert.Equal((handle == 8 ? 24 : 16) + (to.Length * 2), given.Length);
        Assert.All(given[((2 * handle) + 4 + (to.Length * 2))..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void RenamingAMissingChildOrToABadNameFailsAndAALinkIsRefused()
    {
        using TestFolder folder = new();
        folder.MakeFile("a.txt");
        string target = folder.MakeDirectory("target");
        Host.MakeJunction(folder.Combine("link"), target);
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.Throws<IOException>(() => SafeFs.RenameChild(parent, "nothing.txt", "b.txt", replace: true));
        Assert.Throws<ArgumentException>(() => SafeFs.RenameChild(parent, "a.txt", @"sub\b.txt", replace: true));
        Assert.ThrowsAny<IOException>(() => SafeFs.RenameChild(parent, "link", "b", replace: true));
        Assert.True(File.Exists(folder.Combine("a.txt")));
        Assert.True(Directory.Exists(target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHeldFileIsPutInPlaceThroughItsOwnHandle(bool exclusive)
    {
        using TestFolder folder = new();
        folder.MakeFile("name", "old");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeNode file = SafeFs.CreateChild(parent, "name.new", directory: false,
            securityDescriptor: null, exclusive, toRename: true))
        {
            SafeFs.ReplaceAll(file, "written"u8);
            Assert.Throws<IOException>(() => SafeFs.RenameChild(parent, file, "name.new", "name", replace: false));
            Assert.Equal("old", File.ReadAllText(folder.Combine("name")));
            Assert.Throws<ArgumentException>(() => SafeFs.RenameChild(parent, file, "name.new", @"sub\name", replace: true));
            SafeFs.RenameChild(parent, file, "name.new", "name", replace: true);
            Assert.Equal("written"u8.ToArray(), SafeFs.ReadAll(file, 100));
        }
        Assert.Equal("written", File.ReadAllText(folder.Combine("name")));
        Assert.False(File.Exists(folder.Combine("name.new")));
    }

    /// <summary>Between the write and the rename: another file at the name, nothing there, a link,
    /// a folder, or a second name for the same file.</summary>
    [Theory]
    [InlineData("another")]
    [InlineData("nothing")]
    [InlineData("link")]
    [InlineData("folder")]
    [InlineData("second name")]
    public void AFileThatIsNoLongerTheOneAtItsNameIsNotPutInPlace(string now)
    {
        using TestFolder folder = new();
        folder.MakeFile("name", "old");
        string beside = folder.Combine("name.new");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeNode file = SafeFs.CreateChild(parent, "name.new", directory: false, securityDescriptor: null, toRename: true))
        {
            SafeFs.ReplaceAll(file, "written"u8);
            if (now == "second name") { Host.MakeHardLink(folder.Combine("other"), beside); }
            else { File.Move(beside, folder.Combine("aside")); }
            if (now == "another") { File.WriteAllText(beside, "swapped"); }
            if (now == "folder") { _ = folder.MakeDirectory("name.new"); }
            if (now == "link") { Host.MakeJunction(beside, folder.MakeDirectory("target")); }
            UnsafePathException e = Assert.Throws<UnsafePathException>(() => SafeFs.RenameChild(parent, file,
                "name.new", "name", replace: true));
            Assert.False(SafeFs.IsNotThere(e));   // a caller that takes "not there" for "it has been moved" is not misled
        }
        Assert.Equal("old", File.ReadAllText(folder.Combine("name")));
        if (now == "another") { Assert.Equal("swapped", File.ReadAllText(beside)); }
    }

    [Fact]
    public void AFileNotOpenedToBeRenamedOrAFolderIsNotPutInPlace()
    {
        using TestFolder folder = new();
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeNode file = SafeFs.CreateChild(parent, "name.new", directory: false, securityDescriptor: null))
        {
            Assert.Throws<IOException>(() => SafeFs.RenameChild(parent, file, "name.new", "name", replace: true));
        }
        Assert.True(File.Exists(folder.Combine("name.new")));
        using SafeNode directory = SafeFs.CreateChild(parent, "folder", directory: true, securityDescriptor: null, toRename: true);
        Assert.Throws<ArgumentException>(() => SafeFs.RenameChild(parent, directory, "folder", "name", replace: true));
    }

    [Fact]
    public void RenamingAHardLinkedFileIsRefusedAndNothingMoves()
    {
        using TestFolder folder = new();
        string original = folder.MakeFile("a.txt", "shared");
        Host.MakeHardLink(folder.Combine("other.txt"), original);   // a second name for the same file
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.Throws<UnsafePathException>(() => SafeFs.RenameChild(parent, "a.txt", "b.txt", replace: true));
        Assert.True(File.Exists(folder.Combine("a.txt")));
        Assert.True(File.Exists(folder.Combine("other.txt")));
        Assert.False(File.Exists(folder.Combine("b.txt")));
    }

    [Fact]
    public void ALinkAtTheNewNameIsNeverFollowedAndAHardLinkedFileThereIsReplacedWithoutTouchingItsOtherName()
    {
        using TestFolder folder = new();
        folder.MakeFile("a.txt", "moving");
        string target = folder.MakeDirectory("target");
        folder.MakeFile(@"target\keep.txt", "kept");
        Host.MakeJunction(folder.Combine("link"), target);   // a folder link where the new name would go
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.ThrowsAny<IOException>(() => SafeFs.RenameChild(parent, "a.txt", "link", replace: true));
        Assert.Equal("moving", File.ReadAllText(folder.Combine("a.txt")));
        Assert.Equal("kept", File.ReadAllText(folder.Combine("target", "keep.txt")));   // nothing was put inside the target
        Assert.False(File.Exists(folder.Combine("target", "a.txt")));

        string original = folder.MakeFile("b.txt", "old content");
        Host.MakeHardLink(folder.Combine("b-other.txt"), original);
        // the name is replaced; the file that had two names keeps its other one as it was
        SafeFs.RenameChild(parent, "a.txt", "b.txt", replace: true);
        Assert.Equal("moving", File.ReadAllText(folder.Combine("b.txt")));
        Assert.Equal("old content", File.ReadAllText(folder.Combine("b-other.txt")));
    }

    [Fact]
    public void DeletingAChildLinkDeletesTheLinkNotTheTarget()
    {
        using TestFolder folder = new();
        string target = folder.MakeDirectory("target");
        folder.MakeFile(@"target\keep.txt");
        Host.MakeJunction(folder.Combine("link"), target);
        using (SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true))
        {
            SafeFs.DeleteChild(parent, "link");
        }
        Assert.False(Directory.Exists(folder.Combine("link")));
        Assert.True(File.Exists(folder.Combine("target", "keep.txt")));
    }

    [Fact]
    public void PermissionsRoundTripThroughSddl()
    {
        string sddl = AdminOnly.FolderSddl;
        Assert.Equal(sddl, SafeFs.ToSddl(SafeFs.FromSddl(sddl)));
        Assert.Throws<ArgumentException>(() => SafeFs.FromSddl("not sddl"));
    }

    [Fact]
    public void PermissionsCanBeSetThroughTheHandle()
    {
        using TestFolder folder = new();
        string path = folder.MakeDirectory("d");
        string sddl = OwnerSddl("OICI", "0x1f01ff");
        using (SafeNode node = SafeFs.OpenRoot(path, directory: true, SafeAccess.SetSecurity))
        {
            SafeFs.SetSecurity(node, SafeFs.FromSddl(sddl));
        }
        using SafeNode again = SafeFs.OpenRoot(path, directory: true);
        Assert.Equal(SafeFs.ToSddl(SafeFs.FromSddl(sddl)), SafeFs.ToSddl(SafeFs.GetSecurity(again)));
    }

    [Fact]
    public void ATreeGetsTheRuleObjectByObjectParentFirst()
    {
        using TestFolder folder = new();
        string root = folder.MakeDirectory("root");
        folder.MakeFile(@"root\a.txt");
        folder.MakeFile(@"root\sub\b.txt");
        List<string> seen = [];
        using (SafeNode node = SafeFs.OpenRoot(root, directory: true, SafeAccess.SetSecurity))
        {
            SafeFs.SetSecurityTree(node, root, (relative, isDirectory) =>
            {
                seen.Add(relative);
                return OwnerSddl(isDirectory ? "OICI" : string.Empty);
            });
        }
        Assert.Equal(string.Empty, seen[0]);
        Assert.Equal(4, seen.Count);
        Assert.Contains("a.txt", seen);
        Assert.True(seen.IndexOf("sub") < seen.IndexOf(@"sub\b.txt"));
        using SafeNode file = SafeFs.OpenRoot(Path.Join(root, "sub", "b.txt"), directory: false);
        Assert.Equal(SafeFs.ToSddl(SafeFs.FromSddl(OwnerSddl(string.Empty))), SafeFs.ToSddl(SafeFs.GetSecurity(file)));
    }

    [Fact]
    public void ALinkInsideATreeIsRefusedAndWhatItPointsToIsUntouched()
    {
        using TestFolder folder = new();
        string outside = folder.MakeDirectory("outside");
        string root = folder.MakeDirectory("root");
        Host.MakeJunction(Path.Join(root, "link"), outside);
        string before;
        using (SafeNode o = SafeFs.OpenRoot(outside, directory: true)) { before = SafeFs.ToSddl(SafeFs.GetSecurity(o)); }
        using (SafeNode node = SafeFs.OpenRoot(root, directory: true, SafeAccess.SetSecurity))
        {
            Assert.Contains("is a link",
                Assert.Throws<UnsafePathException>(() => SafeFs.SetSecurityTree(node, root,
                    (_, d) => OwnerSddl(d ? "OICI" : string.Empty))).Message,
                StringComparison.Ordinal);
        }
        using SafeNode after = SafeFs.OpenRoot(outside, directory: true);
        Assert.Equal(before, SafeFs.ToSddl(SafeFs.GetSecurity(after)));
    }

    [Fact]
    public void AFileIsReadAndReplacedThroughItsHandle()
    {
        using TestFolder folder = new();
        string path = folder.MakeFile("a.txt", "hello world");
        using (SafeNode node = SafeFs.OpenRoot(path, directory: false, SafeAccess.ReadWrite))
        {
            Assert.Equal("hello world", Encoding.UTF8.GetString(SafeFs.ReadAll(node, 64)));
            SafeFs.ReplaceAll(node, "short"u8);
            Assert.Equal("short", Encoding.UTF8.GetString(SafeFs.ReadAll(node, 64)));
        }
        Assert.Equal("short", File.ReadAllText(path));
    }

    [Fact]
    public void AFileOverTheLimitIsRefusedAndAFolderIsNotAFile()
    {
        using TestFolder folder = new();
        string path = folder.MakeFile("a.txt", new string('x', 100));
        using SafeNode node = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
        Assert.Throws<IOException>(() => SafeFs.ReadAll(node, 99));
        Assert.Equal(100, SafeFs.ReadAll(node, 100).Length);
        using SafeNode directory = SafeFs.OpenRoot(folder.Path, directory: true);
        Assert.Throws<ArgumentException>(() => SafeFs.ReadAll(directory, 10));
    }

    [Fact]
    public void ANodeThatWasDisposedIsNotUsed()
    {
        using TestFolder folder = new();
        SafeNode node = SafeFs.OpenRoot(folder.Path, directory: true);
        node.Dispose();
        Assert.Throws<ObjectDisposedException>(() => SafeFs.ListChildren(node));
        Assert.Throws<ObjectDisposedException>(() => SafeFs.GetSecurity(node));
    }

    [Fact]
    public void ARootHeldWithDenyDeleteCannotBeDeletedMeanwhile()
    {
        using TestFolder folder = new();
        string path = folder.MakeDirectory("d");
        using (SafeNode held = SafeFs.OpenRoot(path, directory: true, SafeAccess.None, denyDelete: true))
        {
            Assert.ThrowsAny<IOException>(() => Directory.Delete(path));
            Assert.True(Directory.Exists(path));
        }
        Directory.Delete(path);
    }

    [Fact]
    public void AFileMadeThroughItsFolderCanBeWrittenAndReadBack()
    {
        using TestFolder folder = new();
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeNode made = SafeFs.CreateChild(parent, "f.txt", directory: false, null))
        {
            SafeFs.ReplaceAll(made, "abc"u8);
            Assert.Equal("abc", Encoding.UTF8.GetString(SafeFs.ReadAll(made, 16)));
        }
        Assert.Equal("abc", File.ReadAllText(folder.Combine("f.txt")));
    }

    [Fact]
    public void ATreeDeeperThanTheOldLimitIsDeletedWithoutRecursionButASecurityWalkStillRefusesIt()
    {
        // A compromised proxy may write its own data folder: a tree nested past the old limit of 64 must not make a removal fail for ever.
        using TestFolder folder = new();
        string deep = folder.Path;
        for (int i = 0; i < 300; i++) { deep = Path.Join(deep, "d"); }
        Directory.CreateDirectory(@"\\?\" + deep);
        File.WriteAllText(@"\\?\" + Path.Join(deep, "leaf.txt"), "x");
        using SafeNode root = SafeFs.OpenRoot(folder.Path, directory: true, SafeAccess.Delete | SafeAccess.SetSecurity);
        Assert.Contains("levels deep",
            Assert.Throws<IOException>(() => SafeFs.SetSecurityTree(root, folder.Path,
                (_, d) => OwnerSddl(d ? "OICI" : string.Empty))).Message,
            StringComparison.Ordinal);
        SafeFs.DeleteTree(root, includeSelf: false);
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder.Path));   // all 300 folders and the file in the last one are gone
    }

    [Fact]
    public async Task ReplacingAFilesContentNeverEmptiesItFirst()
    {
        // A kill, a power loss or a full disk part-way through a rewrite must not leave the file empty or short:
        // its length never drops below the shorter of the two.
        using TestFolder folder = new();
        byte[] old = new byte[48 * 1024 * 1024], fresh = new byte[48 * 1024 * 1024];
        Array.Fill(old, (byte)'o');
        Array.Fill(fresh, (byte)'n');
        string path = folder.Combine("big.bin");
        File.WriteAllBytes(path, old);
        long lowest = long.MaxValue;
        using (SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true))
        using (SafeNode file = SafeFs.OpenChild(parent, "big.bin", directory: false, SafeAccess.ReadWrite))
        {
            using CancellationTokenSource stop = new();
            using ManualResetEventSlim watching = new();
            Task watcher = Task.Run(() =>
            {
                FileInfo info = new(path);
                while (!stop.IsCancellationRequested)
                {
                    info.Refresh();
                    lowest = Math.Min(lowest, info.Length);
                    watching.Set();
                }
            });
            Assert.True(watching.Wait(TimeSpan.FromSeconds(10)));   // writing starts only once the length is being watched
            SafeFs.ReplaceAll(file, fresh);
            stop.Cancel();
            await watcher;
        }
        Assert.Equal(fresh.Length, lowest);
        Assert.Equal(fresh, File.ReadAllBytes(path));
    }

    [Fact]
    public void ReplacingWithShorterContentCutsTheFileToTheNewLength()
    {
        using TestFolder folder = new();
        File.WriteAllText(folder.Combine("f.txt"), "a much longer old content");
        using (SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true))
        using (SafeNode file = SafeFs.OpenChild(parent, "f.txt", directory: false, SafeAccess.ReadWrite))
        {
            SafeFs.ReplaceAll(file, "new"u8);
        }
        Assert.Equal("new", File.ReadAllText(folder.Combine("f.txt")));
    }

    [NotElevatedFact]
    public void PrivilegesCannotBeSwitchedOnWithoutElevation()
    {
        Assert.Throws<UnauthorizedAccessException>(SafeFs.EnablePrivileges);
    }

    [ElevatedFact]
    public void PrivilegesAreSwitchedOnWhenElevated()
    {
        SafeFs.EnablePrivileges();
    }
}
