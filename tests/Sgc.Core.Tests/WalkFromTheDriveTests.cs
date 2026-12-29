// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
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
        foreach (string? reason in new[] { AdminOnly.CheckChain(path), AdminOnly.CheckParentChain(path), AdminOnly.CheckInstall(path),
            Assert.Throws<UnsafePathException>(() => AdminOnly.OpenChecked(path, directory: false)).Message })
        {
            Assert.NotNull(reason);
            Assert.DoesNotContain("link", reason, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(MissingName, reason, StringComparison.Ordinal);
            Assert.True(reason.Contains(" is owned by ", StringComparison.Ordinal)
                || reason.Contains(" can be changed by ", StringComparison.Ordinal), reason);
        }
    }

    [Fact]
    public void EachFolderAboveIsSeenOnceFromTheDriveDownAndTheLastNameIsNot()
    {
        using TestFolder folder = new();
        string path = folder.MakeDirectory("one", "two");
        List<string> expected = [];
        for (string? above = Path.GetDirectoryName(path); above is not null; above = Path.GetDirectoryName(above))
        {
            expected.Insert(0, above);
        }
        List<string> seen = [];
        using SafeNode node = SafeFs.OpenFromDrive(path, null, SafeAccess.None, SafeFs.ShareWithAll, (_, at) =>
        {
            seen.Add(at);
            return null;
        });
        Assert.Equal(expected, seen);
        Assert.True(node.IsDirectory);
    }

    [Fact]
    public void AReasonEndsTheWalkBeforeTheNextNameIsOpened()
    {
        using TestFolder folder = new();
        string stop = folder.MakeDirectory("one");
        List<string> seen = [];
        string message = Assert.Throws<UnsafePathException>(() => SafeFs.OpenFromDrive(Path.Join(stop, MissingName, "more"), null,
            SafeAccess.None, SafeFs.ShareWithAll, (_, at) =>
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
        Assert.Contains("a link above it",
            Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(path, directory: true)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\a\..\b", @"C:\b")]
    [InlineData(@"C:\..\..\b\.\c", @"C:\b\c")]
    [InlineData("C:/a/b", @"C:\a\b")]
    [InlineData(@"C:\a~1\b", @"C:\a~1\b")]
    [InlineData(@"\\server\share\a~1", @"\\server\share\a~1")]
    public void TheFullFormComesFromTheTextAlone(string path, string expected) => Assert.Equal(expected, SafeFs.FullPath(path));

    [Theory]
    [InlineData(@"\??\..\..\Windows")]
    [InlineData(@"\?\..\Windows")]
    [InlineData(@"C:")]
    [InlineData(@"C:a")]
    [InlineData(@"\a")]
    [InlineData("C:\\a\0b")]
    public void OnlyADriveOrANetworkNameStartsAFullPath(string path)
    {
        Assert.Throws<ArgumentException>(() => SafeFs.FullPath(path));
        Assert.NotNull(AdminOnly.CheckChain(path));
    }

    [Fact]
    public void ANameWindowsWouldSpellAnotherWayIsRefused()
    {
        using TestFolder folder = new();
        foreach (string name in new[] { "tail. ", "tail ", "file:stream", new string('x', 256) })
        {
            string path = folder.Combine(name) + @"\inside";
            Assert.Contains("not a plain one",
                Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(path, directory: false)).Message, StringComparison.Ordinal);
            Assert.NotNull(AdminOnly.Check(path));
        }
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(folder.MakeDirectory("tail") + @". \", directory: true));
    }

    [SymlinkFact]
    public void AFileLinkOnTheWayIsALinkNotSomethingMissing()
    {
        using TestFolder folder = new();
        File.CreateSymbolicLink(folder.Combine("link"), folder.MakeFile("target"));
        Assert.Contains("a link above it",
            Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(folder.Combine("link", "inside"), directory: false)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ALetterThatStandsForAFolderIsRefused()
    {
        using TestFolder folder = new();
        string inner = folder.MakeDirectory("inner");
        string[] used = Environment.GetLogicalDrives();
        string letter = "ZYXWVUTSRQPONM".Select(c => $"{c}:").First(l => !used.Contains(l + @"\", StringComparer.OrdinalIgnoreCase));
        Subst($"{letter} \"{folder.Path}\"");
        try
        {
            Assert.True(Directory.Exists(letter + @"\inner"));
            foreach (string path in new[] { letter + @"\", letter + @"\inner" })
            {
                Assert.Contains("a substituted drive",
                    Assert.Throws<UnsafePathException>(() => SafeFs.OpenRoot(path, directory: true)).Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            Subst($"{letter} /D");
        }
        using SafeNode real = SafeFs.OpenRoot(inner, directory: true);

        static void Subst(string arguments)
        {
            using System.Diagnostics.Process subst = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(Path.Join(Environment.SystemDirectory, "subst.exe"), arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
            Assert.True(subst.WaitForExit(10_000));
            Assert.Equal(0, subst.ExitCode);
        }
    }

    [Fact]
    public void AShortSpellingOfTheAppsOwnPathIsTheSamePath()
    {
        using TestFolder folder = new();
        _ = folder.MakeDirectory("a long folder name");
        string app = folder.MakeFile(Path.Join("a long folder name", "App.exe"));
        Assert.True(PathText.IsSame(Host.ShortPath(app), app));
        Assert.True(PathText.IsSame(app.ToUpperInvariant(), app));
        Assert.True(PathText.IsSame(Path.Join(folder.Path, "x", "..", "a long folder name", "App.exe"), app));
        Assert.False(PathText.IsSame(folder.Combine("ALONGF~9", "App.exe"), app));
        Assert.False(PathText.IsSame(folder.Combine("App.exe"), app));
        Assert.False(PathText.IsSame("App.exe", app));
        Assert.False(PathText.IsSame(string.Empty, app));
    }

    [Fact]
    public void APathSomeoneElseWroteIsComparedWithoutLookingAtWhatItNames()
    {
        // Through a link to the app's own folder, by a short name: only a look on disk could tell that it leads to the same file.
        using TestFolder folder = new();
        _ = folder.MakeDirectory("a long folder name");
        string app = folder.MakeFile(Path.Join("a long folder name", "App.exe"));
        Host.MakeJunction(folder.Combine("link"), folder.Path);
        string shortName = Path.GetFileName(Path.GetDirectoryName(Host.ShortPath(app)))!;
        Assert.False(PathText.IsSame(folder.Combine("link", shortName, "App.exe"), app));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileSomeoneHoldsAnOplockOnIsGivenUpOnNotWaitedFor(bool onTheWay)
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held");
        string path = onTheWay ? Path.Join(held, "inside") : held;
        IOException e;
        using (Host.HoldOplock(held))
        {
            e = await Assert.ThrowsAnyAsync<IOException>(() => Task.Run(() => SafeFs.OpenFromDrive(path, null, SafeAccess.Read,
                SafeFs.ShareWithAll, (_, _) => null)
                .Dispose())
                .WaitAsync(TimeSpan.FromSeconds(15)));
        }
        // a file: no path leads through it
        if (onTheWay) { Assert.Equal(3, Assert.IsType<System.ComponentModel.Win32Exception>(e.InnerException).NativeErrorCode); }
        else { AssertStillHeld(e); }
        if (!onTheWay) { SafeFs.OpenRoot(held, directory: false, SafeAccess.Read).Dispose(); }   // let go of: opens as before
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALookGoesOnAtOnceWhileAnotherProgramHoldsTheFile(bool lookOnly)
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held");
        string before;
        using (SafeNode node = SafeFs.OpenRoot(held, directory: false)) { before = SafeFs.ToSddl(SafeFs.GetSecurity(node)); }
        using (Host.HoldOplock(held, lookOnly: lookOnly))
        {
            await Task.Run(() =>
            {
                using SafeNode byPath = SafeFs.OpenFromDrive(held, null, SafeAccess.None, SafeFs.ShareWithAll, (_, _) => null);
                using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
                using SafeFs.Faults calls = new();
                using SafeNode child = SafeFs.OpenChild(parent, "held", directory: false);
                Assert.Equal(1, calls.Calls.Count(c => c == SafeFs.NativeCall.OpenName));   // not tried again
                foreach (SafeNode node in new[] { byPath, child })
                {
                    Assert.Equal(before, SafeFs.ToSddl(SafeFs.GetSecurity(node)));
                    Assert.Equal(held, SafeFs.RealPath(node), ignoreCase: true);
                }
                Assert.Equal(byPath.FileId, child.FileId);
            }).WaitAsync(TimeSpan.FromSeconds(15));
        }
    }

    [Fact]
    public async Task AFileBesideAProgramThatIsHeldIsInUseUntilItIsLetGo()
    {
        using TestFolder folder = new();
        string program = folder.MakeFile("X.exe"), beside = folder.MakeFile("lib.dll");
        _ = folder.MakeDirectory("support");
        string below = folder.MakeFile(Path.Join("support", "helper.lock"));
        Task<bool> InUse() => Task.Run(() => AdminOnly.AnyInUse(program)).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(await InUse());
        foreach (string file in new[] { program, beside })
        {
            using (Host.HoldOplock(file)) { Assert.True(await InUse(), file); }
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { Assert.True(await InUse(), file); }
            // as a program that runs
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) { Assert.False(await InUse(), file); }
        }
        using (Host.HoldOplock(below)) { Assert.False(await InUse()); }   // the helper answers for those itself
        Assert.False(await InUse());
        Assert.False(AdminOnly.AnyInUse(folder.Combine("gone", "X.exe")));
        Assert.False(AdminOnly.AnyInUse("X.exe"));

        // five tries: a busy PC may let the second pass before the holder lets go
        bool waited = false;
        for (int i = 0; i < 5 && !waited; i++)
        {
            using IDisposable holder = i % 2 == 0
                ? Host.HoldOplock(beside)
                : new FileStream(beside, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Task<bool> look = InUse();
            await Task.Delay(100);
            holder.Dispose();
            waited = !await look;
        }
        Assert.True(waited);
    }

    /// <summary>The helper's own rights would let it past a holder that only reads, where the loader would be refused.</summary>
    [ElevatedFact]
    public void AFileThatIsHeldIsInUseWithTheBackupRightsOnToo()
    {
        using TestFolder folder = new();
        string program = folder.MakeFile("X.exe"), beside = folder.MakeFile("lib.dll");
        SafeFs.EnablePrivileges();
        Assert.False(AdminOnly.AnyInUse(program));
        foreach (FileAccess access in new[] { FileAccess.Read, FileAccess.ReadWrite })
        {
            using FileStream held = new(beside, FileMode.Open, access, FileShare.None);
            Assert.True(AdminOnly.AnyInUse(program), $"{access}");
        }
        Assert.False(AdminOnly.AnyInUse(program));
    }

    /// <summary>The one error for "a program that holds it has not let go", whichever call met it.</summary>
    private static void AssertStillHeld(IOException e) =>
        Assert.Equal(742,
            Assert.IsType<System.ComponentModel.Win32Exception>(Assert.IsType<IOException>(e).InnerException).NativeErrorCode);

    // The root of a drive is opened by its path. A lock on the real root would hold up every program on the PC, so a file stands in for it.
    [Fact]
    public async Task TheOpenByPathIsGivenUpOnToo()
    {
        const uint Read = 0x80000000;
        using TestFolder folder = new();
        string held = folder.MakeFile("held");
        using (Host.HoldOplock(held))
        {
            AssertStillHeld(await Assert.ThrowsAnyAsync<IOException>(() => Task.Run(() => SafeFs.OpenByPath(held, Read, SafeFs.ShareWithAll)
                .Dispose())
                .WaitAsync(TimeSpan.FromSeconds(15))));
        }
        SafeFs.OpenByPath(held, Read, SafeFs.ShareWithAll).Dispose();
    }

    [Fact]
    public async Task ARenameThroughItsHandleOverAHeldFileMovesNothing()
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held", "old");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using SafeNode made = SafeFs.CreateChild(parent, "new", directory: false, securityDescriptor: null, toRename: true);
        SafeFs.ReplaceAll(made, "new"u8);
        void Rename() => SafeFs.RenameChild(parent, made, "new", "held", replace: true);
        using (Host.HoldOplock(held, readHandle: true))
        {
            AssertStillHeld(await Assert.ThrowsAnyAsync<IOException>(() => Task.Run(Rename).WaitAsync(TimeSpan.FromSeconds(15))));
            Assert.True(File.Exists(folder.Combine("new")));
            Assert.Equal("old", File.ReadAllText(held));
        }
        Rename();
        made.Dispose();
        Assert.Equal("new", File.ReadAllText(held));
        Assert.False(File.Exists(folder.Combine("new")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHolderThatSharesNothingIsNotWaitedForEither(bool directory)
    {
        using TestFolder folder = new();
        string held = directory ? folder.MakeDirectory("held") : folder.MakeFile("held");
        SafeAccess access = directory ? SafeAccess.None : SafeAccess.Read;   // a folder is opened to be listed too
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using (Host.HoldOplock(held, readHandle: true, alone: true))
        {
            IOException e = await Assert.ThrowsAnyAsync<IOException>(() => Task.Run(() => SafeFs.OpenChild(parent,
                "held", directory, access)
                .Dispose())
                .WaitAsync(TimeSpan.FromSeconds(15)));
            // in use, by its sharing or by its lock
            Assert.True(Assert.IsType<System.ComponentModel.Win32Exception>(e.InnerException).NativeErrorCode is 32 or 742, e.Message);
        }
        SafeFs.OpenChild(parent, "held", directory, access).Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeleteOrARenameDoesNotWaitForAHolderEither(bool delete)
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        void Change()
        {
            if (delete) { SafeFs.DeleteChild(parent, "held"); }
            else { SafeFs.RenameChild(parent, "held", "moved", replace: false); }
        }

        using (Host.HoldOplock(held, readHandle: true))
        {
            AssertStillHeld(await Assert.ThrowsAnyAsync<IOException>(() => Task.Run(Change).WaitAsync(TimeSpan.FromSeconds(15))));
            Assert.True(File.Exists(held));
        }
        Change();   // let go of: as before
        Assert.False(File.Exists(held));

        string another = folder.MakeFile("held");
        IDisposable holder = Host.HoldOplock(another, readHandle: true);
        try
        {
            if (!delete) { File.Delete(folder.Combine("moved")); }
            Task change = Task.Run(Change);
            await Task.Delay(200);
            holder.Dispose();
            await change.WaitAsync(TimeSpan.FromSeconds(15));   // the holder let go in a moment
        }
        finally
        {
            holder.Dispose();
        }
        Assert.False(File.Exists(another));
    }

    [Fact]
    public void ADrivesRootOpensForItsPermissionsAndForWhatIsInIt()
    {
        using TestFolder folder = new();
        string drive = Path.GetPathRoot(folder.Path)!;
        using SafeNode root = SafeFs.OpenDriveRoot(drive);
        Assert.True(root.IsDirectory);
        Assert.NotEmpty(SafeFs.GetSecurity(root));
        string first = folder.Path[drive.Length..].Split('\\')[0];
        using (SafeNode inside = SafeFs.OpenChild(root, first, directory: true)) { Assert.True(inside.IsDirectory); }
        // it was not opened for that, so no other program's sharing counts
        Assert.ThrowsAny<IOException>(() => SafeFs.ListChildren(root));
        foreach (string wrong in new[] { folder.Path, "C:", @"\\server\share\" })
        {
            Assert.ThrowsAny<Exception>(() => SafeFs.OpenDriveRoot(wrong).Dispose());
        }
    }

    // Whoever holds a folder, whatever they share of it, keeps nobody from judging it,
    // from closing it to them and from opening by name what is in it.
    [Fact]
    public void AFolderSomeoneHoldsForThemselvesAloneOpensForItsPermissions()
    {
        using TestFolder folder = new();
        string held = folder.MakeDirectory("held");
        File.WriteAllText(Path.Join(held, "key"), "x");
        Host.MakeJunction(folder.Combine("link"), held);
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        using (SafeNode holder = SafeFs.OpenChild(parent, "held", directory: true, SafeAccess.None, exclusive: true))
        {
            IOException refused = Assert.ThrowsAny<IOException>(() => SafeFs.OpenChild(parent, "held", directory: true).Dispose());
            Assert.Equal(32, Assert.IsType<System.ComponentModel.Win32Exception>(refused.InnerException).NativeErrorCode);
            using SafeNode node = SafeFs.OpenFolderForPermissions(parent, "held", toChange: true);
            Assert.Equal(holder.FileId, node.FileId);
            SafeFs.SetSecurity(node, SafeFs.GetSecurity(node));
            using SafeNode key = SafeFs.OpenChild(node, "key", directory: false);
            Assert.False(key.IsDirectory);
            Assert.ThrowsAny<IOException>(() => SafeFs.ListChildren(node));
        }
        // only when it was asked for
        using (SafeNode look = SafeFs.OpenFolderForPermissions(parent, "held"))
        {
            Assert.ThrowsAny<Exception>(() => SafeFs.SetSecurity(look, SafeFs.GetSecurity(look)));
        }
        Assert.Throws<UnsafePathException>(() => SafeFs.OpenFolderForPermissions(parent, "link").Dispose());
        Assert.ThrowsAny<Exception>(() => SafeFs.OpenFolderForPermissions(parent, @"held\key").Dispose());
    }

    [Fact]
    public async Task ARenameOverAFileSomeoneHoldsIsGivenUpOnToo()
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held", "old");
        string fresh = folder.MakeFile("fresh", "new");
        using SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true);
        void Replace() => SafeFs.RenameChild(parent, "fresh", "held", replace: true);
        using (Host.HoldOplock(held, readHandle: true))
        {
            _ = await Assert.ThrowsAnyAsync<IOException>(() => Task.Run(Replace).WaitAsync(TimeSpan.FromSeconds(15)));
            Assert.True(File.Exists(fresh));
            Assert.True(File.Exists(held));
        }
        Replace();   // let go of: as before
        Assert.Equal("new", File.ReadAllText(held));
    }

    [Fact]
    public async Task ACallThatIsOverEndsNoLaterOneOnTheSameThread()
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held");
        _ = folder.MakeFile("gone");
        TimeSpan waited = default;
        TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable holder = Host.HoldOplock(held);
        try
        {
            Task open = Task.Factory.StartNew(() =>
            {
                using (SafeNode parent = SafeFs.OpenRoot(folder.Path, directory: true)) { SafeFs.DeleteChild(parent, "gone"); }
                Stopwatch clock = Stopwatch.StartNew();
                waiting.SetResult();
                File.OpenHandle(held).Dispose();   // an ordinary open, which waits for the holder
                waited = clock.Elapsed;
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            await waiting.Task;
            await Task.Delay(SafeFs.HeldTries * SafeFs.HeldWait * 2);   // past the moment the delete would have been ended
            holder.Dispose();
            await open.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            holder.Dispose();
        }
        Assert.True(waited.TotalMilliseconds > SafeFs.HeldTries * SafeFs.HeldWait, $"{waited}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SettingPermissionsDoesNotWaitForAHolderEither(bool directory)
    {
        using TestFolder folder = new();
        string held = directory ? folder.MakeDirectory("held") : folder.MakeFile("held");
        byte[] security = SafeFs.FromSddl($"O:{Host.CurrentUserSid}G:{Host.CurrentUserSid}D:P(A;;FA;;;{Host.CurrentUserSid})");
        using SafeNode node = SafeFs.OpenRoot(held, directory, SafeAccess.SetSecurity);
        byte[] before = SafeFs.GetSecurity(node);
        using (Host.HoldOplock(held, readHandle: true))
        {
            AssertStillHeld(await Assert.ThrowsAnyAsync<IOException>(() => Task.Run(() => SafeFs.SetSecurity(node, security))
                .WaitAsync(TimeSpan.FromSeconds(15))));
            Assert.Equal(before, SafeFs.GetSecurity(node));
        }
        SafeFs.SetSecurity(node, security);   // let go of: as before
        Assert.Equal(SafeFs.ToSddl(security), SafeFs.ToSddl(SafeFs.GetSecurity(node)));
    }

    [Fact]
    public async Task AHolderThatLetsGoInAMomentIsWaitedFor()
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held");
        IDisposable holder = Host.HoldOplock(held);
        try
        {
            Task<bool> open = Task.Run(() =>
            {
                using SafeNode node = SafeFs.OpenRoot(held, directory: false, SafeAccess.Read);
                return SafeFs.ReadAll(node, 10).Length == 1;
            });
            await Task.Delay(200);
            holder.Dispose();
            Assert.True(await open.WaitAsync(TimeSpan.FromSeconds(15)));
        }
        finally
        {
            holder.Dispose();
        }
    }

    [Fact]
    public void AFileIsOpenedToBeReadOnlyWhileNoOneCanWriteIt()
    {
        Assert.Equal(5u, SafeFs.CheckedShare(directory: false, SafeAccess.Read, denyDelete: false));   // read and delete, not write
        Assert.Equal(1u, SafeFs.CheckedShare(directory: false, SafeAccess.Read, denyDelete: true));
        Assert.Equal(7u, SafeFs.CheckedShare(directory: false, SafeAccess.None, denyDelete: false));
        Assert.Equal(3u, SafeFs.CheckedShare(directory: true, SafeAccess.Read, denyDelete: true));
        using TestFolder folder = new();
        string file = folder.MakeFile("a.txt");
        uint share = SafeFs.CheckedShare(directory: false, SafeAccess.Read, denyDelete: false);
        using (new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.ThrowsAny<IOException>(() => SafeFs.OpenFromDrive(file, false, SafeAccess.Read, share, null).Dispose());
        }
        using SafeNode node = SafeFs.OpenFromDrive(file, false, SafeAccess.Read, share, null);
        Assert.ThrowsAny<IOException>(() => new FileStream(file, FileMode.Open, FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete).Dispose());
    }

    [Fact]
    public void APathThroughAFileIsNotThere()
    {
        using TestFolder folder = new();
        string path = Path.Join(folder.MakeFile("a.txt"), "inside");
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
            SafeFs.SetSecurity(node,
                SafeFs.FromSddl($"O:{Host.CurrentUserSid}G:{Host.CurrentUserSid}D:P(A;OICI;FA;;;{Host.CurrentUserSid})"));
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
        string file = Path.Join(Environment.SystemDirectory, "drivers");
        Assert.Null(AdminOnly.CheckChain(file));
        using SafeNode node = AdminOnly.OpenChecked(file, directory: true);
        using SafeNode same = SafeFs.OpenRoot(file, directory: true);
        Assert.Equal(same.FileId, node.FileId);
        Assert.Throws<UnsafePathException>(() => AdminOnly.OpenChecked(file, directory: false).Dispose());
    }
}
