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
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// New-ControlFolder and Use-ControlFolder from tools\ChappaaiAdmin.ps1: tor's control
/// cookie gets a folder of its own inside tor's data folder, openable by Administrators, SYSTEM and tor's own
/// service identity only. (The data folder's own files are open to LocalService too, which tor's shutdown
/// writes need, and so would be the cookie, and with it control of tor.)
/// </summary>
public static partial class ControlFolder
{
    private const string FolderName = "control";
    private const string CookieName = "control_auth_cookie";

    /// <summary>
    /// Makes dataDir\control with its permissions set at creation, or sets them on the one that is there, and
    /// everything inside it, object by object through handles. tor (and, before the lock-down, LocalService or
    /// the account) can rename things in the data folder, so a check by name and then a change by name would
    /// let it swap "control" for a link to, say, System32 in between: here the data folder is opened once
    /// without following a link, and "control" is opened relative to it, or created there; a link or a file
    /// in its place is refused and nothing is changed. Needs an elevated process.
    /// </summary>
    /// <param name="dataDir">tor's data folder.</param>
    /// <param name="serviceSid">tor's service SID (S-1-5-80 and five numbers).</param>
    /// <returns>Where the cookie goes: dataDir\control\control_auth_cookie.</returns>
    /// <exception cref="ArgumentException">Not a service SID, or the data folder is not a full path.</exception>
    /// <exception cref="UnsafePathException">A link is the data folder, "control" or something inside it, or a file is called "control".</exception>
    /// <exception cref="UnauthorizedAccessException">The process is not elevated.</exception>
    public static string Create(string dataDir, string serviceSid) => Make(dataDir, serviceSid, mustBeNew: false);

    /// <summary>
    /// Makes dataDir\control as <see cref="Create"/> does, with the same permissions, but only when nothing has that name yet: a folder, a file or a link that is
    /// there is left as it was. For a caller that must know that there was none before. Needs an elevated process.
    /// </summary>
    /// <param name="dataDir">tor's data folder.</param>
    /// <param name="serviceSid">tor's service SID (S-1-5-80 and five numbers).</param>
    /// <returns>Where the cookie goes: dataDir\control\control_auth_cookie.</returns>
    /// <exception cref="ArgumentException">Not a service SID, or the data folder is not a full path.</exception>
    /// <exception cref="UnsafePathException">A link is the data folder.</exception>
    /// <exception cref="IOException">Something called "control" is there already, or the folder cannot be made.</exception>
    /// <exception cref="UnauthorizedAccessException">The process is not elevated.</exception>
    public static string CreateFresh(string dataDir, string serviceSid) => Make(dataDir, serviceSid, mustBeNew: true);

    private static string Make(string dataDir, string serviceSid, bool mustBeNew)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDir);
        ArgumentNullException.ThrowIfNull(serviceSid);
        if (!Path.IsPathFullyQualified(dataDir)) { throw new ArgumentException($"Not a full path: {dataDir}", nameof(dataDir)); }
        if (!ServiceSid().IsMatch(serviceSid)) { throw new ArgumentException($"Not a service SID: '{serviceSid}'.", nameof(serviceSid)); }
        SafeFs.EnablePrivileges();
        dataDir = Path.GetFullPath(dataDir).TrimEnd('\\');   // the path returned is the one that was opened
        string controlPath = Path.Join(dataDir, FolderName);
        using (SafeNode data = SafeFs.OpenRoot(dataDir, directory: true))
        {
            SafeEntry? seen = null;
            foreach (SafeEntry entry in SafeFs.ListChildren(data))
            {
                if (string.Equals(entry.Name, FolderName, StringComparison.OrdinalIgnoreCase)) { seen = entry; break; }
            }
            if (seen is null)
            {
                // Fails if one appeared meanwhile.
                using (SafeFs.CreateChild(data, FolderName, directory: true, SafeFs.FromSddl(SddlFor(serviceSid, directory: true)))) { }
            }
            else
            {
                if (mustBeNew) { throw new IOException($"{controlPath} is there already; nothing was changed."); }
                if (seen.Value.IsLink) { throw new UnsafePathException($"{controlPath} is a link; nothing was changed."); }
                if (!seen.Value.IsDirectory) { throw new UnsafePathException($"{controlPath} is a file, not a folder; nothing was changed."); }
                using SafeNode control = SafeFs.OpenChild(data, seen.Value.Name, directory: true, SafeAccess.SetSecurity);   // refuses a link that took its place
                SafeFs.SetSecurityTree(control, controlPath, (_, directory) => SddlFor(serviceSid, directory));
            }
        }
        return Path.Join(controlPath, CookieName);
    }

    /// <summary>
    /// SDDL for one object in the control folder: Administrators and SYSTEM full control, tor's service identity modify,
    /// and the owner (LocalService, for what tor creates) only read-permissions, never change. Folders pass these on.
    /// </summary>
    internal static string SddlFor(string serviceSid, bool directory)
    {
        string inherit = directory ? "OICI" : string.Empty;
        return $"O:BAG:SYD:P(A;{inherit};FA;;;BA)(A;{inherit};FA;;;SY)(A;{inherit};0x1301bf;;;{serviceSid})(A;{inherit};RC;;;OW)";
    }

    [GeneratedRegex(@"^S-1-5-80(-[0-9]+){5}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceSid();
}
