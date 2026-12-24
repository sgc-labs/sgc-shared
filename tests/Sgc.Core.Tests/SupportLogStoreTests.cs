// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Sgc.Core.Tests;

/// <summary>Support log: kept in the helper's admin-only folder, opened by handle, never through a link;
/// no log when the checks fail.</summary>
public sealed class SupportLogStoreTests
{
    private static readonly string[] Writers = ["S-1-5-32-544", "S-1-5-18"];   // Administrators and SYSTEM
    private static readonly byte[] Sample = Encoding.ASCII.GetBytes("run 2026-12-02T10:15Z SnowflakeSetup\nend Worked exit=0 5\n");

    /// <summary>The helper's own check, on the folder only:
    /// the full chain cannot pass in a scratch folder, whose parents are the user's.</summary>
    private static readonly Func<string, string?> Own = AdminOnly.Check;

    private static string AdminParent(TestFolder temp)
    {
        string parent = temp.Combine("admin");
        AdminOnly.CreateFolder(parent);
        return parent;
    }

    private static string LogFolderIn(string helperFolder) => Path.Combine(helperFolder, SupportLogStore.FolderName);

    private static void PlaceLog(string helperFolder, byte[] bytes)
    {
        _ = Directory.CreateDirectory(LogFolderIn(helperFolder));
        File.WriteAllBytes(SupportLogStore.PathFor(helperFolder), bytes);
    }

    [Fact]
    public void TheLogIsInASupportFolderInsideTheHelpersOwnFolder()
    {
        Assert.Equal(@"C:\Program Files\Sample App\support\support.log", SupportLogStore.PathFor(@"C:\Program Files\Sample App"));
        _ = Assert.Throws<ArgumentException>(() => SupportLogStore.PathFor(string.Empty));
    }

