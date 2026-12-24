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
using System.Security.AccessControl;
using System.Security.Principal;

namespace Sgc.Core;

/// <summary>
/// Test-AdminOnly and New-AdminDirectory from tools\ChappaaiAdmin.ps1 (security invariant 1): whether a
/// folder or file can be changed by administrators and SYSTEM only, and making a folder that way.
/// Everything is read through a handle that refuses links (invariant 2), never by path alone.
/// </summary>
public static class AdminOnly
{
    /// <summary>BUILTIN\Administrators.</summary>
    public const string AdministratorsSid = "S-1-5-32-544";

    /// <summary>NT AUTHORITY\SYSTEM.</summary>
    public const string SystemSid = "S-1-5-18";

    /// <summary>NT SERVICE\TrustedInstaller, which owns most of Windows' own folders.</summary>
    public const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    /// <summary>The permissions a new admin-only folder gets: Administrators and SYSTEM only, nothing inherited.</summary>
    internal const string FolderSddl = "O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)";

    private const string CreatorOwnerSid = "S-1-3-0";

    // Individual bits only: FullControl and Modify are composites that include the read bits.
    private const int WriteData = 0x2, AppendData = 0x4, DeleteChild = 0x40, WriteExtendedAttributes = 0x10, WriteAttributes = 0x100;
    private const int DeleteRight = 0x10000, WriteDac = 0x40000, WriteOwner = 0x80000;
    private const int GenericAll = 0x10000000, GenericWrite = 0x40000000, MaximumAllowed = 0x02000000;

    // What may change the thing itself or what is inside it.
    private const int TargetMask = WriteData | AppendData | WriteExtendedAttributes | WriteAttributes | DeleteRight | DeleteChild | WriteDac | WriteOwner | GenericAll | GenericWrite | MaximumAllowed;

    // A folder above only has to keep what is in it in place, and its own permissions. So no other account may have on it:
    // - DeleteChild: to delete or rename anything in it, whatever the permissions of that thing are;
    // - DeleteRight: to delete or rename the folder itself, and put another in its place (on a drive's root it counts only above a program that is run elevated: DriveRootMask);
    // - WriteDac: to change its permissions, and so give themselves any of the others;
    // - WriteOwner: to take it over, because an owner may change the permissions;
    // - GenericAll, which holds all four, and MaximumAllowed, which is no right of its own and is never expected in a permission.
    // Others may have, unlike on the thing itself (TargetMask):
    // - WriteData and AppendData: to add files and folders. Every account may in ProgramData, and may add folders at the root of a drive, and
    //   nobody can put a new thing at a name that is taken. A name still free is another matter: whoever makes something there must
    //   refuse one that exists (CreateFolder) or check it like anything else;
    // - WriteAttributes and WriteExtendedAttributes: they move nothing;
    // - GenericWrite, which holds those four.
    // One thing WriteData or WriteAttributes does allow: an empty folder can be made a link, also after CheckParentChain has passed it. So make things in it
    // only through a handle that refuses links (SafeFs, CreateFolder), never by its path.
    private const int ParentMask = DeleteChild | DeleteRight | WriteDac | WriteOwner | GenericAll | MaximumAllowed;

    // The same for the root of a drive, without the delete right on the root itself: Windows never renames a volume's root folder (Microsoft
    // Learn, FILE_RENAME_INFORMATION) and never deletes a folder that has something in it, so the right moves nothing. A drive formatted in
    // Windows gives it to every signed-in user (Modify). What a folder below inherits counts there as before. Not for a program that is run elevated
    // (CheckInstall): there the root is judged as any folder, as the elevated launcher does.
    private const int DriveRootMask = ParentMask & ~DeleteRight;

    /// <summary>
    /// Null when only Administrators, SYSTEM and TrustedInstaller can change this folder or file (and, for a folder,
    /// what new items inherit); otherwise the reason. Read-only. A link, a missing or network path, a path that is not
    /// full, or one that cannot be opened or read gives a reason; an empty path throws. Looks only at this one folder
    /// or file and its own permissions: a folder's contents are not checked, and a file moved in keeps its own.
    /// </summary>
    public static string? Check(string path) => CheckPath(path, parent: false, above: null);

