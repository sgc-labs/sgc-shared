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
using System.ComponentModel;

namespace Sgc.Core;

/// <summary>
/// Lets one elevated helper run at a time (docs/elevated-helper.md), so two helpers (say, from two signed-in accounts)
/// cannot change the proxy at once, one passing its checks just before the other's change. A helper takes it after its own checks
/// and holds it until it ends. The lock is <c>support\helper.lock</c> in the helper's administrator-only folder, opened with no sharing.
/// Not a <c>Global\</c> mutex: any account could create that name first and keep every helper out.
/// Ending or killing the process frees the lock. The file stays for the next helper, except at removal (<see cref="RemoveFiles(string)"/>).
/// </summary>
public sealed class HelperLock : IDisposable
{
    /// <summary>The file's name, inside <see cref="SupportLogStore.FolderName"/>.</summary>
    public const string FileName = "helper.lock";

    // Administrators and SYSTEM full control, owned by Administrators, nothing inherited. Every other account may look at the file's permissions and
    // attributes only (0x120080: read permissions, read attributes, synchronise), which the app's check of the install folder needs, and never read,
    // change or open its data: a handle open for data keeps this one from being opened with no sharing. An account that holds it on purpose through
    // the handle it may have (an oplock) can make a helper, or the check before it, refuse or wait, and a removal wait before it has changed anything,
    // which goes on once the file is let go. It can never make a helper go on without the lock.
    internal const string FileSddl = "O:BAG:SYD:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;0x120080;;;BU)";

    private const int SharingViolation = 32, FileExists = 80, AlreadyExists = 183;

    /// <summary>ERROR_OPLOCK_BREAK_IN_PROGRESS: a program that holds an oplock on the file has not let go, though <see cref="SafeFs"/> gave it about a second.</summary>
    internal const int StillHeld = SafeFs.StillHeld;

    private readonly SafeNode _folder;
    private readonly SafeNode _file;

    private HelperLock(SafeNode folder, SafeNode file)
    {
        _folder = folder;
        _file = file;
    }

    /// <summary>Takes the lock for a helper folder.</summary>
    /// <param name="helperFolder">The helper's own folder (a full path, already checked to be administrator-only).</param>
    /// <returns>The lock, or null when another helper, or another program, holds it and has not let go within about a second.</returns>
    /// <exception cref="IOException">The lock could not be made or opened for any other reason (then nothing may be changed).</exception>
    /// <exception cref="UnauthorizedAccessException">The process is not elevated.</exception>
    public static HelperLock? TryTake(string helperFolder) => TryTake(helperFolder, AdminOnly.CheckChain, elevated: true);

    internal static HelperLock? TryTake(string helperFolder, Func<string, string?> check, bool elevated)
    {
        ArgumentException.ThrowIfNullOrEmpty(helperFolder);
        ArgumentNullException.ThrowIfNull(check);
        if (!Path.IsPathFullyQualified(helperFolder)) { throw new ArgumentException("Not a full path.", nameof(helperFolder)); }
        if (check(helperFolder) is not null) { throw new UnsafePathException("The helper's folder is not one only administrators can change."); }
        if (elevated) { SafeFs.EnablePrivileges(); }
        using SafeNode root = SafeFs.OpenRoot(helperFolder, directory: true);
        SafeNode folder = SupportLogStore.OpenOrCreate(root, SupportLogStore.FolderName, directory: true, elevated ? SupportLogStore.FolderSddl : null, SafeAccess.None);
        SafeNode? file = null;
        try
        {
            if (check(Path.Combine(helperFolder, SupportLogStore.FolderName)) is not null) { throw new UnsafePathException("The helper's support folder is not one only administrators can change."); }
            int made = 0, held = 0;
            while (made < 3 && file is null)
            {
                try { file = SupportLogStore.OpenOrCreate(folder, FileName, directory: false, elevated ? FileSddl : null, SafeAccess.ReadWrite, exclusive: true); }
                catch (IOException e) when (e is not UnsafePathException && e.InnerException is Win32Exception { NativeErrorCode: SharingViolation })
                {
                    // Another helper holds it, or a program such as an antivirus one looks at it for a moment: only the first still has it a second later.
                    if (++held > SafeFs.HeldTries)
                    {
                        folder.Dispose();
                        return null;
                    }
                    Thread.Sleep(SafeFs.HeldWait);
                }
                catch (IOException e) when (e is not UnsafePathException && e.InnerException is Win32Exception { NativeErrorCode: StillHeld })
                {
                    folder.Dispose();
                    return null;   // the open has waited its second already
                }
                catch (IOException e) when (e is not UnsafePathException && e.InnerException is Win32Exception { NativeErrorCode: FileExists or AlreadyExists })
                {
                    made++;   // two helpers made it at the same moment: the other one has it open, so the next try finds it held
                }
            }
            if (file is null) { throw new IOException("The helper's lock could not be taken."); }
            if (check(Path.Combine(helperFolder, SupportLogStore.FolderName, FileName)) is not null) { throw new UnsafePathException("The helper's lock file is not one only administrators can change."); }
            return new HelperLock(folder, file);
        }
        catch
        {
            file?.Dispose();
            folder.Dispose();
            throw;
        }
    }

    /// <summary>
    /// At complete removal, after this helper has released the lock and closed the support log: deletes the lock file, the support log
    /// (<see cref="SupportLogStore.FileName"/>) and its guard (<see cref="SupportLogStore.GuardName"/>), then the support folder if empty.
    /// The installer's list names only the lock, so an update keeps the log; only complete removal runs this.
    /// Deletes by name relative to the folder handle; links are deleted, never followed. Files another helper holds,
    /// and anything else in the folder, are left. Never throws: what cannot be deleted stays.
    /// </summary>
    /// <param name="helperFolder">A full path, already checked to be administrator-only.</param>
    public static void RemoveFiles(string helperFolder) => RemoveFiles(helperFolder, AdminOnly.CheckChain);

    internal static void RemoveFiles(string helperFolder, Func<string, string?> check)
    {
        try
        {
            if (string.IsNullOrEmpty(helperFolder) || !Path.IsPathFullyQualified(helperFolder) || check(helperFolder) is not null) { return; }
            using SafeNode root = SafeFs.OpenRoot(helperFolder, directory: true);
            using (SafeNode folder = SafeFs.OpenChild(root, SupportLogStore.FolderName, directory: true))
            {
                TryDelete(folder, FileName);
                TryDelete(folder, SupportLogStore.FileName);
                TryDelete(folder, SupportLogStore.GuardName);
            }
            TryDelete(root, SupportLogStore.FolderName);   // a folder is deleted only when it is empty: one with the log (or a held lock) in it stays
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // no support folder, or it cannot be opened: nothing to delete
        }
    }

    private static void TryDelete(SafeNode parent, string name)
    {
        try { SafeFs.DeleteChild(parent, name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // not there, held by another helper, or (the folder) not empty: left as it is
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _file.Dispose();
        _folder.Dispose();
    }
}
