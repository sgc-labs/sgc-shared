// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace Sgc.Core.Tests;

/// <summary>
/// What the app's removal does with the helper's lock once it has let go (sgc-labs/sgc-shared#67, sgc-labs/PuddleJumper#135): the lock's files are
/// deleted, the support folder too when nothing else is in it, and nothing another helper holds, nothing but those names and nothing a link points at.
/// </summary>
public sealed class HelperLockTests
{
    private static string Support(TestFolder folder) => folder.Combine(SupportLogStore.FolderName);

    private static string LockFile(TestFolder folder) => folder.Combine(SupportLogStore.FolderName, HelperLock.FileName);

    private static HelperLock? Take(TestFolder folder) => HelperLock.TryTake(folder.Path, _ => null, elevated: false);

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
    public void TheSupportLogAndAnythingElseInTheFolderAreLeftAndSoIsTheFolder()
    {
        using TestFolder folder = new();
        using (Take(folder)) { }
        string log = folder.MakeFile(Path.Combine(SupportLogStore.FolderName, SupportLogStore.FileName), "a line");
        Remove(folder);
        Assert.False(File.Exists(LockFile(folder)));
        Assert.Equal("a line", File.ReadAllText(log));   // the installer's own list removes a log that was there before the removal began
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
        string kept = folder.MakeFile(Path.Combine("elsewhere", HelperLock.FileName));
        string helper = folder.MakeDirectory("helper");
        Host.MakeJunction(Path.Combine(helper, SupportLogStore.FolderName), elsewhere);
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
}