    /// <summary>
    /// Every folder above the path, from the drive root down, then <see cref="Check"/> for the path itself: each folder is checked
    /// before anything in it is opened. A folder above may let other accounts create items in it and change its attributes, but not delete or rename it or what is
    /// inside it, change its permissions or take ownership; its owner must be Administrators, SYSTEM or TrustedInstaller. The right to
    /// delete a drive's root itself is let by, since Windows never does; <see cref="CheckInstall"/> counts it all the same. So while it is there, no other account can newly get a way to replace it; what a handle
    /// opened before may do is not seen, and once it is removed its name may be free to all.
    /// To use what was checked, open it with <see cref="OpenChecked"/>.
    /// Returns the first reason, or null.
    /// </summary>
    public static string? CheckChain(string path) => CheckPath(path, parent: false, CheckAbove);

    /// <summary>
    /// For a folder something will be made in: every folder above it, from the drive root down, and then it must pass the looser parent rule. Others
    /// may add items (as every user may in ProgramData) but not delete or rename it (a drive's root nobody can) or its contents, change permissions or take
    /// ownership, and the owner must be Administrators, SYSTEM or TrustedInstaller. Unlike <see cref="CheckChain"/>,
    /// the folder itself skips the strict rule, which a stock ProgramData fails. Returns the first reason, or null.
    /// </summary>
    public static string? CheckParentChain(string folder) => CheckPath(folder, parent: true, CheckAbove);

