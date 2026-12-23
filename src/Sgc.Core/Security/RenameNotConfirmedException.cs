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
/// A file was renamed, but what is at its new name now could not be looked at or is another file. Every other failure of a rename means that it did not happen.
/// It never looks like a file that is missing or in use, so nobody tries the rename again.
/// </summary>
public class RenameNotConfirmedException : IOException
{
    /// <summary>Creates the exception with no message.</summary>
    public RenameNotConfirmedException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public RenameNotConfirmedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the failure that caused it.</summary>
    public RenameNotConfirmedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
