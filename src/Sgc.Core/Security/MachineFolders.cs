// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using Microsoft.Win32;

namespace Sgc.Core;

/// <summary>The all-users folders an app looks up.</summary>
public enum MachineFolder
{
    /// <summary>The all-users data folder (C:\ProgramData on most PCs).</summary>
    ProgramData,

    /// <summary>The all-users Start menu's Programs folder.</summary>
    CommonPrograms,
}

/// <summary>
/// Same as Get-MachineFolder in tools\ChappaaiAdmin.ps1: all-users folders from HKLM, system drive
/// from the Windows folder. Never from environment variables: a user can set them, an elevated child
/// inherits them, and .NET's CommonApplicationData and CommonPrograms follow them (security invariant 3).
/// </summary>
public static class MachineFolders
{
    private const string ProfileListKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";
    private const string UserShellFoldersKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";

    /// <summary>The folder's full path, without a trailing backslash (a drive's root keeps its own).</summary>
    /// <exception cref="InvalidOperationException">Windows' record of the folder is missing or is not a plain path.</exception>
    public static string Get(MachineFolder folder)
    {
        if (!Enum.IsDefined(folder)) { throw new ArgumentOutOfRangeException(nameof(folder), folder, "Not a folder this app looks up."); }
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        using RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        string? programData = ReadUnexpanded(hklm, ProfileListKey, "ProgramData");
        string? commonPrograms = folder == MachineFolder.CommonPrograms ? ReadUnexpanded(hklm, UserShellFoldersKey, "Common Programs") : null;
        return Resolve(folder, programData, commonPrograms, windows);
    }

    /// <summary>
    /// The path from Windows' unexpanded records. %SystemDrive% becomes the drive of <paramref name="windowsFolder"/>;
    /// %ProgramData% (inside the Start menu record) becomes the ProgramData path resolved here. No other
    /// token is expanded, and no environment variable is read.
    /// </summary>
    internal static string Resolve(MachineFolder folder, string? programDataRaw, string? commonProgramsRaw, string windowsFolder)
    {
        if (!Enum.IsDefined(folder)) { throw new ArgumentOutOfRangeException(nameof(folder), folder, "Not a folder this app looks up."); }
        string drive = (Path.GetPathRoot(windowsFolder) ?? string.Empty).TrimEnd('\\');
        string programData = ExpandDrive(programDataRaw, drive);
        string path = programData;
        if (folder == MachineFolder.CommonPrograms)
        {
            // The ProgramData value is checked first, so a bad one never ends up inside the Start menu path.
            RequirePlain(programData, nameof(MachineFolder.ProgramData), programDataRaw);
            path = ExpandDrive(commonProgramsRaw, drive).Replace("%ProgramData%", programData, StringComparison.OrdinalIgnoreCase);
        }
        RequirePlain(path, folder.ToString(), folder == MachineFolder.CommonPrograms ? commonProgramsRaw : programDataRaw);
        string trimmed = path.TrimEnd('\\');
        return trimmed.Length == 2 ? trimmed + '\\' : trimmed;   // "C:" alone would mean the current folder of C:
    }

    private static string ExpandDrive(string? raw, string drive) =>
        (raw ?? string.Empty).Replace("%SystemDrive%", drive, StringComparison.OrdinalIgnoreCase);

    private static void RequirePlain(string path, string name, string? raw)
    {
        // A drive letter and a backslash: no relative, rooted-only, UNC or device path, and no token left over.
        bool plain = path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\'
            && !path.Contains('%', StringComparison.Ordinal) && Path.IsPathFullyQualified(path);
        if (!plain) { throw new InvalidOperationException($"Windows' record of the {name} folder is not a plain path: {raw}"); }
    }

    private static string? ReadUnexpanded(RegistryKey hklm, string subKey, string name)
    {
        using RegistryKey? key = hklm.OpenSubKey(subKey);
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }
}