    /// <summary>
    /// <see cref="CheckChain"/> and then the file or folder it checked, open: what is used is what was checked, with no second look-up of the path.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <param name="directory">True for a folder, false for a file.</param>
    /// <param name="access">What to open it for.</param>
    /// <param name="denyDelete">Keep anyone else from deleting or renaming it while it is open.</param>
    /// <exception cref="UnsafePathException">The reason <see cref="CheckChain"/> would give, or the wrong kind.</exception>
    /// <exception cref="IOException">It cannot be opened: missing, access denied, or, for a file to be read, open for writing somewhere.</exception>
    public static SafeNode OpenChecked(string path, bool directory, SafeAccess access = SafeAccess.None, bool denyDelete = false)
    {
        if (PlaceProblem(SafeFs.FullPath(path)) is { } place) { throw new UnsafePathException(place); }
        SafeNode node = SafeFs.OpenFromDrive(path, directory, access, SafeFs.CheckedShare(directory, access, denyDelete), CheckAbove);
        try
        {
            string? reason = CheckDescriptor(path, SafeFs.GetSecurity(node));
            return reason is null ? node : throw new UnsafePathException(reason);
        }
        catch
        {
            node.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Run before starting a program elevated from its folder: <see cref="CheckChain"/> on the program, then
    /// <see cref="CheckTree"/> on its folder, since libraries and settings files beside it load elevated too.
    /// The drive's root is judged as any folder above, its delete right included: the elevated launcher does the same (src\Sgc.Launcher\folder.go), and what this
    /// lets pass the launcher must start, or the person says yes to Windows for nothing. Returns the first reason, or null.
    /// </summary>
    public static string? CheckInstall(string programPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(programPath);
        string? reason = CheckPath(programPath, parent: false, CheckAboveProgram);
        if (reason is not null) { return reason; }
        string? folder = Path.GetDirectoryName(SafeFs.FullPath(programPath));
        return folder is null ? $"{programPath} is not in a folder" : CheckTree(folder);
    }

    /// <summary>The most entries <see cref="CheckTree"/> will look at, and how deep it goes: a folder with more than that is refused, not skipped.</summary>
    internal const int TreeMostEntries = 20000, TreeMostDepth = 32;

    /// <summary>
    /// Checks a folder and everything inside it against <see cref="Check"/>'s rule: owned by Administrators, SYSTEM
    /// or TrustedInstaller and changeable by no one else. Each item is opened by handle relative to its folder, never
    /// following a link. Each file is checked, since a file moved in keeps its permissions. Refuses links, files with
    /// another name, nodes that cannot be read, and trees deeper than 32 folders or over 20,000 entries.
    /// Returns the first reason, or null. Read-only.
    /// </summary>
    public static string? CheckTree(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (!Path.IsPathFullyQualified(folder)) { return $"{folder} is not a full path"; }
        try
        {
            string full = Path.TrimEndingDirectorySeparator(SafeFs.FullPath(folder));
            if (PlaceProblem(full) is { } place) { return place; }
            using SafeNode root = SafeFs.OpenRoot(full, directory: true);
            int seen = 0;
            return Walk(root, full, 0, ref seen);
        }
        catch (UnsafePathException e)
        {
            return e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return $"{folder} cannot be checked: {e.Message}";
        }

        static string? Walk(SafeNode node, string what, int depth, ref int seen)
        {
            string? reason = CheckDescriptor(what, SafeFs.GetSecurity(node));
            if (reason is not null) { return reason; }
            if (!node.IsDirectory) { return null; }
            if (depth >= TreeMostDepth) { return $"{what} is more than {TreeMostDepth} folders deep"; }
            foreach (SafeEntry entry in SafeFs.ListChildren(node))
            {
                string path = Path.Combine(what, entry.Name);
                if (entry.IsLink) { return $"{path} is a link"; }
                if (++seen > TreeMostEntries) { return $"{what} holds more than {TreeMostEntries} items"; }
                using SafeNode child = SafeFs.OpenChild(node, entry.Name, entry.IsDirectory);
                reason = Walk(child, path, depth + 1, ref seen);
                if (reason is not null) { return reason; }
            }
            return null;
        }
    }

    /// <summary>True when Windows could not load a file beside the program because it is in use. A scanner gets a second to finish; false when it cannot be told.</summary>
    public static bool AnyInUse(string programPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(programPath);
        try
        {
            if (Path.GetDirectoryName(programPath) is not { Length: > 0 } folder) { return false; }
            using SafeNode beside = SafeFs.OpenRoot(folder, directory: true);
            string[] held = [.. SafeFs.ListChildren(beside).Where(e => !e.IsDirectory && !e.IsLink).Select(e => e.Name)];
            for (int left = SafeFs.HeldTries; ; left--)
            {
                held = [.. held.Where(name => !SafeFs.IsFree(beside, name))];
                if (held.Length == 0 || left == 0) { return held.Length != 0; }
                Thread.Sleep(SafeFs.HeldWait);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>
    /// Makes a folder with Administrators and SYSTEM permissions set at creation (no moment when it exists with
    /// inherited ones) and owned by Administrators. The parent must exist and not be a link. Fails if the folder is
    /// already there: a folder another account made first must never be used. The parents are not
    /// checked here: run <see cref="CheckInstall"/> before anything is run elevated from the folder.
    /// </summary>
    /// <exception cref="ArgumentException">Not a full path, or a drive root.</exception>
    /// <exception cref="UnauthorizedAccessException">The process is not elevated.</exception>
    /// <exception cref="UnsafePathException">Not on a fixed drive, the parent is a link, or the new folder did not come out admin-only.</exception>
    /// <exception cref="IOException">The folder exists already, or cannot be made.</exception>
    public static void CreateFolder(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path)) { throw new ArgumentException($"Not a full path: {path}", nameof(path)); }
        string full = SafeFs.FullPath(path).TrimEnd('\\');
        string? parentPath = Path.GetDirectoryName(full);
        string name = Path.GetFileName(full);
        if (parentPath is null || name.Length == 0) { throw new ArgumentException("Not a folder that can be made.", nameof(path)); }
        if (PlaceProblem(full) is { } place) { throw new UnsafePathException(place); }   // before anything is made
        SafeFs.EnablePrivileges();
        using SafeNode parent = SafeFs.OpenRoot(parentPath, directory: true);
        using SafeNode made = SafeFs.CreateChild(parent, name, directory: true, SafeFs.FromSddl(FolderSddl));
        string? reason = CheckDescriptor(full, SafeFs.GetSecurity(made));   // through the handle it was made by: the path is not looked up again
        if (reason is not null) { throw new UnsafePathException($"Refusing {full}: {reason}"); }
    }

    /// <summary>The rule alone, on a binary security descriptor: null when only trusted accounts can change what it guards or, for a parent, when no one else can move it or what is in it, or take it over.</summary>
    /// <param name="what">The full path: used in the reason, and a drive's root (<c>D:\</c>) is known by it.</param>
    /// <param name="parent">True for the looser parent-folder rule (see <see cref="CheckChain"/>).</param>
    public static string? CheckDescriptor(string what, byte[] descriptor, bool parent = false) =>
        Judge(what, descriptor, !parent ? TargetMask : IsDriveRoot(what) ? DriveRootMask : ParentMask, parent);

    private static string? Judge(string what, byte[] descriptor, int mask, bool parent)
    {
        RawSecurityDescriptor security = new(descriptor, 0);
        if (security.Owner is null || !IsTrusted(security.Owner.Value)) { return $"{what} is owned by {Describe(security.Owner)}"; }
        if (security.DiscretionaryAcl is null) { return $"{what} has no permissions list, so everyone can change it"; }
        foreach (GenericAce entry in security.DiscretionaryAcl)
        {
            if (entry is not QualifiedAce ace) { return $"{what} has a permission entry that cannot be checked"; }
            if (ace.AceQualifier != AceQualifier.AccessAllowed || (ace.AccessMask & mask) == 0) { continue; }
            string sid = ace.SecurityIdentifier.Value;
            if (IsTrusted(sid)) { continue; }
            // An entry that only applies to what is made inside the folder does not apply to the folder itself.
            // For the thing being checked it still counts (new items would inherit it), except CREATOR OWNER's,
            // which applies to each new item's creator only.
            bool inheritOnly = (ace.AceFlags & AceFlags.InheritOnly) != 0;
            if (inheritOnly && (parent || sid == CreatorOwnerSid)) { continue; }
            return $"{what} can be changed by {Describe(ace.SecurityIdentifier)}";
        }
        return null;
    }

    /// <summary>
    /// A reason when the full path is not on a fixed drive, otherwise null. A removable drive's permissions are only
    /// what the last computer it was in wrote, and anyone holding it can change them there (the launcher checks the
    /// same, in src\Sgc.Launcher\folder.go). A hard disk plugged in by USB, Thunderbolt or eSATA is fixed to Windows
    /// (GetDriveTypeW), so it is not caught here: docs/decisions.md, #141. Called after <see cref="SafeFs.NotLocalReason"/>, so the path is a drive path.
    /// </summary>
    internal static string? NotFixedReason(string fullPath, Func<string, DriveType> driveType)
    {
        ArgumentNullException.ThrowIfNull(driveType);
        string? root = Path.GetPathRoot(fullPath);
        if (root is not { Length: 3 } || !char.IsAsciiLetter(root[0]) || root[1] != ':') { return $"{fullPath} is not on a drive; refused."; }
        DriveType type = driveType(root);
        return type == DriveType.Fixed ? null : $"{fullPath} is not on a fixed drive ({type}); refused.";
    }

    private static DriveType DriveTypeOf(string root) => new DriveInfo(root).DriveType;

    /// <summary>
    /// What is looked at first, for every way in: a network or device path is refused from its text, then a drive that is not a fixed one. Nothing below the
    /// drive's root is touched for either; only then is the path opened, from that root down.
    /// </summary>
    private static string? PlaceProblem(string full) => SafeFs.NotLocalReason(full) ?? NotFixedReason(full, DriveTypeOf);

    private static string? CheckPath(string path, bool parent, Func<SafeNode, string, string?>? above)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path)) { return $"{path} is not a full path"; }
        try
        {
            if (PlaceProblem(SafeFs.FullPath(path)) is { } place) { return place; }
            using SafeNode node = SafeFs.OpenFromDrive(path, directory: null, SafeAccess.None, SafeFs.ShareWithAll, above);
            return CheckDescriptor(path, SafeFs.GetSecurity(node), parent);
        }
        catch (UnsafePathException e)
        {
            return e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return $"{path} cannot be checked: {e.Message}";
        }
    }

