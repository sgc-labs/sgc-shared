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
using System.Runtime.InteropServices;

namespace Sgc.Core;

public static partial class SafeFs
{
    /// <summary>A Windows call that <see cref="Faults"/> can make fail.</summary>
    internal enum NativeCall
    {
        /// <summary>NtCreateFile, on the root of a drive.</summary>
        OpenDrive,

        /// <summary>NtCreateFile, on one name in a folder: to open it or to make it.</summary>
        OpenName,

        /// <summary>GetFileInformationByHandle: whether it is a folder, a link or a file with other names.</summary>
        ReadKind,

        /// <summary>GetFinalPathNameByHandleW: where it really is.</summary>
        ReadPath,

        /// <summary>GetKernelObjectSecurity.</summary>
        ReadSecurity,

        /// <summary>OpenThread, for the limit on a wait.</summary>
        OpenThread,

        /// <summary>NtSetInformationFile, for a rename.</summary>
        Rename,

        /// <summary>GetFileInformationByHandleEx: the next names in a folder.</summary>
        List,

        /// <summary>SetKernelObjectSecurity.</summary>
        SetSecurity,

        /// <summary>SetFileInformationByHandle, for a POSIX delete.</summary>
        Delete,

        /// <summary>SetFileInformationByHandle, for the classic delete.</summary>
        DeleteClassic,
    }

    /// <summary>
    /// For tests only: on the thread that makes one, and until it is disposed, one Windows call fails with a chosen error or something happens just before a call, and each handle opened is kept so that
    /// a test can see it closed. Nothing in src makes one (a test holds it to that); without one every method here does nothing.
    /// </summary>
    internal sealed class Faults : IDisposable
    {
        [ThreadStatic]
        private static Faults? _here;

        private readonly int _at, _error;
        private readonly List<NativeCall> _calls = [];
        private readonly List<SafeHandle> _handles = [];

        /// <param name="at">Which call fails, counted from 0 over every call of <see cref="NativeCall"/>; -1 for none, to see the calls alone.</param>
        /// <param name="error">The Win32 error it fails with.</param>
        public Faults(int at = -1, int error = 0)
        {
            if (_here is not null) { throw new InvalidOperationException("This thread has one."); }
            (_at, _error) = (at, error);
            _here = this;
        }

        /// <summary>Run just before each call, as somebody else who is quick enough would.</summary>
        public Action<NativeCall>? Before { get; init; }

        /// <summary>Every call so far, the one that failed too.</summary>
        public IReadOnlyList<NativeCall> Calls => _calls;

        /// <summary>Every handle so far, also one that came with a failure and is not valid.</summary>
        public IReadOnlyList<SafeHandle> Handles => _handles;

        /// <summary>True when the call that is about to be made has to fail: it is then not made, and the thread's last error is the chosen one.</summary>
        public static bool Fails(NativeCall call)
        {
            if (_here is not { } here) { return false; }
            here.Before?.Invoke(call);
            here._calls.Add(call);
            if (here._calls.Count - 1 != here._at) { return false; }
            Marshal.SetLastPInvokeError(here._error);
            return true;
        }

        /// <summary>The chosen error as an NTSTATUS, for the calls that give one (NTSTATUS_FROM_WIN32 in ntstatus.h).</summary>
        public static int Status() => unchecked((int)0xC0070000) | Marshal.GetLastPInvokeError();

        /// <summary>Keeps a handle a call has just given.</summary>
        public static T Seen<T>(T handle)
            where T : SafeHandle
        {
            _here?._handles.Add(handle);
            return handle;
        }

        public void Dispose() => _here = null;
    }
}
