// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>Get-MachineFolder: the all-users folders from Windows' own records, never from environment variables.</summary>
public sealed class MachineFoldersTests
{
    private const string Windows = @"D:\Windows";
    private const string StartMenu = @"%ProgramData%\Microsoft\Windows\Start Menu\Programs";

    [Fact]
    public void ProgramDataTakesTheSystemDriveFromWindowsFolder()
    {
        Assert.Equal(@"D:\ProgramData", MachineFolders.Resolve(MachineFolder.ProgramData, @"%SystemDrive%\ProgramData", null, Windows));
    }

    [Fact]
    public void TokensAreMatchedWithoutRegardToCase()
    {
        Assert.Equal(@"D:\ProgramData", MachineFolders.Resolve(MachineFolder.ProgramData, @"%systemdrive%\ProgramData", null, Windows));
    }

    [Fact]
    public void ACompletePathIsKeptAndItsTrailingBackslashDropped()
    {
        Assert.Equal(@"E:\Data", MachineFolders.Resolve(MachineFolder.ProgramData, @"E:\Data\", null, Windows));
    }

    [Fact]
    public void CommonProgramsTakesProgramDataFromTheProgramDataRecord()
    {
        string path = MachineFolders.Resolve(MachineFolder.CommonPrograms, @"%SystemDrive%\ProgramData", StartMenu, Windows);
        Assert.Equal(@"D:\ProgramData\Microsoft\Windows\Start Menu\Programs", path);
    }

    [Fact]
    public void CommonProgramsFollowsAProgramDataThatIsNotOnTheSystemDrive()
    {
        string path = MachineFolders.Resolve(MachineFolder.CommonPrograms, @"E:\Shared", @"%ProgramData%\Start Menu\Programs", Windows);
        Assert.Equal(@"E:\Shared\Start Menu\Programs", path);
    }

    [Fact]
    public void CommonProgramsMayNameTheSystemDriveItself()
    {
        string path = MachineFolders.Resolve(MachineFolder.CommonPrograms, @"%SystemDrive%\ProgramData",
            @"%SystemDrive%\Menu\Programs", Windows);
        Assert.Equal(@"D:\Menu\Programs", path);
    }

    [Theory]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"%SystemDrive%\", @"D:\")]
    [InlineData(@"C:\Data\", @"C:\Data")]
    public void ADrivesRootKeepsItsBackslash(string recorded, string path) =>
        Assert.Equal(path, MachineFolders.Resolve(MachineFolder.ProgramData, recorded, null, Windows));

    [Fact]
    public void EnvironmentVariablesAreNeverRead()
    {
        string? programData = Environment.GetEnvironmentVariable("ProgramData");
        string? systemDrive = Environment.GetEnvironmentVariable("SystemDrive");
        string realProgramData = MachineFolders.Get(MachineFolder.ProgramData);
        string realPrograms = MachineFolders.Get(MachineFolder.CommonPrograms);
        try
        {
            Environment.SetEnvironmentVariable("ProgramData", @"Z:\Evil");
            Environment.SetEnvironmentVariable("SystemDrive", "Z:");
            Assert.Equal(realProgramData, MachineFolders.Get(MachineFolder.ProgramData));
            Assert.Equal(realPrograms, MachineFolders.Get(MachineFolder.CommonPrograms));
            Assert.Equal(@"D:\ProgramData", MachineFolders.Resolve(MachineFolder.ProgramData, @"%SystemDrive%\ProgramData", null, Windows));
            Assert.Equal(@"D:\ProgramData\Menu",
                MachineFolders.Resolve(MachineFolder.CommonPrograms, @"%SystemDrive%\ProgramData", @"%ProgramData%\Menu", Windows));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ProgramData", programData);
            Environment.SetEnvironmentVariable("SystemDrive", systemDrive);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ProgramData")]                       // relative
    [InlineData(@"\ProgramData")]                     // rooted, but no drive
    [InlineData(@"\\server\share")]                   // not a local drive
    [InlineData(@"\\?\C:\ProgramData")]               // device path
    [InlineData(@"C:ProgramData")]                    // drive-relative
    [InlineData(@"%OtherDrive%\ProgramData")]         // a token Windows records but Chappa'ai does not expand
    [InlineData(@"C:\%UserName%\ProgramData")]
    public void ARecordThatIsNotAPlainPathIsRefused(string? raw)
    {
        Assert.Throws<InvalidOperationException>(() => MachineFolders.Resolve(MachineFolder.ProgramData, raw, null, Windows));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"%Unknown%\Programs")]
    [InlineData(@"Programs")]
    public void ACommonProgramsRecordThatIsNotAPlainPathIsRefused(string? raw)
    {
        Assert.Throws<InvalidOperationException>(() => MachineFolders.Resolve(MachineFolder.CommonPrograms,
            @"C:\ProgramData", raw, Windows));
    }

    [Fact]
    public void ABadProgramDataIsRefusedEvenWhenTheStartMenuRecordIsFine()
    {
        Assert.Throws<InvalidOperationException>(() => MachineFolders.Resolve(MachineFolder.CommonPrograms, null,
            @"C:\Menu\Programs", Windows));
    }

    [Fact]
    public void AnUnknownFolderIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MachineFolders.Get((MachineFolder)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => MachineFolders.Resolve((MachineFolder)99, @"C:\ProgramData", null, Windows));
    }

    [Fact]
    public void ThisPcsProgramDataIsAFolderThatExists()
    {
        string path = MachineFolders.Get(MachineFolder.ProgramData);
        Assert.True(Directory.Exists(path), path);
        Assert.Equal(path, Path.GetFullPath(path));
        Assert.DoesNotContain('%', path);
    }

    [Fact]
    public void ThisPcsStartMenuProgramsIsAFolderThatExistsInsideProgramData()
    {
        string path = MachineFolders.Get(MachineFolder.CommonPrograms);
        Assert.True(Directory.Exists(path), path);
        Assert.StartsWith(MachineFolders.Get(MachineFolder.ProgramData) + "\\", path, StringComparison.OrdinalIgnoreCase);
    }
}