    private static string? CheckAbove(SafeNode folder, string path) => CheckDescriptor(path, SafeFs.GetSecurity(folder), parent: true);

    private static string? CheckAboveProgram(SafeNode folder, string path) => CheckAboveProgram(path, SafeFs.GetSecurity(folder));

    /// <summary>The rule for a folder above a program that is run elevated, on its descriptor: no exception for a drive's root.</summary>
    internal static string? CheckAboveProgram(string what, byte[] descriptor) => Judge(what, descriptor, ParentMask, parent: true);

    /// <summary>
    /// Exactly a letter, a colon and a backslash. Nothing else can pass for it: <see cref="SafeFs.OpenRoot"/> refuses a drive letter that stands
    /// for a folder (subst), and a drive mounted in a folder is a link.
    /// </summary>
    public static bool IsDriveRoot(string path) => path is [var letter, ':', '\\'] && char.IsAsciiLetter(letter);

    private static bool IsTrusted(string sid) => sid is AdministratorsSid or SystemSid or TrustedInstallerSid;

    /// <summary>
    /// Who a reason names. Only Windows' own groups and accounts, which Windows names without asking anyone (Microsoft Learn, LookupAccountSid:
    /// well-known identities are looked up first, on this PC), are named; every other account is named by number only. Looking one of those up can
    /// ask a domain controller or a trusted domain over the network, which an elevated check must not wait on, and its name can be a person's
    /// work or school email address, which a reason must not carry.
    /// </summary>
    internal static string Describe(SecurityIdentifier? sid)
    {
        if (sid is null) { return "no one"; }
        if (!NamedLocally(sid.Value)) { return sid.Value; }
        try
        {
            return $"{sid.Translate(typeof(NTAccount)).Value} ({sid.Value})";
        }
        catch (Exception e) when (e is IdentityNotMappedException or SystemException)
        {
            return sid.Value;
        }
    }

