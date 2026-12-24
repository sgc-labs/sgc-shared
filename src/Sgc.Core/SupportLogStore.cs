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
namespace Sgc.Core;

/// <summary>
/// The helper's support log: <c>support\support.log</c> in the helper's own folder (docs/elevated-helper.md, "Support log"). The helper
/// will not run unless that folder and every folder above it are changeable by administrators and SYSTEM only
/// (<see cref="AdminOnly.CheckChain"/>), so no path comes from the environment. Every account may read the log, which is safe because it is
/// masked by construction (<see cref="ISupportLog"/>), and lets the app make a report without administrator approval. Both are opened by
/// handle and any link is refused (<see cref="SafeFs"/>). If the checks fail there is no log.
/// </summary>
public sealed class SupportLogStore : ISupportStore
{
    /// <summary>The folder's name, inside the helper's folder.</summary>
    public const string FolderName = "support";

    /// <summary>The file's name, inside <see cref="FolderName"/>.</summary>
    public const string FileName = "support.log";

    // Administrators and SYSTEM full control, every account (Users) read only, nothing inherited, owned by Administrators; set when the
    // thing is made.
    internal const string FolderSddl = "O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;FR;;;BU)";
    internal const string FileSddl = "O:BAG:SYD:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;FR;;;BU)";

    /// <summary>The guard's name, inside <see cref="FolderName"/>.</summary>
    public const string GuardName = "support.lock";

    private const int ErrorFileNotFound = 2, ErrorPathNotFound = 3, SharingViolation = 32, FileExists = 80, AlreadyExists = 183;
    private const int GuardTries = 40;
    private static readonly TimeSpan GuardWait = TimeSpan.FromMilliseconds(25);
    private const int MostBytes = SupportLogFormat.MaxBytes * 2;

    private readonly SafeNode _folder;
    private readonly SafeNode _file;

    private SupportLogStore(SafeNode folder, SafeNode file)
    {
        _folder = folder;
        _file = file;
    }

    /// <summary>The log's file for a helper folder.</summary>
    public static string PathFor(string helperFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(helperFolder);
        return Path.Combine(helperFolder, FolderName, FileName);
    }

