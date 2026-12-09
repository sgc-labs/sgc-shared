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
/// A path was refused rather than used: a link (junction or symbolic link) is in it or above it,
/// a file has other names, a folder was found where a file was wanted (or the other way round),
/// or the path is not on a local drive. Other failures (no such folder, access denied) are plain
/// <see cref="IOException"/>s.
/// </summary>
public class UnsafePathException : IOException
{
    /// <summary>Creates the exception with no message.</summary>
    public UnsafePathException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public UnsafePathException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the failure that caused it.</summary>
    public UnsafePathException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
