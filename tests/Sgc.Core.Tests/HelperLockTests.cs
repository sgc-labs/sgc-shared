// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core.Tests;

/// <summary>
/// App removal after the helper lets go: deletes the lock files and, if empty, the support folder.
/// It never deletes a lock another helper holds, any other name, or what a link points at.
/// </summary>
public sealed class HelperLockTests
{
    private static string Support(TestFolder folder) => folder.Combine(SupportLogStore.FolderName);

    private static string LockFile(TestFolder folder) => folder.Combine(SupportLogStore.FolderName, HelperLock.FileName);

    private static HelperLock? Take(TestFolder folder) => HelperLock.TryTake(folder.Path, _ => null, elevated: false);

    [Fact]
    public async Task ALockSomeoneLooksAtForAMomentIsStillTaken()
    {
        using TestFolder folder = new();
        Take(folder)!.Dispose();
        FileStream looker = new(folder.Combine(SupportLogStore.FolderName, HelperLock.FileName), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        Task<HelperLock?> take = Task.Run(() => Take(folder));
        await Task.Delay(200);
        await looker.DisposeAsync();
        using HelperLock? taken = await take;
        Assert.NotNull(taken);
    }

    [Theory]
    [InlineData(0x108, (uint)SafeAccess.ReadWrite, true, true)]    // a lock: held, never read or written
    [InlineData(0x108, (uint)SafeAccess.ReadWrite, false, false)]  // a file to be read or written
    [InlineData(0x108, (uint)SafeAccess.None, false, true)]        // a look at the properties
    [InlineData(0, (uint)SafeAccess.ReadWrite, true, false)]       // an ordinary open
    [InlineData(unchecked((int)0xC0000043), (uint)SafeAccess.ReadWrite, true, false)]   // another helper has the lock
    public void OnlyALookOrALockGoesOnWithoutWaitingForWhoeverHasTheFile(int status, uint access, bool holdOnly, bool goesOn) =>
        Assert.Equal(goesOn, SafeFs.IsOpenAnyway(status, access, holdOnly));

    [Fact]
    public async Task ALockSomeoneOnlyLooksAtIsTakenAtOnceAndStillKeepsASecondHelperOut()
    {
        using TestFolder folder = new();
        Take(folder)!.Dispose();
        using (Host.HoldOplock(LockFile(folder), lookOnly: true))
        {
            SafeFs.OpenRoot(LockFile(folder), directory: false).Dispose();   // the folder check's look
            using (HelperLock? first = await Task.Run(() => Take(folder)).WaitAsync(TimeSpan.FromSeconds(30)))
            {
                Assert.NotNull(first);
                Assert.Null(await Task.Run(() => Take(folder)).WaitAsync(TimeSpan.FromSeconds(30)));
            }
            using HelperLock? next = await Task.Run(() => Take(folder)).WaitAsync(TimeSpan.FromSeconds(30));
            Assert.NotNull(next);
        }
        using HelperLock? taken = Take(folder);
        Assert.NotNull(taken);
    }

    [ElevatedFact]
    public async Task WhileAnOrdinaryAccountLooksAtTheRealLockTheFolderCheckGoesOnAndOneHelperGetsTheLock()
    {
        using TestFolder temp = new();
        string helper = temp.Combine("helper");
        AdminOnly.CreateFolder(helper);
        HelperLock? TakeReal() => HelperLock.TryTake(helper, AdminOnly.Check, elevated: true);
        TakeReal()!.Dispose();
        string file = Path.Join(helper, SupportLogStore.FolderName, HelperLock.FileName);
        Assert.Null(AdminOnly.CheckTree(helper));
        IDisposable holder = Host.WithoutAdministratorRights(() =>
        {
            _ = Assert.Throws<UnauthorizedAccessException>(() => File.OpenRead(file).Dispose());   // never its data
            // the holder's own thread is refused too
            Assert.Equal(5, Assert.Throws<System.ComponentModel.Win32Exception>(() => Host.HoldOplock(file).Dispose()).NativeErrorCode);
            return Host.HoldOplock(file, lookOnly: true);
        });
        using (holder)
        {
            Assert.Null(await Task.Run(() => AdminOnly.CheckTree(helper)).WaitAsync(TimeSpan.FromSeconds(30)));
            using HelperLock? first = await Task.Run(TakeReal).WaitAsync(TimeSpan.FromSeconds(30));
            Assert.NotNull(first);
            Assert.Null(await Task.Run(TakeReal).WaitAsync(TimeSpan.FromSeconds(30)));
        }
        Assert.Null(AdminOnly.CheckTree(helper));
        using HelperLock? taken = TakeReal();
        Assert.NotNull(taken);
    }

    private static void Remove(TestFolder folder) => HelperLock.RemoveFiles(folder.Path, _ => null);

    [Fact]
    public void ALockTakenAndLetGoIsDeletedWithItsGuardAndTheSupportFolderThatHeldOnlyThem()
    {
        using TestFolder folder = new();
        using (HelperLock? held = Take(folder)) { Assert.NotNull(held); }
        Assert.True(File.Exists(LockFile(folder)));   // letting go alone leaves the file: the removal is what deletes it
        File.WriteAllText(folder.Combine(SupportLogStore.FolderName, SupportLogStore.GuardName), string.Empty);
        Remove(folder);
        Assert.False(Directory.Exists(Support(folder)));
        Assert.True(Directory.Exists(folder.Path));   // the helper's own folder is the installer's to remove
    }

    [Fact]
    public void ALockAnotherHelperHoldsIsLeftAndStillHeld()
    {
        using TestFolder folder = new();
        using (HelperLock? other = Take(folder))
        {
            Assert.NotNull(other);
            Remove(folder);
            Assert.True(File.Exists(LockFile(folder)));
            Assert.Null(Take(folder));   // still the other helper's
        }
        using HelperLock? again = Take(folder);
        Assert.NotNull(again);
    }

    [Fact]
    public void TheSupportLogGoesTooButAnythingElseInTheFolderIsLeftAndSoIsTheFolder()
    {
        // the installer's own list names only the lock, so an update keeps the log: the complete removal's helper is what deletes it
        using TestFolder folder = new();
        using (Take(folder)) { }
        string log = folder.MakeFile(Path.Join(SupportLogStore.FolderName, SupportLogStore.FileName), "a line");
        string other = folder.MakeFile(Path.Join(SupportLogStore.FolderName, "support.log.1"), "kept");
        string beside = folder.MakeFile(SupportLogStore.FileName, "beside");   // the same name outside the support folder
        Remove(folder);
        Assert.False(File.Exists(LockFile(folder)));
        Assert.False(File.Exists(log));
        Assert.Equal("kept", File.ReadAllText(other));   // only the names it knows
        Assert.Equal("beside", File.ReadAllText(beside));
        Assert.True(Directory.Exists(Support(folder)));   // not empty, so it stays
    }

    [Fact]
    public void ALockLogAndGuardAloneAreAllDeletedWithTheirFolder()
    {
        using TestFolder folder = new();
        using (Take(folder)) { }
        _ = folder.MakeFile(Path.Join(SupportLogStore.FolderName, SupportLogStore.FileName), "a line");
        _ = folder.MakeFile(Path.Join(SupportLogStore.FolderName, SupportLogStore.GuardName), "");
        Remove(folder);
        Assert.False(Directory.Exists(Support(folder)));
        Assert.True(Directory.Exists(folder.Path));
    }

    [SymlinkFact]
    public void ASupportLogThatIsALinkIsDeletedAsALinkAndWhatItPointsAtIsKept()
    {
        using TestFolder folder = new();
        string target = folder.MakeFile("target", "kept");
        Directory.CreateDirectory(Support(folder));
        File.CreateSymbolicLink(folder.Combine(SupportLogStore.FolderName, SupportLogStore.FileName), target);
        Remove(folder);
        Assert.False(Directory.Exists(Support(folder)));
        Assert.Equal("kept", File.ReadAllText(target));
    }

    [Fact]
    public void WithNoSupportFolderOrABadFolderNothingIsMadeAndNothingThrows()
    {
        using TestFolder folder = new();
        Remove(folder);
        HelperLock.RemoveFiles("relative", _ => null);
        HelperLock.RemoveFiles(string.Empty, _ => null);
        HelperLock.RemoveFiles(folder.Combine("not-there"), _ => null);
        Assert.False(Directory.Exists(Support(folder)));
        Assert.False(Directory.Exists(folder.Combine("not-there")));
    }

    [Fact]
    public void AFolderThatFailsTheCheckIsNotTouched()
    {
        using TestFolder folder = new();
        using (Take(folder)) { }
        HelperLock.RemoveFiles(folder.Path, _ => "the folder can be changed by Users");
        HelperLock.RemoveFiles(folder.Path);   // the real check: a folder in the profile is no administrator-only place
        Assert.True(File.Exists(LockFile(folder)));
    }

    [Fact]
    public void ASupportFolderThatIsAJunctionIsNotFollowed()
    {
        using TestFolder folder = new();
        string elsewhere = folder.MakeDirectory("elsewhere");
        string kept = folder.MakeFile(Path.Join("elsewhere", HelperLock.FileName));
        string helper = folder.MakeDirectory("helper");
        Host.MakeJunction(Path.Join(helper, SupportLogStore.FolderName), elsewhere);
        HelperLock.RemoveFiles(helper, _ => null);
        Assert.True(File.Exists(kept));
    }

    [SymlinkFact]
    public void ALockFileThatIsALinkIsDeletedAsALinkAndWhatItPointsAtIsKept()
    {
        using TestFolder folder = new();
        string target = folder.MakeFile("target", "kept");
        Directory.CreateDirectory(Support(folder));
        File.CreateSymbolicLink(LockFile(folder), target);
        Remove(folder);
        Assert.False(Directory.Exists(Support(folder)));
        Assert.Equal("kept", File.ReadAllText(target));
    }

    [Fact]
    public void ALockSomeoneOnlyLooksAtIsStillDeletedAtOnceSoTheNextHelperCanTakeOneAgain()
    {
        // Any account may hold a look-only handle on the lock (HelperLock.FileSddl). It must not block a helper
        // or keep the name or folder: a classic delete leaves both until it closes, and reopening the name fails.
        using TestFolder folder = new();
        using (Take(folder)) { }
        using SafeFileHandle looking = OpenToLookAt(LockFile(folder));
        Assert.False(looking.IsInvalid, "no handle that only looks at the lock");
        Remove(folder);
        Assert.False(File.Exists(LockFile(folder)));
        Assert.False(Directory.Exists(Support(folder)));
        using HelperLock? again = Take(folder);
        Assert.NotNull(again);
    }

    [Fact]
    public void TheRealEnvironmentDeletesTheLockFilesWithTheRealCheck()
    {
        using TestFolder folder = new();
        using (Take(folder)) { }
        IElevatedEnvironment real = new WindowsElevatedEnvironment();
        real.RemoveLockFiles(folder.Path);   // the real check: a folder in the profile is no administrator-only place
        Assert.True(File.Exists(LockFile(folder)));
        IElevatedEnvironment passing = new WindowsElevatedEnvironment(_ => null);
        passing.RemoveLockFiles(folder.Path);
        Assert.False(Directory.Exists(Support(folder)));
    }

    // READ_CONTROL | FILE_READ_ATTRIBUTES | SYNCHRONIZE, the most HelperLock.FileSddl gives other accounts, and no sharing at all
    private static SafeFileHandle OpenToLookAt(string path) => CreateFile(path, 0x120080, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
}
