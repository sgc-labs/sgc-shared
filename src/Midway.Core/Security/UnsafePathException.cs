// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Core;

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
