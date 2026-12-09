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

    // A parent folder only has to stay in place and keep its permissions: others may add items to it (as the
    // root of a drive lets every user add folders), but not delete or rename what is inside, rename or delete
    // the parent itself, change its permissions or take it over.
    private const int ParentMask = DeleteChild | DeleteRight | WriteDac | WriteOwner | GenericAll | MaximumAllowed;

    /// <summary>
    /// Null when only Administrators, SYSTEM and TrustedInstaller can change the folder or file (and, for
    /// a folder, what new items inside it inherit); otherwise the reason. Read-only: it changes nothing.
    /// A link, a path that cannot be opened or read, a missing path, a network path and a path that is not a full
    /// path all give a reason (an empty path throws). It looks at this one folder or file and its own permissions
    /// only: what is already inside a folder is not examined, and a file moved in keeps the permissions it had.
    /// </summary>
    public static string? Check(string path) => CheckPath(path, parent: false);

    /// <summary>
    /// <see cref="Check"/> for the path, then for every parent up to the drive root. A parent may let other
    /// accounts create items in it, but not delete or rename what is inside it, change its permissions or
    /// take ownership; its owner must be Administrators, SYSTEM or TrustedInstaller. Returns the first reason, or null.
    /// </summary>
    public static string? CheckChain(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path)) { return $"{path} is not a full path"; }
        string full = Path.GetFullPath(path);
        string? reason = Check(full);
        if (reason is not null) { return reason; }
        for (string? folder = Path.GetDirectoryName(full.TrimEnd('\\')); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            reason = CheckPath(folder, parent: true);
            if (reason is not null) { return reason; }
        }
        return null;
    }

    /// <summary>
    /// For a folder that something will be made inside: the folder and every folder above it must pass the looser rule for a parent (others may
    /// add items, as every user may in ProgramData, but not delete or rename what is inside, change permissions or take ownership), and its owner
    /// must be Administrators, SYSTEM or TrustedInstaller. Unlike <see cref="CheckChain"/>, the folder itself is not held to the strict rule: a stock
    /// ProgramData lets every user add folders and fails that one. Returns the first reason, or null.
    /// </summary>
    public static string? CheckParentChain(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (!Path.IsPathFullyQualified(folder)) { return $"{folder} is not a full path"; }
        for (string? one = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); one is not null; one = Path.GetDirectoryName(one))
        {
            string? reason = CheckPath(one, parent: true);
            if (reason is not null) { return reason; }
        }
        return null;
    }

    /// <summary>
    /// What is checked before a program is run as administrator from its folder: the program and every folder above it (<see cref="CheckChain"/>),
    /// and then everything inside the program's own folder (<see cref="CheckTree"/>), because a library or a settings file that others can change
    /// beside the program is loaded as administrator too. Returns the first reason, or null.
    /// </summary>
    public static string? CheckInstall(string programPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(programPath);
        string? reason = CheckChain(programPath);
        if (reason is not null) { return reason; }
        string? folder = Path.GetDirectoryName(Path.GetFullPath(programPath));
        return folder is null ? $"{programPath} is not in a folder" : CheckTree(folder);
    }

    /// <summary>The most entries <see cref="CheckTree"/> will look at, and how deep it goes: a folder with more than that is refused, not skipped.</summary>
    internal const int TreeMostEntries = 20000, TreeMostDepth = 32;

    /// <summary>
    /// A folder and everything inside it (files and folders, each opened by handle relative to its folder, never following a link) must pass
    /// <see cref="Check"/>'s rule: owned by Administrators, SYSTEM or TrustedInstaller and changeable by no one else. A file that was moved in keeps
    /// the permissions it had, so each file is looked at, not just the folder. A link, a file with another name, a node that cannot be read, a
    /// tree deeper than 32 folders or with more than 20,000 entries is refused. Returns the first reason, or null. Read-only.
    /// </summary>
    public static string? CheckTree(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (!Path.IsPathFullyQualified(folder)) { return $"{folder} is not a full path"; }
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string? notLocal = SafeFs.NotLocalReason(full);
        if (notLocal is not null) { return notLocal; }
        try
        {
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

    /// <summary>
    /// Makes a folder with Administrators and SYSTEM permissions set at creation (no moment when it exists with
    /// inherited ones) and owned by Administrators. The parent must exist and not be a link. Fails if the folder is
    /// already there: a folder another account made first must never be used (issue sgc-labs/Chappaai#121). The parents are not
    /// checked here: run <see cref="CheckChain"/> before anything is run elevated from the folder.
    /// </summary>
    /// <exception cref="ArgumentException">Not a full path, or a drive root.</exception>
    /// <exception cref="UnauthorizedAccessException">The process is not elevated.</exception>
    /// <exception cref="UnsafePathException">The parent is a link, or the new folder did not come out admin-only.</exception>
    /// <exception cref="IOException">The folder exists already, or cannot be made.</exception>
    public static void CreateFolder(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path)) { throw new ArgumentException($"Not a full path: {path}", nameof(path)); }
        string full = Path.GetFullPath(path).TrimEnd('\\');
        string? parentPath = Path.GetDirectoryName(full);
        string name = Path.GetFileName(full);
        if (parentPath is null || name.Length == 0) { throw new ArgumentException("Not a folder that can be made.", nameof(path)); }
        SafeFs.EnablePrivileges();
        using (SafeNode parent = SafeFs.OpenRoot(parentPath, directory: true))
        using (SafeFs.CreateChild(parent, name, directory: true, SafeFs.FromSddl(FolderSddl)))
        {
        }
        string? reason = Check(full);
        if (reason is not null) { throw new UnsafePathException($"Refusing {full}: {reason}"); }
    }

    /// <summary>The rule alone, on a security descriptor: null when only trusted accounts can change what it guards.</summary>
    /// <param name="what">The path, for the reason.</param>
    /// <param name="descriptor">A binary security descriptor, with its owner and permissions.</param>
    /// <param name="parent">True to apply the looser rule for a parent folder (see <see cref="CheckChain"/>).</param>
    public static string? CheckDescriptor(string what, byte[] descriptor, bool parent = false)
    {
        RawSecurityDescriptor security = new(descriptor, 0);
        if (security.Owner is null || !IsTrusted(security.Owner.Value)) { return $"{what} is owned by {Describe(security.Owner)}"; }
        if (security.DiscretionaryAcl is null) { return $"{what} has no permissions list, so everyone can change it"; }
        int mask = parent ? ParentMask : TargetMask;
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

    private static string? CheckPath(string path, bool parent)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!Path.IsPathFullyQualified(path)) { return $"{path} is not a full path"; }
        // Before anything touches the path: a network name would be looked up on the network.
        string? notLocal = SafeFs.NotLocalReason(Path.GetFullPath(path));
        if (notLocal is not null) { return notLocal; }
        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            using SafeNode node = SafeFs.OpenRoot(path, (attributes & FileAttributes.Directory) != 0);
            return CheckDescriptor(path, SafeFs.GetSecurity(node), parent);
        }
        catch (UnsafePathException e)
        {
            return e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{path} cannot be checked: {e.Message}";
        }
    }

    private static bool IsTrusted(string sid) => sid is AdministratorsSid or SystemSid or TrustedInstallerSid;

    private static string Describe(SecurityIdentifier? sid)
    {
        if (sid is null) { return "no one"; }
        // Accounts of this PC or a domain (S-1-5-21-...) are named by number only: looking one up can ask a
        // domain controller, and an elevated check must not wait on the network. Windows' own are named.
        if (sid.Value.StartsWith("S-1-5-21-", StringComparison.Ordinal)) { return sid.Value; }
        try
        {
            return $"{sid.Translate(typeof(NTAccount)).Value} ({sid.Value})";
        }
        catch (Exception e) when (e is IdentityNotMappedException or SystemException)
        {
            return sid.Value;
        }
    }
}