    /// <summary>
    /// True for Windows' own well-known identities (Microsoft Learn, "Well-known SIDs"): Everyone (S-1-1-0), Local and Console Logon (S-1-2-0, S-1-2-1),
    /// the Creator identities (S-1-3-0 to S-1-3-4), the NT Authority accounts and groups with one number after S-1-5 (SYSTEM S-1-5-18, Authenticated
    /// Users S-1-5-11 and the like), the Builtin groups (S-1-5-32-n, such as Users S-1-5-32-545) and All Application Packages (S-1-15-2-1, S-1-15-2-2).
    /// False for everything else: accounts of this PC or a domain (S-1-5-21-...), Microsoft Entra accounts (S-1-12-1-...), service and other
    /// numbered identities.
    /// </summary>
    internal static bool NamedLocally(string sid)
    {
        string[] parts = sid.Split('-');
        if (parts.Length < 4 || parts[0] != "S" || parts[1] != "1" || !parts.Skip(2).All(p => p.Length > 0 && p.All(char.IsAsciiDigit))) { return false; }
        string authority = parts[2];
        int count = parts.Length - 3;   // the numbers after the authority
        return authority switch
        {
            "1" => count == 1 && parts[3] == "0",
            "2" => count == 1 && parts[3] is "0" or "1",
            "3" => count == 1 && parts[3] is "0" or "1" or "2" or "3" or "4",
            "5" => count == 1 || (count == 2 && parts[3] == "32"),
            "15" => count == 2 && parts[3] == "2" && parts[4] is "1" or "2",
            _ => false,
        };
    }
}
