// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>New-ControlFolder: tor's control cookie folder, made or locked down through handles.</summary>
public sealed class ControlFolderTests
{
    private const string ServiceSid = "S-1-5-80-1-2-3-4-5";

    private static string Normal(string sddl) => SafeFs.ToSddl(SafeFs.FromSddl(sddl));

    private static string Held(string path, bool directory)
    {
        using SafeNode node = SafeFs.OpenRoot(path, directory);
        return SafeFs.ToSddl(SafeFs.GetSecurity(node));
    }

    [Fact]
    public void TheRuleForAFolderPassesItsRightsOn()
    {
        Assert.Equal(
            "O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1301bf;;;S-1-5-80-1-2-3-4-5)(A;OICI;RC;;;OW)",
            ControlFolder.SddlFor(ServiceSid, directory: true));
    }

    [Fact]
    public void TheRuleForAFileDoesNot()
    {
        Assert.Equal(
            "O:BAG:SYD:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;0x1301bf;;;S-1-5-80-1-2-3-4-5)(A;;RC;;;OW)",
            ControlFolder.SddlFor(ServiceSid, directory: false));
    }

    [Fact]
    public void TheRuleIsValidSddlThatNamesTheOwnerOnlyForReadingPermissions()
    {
        string sddl = SafeFs.ToSddl(SafeFs.FromSddl(ControlFolder.SddlFor(ServiceSid, directory: true)));
        Assert.Contains("(A;OICI;RC;;;OW)", sddl, StringComparison.Ordinal);
        Assert.DoesNotContain(";;;BU)", sddl, StringComparison.Ordinal);
        Assert.DoesNotContain(";;;WD)", sddl, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("S-1-5-18")]                    // SYSTEM
    [InlineData("S-1-5-80-1-2-3-4")]            // four numbers
    [InlineData("S-1-5-80-1-2-3-4-5-6")]        // six numbers
    [InlineData("S-1-5-80-a-b-c-d-e")]
    [InlineData("S-1-5-80-1-2-3-4-5\nS-1-1-0")]
    [InlineData("S-1-5-80-1-2-3-4-5\n")]        // $ would accept a trailing newline
    [InlineData("S-1-5-80-١-2-3-4-5")]     // \d would accept an Arabic-Indic digit
    [InlineData("X-1-5-80-1-2-3-4-5")]
    [InlineData("(A;;FA;;;WD)")]
    public void ANameThatIsNotAServiceSidIsRefusedBeforeAnythingIsTouched(string sid)
    {
        using TestFolder folder = new();
        Assert.Throws<ArgumentException>(() => ControlFolder.Create(folder.Path, sid));
        Assert.Throws<ArgumentException>(() => ControlFolder.CreateFresh(folder.Path, sid));
        Assert.Empty(Directory.GetFileSystemEntries(folder.Path));
    }

    [Theory]
    [InlineData("data")]
    [InlineData(@"C:data")]
    public void ADataFolderThatIsNotAFullPathIsRefusedNotResolvedAgainstTheCurrentFolder(string dataDir)
    {
        Assert.Throws<ArgumentException>(() => ControlFolder.Create(dataDir, ServiceSid));
        Assert.Throws<ArgumentException>(() => ControlFolder.CreateFresh(dataDir, ServiceSid));
    }

    [NotElevatedFact]
    public void NothingIsMadeWithoutElevation()
    {
        using TestFolder folder = new();
        Assert.Throws<UnauthorizedAccessException>(() => ControlFolder.Create(folder.Path, ServiceSid));
        Assert.Throws<UnauthorizedAccessException>(() => ControlFolder.CreateFresh(folder.Path, ServiceSid));
        Assert.Empty(Directory.GetFileSystemEntries(folder.Path));
    }

    [ElevatedFact]
    public void AMissingControlFolderIsMadeWithTheRuleAtCreation()
    {
        using TestFolder folder = new();
        string cookie = ControlFolder.Create(folder.Path, ServiceSid);
        Assert.Equal(folder.Combine("control", "control_auth_cookie"), cookie);
        Assert.True(Directory.Exists(folder.Combine("control")));
        Assert.False(File.Exists(cookie));
        Assert.Equal(Normal(ControlFolder.SddlFor(ServiceSid, directory: true)), Held(folder.Combine("control"), directory: true));
    }

    [ElevatedFact]
    public void ANewControlFolderHasExactlyThePermissionsThatCreateGives()
    {
        using TestFolder folder = new();
        folder.MakeDirectory("one");
        folder.MakeDirectory("two");
        string cookie = ControlFolder.CreateFresh(folder.Combine("one"), ServiceSid);
        _ = ControlFolder.Create(folder.Combine("two"), ServiceSid);
        Assert.Equal(folder.Combine("one", "control", "control_auth_cookie"), cookie);
        Assert.False(File.Exists(cookie));
        Assert.Equal(Held(folder.Combine("two", "control"), directory: true), Held(folder.Combine("one", "control"), directory: true));
        Assert.Equal(Normal(ControlFolder.SddlFor(ServiceSid, directory: true)), Held(folder.Combine("one", "control"), directory: true));
    }

    [ElevatedFact]
    public void ANewControlFolderIsRefusedWhereAFolderHasItsNameAndThatIsLeftAsItWas() => RefusedAndLeft("folder");

    [ElevatedFact]
    public void ANewControlFolderIsRefusedWhereAFileHasItsNameAndThatIsLeftAsItWas() => RefusedAndLeft("file");

    [ElevatedFact]
    public void ANewControlFolderIsRefusedWhereALinkHasItsNameAndThatIsLeftAsItWas() => RefusedAndLeft("link");

    private static void RefusedAndLeft(string there)
    {
        using TestFolder folder = new();
        string target = folder.MakeDirectory("target"), inner = folder.MakeFile(@"target\inner.txt"),
            control = folder.Combine("data", "control");
        folder.MakeDirectory("data");
        switch (there)
        {
            case "folder":
                folder.MakeFile(@"data\control\inner.txt");
                break;
            case "file":
                folder.MakeFile(@"data\control");
                break;
            default:
                Host.MakeJunction(control, target);
                break;
        }
        string Now() => there switch
        {
            "folder" => Held(control, directory: true) + Held(Path.Join(control, "inner.txt"), directory: false),
            "file" => Held(control, directory: false),
            _ => new DirectoryInfo(control).LinkTarget + Held(target, directory: true) + Held(inner, directory: false),
        };
        string before = Now();
        Assert.Contains("is there already",
            Assert.Throws<IOException>(() => ControlFolder.CreateFresh(folder.Combine("data"), ServiceSid)).Message,
            StringComparison.Ordinal);
        Assert.Equal(before, Now());
    }

    [ElevatedFact]
    public void ControlFolderAndEverythingInsideItIsLockedDownObjectByObject()
    {
        using TestFolder folder = new();
        folder.MakeFile(@"control\control_auth_cookie");
        folder.MakeFile(@"control\sub\inner.txt");
        string other = folder.MakeFile("other.txt");
        string otherBefore = Held(other, directory: false);
        ControlFolder.Create(folder.Path, ServiceSid);
        Assert.Equal(Normal(ControlFolder.SddlFor(ServiceSid, directory: true)), Held(folder.Combine("control"), directory: true));
        Assert.Equal(Normal(ControlFolder.SddlFor(ServiceSid, directory: true)), Held(folder.Combine("control", "sub"), directory: true));
        Assert.Equal(Normal(ControlFolder.SddlFor(ServiceSid, directory: false)),
            Held(folder.Combine("control", "control_auth_cookie"), directory: false));
        Assert.Equal(Normal(ControlFolder.SddlFor(ServiceSid, directory: false)),
            Held(folder.Combine("control", "sub", "inner.txt"), directory: false));
        Assert.Equal(otherBefore, Held(other, directory: false));   // nothing outside "control" is touched
    }

    [ElevatedFact]
    public void ALinkCalledControlIsRefusedAndWhatItPointsToIsUntouched()
    {
        using TestFolder folder = new();
        string target = folder.MakeDirectory("target");
        string before = Held(target, directory: true);
        Host.MakeJunction(folder.Combine("data", "control"), target);
        Assert.Contains("is a link",
            Assert.Throws<UnsafePathException>(() => ControlFolder.Create(folder.Combine("data"), ServiceSid)).Message,
            StringComparison.Ordinal);
        Assert.Equal(before, Held(target, directory: true));
    }

    [ElevatedFact]
    public void ALinkInsideControlIsRefused()
    {
        using TestFolder folder = new();
        string target = folder.MakeDirectory("target");
        string before = Held(target, directory: true);
        folder.MakeDirectory("data", "control");
        Host.MakeJunction(folder.Combine("data", "control", "link"), target);
        Assert.Throws<UnsafePathException>(() => ControlFolder.Create(folder.Combine("data"), ServiceSid));
        Assert.Equal(before, Held(target, directory: true));
    }

    [ElevatedFact]
    public void AFileCalledControlIsRefusedAndLeftAlone()
    {
        using TestFolder folder = new();
        string file = folder.MakeFile(@"data\control");
        string before = Held(file, directory: false);
        Assert.Contains("is a file",
            Assert.Throws<UnsafePathException>(() => ControlFolder.Create(folder.Combine("data"), ServiceSid)).Message,
            StringComparison.Ordinal);
        Assert.Equal(before, Held(file, directory: false));
    }

    [ElevatedFact]
    public void ADataFolderThatIsALinkIsRefused()
    {
        using TestFolder folder = new();
        string target = folder.MakeDirectory("target");
        Host.MakeJunction(folder.Combine("data"), target);
        Assert.Throws<UnsafePathException>(() => ControlFolder.Create(folder.Combine("data"), ServiceSid));
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }
}