    /// <summary>
    /// Opens the log for writing, making the folder and file if they are not there. Null when the helper's folder is not one only
    /// administrators can change, when anything on the way is a link, or when anything cannot be opened or made. Never throws. Call it only
    /// in a process with administrator rights.
    /// </summary>
    /// <param name="helperFolder">The helper's own folder (a full path).</param>
    /// <param name="check">Why a folder or file may not be written to (null when it may); <see cref="AdminOnly.CheckChain"/> unless a test
    /// says otherwise.</param>
    /// <param name="create">False to open only a log that is already there: null when the folder or the file is not.</param>
    public static SupportLogStore? OpenForWrite(string helperFolder, Func<string, string?>? check = null, bool create = true)
    {
        check ??= AdminOnly.CheckChain;
        SafeNode? folder = null, file = null;
        try
        {
            if (string.IsNullOrEmpty(helperFolder) || !Path.IsPathFullyQualified(helperFolder) || check(helperFolder) is not null)
            {
                return null;
            }
            SafeFs.EnablePrivileges();
            using SafeNode root = SafeFs.OpenRoot(helperFolder, directory: true);
            folder = create
                ? OpenOrCreate(root, FolderName, directory: true, FolderSddl, SafeAccess.None)
                : SafeFs.OpenChild(root, FolderName, directory: true, SafeAccess.None);
            if (check(Path.Combine(helperFolder, FolderName)) is not null)
            {
                folder.Dispose();
                return null;
            }
            file = create
                ? OpenOrCreate(folder, FileName, directory: false, FileSddl, SafeAccess.ReadWrite)
                : SafeFs.OpenChild(folder, FileName, directory: false, SafeAccess.ReadWrite);
            if (check(PathFor(helperFolder)) is not null)
            {
                file.Dispose();
                folder.Dispose();
                return null;
            }
            return new SupportLogStore(folder, file);
        }
        catch (Exception)
        {
            file?.Dispose();
            folder?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// The log's bytes for a report, read with no administrator rights. Null when there is no log, when it is a link or cannot be read, or
    /// when it, its folder or anything above can be changed by others than administrators: a log anyone could have written is not read.
    /// Never throws.
    /// </summary>
    /// <param name="helperFolder">The helper's own folder (a full path).</param>
    /// <param name="check">As for <see cref="OpenForWrite"/>.</param>
    public static byte[]? ReadFrom(string helperFolder, Func<string, string?>? check = null)
    {
        check ??= AdminOnly.CheckChain;
        try
        {
            if (string.IsNullOrEmpty(helperFolder) || !Path.IsPathFullyQualified(helperFolder) || check(PathFor(helperFolder)) is not null)
            {
                return null;
            }
            using SafeNode root = SafeFs.OpenRoot(helperFolder, directory: true);
            using SafeNode folder = SafeFs.OpenChild(root, FolderName, directory: true);
            using SafeNode file = SafeFs.OpenChild(folder, FileName, directory: false, SafeAccess.Read);
            return SafeFs.ReadAll(file, MostBytes);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes the log, never through a link, and only when the helper's folder is one only administrators can change. Not being there is
    /// fine; the folder is left for the next log. Throws <see cref="IOException"/> (or <see cref="UnsafePathException"/>) when it cannot be
    /// deleted, for example while a helper has it open.
    /// </summary>
    /// <param name="helperFolder">The helper's own folder (a full path).</param>
    /// <param name="check">As for <see cref="OpenForWrite"/>.</param>
    public static void Delete(string helperFolder, Func<string, string?>? check = null)
    {
        check ??= AdminOnly.CheckChain;
        if (string.IsNullOrEmpty(helperFolder) || !Path.IsPathFullyQualified(helperFolder))
        {
            throw new ArgumentException("Not a full path.", nameof(helperFolder));
        }
        if (check(helperFolder) is { } reason) { throw new UnsafePathException($"Refusing {helperFolder}: {reason}"); }
        try
        {
            using SafeNode root = SafeFs.OpenRoot(helperFolder, directory: true);
            using SafeNode folder = SafeFs.OpenChild(root, FolderName, directory: true);
            SafeFs.DeleteChild(folder, FileName);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            // no log was kept
        }
    }

    /// <inheritdoc />
    public byte[]? Read()
    {
        try { return SafeFs.ReadAll(_file, MostBytes); }
        catch (IOException) { return null; }   // over the size the log ever keeps: it is started afresh
    }

    /// <inheritdoc />
    public void Write(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        SafeFs.ReplaceAll(_file, bytes);
    }

    /// <summary>
    /// Takes <c>support\support.lock</c>, held unshared while one line is added, so a second helper (one refused as busy, or an installer's
    /// removal) appends to what the running helper wrote instead of writing back an older copy. It uses <see cref="HelperLock.FileSddl"/>:
    /// other accounts cannot read it, change it or open it for data. One that holds it on purpose can keep a line out, and do what holding
    /// <c>helper.lock</c> can. After about a second it returns null and that line is not written. A kill frees it.
    /// </summary>
    /// <exception cref="IOException">It could not be created or opened for another reason; the log then stops for the run.</exception>
    public IDisposable? Guard() => TakeGuard(_folder);

    internal static IDisposable? TakeGuard(SafeNode folder)
    {
        for (int attempt = 0; attempt < GuardTries; attempt++)
        {
            try { return OpenOrCreate(folder, GuardName, directory: false, HelperLock.FileSddl, SafeAccess.ReadWrite, exclusive: true); }
            catch (IOException e) when (e is not UnsafePathException
                && e.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: SharingViolation
                    or FileExists or AlreadyExists })
            {
                Thread.Sleep(GuardWait);   // another writer is adding its line (or made the guard at this moment): a few milliseconds
            }
            catch (IOException e) when (e is not UnsafePathException
                && e.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: HelperLock.StillHeld })
            {
                return null;   // the open has waited its second already
            }
        }
        return null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _file.Dispose();
        _folder.Dispose();
    }

    /// <summary>
    /// The child if it is there (never a link); otherwise made, with its permissions set at creation. One made by another process between
    /// the look and the make (two helpers starting at once) is opened, and the caller checks it as one found. An unshared
    /// (<paramref name="exclusive"/>) open is left to the caller, which tries again: the other process holds it.
    /// </summary>
    internal static SafeNode OpenOrCreate(SafeNode parent, string name, bool directory, string? sddl,
        SafeAccess access, bool exclusive = false) =>
        OpenOrCreate(parent, name, directory, sddl, access, exclusive, beforeMake: null);

    /// <param name="beforeMake">A test's seam: runs after the child was not found and before it is made, where another process can make
    /// it.</param>
    internal static SafeNode OpenOrCreate(SafeNode parent, string name, bool directory, string? sddl, SafeAccess access,
        bool exclusive, Action? beforeMake)
    {
        try
        {
            return SafeFs.OpenChild(parent, name, directory, access, exclusive);
        }
        catch (Exception e) when (e is not UnsafePathException
            && e is IOException { InnerException: System.ComponentModel.Win32Exception { NativeErrorCode: ErrorFileNotFound
                or ErrorPathNotFound } })
        {
            beforeMake?.Invoke();
            try
            {
                return SafeFs.CreateChild(parent, name, directory, sddl is null ? null : SafeFs.FromSddl(sddl), exclusive);
            }
            catch (Exception made) when (!exclusive
                && made is not UnsafePathException
                && made is IOException { InnerException: System.ComponentModel.Win32Exception { NativeErrorCode: FileExists
                    or AlreadyExists } })
            {
                return SafeFs.OpenChild(parent, name, directory, access);   // made at the same moment by another process: found
            }
        }
    }
}
