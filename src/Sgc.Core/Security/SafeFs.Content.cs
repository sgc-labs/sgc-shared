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
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

public static partial class SafeFs
{
    /// <summary>A file's whole content; opened with <see cref="SafeAccess.Read"/> or <see cref="SafeAccess.ReadWrite"/>.</summary>
    /// <exception cref="IOException">The file is over <paramref name="maxBytes"/>.</exception>
    public static byte[] ReadAll(SafeNode file, int maxBytes)
    {
        SafeFileHandle handle = LiveFile(file);
        long length = RandomAccess.GetLength(handle);
        if (length > maxBytes) { throw new IOException($"File over {maxBytes} bytes; refused."); }
        byte[] bytes = new byte[length];
        int got = 0;
        while (got < bytes.Length)
        {
            int read = RandomAccess.Read(handle, bytes.AsSpan(got), got);
            if (read <= 0) { break; }
            got += read;
        }
        return got == bytes.Length ? bytes : bytes[..got];
    }

    /// <summary>
    /// The first <paramref name="count"/> bytes of a file, fewer when it is shorter; opened with <see cref="SafeAccess.Read"/> or
    /// <see cref="SafeAccess.ReadWrite"/>.
    /// </summary>
    public static byte[] ReadHead(SafeNode file, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        SafeFileHandle handle = LiveFile(file);
        byte[] bytes = new byte[(int)Math.Min(count, RandomAccess.GetLength(handle))];
        int got = 0;
        while (got < bytes.Length)
        {
            int read = RandomAccess.Read(handle, bytes.AsSpan(got), got);
            if (read <= 0) { break; }
            got += read;
        }
        return got == bytes.Length ? bytes : bytes[..got];
    }

    /// <summary>
    /// Replaces a file's whole content through its handle and flushes it to disk; it must have been opened with
    /// <see cref="SafeAccess.ReadWrite"/>.
    /// </summary>
    public static void ReplaceAll(SafeNode file, ReadOnlySpan<byte> data)
    {
        // Overwrite, then cut to length: a kill, power loss or full disk in between leaves the new start, not an empty or short file.
        SafeFileHandle handle = LiveFile(file);
        RandomAccess.Write(handle, data, 0);
        RandomAccess.SetLength(handle, data.Length);
        RandomAccess.FlushToDisk(handle);
    }
}
