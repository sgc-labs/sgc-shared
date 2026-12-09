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
/// Where the helper's support log lives: <c>support\support.log</c> inside the helper's own folder (docs/elevated-helper.md, "Support log"). That is the
/// one place the helper already trusts, because it will not run unless the folder and every folder above it can be changed by administrators
/// and SYSTEM only (<see cref="AdminOnly.CheckChain"/>), so no path is made from the environment and nothing new has to be checked. Administrators
/// and SYSTEM may change the folder and the file; every account may read them, which is safe because the log is masked by construction
/// (<see cref="ISupportLog"/>), and is what lets the app make a report with no administrator approval. The folder and file are opened by handle and
/// a link anywhere is refused (<see cref="SafeFs"/>), and nothing is written unless the checks pass: with them failing there is no log.
/// </summary>
public sealed class SupportLogStore : ISupportStore
{
    /// <summary>The folder's name, inside the helper's folder.</summary>
    public const string FolderName = "support";

    /// <summary>The file's name, inside <see cref="FolderName"/>.</summary>
    public const string FileName = "support.log";

    // Administrators and SYSTEM full control, every account (Users) read only, nothing inherited, owned by Administrators; set when the thing is made.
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
    /// Opens the log for writing, making the folder and file if they are not there. Null (and nothing made or changed beyond what a failed attempt
    /// leaves) when the helper's folder is not one only administrators can change, when anything on the way is a link, or when anything cannot be
    /// opened or made. Never throws. Call it only in a process with administrator rights.
    /// </summary>
    /// <param name="helperFolder">The helper's own folder (a full path).</param>
    /// <param name="check">Why a folder or file may not be written to (null when it may); <see cref="AdminOnly.CheckChain"/> unless a test says otherwise.</param>
    /// <param name="create">False to open only a log that is already there (a removal by the installer, issue sgc-labs/Chappaai#222, makes nothing): null when the folder or the file is not.</param>
    public static SupportLogStore? OpenForWrite(string helperFolder, Func<string, string?>? check = null, bool create = true)
    {
        check ??= AdminOnly.CheckChain;
        SafeNode? folder = null, file = null;
        try
        {
            if (string.IsNullOrEmpty(helperFolder) || !Path.IsPathFullyQualified(helperFolder) || check(helperFolder) is not null) { return null; }
            SafeFs.EnablePrivileges();
            using SafeNode root = SafeFs.OpenRoot(helperFolder, directory: true);
            folder = create ? OpenOrCreate(root, FolderName, directory: true, FolderSddl, SafeAccess.None) : SafeFs.OpenChild(root, FolderName, directory: true, SafeAccess.None);
            if (check(Path.Combine(helperFolder, FolderName)) is not null) { folder.Dispose(); return null; }
            file = create ? OpenOrCreate(folder, FileName, directory: false, FileSddl, SafeAccess.ReadWrite) : SafeFs.OpenChild(folder, FileName, directory: false, SafeAccess.ReadWrite);
            if (check(PathFor(helperFolder)) is not null) { file.Dispose(); folder.Dispose(); return null; }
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
    /// The log's bytes for a report, read with no administrator rights: null when there is no log, when it, its folder or anything above is not
    /// one only administrators can change (a log anyone could have written is not read), when it is a link, or when it cannot be read. Never throws.
    /// </summary>
    /// <param name="helperFolder">The helper's own folder (a full path).</param>
    /// <param name="check">As for <see cref="OpenForWrite"/>.</param>
    public static byte[]? ReadFrom(string helperFolder, Func<string, string?>? check = null)
    {
        check ??= AdminOnly.CheckChain;
        try
        {
            if (string.IsNullOrEmpty(helperFolder) || !Path.IsPathFullyQualified(helperFolder) || check(PathFor(helperFolder)) is not null) { return null; }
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
    /// Deletes the log (issue sgc-labs/Chappaai#202), through the folder's handle and never by a link: a link where the folder or the file should be is refused, and
    /// nothing is deleted when the helper's folder is not one only administrators can change. Not being there is fine; the folder is left for the next
    /// log. Throws <see cref="IOException"/> (or <see cref="UnsafePathException"/>) when it cannot be deleted, for example while a helper has it open.
    /// </summary>
    /// <param name="helperFolder">The helper's own folder (a full path).</param>
    /// <param name="check">As for <see cref="OpenForWrite"/>.</param>
    public static void Delete(string helperFolder, Func<string, string?>? check = null)
    {
        check ??= AdminOnly.CheckChain;
        if (string.IsNullOrEmpty(helperFolder) || !Path.IsPathFullyQualified(helperFolder)) { throw new ArgumentException("Not a full path.", nameof(helperFolder)); }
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
    /// The guard: <c>support\support.lock</c>, opened with no sharing for as long as one line is added (sgc-shared#19), so a second helper (one refused
    /// as busy, or an installer's removal) adds its line to what the running helper wrote instead of writing back the copy it read earlier. It has the
    /// lock file's permissions (<see cref="HelperLock.FileSddl"/>): every other account may read its permissions only, never open it for data, so no
    /// account can hold it to keep the helper's lines out. Tried for about a second; null (that line is not written) when another writer has it all that
    /// time. A kill frees it.
    /// </summary>
    /// <exception cref="IOException">It could not be made or opened for another reason (then the log stops for the run).</exception>
    public IDisposable? Guard()
    {
        for (int attempt = 0; attempt < GuardTries; attempt++)
        {
            try { return OpenOrCreate(_folder, GuardName, directory: false, HelperLock.FileSddl, SafeAccess.ReadWrite, exclusive: true); }
            catch (IOException e) when (e is not UnsafePathException && e.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: SharingViolation or FileExists or AlreadyExists })
            {
                Thread.Sleep(GuardWait);   // another writer is adding its line (or made the guard at this moment): a few milliseconds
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

    /// <summary>The child if it is there (never a link); otherwise made, with its permissions set at creation.</summary>
    internal static SafeNode OpenOrCreate(SafeNode parent, string name, bool directory, string? sddl, SafeAccess access, bool exclusive = false)
    {
        try
        {
            return SafeFs.OpenChild(parent, name, directory, access, exclusive);
        }
        catch (Exception e) when (e is not UnsafePathException && e is IOException { InnerException: System.ComponentModel.Win32Exception { NativeErrorCode: ErrorFileNotFound or ErrorPathNotFound } })
        {
            return SafeFs.CreateChild(parent, name, directory, sddl is null ? null : SafeFs.FromSddl(sddl), exclusive);
        }
    }
}
