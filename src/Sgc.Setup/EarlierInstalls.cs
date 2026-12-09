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
using System.Runtime.InteropServices;

namespace Sgc.Setup;

/// <summary>
/// Whether an earlier install of the app, made by another installer than this one (<see cref="SetupFacts.EarlierUpgradeCodes"/>), is still on the PC. Its files would
/// share the folder this setup installs to while Windows counts two programs, so the setup asks for it to be removed first (<see cref="SetupRefusal.RemoveEarlier"/>).
/// Windows Installer is asked by upgrade code (<c>MsiEnumRelatedProducts</c>, Microsoft Learn: installed and advertised products with that UpgradeCode property).
/// </summary>
public static class EarlierInstalls
{
    private const int Success = 0;

    /// <summary>Whether any of <paramref name="upgradeCodes"/> has a product installed. What cannot be read is not refused: a setup is never blocked on a guess.</summary>
    /// <param name="upgradeCodes">The earlier installers' upgrade codes, in braces.</param>
    public static bool AnyOnThisPc(IEnumerable<string> upgradeCodes) => Any(upgradeCodes, Installed);

    /// <summary><see cref="AnyOnThisPc"/> with Windows Installer's answer for one code given (a test gives its own).</summary>
    /// <param name="upgradeCodes">The upgrade codes.</param>
    /// <param name="installed">Whether a product with the code is installed; null when Windows Installer could not say.</param>
    public static bool Any(IEnumerable<string> upgradeCodes, Func<string, bool?> installed)
    {
        ArgumentNullException.ThrowIfNull(upgradeCodes);
        ArgumentNullException.ThrowIfNull(installed);
        return upgradeCodes.Any(code => installed(code) == true);
    }

    // the first product with the code: one is enough
    private static bool? Installed(string upgradeCode)
    {
        try
        {
            char[] product = new char[39];   // 38 characters of a GUID in braces and the closing null (Microsoft Learn)
            return MsiEnumRelatedProductsW(upgradeCode, 0, 0, product) switch
            {
                Success => true,
                NoMoreItems => false,
                _ => null,   // bad configuration or a bad code: not known
            };
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    private const int NoMoreItems = 259;

    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int MsiEnumRelatedProductsW(string lpUpgradeCode, int dwReserved, int iProductIndex, [Out] char[] lpProductBuf);
}
