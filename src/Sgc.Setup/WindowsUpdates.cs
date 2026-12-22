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

namespace Sgc.Setup;

/// <summary>
/// Refuses a Windows 10 that lacks the CET fix. .NET 9+ marks apps as shadow-stack (CET) compatible, and on a CET-capable processor
/// the runtime ends the app before any of its code runs if ntdll.dll is too old. The apps cannot report this, so setup checks before installing anything,
/// on every processor: an update is the answer on any of them.
/// Builds 19041 to 19045 share one ntdll.dll and one update number (UBR), and updates are cumulative, so one number divides them (<see cref="LeastUpdate"/>).
/// The check is done in code because neither an MSI launch condition (it reads a DWORD as text, such as "#6456") nor a bundle condition
/// (built-in variables only, read before any search) can compare the UBR as a number. Any other build, or a missing or non-numeric value, passes.
/// </summary>
public static class WindowsUpdates
{
    /// <summary>The first and last build of Windows 10 version 2004 to 22H2, which take the same updates.</summary>
    public const int FirstBuild = 19041, LastBuild = 19045;

    /// <summary>
    /// The least update number let through. ntdll.dll revision 5007 is known to have the fix; it came with the update of 8 October 2024 (KB5044273, update number 5011).
    /// No Microsoft page names the first fixed one. The update before it is number 4957, so any value from 4958 to 5011 divides the same updates.
    /// </summary>
    public const int LeastUpdate = 5007;

    /// <summary>Where Windows keeps its build (<c>CurrentBuildNumber</c>, text) and update number (<c>UBR</c>, a number), under HKEY_LOCAL_MACHINE.</summary>
    public const string RegistryKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    /// <summary>
    /// Oldest build the apps start on: Windows 10 1607 and Windows Server 2016. .NET 11's supported-OS list
    /// (dotnet/core, release-notes/11.0/supported-os.md) names nothing older, and no Windows 8.1.
    /// </summary>
    public const int FirstSupportedBuild = 14393;

    /// <summary>Windows Update in Windows' Settings (Microsoft Learn, "Launch the Windows Settings app": ms-settings:windowsupdate).</summary>
    public const string SettingsPage = "ms-settings:windowsupdate";

    /// <summary>Whether this build (such as 19045) and update number (such as 6456) lack the fix. Null means Windows gave no value; it passes.</summary>
    public static bool Missing(int? build, int? update) => build is >= FirstBuild and <= LastBuild && update is { } u && u < LeastUpdate;

    /// <summary>Whether a Windows with this build is older than any the apps start on (<see cref="FirstSupportedBuild"/>). Null is a value Windows did not give, and passes.</summary>
    /// <param name="build">The build, such as 9600 (Windows 8.1).</param>
    public static bool TooOld(int? build) => build is { } b && b < FirstSupportedBuild;

    /// <summary>Whether this PC lacks the fix, from the 64-bit registry as it is.</summary>
    public static bool MissingOnThisPc() => Read((build, update) => Missing(build, update));

    /// <summary>Whether this PC's Windows is older than any the apps start on, from the 64-bit registry as it is.</summary>
    public static bool TooOldOnThisPc() => Read((build, _) => TooOld(build));

    private static bool Read(Func<int?, int?, bool> judge)
    {
        try
        {
            using RegistryKey root = Microsoft.Win32.RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? key = root.OpenSubKey(RegistryKey);
            return judge(Number(key?.GetValue("CurrentBuildNumber")), Number(key?.GetValue("UBR")));
        }
        catch (Exception e) when (e is System.Security.SecurityException or System.IO.IOException or UnauthorizedAccessException)
        {
            return false;   // what cannot be read is not refused
        }
    }

    /// <summary>A registry value as a number: a DWORD as it is, text of plain digits as that number, anything else null.</summary>
    /// <param name="value">The value.</param>
    internal static int? Number(object? value) => value switch
    {
        int n => n,
        string s when int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) => n,
        _ => null,
    };
}
