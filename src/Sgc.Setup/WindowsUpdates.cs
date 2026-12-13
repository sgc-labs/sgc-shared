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
/// The refusal of a Windows 10 that is missing its updates (sgc-labs/PuddleJumper#92). .NET 9 and later mark a program as built for the processor's shadow stack (CET),
/// and on a CET-capable processor the runtime ends the program at once, before any of its code runs, when Windows' own ntdll.dll is older than the one that fixed CET
/// for it, 10.0.19041.5007 (dotnet/runtime#110920). The family's apps cannot say so themselves, so their setup does, before anything is installed.
/// <para>
/// Windows 10 version 2004 to 22H2 (builds 19041 to 19045) share one ntdll.dll and one numbering of updates (the UBR), and an update carries every earlier one, so a
/// number below 5007 cannot have the fix. The check is done here, as numbers, because neither an MSI's launch condition (it reads a DWORD as text such as "#6456")
/// nor a bundle's own condition (built-in variables only, read before any search) can compare the update number as a number. Only what Windows says is refused:
/// any other build, or a value that is missing or not a number, passes.
/// </para>
/// </summary>
public static class WindowsUpdates
{
    /// <summary>The first and last build of Windows 10 version 2004 to 22H2, which take the same updates.</summary>
    public const int FirstBuild = 19041, LastBuild = 19045;

    /// <summary>The first update number whose ntdll.dll has the fix (10.0.19041.5007).</summary>
    public const int FirstFixedUpdate = 5007;

    /// <summary>Where Windows keeps its build (<c>CurrentBuildNumber</c>, text) and update number (<c>UBR</c>, a number), under HKEY_LOCAL_MACHINE.</summary>
    public const string RegistryKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    /// <summary>
    /// The first build the family's apps start on: Windows 10 version 1607 and Windows Server 2016. .NET 11's list of supported Windows (dotnet/core,
    /// release-notes/11.0/supported-os.md, read 13 Dec 2026) names nothing older, and Windows 8.1 not at all.
    /// </summary>
    public const int FirstSupportedBuild = 14393;

    /// <summary>Windows Update in Windows' Settings (Microsoft Learn, "Launch the Windows Settings app": ms-settings:windowsupdate).</summary>
    public const string SettingsPage = "ms-settings:windowsupdate";

    /// <summary>Whether a Windows with this build and update number lacks the fix. Null is a value Windows did not give, and passes.</summary>
    /// <param name="build">The build, such as 19045.</param>
    /// <param name="update">The update number, such as 6456.</param>
    public static bool Missing(int? build, int? update) => build is >= FirstBuild and <= LastBuild && update is { } u && u < FirstFixedUpdate;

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
