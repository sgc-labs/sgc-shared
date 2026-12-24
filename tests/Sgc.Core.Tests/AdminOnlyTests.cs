// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;

namespace Sgc.Core.Tests;

/// <summary>Test-AdminOnly and New-AdminDirectory: the rule on descriptors, then on real folders.</summary>
public sealed class AdminOnlyTests
{
    private const string Owner = "O:BAG:SYD:";
    private const string AdminAndSystem = "(A;;FA;;;BA)(A;;FA;;;SY)";

    private static string? Check(string sddl, bool parent = false) =>
        AdminOnly.CheckDescriptor("the folder", SafeFs.FromSddl(sddl), parent);

    [Fact]
    public void AdministratorsAndSystemOnlyIsAdminOnly()
    {
        Assert.Null(Check(AdminOnly.FolderSddl));
    }

    [Fact]
    public void TrustedInstallerMayOwnItAndUsersMayReadIt()
    {
        string sddl = $"O:{AdminOnly.TrustedInstallerSid}G:SYD:P{AdminAndSystem}(A;;0x1200a9;;;BU)(A;;0x1200a9;;;AC)";
        Assert.Null(Check(sddl));
    }

    [Fact]
    public void AnOwnerWhoIsNotTrustedIsRefusedEvenWithNoOtherEntries()
    {
        string? reason = Check($"O:BUG:SYD:P{AdminAndSystem}");
        Assert.NotNull(reason);
        Assert.Contains("is owned by", reason, StringComparison.Ordinal);
        Assert.Contains("S-1-5-32-545", reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("S-1-5-21-1004336348-1177238915-682003330-1001")]   // an account of this PC or a domain
    // a work or school (Microsoft Entra) account: its name is an email address
    [InlineData("S-1-12-1-1234567890-1234567890-1234567890-1234567890")]
    [InlineData("S-1-5-64-10")]   // NTLM authentication: well known, but not one a reason needs to name
    [InlineData("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464")]   // a service's own identity
    [InlineData("S-1-15-3-1")]    // an app capability
    public void AccountsOutsideWindowsOwnAreNamedByNumberOnly(string value)
    {
        // Looking these up may ask a domain controller over the network, and can give a person's email address: the number is enough.
        Assert.False(AdminOnly.NamedLocally(value));
        Assert.Equal(value, AdminOnly.Describe(new System.Security.Principal.SecurityIdentifier(value)));
    }

    [Theory]
    [InlineData("S-1-1-0")]        // Everyone
    [InlineData("S-1-3-0")]        // Creator Owner
    [InlineData("S-1-5-11")]       // Authenticated Users
    [InlineData("S-1-5-18")]       // SYSTEM
    [InlineData("S-1-5-32-545")]   // Users
    [InlineData("S-1-15-2-1")]     // All Application Packages
    public void WindowsOwnAccountsAreNamedWithTheirNumber(string value)
    {
        Assert.True(AdminOnly.NamedLocally(value));
        string named = AdminOnly.Describe(new System.Security.Principal.SecurityIdentifier(value));
        Assert.EndsWith($" ({value})", named, StringComparison.Ordinal);   // the name is in the PC's language, so only its form is pinned
        Assert.True(named.Length > value.Length + 3, named);
    }

    [Theory]
    [InlineData("")]
    [InlineData("S-1")]
    [InlineData("S-1-5")]
    [InlineData("S-1-5-x")]
    [InlineData("S-1-5--18")]
    [InlineData("s-1-5-18")]
    [InlineData("S-1-2-2")]
    [InlineData("S-1-3-5")]
    [InlineData("S-1-15-2-3")]
    [InlineData("S-1-5-32-545-1")]
    public void AnythingElseIsNotNamedLocally(string value)
    {
        Assert.False(AdminOnly.NamedLocally(value));
    }

    [Fact]
    public void NoOneIsDescribedAsNoOne()
    {
        Assert.Equal("no one", AdminOnly.Describe(null));
    }

    [Theory]
    [InlineData("0x2")]         // write data / add file
    [InlineData("0x4")]         // append data / add subfolder
    [InlineData("0x10")]        // write extended attributes
    [InlineData("0x100")]       // write attributes
    [InlineData("0x10000")]     // delete
    [InlineData("0x40")]        // delete subfolders and files
    [InlineData("0x40000")]     // change permissions
    [InlineData("0x80000")]     // take ownership
    [InlineData("GA")]          // generic all
    [InlineData("GW")]          // generic write
    [InlineData("0x1301bf")]    // modify
    public void UsersWhoCanChangeItAreNamed(string rights)
    {
        string? reason = Check($"{Owner}P{AdminAndSystem}(A;;{rights};;;BU)");
        Assert.NotNull(reason);
        Assert.Contains("can be changed by", reason, StringComparison.Ordinal);
        Assert.Contains("S-1-5-32-545", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadAndExecuteOnlyIsFine()
    {
        Assert.Null(Check($"{Owner}P{AdminAndSystem}(A;OICI;0x1200a9;;;BU)(A;;0x1200a9;;;WD)"));
    }

    [Fact]
    public void EveryoneWithModifyIsRefused()
    {
        string? reason = Check($"{Owner}P{AdminAndSystem}(A;;0x1301bf;;;WD)");
        Assert.NotNull(reason);
        Assert.Contains("S-1-1-0", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ADenyEntryIsNotAGrant()
    {
        Assert.Null(Check($"{Owner}P{AdminAndSystem}(D;;FA;;;BU)"));
    }

    [Fact]
    public void CreatorOwnersInheritOnlyEntryIsATemplateNotAGrant()
    {
        Assert.Null(Check($"{Owner}P{AdminAndSystem}(A;OICIIO;FA;;;CO)"));
    }

    [Fact]
    public void CreatorOwnerWithAnEntryThatAppliesIsRefused()
    {
        Assert.NotNull(Check($"{Owner}P{AdminAndSystem}(A;OICI;FA;;;CO)"));
    }

    [Fact]
    public void AnInheritOnlyGrantToUsersStillCountsBecauseNewItemsWouldGetIt()
    {
        string? reason = Check($"{Owner}P{AdminAndSystem}(A;OICIIO;0x1301bf;;;BU)");
        Assert.NotNull(reason);
        Assert.Contains("S-1-5-32-545", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void NoPermissionsListMeansEveryoneCanChangeIt()
    {
        string? reason = Check("O:BAG:SYD:NO_ACCESS_CONTROL");
        Assert.NotNull(reason);
        Assert.Contains("no permissions list", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AParentMayLetUsersAddFoldersAsTheRootOfADriveDoes()
    {
        // C:\ itself: authenticated users may add folders; the "modify" entry is for what is inside, not the root.
        string sddl = $"O:SYG:SYD:PAI{AdminAndSystem}(A;;0x1200a9;;;BU)(A;;0x4;;;AU)(A;OICIIO;0x1301bf;;;AU)(A;;0x2;;;AU)";
        Assert.Null(Check(sddl, parent: true));
    }

    [Theory]
    [InlineData("0x40")]        // delete subfolders and files: could replace what is inside
    [InlineData("0x10000")]     // delete: could rename the parent away
    [InlineData("0x40000")]     // change permissions
    [InlineData("0x80000")]     // take ownership
    [InlineData("GA")]
    [InlineData("0x1301bf")]    // modify
    [InlineData("0x02000000")]  // the most Windows will give
    public void AParentUsersCanDeleteFromOrReclaimIsRefused(string rights)
    {
        string? reason = Check($"{Owner}P{AdminAndSystem}(A;;{rights};;;BU)", parent: true);
        Assert.NotNull(reason);
        Assert.Contains("S-1-5-32-545", reason, StringComparison.Ordinal);
    }

    // What Windows gives a drive it formats, as read from a second drive:
    // signed-in users may modify the root and everything they inherit from it.
    private const string DataDrive =
        "(A;OICIIO;SDGXGWGR;;;AU)(A;;0x1301bf;;;AU)(A;;FA;;;SY)(A;OICIIO;GA;;;SY)(A;OICIIO;GA;;;BA)(A;;FA;;;BA)"
        + "(A;;0x1200a9;;;BU)(A;OICIIO;GXGR;;;BU)";

    [Fact]
    public void ADriveRootCannotBeDeletedSoThatRightOnItDoesNotCount()
    {
        byte[] drive = SafeFs.FromSddl("O:SYG:SYD:" + DataDrive);
        Assert.Null(AdminOnly.CheckDescriptor(@"D:\", drive, parent: true));
        Assert.NotNull(AdminOnly.CheckDescriptor(@"D:\", drive));   // still not a place only administrators can change
    }

    [Theory]
    [InlineData("AU")]
    [InlineData("BU")]
    [InlineData("WD")]
    public void TheDeleteRightAloneIsWhatDoesNotCountOnADriveRootWhoeverHasIt(string who)
    {
        byte[] root = SafeFs.FromSddl($"O:SYG:SYD:{AdminAndSystem}(A;;0x10000;;;{who})");
        Assert.Null(AdminOnly.CheckDescriptor(@"D:\", root, parent: true));
        Assert.Null(AdminOnly.CheckDescriptor(@"d:\", root, parent: true));
        Assert.NotNull(AdminOnly.CheckDescriptor("D:/", root, parent: true));   // not as Windows writes a root: judged as any folder
        Assert.NotNull(AdminOnly.CheckDescriptor(@"D:\relay", root, parent: true));
    }

    [Fact]
    public void AboveAProgramThatIsRunElevatedADriveRootIsJudgedAsAnyFolder()
    {
        // as the elevated launcher judges it (src\Sgc.Launcher\folder.go, parentMask):
        // what the app lets pass before Windows asks, the launcher must start after
        byte[] drive = SafeFs.FromSddl("O:SYG:SYD:" + DataDrive);
        Assert.NotNull(AdminOnly.CheckAboveProgram(@"D:\", drive));
        Assert.NotNull(AdminOnly.CheckAboveProgram(@"D:\", SafeFs.FromSddl($"O:SYG:SYD:{AdminAndSystem}(A;;0x10000;;;AU)")));
        // Windows' own drive: others may add a folder
        Assert.Null(AdminOnly.CheckAboveProgram(@"C:\", SafeFs.FromSddl($"O:SYG:SYD:{AdminAndSystem}(A;;0x4;;;AU)")));
        string launcher = File.ReadAllText(Path.Combine(RepoRoot.Library, "src", "Sgc.Launcher", "folder.go"));
        // and a PC with Windows' own drive alone would not notice CheckInstall going back to the other rule
        string rules = File.ReadAllText(Path.Combine(RepoRoot.Library, "src", "Sgc.Core", "Security", "AdminOnly.cs"));
        Assert.Contains("CheckPath(programPath, parent: false, CheckAboveProgram)", rules, StringComparison.Ordinal);
        Assert.Contains("parentMask = 0x40 | 0x10000 | 0x40000 | 0x80000 | 0x10000000 | 0x02000000", launcher, StringComparison.Ordinal);
    }

    [Fact]
    public void AProgramOnADriveOthersMayDeleteTheRootOfIsRefusedWhereItsFolderAloneIsNot()
    {
        // Read-only, on each drive of this PC whose root gives that right: the same path is judged by the two rules from the drive down.
        foreach (DriveInfo drive in DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady && AdminOnly.CheckParentChain(d.Name) is null))
        {
            byte[] permissions;
            using (SafeNode root = SafeFs.OpenDriveRoot(drive.Name)) { permissions = SafeFs.GetSecurity(root); }
            string missing = Path.Join(drive.Name, "sgc-no-such-folder", "helper.exe"), rootsOwn = $"{drive.Name} can be changed by";
            Assert.DoesNotContain(rootsOwn, AdminOnly.CheckChain(missing), StringComparison.Ordinal);
            Assert.Equal(AdminOnly.CheckAboveProgram(drive.Name, permissions) is not null,
                AdminOnly.CheckInstall(missing)!.Contains(rootsOwn, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(@"D:\relay")]
    [InlineData(@"D:")]
    [InlineData(@"D:\\")]
    [InlineData(@"\\?\D:\")]
    [InlineData(@"\:\")]
    [InlineData("")]
    public void TheSameRightOnAnythingElseCounts(string what)
    {
        Assert.NotNull(AdminOnly.CheckDescriptor(what, SafeFs.FromSddl("O:SYG:SYD:" + DataDrive), parent: true));
    }

    [Fact]
    public void AFolderThatInheritsFromSuchADriveIsRefused()
    {
        // What a folder made at the root of that drive gets, here owned by SYSTEM so only the inherited entry can be the reason.
        byte[] inherited =
            SafeFs.FromSddl("O:SYG:SYD:(A;ID;FA;;;BA)(A;OICIIOID;GA;;;BA)(A;ID;FA;;;SY)(A;OICIIOID;GA;;;SY)(A;ID;0x1301bf;;;AU)"
                + "(A;OICIIOID;SDGXGWGR;;;AU)(A;ID;0x1200a9;;;BU)(A;OICIIOID;GXGR;;;BU)");
        foreach (bool parent in new[] { true, false })
        {
            string? reason = AdminOnly.CheckDescriptor(@"D:\relay", inherited, parent);
            Assert.NotNull(reason);
            Assert.Contains("S-1-5-11", reason, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("0x40")]        // delete subfolders and files
    [InlineData("0x40000")]     // change permissions
    [InlineData("0x80000")]     // take ownership
    [InlineData("GA")]
    [InlineData("0x02000000")]  // the most Windows will give
    public void EveryOtherRightOnADriveRootStillCounts(string rights)
    {
        Assert.NotNull(AdminOnly.CheckDescriptor(@"D:\", SafeFs.FromSddl($"O:SYG:SYD:{AdminAndSystem}(A;;{rights};;;AU)"), parent: true));
    }

    [Fact]
    public void EveryFixedDriveOfThisPcIsJudgedAsItIs()
    {
        // Read-only. Which drives there are differs from PC to PC,
        // so this says only that the root alone is never refused for the delete right.
        foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            byte[] permissions;
            using (SafeNode root = SafeFs.OpenDriveRoot(drive.Name)) { permissions = SafeFs.GetSecurity(root); }
            // the rule for any other folder, given the same permissions without that right, must say the same
            Assert.Equal(AdminOnly.CheckDescriptor("a folder", WithoutDelete(permissions), parent: true) is null,
                AdminOnly.CheckParentChain(drive.Name) is null);
        }
    }

    private static byte[] WithoutDelete(byte[] descriptor)
    {
        RawSecurityDescriptor security = new(descriptor, 0);
        foreach (GenericAce ace in security.DiscretionaryAcl ?? new RawAcl(2, 0))
        {
            if (ace is KnownAce known) { known.AccessMask &= ~0x10000; }
        }
        byte[] without = new byte[security.BinaryLength];
        security.GetBinaryForm(without, 0);
        return without;
    }

    /// <summary>Adding to a folder above, and its attributes, move nothing that is in it.
    /// The same rights on the thing itself count.</summary>
    [Theory]
    [InlineData("0x2")]          // add files
    [InlineData("0x4")]          // add folders
    [InlineData("0x10")]         // extended attributes
    [InlineData("0x100")]        // attributes
    [InlineData("GW")]           // Windows' name for all four
    public void AParentUsersCanAddToIsFineAndTheThingItselfIsNot(string rights)
    {
        string sddl = $"O:SYG:SYD:P{AdminAndSystem}(A;;{rights};;;BU)";
        Assert.Null(Check(sddl, parent: true));
        Assert.NotNull(Check(sddl));
    }

    [Fact]
    public void AParentsInheritOnlyEntriesDoNotApplyToIt()
    {
        Assert.Null(Check($"{Owner}P{AdminAndSystem}(A;OICIIO;0x1301bf;;;BU)", parent: true));
    }

    [Fact]
    public void AParentOwnedByUsersIsRefused()
    {
        Assert.NotNull(Check($"O:BUG:SYD:P{AdminAndSystem}", parent: true));
    }

    [Fact]
    public void WindowsOwnFoldersAreAdminOnlyAllTheWayUp()
    {
        Assert.Null(AdminOnly.Check(Environment.SystemDirectory));
        Assert.Null(AdminOnly.Check(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
        Assert.Null(AdminOnly.CheckChain(Environment.SystemDirectory));
        Assert.Null(AdminOnly.CheckChain(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
    }

    [Fact]
    public void AFolderInTheUsersProfileIsNot()
    {
        using TestFolder folder = new();
        string? reason = AdminOnly.Check(folder.Path);
        Assert.NotNull(reason);
        Assert.Contains(folder.Path, reason, StringComparison.Ordinal);
        AssertRefusedForItsPermissions(reason);
    }

    [Fact]
    public void AFileInTheUsersProfileIsCheckedToo()
    {
        using TestFolder folder = new();
        AssertRefusedForItsPermissions(AdminOnly.Check(folder.MakeFile("a.txt")));
    }

    [Fact]
    public void AFileWithAnotherNameIsRefused()
    {
        using TestFolder folder = new();
        string original = folder.MakeFile("a.txt");
        Host.MakeHardLink(folder.Combine("b.txt"), original);
        Assert.Contains("hard-linked", AdminOnly.Check(original), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("folder")]
    [InlineData(@"C:folder")]
    [InlineData(@"\folder")]
    public void APathThatIsNotAFullPathIsRefusedNotResolvedAgainstTheCurrentFolder(string path)
    {
        Assert.Contains("not a full path", AdminOnly.Check(path), StringComparison.Ordinal);
        Assert.Contains("not a full path", AdminOnly.CheckChain(path), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => AdminOnly.CreateFolder(path));
    }

    private static void AssertRefusedForItsPermissions(string? reason)
    {
        Assert.NotNull(reason);
        Assert.True(reason.Contains("is owned by", StringComparison.Ordinal)
            || reason.Contains("can be changed by", StringComparison.Ordinal), reason);
    }

    [Fact]
    public void AMissingPathGivesAReasonNotACrash()
    {
        using TestFolder folder = new();
        string? reason = AdminOnly.Check(folder.Combine("missing"));
        Assert.NotNull(reason);
        Assert.Contains("cannot be checked", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AJunctionIsALinkAndIsRefused()
    {
        using TestFolder folder = new();
        Host.MakeJunction(folder.Combine("link"), Environment.SystemDirectory);
        string? reason = AdminOnly.Check(folder.Combine("link"));
        Assert.NotNull(reason);
        Assert.Contains("is a link", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void APathUnderAJunctionToSystem32IsNotTakenForSystem32()
    {
        using TestFolder folder = new();
        Host.MakeJunction(folder.Combine("link"), Environment.SystemDirectory);
        string path = Path.Combine(folder.Combine("link"), "drivers");
        Assert.Contains("a link above it", AdminOnly.Check(path), StringComparison.Ordinal);
        // the folder that holds the link comes first, and it is this account's
        AssertRefusedForItsPermissions(AdminOnly.CheckChain(path));
    }

    [SymlinkFact]
    public void ASymbolicLinkIsRefused()
    {
        using TestFolder folder = new();
        File.CreateSymbolicLink(folder.Combine("link"), folder.MakeFile("target"));
        Directory.CreateSymbolicLink(folder.Combine("dirlink"), Environment.SystemDirectory);
        Assert.Contains("is a link", AdminOnly.Check(folder.Combine("link")), StringComparison.Ordinal);
        Assert.Contains("is a link", AdminOnly.Check(folder.Combine("dirlink")), StringComparison.Ordinal);
        Assert.Contains("a link above it", AdminOnly.Check(Path.Combine(folder.Combine("dirlink"), "drivers")), StringComparison.Ordinal);
    }

    [Fact]
    public void ACheckOfAPathOffTheLocalDrivesIsRefusedWithoutTouchingTheNetwork()
    {
        string? reason = AdminOnly.Check(@"\\server\share\folder");
        Assert.NotNull(reason);
        Assert.Contains("not on a local drive", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyAFixedDriveCanHoldAnAdminOnlyFolder()
    {
        Assert.Null(AdminOnly.NotFixedReason(@"C:\Program Files\X", _ => DriveType.Fixed));
        foreach (DriveType other in new[] { DriveType.Removable, DriveType.CDRom, DriveType.Ram, DriveType.Unknown,
            DriveType.NoRootDirectory, DriveType.Network })
        {
            Assert.Contains("is not on a fixed drive", AdminOnly.NotFixedReason(@"E:\X", _ => other), StringComparison.Ordinal);
        }
        string asked = "";
        AdminOnly.NotFixedReason(@"e:\a\b", root =>
        {
            asked = root;
            return DriveType.Fixed;
        });
        Assert.Equal(@"e:\", asked);
        Assert.Contains("is not on a drive", AdminOnly.NotFixedReason(@"\\server\share\x", _ => DriveType.Fixed), StringComparison.Ordinal);
        Assert.Null(AdminOnly.Check(Environment.SystemDirectory));   // the real drive type: Windows' own drive is fixed
    }

    [NotElevatedFact]
    public void MakingAFolderNeedsAnElevatedProcess()
    {
        using TestFolder folder = new();
        Assert.Throws<UnauthorizedAccessException>(() => AdminOnly.CreateFolder(folder.Combine("made")));
        Assert.False(Directory.Exists(folder.Combine("made")));
    }

    [ElevatedFact]
    public void AMadeFolderIsAdminOnlyAndOwnedByAdministrators()
    {
        using TestFolder folder = new();
        string made = folder.Combine("made");
        AdminOnly.CreateFolder(made);
        Assert.True(Directory.Exists(made));
        Assert.Null(AdminOnly.Check(made));
        using SafeNode node = SafeFs.OpenRoot(made, directory: true);
        Assert.Equal(AdminOnly.FolderSddl, SafeFs.ToSddl(SafeFs.GetSecurity(node)));
    }

    [ElevatedFact]
    public void AFolderThatIsAlreadyThereIsNeverUsed()
    {
        using TestFolder folder = new();
        string there = folder.MakeDirectory("there");
        Assert.ThrowsAny<IOException>(() => AdminOnly.CreateFolder(there));
        Assert.NotNull(AdminOnly.Check(there));   // still the user's own, untouched
    }

    [ElevatedFact]
    public void BelowAnUntrustedParentTheChainIsNotAdminOnly()
    {
        using TestFolder folder = new();
        string made = folder.Combine("made");
        AdminOnly.CreateFolder(made);
        Assert.Null(AdminOnly.Check(made));
        string? reason = AdminOnly.CheckChain(made);   // the user's profile folder above it is theirs
        AssertRefusedForItsPermissions(reason);
        Assert.DoesNotContain(made, reason, StringComparison.Ordinal);   // it is a parent that fails, not the made folder
    }

    [ElevatedFact]
    public void AFolderIsNotMadeThroughAJunctionParent()
    {
        using TestFolder folder = new();
        string outside = folder.MakeDirectory("outside");
        Host.MakeJunction(folder.Combine("link"), outside);
        Assert.Throws<UnsafePathException>(() => AdminOnly.CreateFolder(Path.Combine(folder.Combine("link"), "made")));
        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    [Theory]
    [InlineData(@"\\server\share\folder")]
    [InlineData(@"\\?\C:\Windows\folder")]
    public void AFolderOffThisPcsDrivesIsRefusedBeforeAnythingElse(string path) =>
        Assert.Contains("not on a local drive",
            Assert.Throws<UnsafePathException>(() => AdminOnly.CreateFolder(path)).Message, StringComparison.Ordinal);

    [Fact]
    public void ARootOrAnEmptyNameIsNotAFolderThatCanBeMade()
    {
        Assert.Throws<ArgumentException>(() => AdminOnly.CreateFolder(@"C:\"));
        Assert.Throws<ArgumentException>(() => AdminOnly.CreateFolder(""));
    }
}