    [Fact]
    public void ALogThatIsThereIsReadWhenTheFolderChecksPass()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        PlaceLog(helper, Sample);
        Assert.Equal(Sample, SupportLogStore.ReadFrom(helper, _ => null));
    }

    [Fact]
    public void ALogInAFolderThatAnyoneCouldHaveWrittenToIsNotRead()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");   // the person's own: not admin-only
        PlaceLog(helper, Sample);
        Assert.Null(SupportLogStore.ReadFrom(helper));   // the real check
        Assert.Null(SupportLogStore.ReadFrom(helper, path => $"{path} can be changed by Users"));
    }

    [Fact]
    public void NothingThereAndNothingUsableAreBothNoLogWithoutAnError()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        Assert.Null(SupportLogStore.ReadFrom(helper, _ => null));                    // no support folder
        _ = Directory.CreateDirectory(LogFolderIn(helper));
        Assert.Null(SupportLogStore.ReadFrom(helper, _ => null));                    // no file
        Assert.Null(SupportLogStore.ReadFrom(temp.Combine("nope"), _ => null));      // no helper folder
        Assert.Null(SupportLogStore.ReadFrom("not a full path", _ => null));
        Assert.Null(SupportLogStore.ReadFrom(string.Empty, _ => null));
        Assert.Null(SupportLogStore.OpenForWrite(string.Empty, _ => null));
        Assert.Null(SupportLogStore.OpenForWrite("relative\\folder", _ => null));
    }

    [Fact]
    public void ALogFileLargerThanAnyLogIsNotRead()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        PlaceLog(helper, new byte[SupportLogFile.MaxBytes * 2 + 1]);
        Assert.Null(SupportLogStore.ReadFrom(helper, _ => null));
    }

    [Fact]
    public void ALinkInThePlaceOfTheFolderOrTheFileIsNeverFollowed()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        string elsewhere = temp.MakeDirectory("elsewhere");
        File.WriteAllBytes(Path.Combine(elsewhere, SupportLogStore.FileName), Sample);
        Host.MakeJunction(LogFolderIn(helper), elsewhere);
        Assert.Null(SupportLogStore.ReadFrom(helper, _ => null));   // the folder is a junction to a folder that holds a log
        Assert.Null(SupportLogStore.OpenForWrite(helper, _ => null));
        Assert.Equal(Sample, File.ReadAllBytes(Path.Combine(elsewhere, SupportLogStore.FileName)));   // and what is there was not touched
    }

    [Fact]
    public void AFileWithASecondNameIsNeverRead()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        string other = temp.MakeFile("other.txt", "their file");
        _ = Directory.CreateDirectory(LogFolderIn(helper));
        Host.MakeHardLink(SupportLogStore.PathFor(helper), other);
        Assert.Null(SupportLogStore.ReadFrom(helper, _ => null));
    }

    [Fact]
    public void AFolderAnotherHelperMakesAtTheSameMomentIsFoundAndUsed()
    {
        // Two helpers start at once: both look, find no support folder, and make one.
        // The second's make finds it there; it must use that one, not fail.
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        using SafeNode root = SafeFs.OpenRoot(helper, directory: true);
        using (SafeNode folder = SupportLogStore.OpenOrCreate(root, SupportLogStore.FolderName, directory: true, sddl: null,
            SafeAccess.None, exclusive: false,
            beforeMake: () => Directory.CreateDirectory(LogFolderIn(helper))))
        {
            Assert.True(folder.IsDirectory);
        }
        File.WriteAllBytes(SupportLogStore.PathFor(helper), Sample);
        Assert.Equal(Sample, SupportLogStore.ReadFrom(helper, _ => null));   // the other helper's folder, used as found
    }

    [Fact]
    public void AFileAnotherHelperMakesAtTheSameMomentIsOpenedAsItIsNotMadeAfresh()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        _ = Directory.CreateDirectory(LogFolderIn(helper));
        using SafeNode root = SafeFs.OpenRoot(helper, directory: true);
        using SafeNode folder = SafeFs.OpenChild(root, SupportLogStore.FolderName, directory: true, SafeAccess.None);
        using (SafeNode file = SupportLogStore.OpenOrCreate(folder, SupportLogStore.FileName, directory: false, sddl: null,
            SafeAccess.ReadWrite, exclusive: false,
            beforeMake: () => File.WriteAllBytes(SupportLogStore.PathFor(helper), Sample)))
        {
            Assert.Equal(Sample, SafeFs.ReadAll(file, 1024));   // the other helper's lines are kept
        }
    }

    [Fact]
    public void AnUnsharedFileMadeAtTheSameMomentIsLeftToTheCallerToTryAgain()
    {
        // The lock and the guard are opened unshared: the other helper holds the one it made,
        // so the caller's own retry decides (busy, or wait).
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        using SafeNode root = SafeFs.OpenRoot(helper, directory: true);
        IOException refused = Assert.ThrowsAny<IOException>(() => SupportLogStore.OpenOrCreate(root, SupportLogStore.GuardName,
            directory: false, sddl: null, SafeAccess.ReadWrite, exclusive: true,
            beforeMake: () => File.WriteAllBytes(Path.Combine(helper, SupportLogStore.GuardName), [])));
        Assert.IsNotType<UnsafePathException>(refused);
        Assert.Equal(183, Assert.IsType<System.ComponentModel.Win32Exception>(refused.InnerException).NativeErrorCode);   // already exists
    }

    [Fact]
    public async Task AGuardAnotherAccountHoldsOnPurposeCostsOneLineAndNotTheLog()
    {
        using TestFolder temp = new();
        string guard = temp.MakeFile(SupportLogStore.GuardName);
        using SafeNode folder = SafeFs.OpenRoot(temp.Path, directory: true);
        using (Host.HoldOplock(guard, lookOnly: true))
        {
            System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
            // null, not an error, which would stop the log for the run
            Assert.Null(await Task.Run(() => SupportLogStore.TakeGuard(folder)).WaitAsync(TimeSpan.FromSeconds(30)));
            // one second and room for a busy PC, never one second for each of its tries
            Assert.True(took.Elapsed < TimeSpan.FromSeconds(10), $"it took {took.Elapsed}");
        }
        using IDisposable? taken = SupportLogStore.TakeGuard(folder);
        Assert.NotNull(taken);
    }

    [Fact]
    public void ALinkMadeAtTheSameMomentIsStillNeverFollowed()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        string elsewhere = temp.MakeDirectory("elsewhere");
        using SafeNode root = SafeFs.OpenRoot(helper, directory: true);
        _ = Assert.Throws<UnsafePathException>(() => SupportLogStore.OpenOrCreate(root, SupportLogStore.FolderName, directory: true,
            sddl: null, SafeAccess.None, exclusive: false,
            beforeMake: () => Host.MakeJunction(LogFolderIn(helper), elsewhere)));
    }

    [NotElevatedFact]
    public void WithoutAdministratorRightsNothingIsMadeAndThereIsNoLog()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");
        // even with the folder checks passed: the log is written only by the elevated helper
        Assert.Null(SupportLogStore.OpenForWrite(helper, _ => null));
        Assert.False(Directory.Exists(LogFolderIn(helper)));
    }

    [Fact]
    public void WhereTheRealChecksFailNothingIsMadeAndThereIsNoLog()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");   // a folder the person can change
        Assert.Null(SupportLogStore.OpenForWrite(helper));
        Assert.False(Directory.Exists(LogFolderIn(helper)));
    }

    // ---- these need administrator rights: tests\Run-ElevatedTests.ps1, or tests\Run-InContainer.ps1 -Filter SupportLogStore ----

    [ElevatedFact]
    public void InAnAdminOnlyFolderTheLogIsMadeWithItsPermissionsSetAndPassesTheAdminOnlyCheck()
    {
        using TestFolder temp = new();
        string helper = AdminParent(temp);
        using (SupportLogStore? store = SupportLogStore.OpenForWrite(helper, Own))
        {
            Assert.NotNull(store);
            Assert.Empty(store.Read()!);   // new, so empty
        }
        Assert.Null(AdminOnly.Check(SupportLogStore.PathFor(helper)));
        Assert.Null(AdminOnly.Check(LogFolderIn(helper)));
        AssertEveryoneMayOnlyRead(LogFolderIn(helper), directory: true);
        AssertEveryoneMayOnlyRead(SupportLogStore.PathFor(helper), directory: false);
    }

    [ElevatedFact]
    public void TwoStoresOverOneLogTakeTurnsThroughTheGuardAndLoseNoLine()
    {
        // A helper refused as busy opens the log beside the running one; the guard file lets one add its line at a time
        using TestFolder temp = new();
        string helper = AdminParent(temp);
        SupportLogStore first = SupportLogStore.OpenForWrite(helper, Own)!;
        SupportLogStore second = SupportLogStore.OpenForWrite(helper, Own)!;
        string guardPath = Path.Combine(LogFolderIn(helper), SupportLogStore.GuardName);
        // each log disposes its store
        using (SupportLogFile running = new(first, () => new DateTime(2026, 12, 2, 11, 0, 0, DateTimeKind.Utc)))
        using (SupportLogFile busy = new(second, () => new DateTime(2026, 12, 2, 11, 0, 0, DateTimeKind.Utc)))
        {
            using (IDisposable? held = first.Guard())
            {
                Assert.NotNull(held);
                // the guard has the lock file's permissions: only administrators and SYSTEM may change it
                Assert.Null(AdminOnly.Check(guardPath));
                DateTime began = DateTime.UtcNow;
                Assert.Null(second.Guard());   // held all the time it waits: that line would not be written
                Assert.True(DateTime.UtcNow - began >= TimeSpan.FromMilliseconds(500), "it waited before giving up");
            }
            using (IDisposable? now = second.Guard()) { Assert.NotNull(now); }   // let go, it is free again
            running.RunStarted(SupportOp.SnowflakeSetup);
            busy.Refused(SupportRefusal.Busy);
            running.RunEnded(SupportOutcome.Worked, 0, TimeSpan.FromMilliseconds(5));
        }
        Assert.Equal("run 2026-12-02T11:00Z SnowflakeSetup\nrefused 2026-12-02T11:00Z Busy\nend Worked exit=0 5\n",
            Encoding.ASCII.GetString(File.ReadAllBytes(SupportLogStore.PathFor(helper))));
    }

    private static void AssertEveryoneMayOnlyRead(string path, bool directory)
    {
        FileSystemSecurity security = directory ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected, $"{path} inherits permissions");
        AuthorizationRuleCollection rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier));
        // BUILTIN\Users
        FileSystemAccessRule users = rules.Cast<FileSystemAccessRule>().Single(r => r.IdentityReference.Value == "S-1-5-32-545");
        Assert.Equal(AccessControlType.Allow, users.AccessControlType);
        Assert.True((users.FileSystemRights & FileSystemRights.ReadData) != 0);
        FileSystemRights write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes
            | FileSystemRights.WriteAttributes
            | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions
            | FileSystemRights.TakeOwnership;
        Assert.Equal((FileSystemRights)0, users.FileSystemRights & write);
        Assert.All(rules.Cast<FileSystemAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & write) != 0),
            r => Assert.Contains(r.IdentityReference.Value, Writers));   // Administrators and SYSTEM are the only accounts that may write
        Assert.Equal("S-1-5-32-544", security.GetOwner(typeof(SecurityIdentifier))!.Value);
    }

    [ElevatedFact]
    public void WhatTheLogWritesIsKeptAndReadBackByTheNextRunAndByTheReport()
    {
        using TestFolder temp = new();
        string helper = AdminParent(temp);
        using (SupportLogStore store = SupportLogStore.OpenForWrite(helper, Own)!)
        {
            store.Write(Sample);
            Assert.Equal(Sample, store.Read());
            store.Write(Sample[..10]);   // a shorter log replaces the longer one whole
            Assert.Equal(Sample[..10], store.Read());
            store.Write(Sample);
        }
        Assert.Equal(Sample, File.ReadAllBytes(SupportLogStore.PathFor(helper)));
        using (SupportLogFile log = new(SupportLogStore.OpenForWrite(helper, Own)!,
            () => new DateTime(2026, 12, 2, 11, 0, 0, DateTimeKind.Utc)))
        {
            log.Refused(SupportRefusal.NotTheApp);   // the older log is kept and added to
        }
        byte[]? read = SupportLogStore.ReadFrom(helper, Own);   // with the real check, in a real admin-only folder
        Assert.NotNull(read);
        Assert.Equal("run 2026-12-02T10:15Z SnowflakeSetup\nend Worked exit=0 5\nrefused 2026-12-02T11:00Z NotTheApp\n",
            Encoding.ASCII.GetString(read));
        string? report = SupportReport.Build(read, "Sample App", "0.9.0", DateTime.UtcNow);
        Assert.Contains("Entry 2: the helper did nothing, 2 Dec 2026 11:00 UTC", report, StringComparison.Ordinal);
    }

    [ElevatedFact]
    public void ALinkWhereTheFolderOrFileShouldBeIsRefusedAndWhatItPointsToIsNotWrittenTo()
    {
        using TestFolder temp = new();
        string helper = AdminParent(temp);
        string elsewhere = temp.MakeDirectory("elsewhere");
        Host.MakeJunction(LogFolderIn(helper), elsewhere);
        Assert.Null(SupportLogStore.OpenForWrite(helper, Own));
        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
        Directory.Delete(LogFolderIn(helper));   // removes the junction itself

        _ = Directory.CreateDirectory(LogFolderIn(helper));
        string target = temp.MakeFile("target.txt", "theirs");
        Host.MakeHardLink(SupportLogStore.PathFor(helper), target);   // a second name for someone else's file
        Assert.Null(SupportLogStore.OpenForWrite(helper, Own));
        Assert.Equal("theirs", File.ReadAllText(target));
    }

    [ElevatedFact]
    public void AHelperFolderOthersCanChangeGetsNoLogEvenForAnAdministrator()
    {
        using TestFolder temp = new();
        string helper = temp.MakeDirectory("helper");   // the person's own folder: not admin-only
        Assert.Null(SupportLogStore.OpenForWrite(helper, Own));
        Assert.False(Directory.Exists(LogFolderIn(helper)));
    }

    [ElevatedFact]
    public void AFolderThatIsThereButCouldBeChangedByOthersIsNotUsed()
    {
        using TestFolder temp = new();
        string helper = AdminParent(temp);
        string logFolder = LogFolderIn(helper);
        _ = Directory.CreateDirectory(logFolder);
        DirectorySecurity open = new DirectoryInfo(logFolder).GetAccessControl();
        open.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(logFolder).SetAccessControl(open);
        Assert.Null(SupportLogStore.OpenForWrite(helper, Own));
        Assert.Empty(Directory.GetFileSystemEntries(logFolder));   // nothing was put in it
        Assert.Null(SupportLogStore.ReadFrom(helper, Own));             // and it is not read either
    }
}
