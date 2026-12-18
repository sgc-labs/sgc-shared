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
#if NETFRAMEWORK
using Microsoft.Win32;
#endif

namespace Sgc.Setup;

/// <summary>
/// Checks for .NET Framework 4.8, which the setup window needs, before the window's thread starts.
/// The setup program's config sets no <c>sku</c> on <c>supportedRuntime</c>, so it also starts on older .NET Framework 4.
/// This check then says what is missing; .NET's own message could hold a quiet run open with nobody to answer it.
/// It uses only the registry (in mscorlib), so it runs where 4.8 is missing.
/// </summary>
internal static class FrameworkCheck
{
    /// <summary>
    /// Lowest <c>Release</c> value of .NET Framework 4.8 on any Windows; at or above it, 4.8 or later is installed.
    /// From Microsoft Learn, "How to: Determine which .NET Framework versions are installed". 4.7.2 is 461808 or 461814; 4.8.1 is 533320.
    /// </summary>
    internal const int MinimumRelease = 528040;

    /// <summary>Microsoft's page for .NET Framework 4.8's runtime (dotnet.microsoft.com), which the setup offers to open where it is missing.</summary>
    internal const string DownloadPage = "https://dotnet.microsoft.com/download/dotnet-framework/net48";

    /// <summary>Whether 4.8 is missing: no <c>Release</c> value, or one below <see cref="MinimumRelease"/>.</summary>
    /// <param name="release">The <c>Release</c> value, or null when there is none.</param>
    internal static bool IsMissing(int? release) => release is not >= MinimumRelease;

    /// <summary>
    /// The <c>Release</c> value under <c>HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full</c>, or null when there is none.
    /// Reads the 64-bit view: 64-bit Windows' own view whatever this program's bitness, the 32-bit view on 32-bit Windows
    /// (Microsoft Learn, "RegistryView Enum"). A 32-bit program on 64-bit Windows would see the key under WOW6432Node.
    /// On .NET 11 nothing is read: that build is never a setup program.
    /// </summary>
    internal static int? ReadRelease()
    {
#if NETFRAMEWORK
        using RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using RegistryKey? full = root.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full");
        return full?.GetValue("Release") is int release ? release : null;
#else
        return MinimumRelease;
#endif
    }
}
