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
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core;

public static partial class SafeFs
{
    /// <summary>How often a file or folder held with an oplock is tried again, and the milliseconds between: one second in all.</summary>
    internal const int HeldTries = 20, HeldWait = 50;

    /// <summary>ERROR_OPLOCK_BREAK_IN_PROGRESS, the error of every call here given up after that second.</summary>
    internal const int StillHeld = 742;

    private static SafeFileHandle NtOpenRelative(SafeNode parent, string name, uint access, uint disposition, uint options,
        byte[]? descriptor, string verb, uint share = ShareAll, string? at = null, bool holdOnly = false)
    {
        RequirePlainName(name);
        return NtOpen(NativeCall.OpenName, Live(parent), name, access, disposition, options, descriptor, verb, share, at ?? name,
            holdOnly: holdOnly);
    }

    private static SafeFileHandle NtOpen(NativeCall call, SafeFileHandle? parent, string name, uint access, uint disposition, uint options,
        byte[]? descriptor, string verb, uint share, string what, int tries = HeldTries, bool holdOnly = false)
    {
        bool added = false;
        IntPtr nameBuffer = Marshal.StringToHGlobalUni(name);
        IntPtr unicodeString = IntPtr.Zero;
        GCHandle pin = default;
        try
        {
            parent?.DangerousAddRef(ref added);
            NativeMethods.UnicodeString text = new()
            {
                Length = (ushort)(name.Length * 2),
                MaximumLength = (ushort)((name.Length * 2) + 2),
                Buffer = nameBuffer
            };
            unicodeString = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.UnicodeString>());
            Marshal.StructureToPtr(text, unicodeString, false);
            NativeMethods.ObjectAttributes attributes = new()
            {
                Length = Marshal.SizeOf<NativeMethods.ObjectAttributes>(),
                Root = parent?.DangerousGetHandle() ?? IntPtr.Zero,
                Name = unicodeString,
                Attributes = ObjCaseInsensitive,
            };
            if (descriptor is not null)
            {
                pin = GCHandle.Alloc(descriptor, GCHandleType.Pinned);
                attributes.SecurityDescriptor = pin.AddrOfPinnedObject();
            }
            // The holder of an oplock can make an open wait for as long as it likes. This option gives an answer at once (Microsoft Learn,
            // NtCreateFile), so no one can keep an elevated process waiting here.
            int status;
            SafeFileHandle handle;
            for (int left = tries; ; left--)
            {
                if (Faults.Fails(call)) { (status, handle) = (Faults.Status(), new SafeFileHandle()); }
                else
                {
                    status = NativeMethods.NtCreateFile(out handle, access, ref attributes, out _, IntPtr.Zero, 0, share, disposition,
                        options | OptionCompleteIfOplocked, IntPtr.Zero, 0);
                }
                _ = Faults.Seen(handle);
                if (IsOpenAnyway(status, access, holdOnly)) { status = 0; }
                if (status != OplockBreakInProgress || left == 0) { break; }
                handle.Dispose();
                Thread.Sleep(HeldWait);
            }
            if (status != 0)
            {
                int error = NativeMethods.RtlNtStatusToDosError(status);
                handle.Dispose();
                throw new IOException($"Cannot {verb} {what} (error {error}).", new Win32Exception(error));
            }
            return handle;
        }
        finally
        {
            Marshal.FreeHGlobal(nameBuffer);
            if (unicodeString != IntPtr.Zero) { Marshal.FreeHGlobal(unicodeString); }
            if (pin.IsAllocated) { pin.Free(); }
            if (added) { parent!.DangerousRelease(); }
        }
    }

    /// <summary>
    /// Whether an open that met an oplock can be used at once. Windows answers with a success code. Reading, writing, deleting and renaming
    /// through the handle can wait for the holder (Microsoft Learn, "Breaking Oplocks"); looking at properties, holding and closing do not.
    /// </summary>
    internal static bool IsOpenAnyway(int status, uint access, bool holdOnly) =>
        status == OplockBreakInProgress && (holdOnly || (access & ~Meta) == 0);

    /// <summary>
    /// Makes one call that deletes, renames or sets permissions. Such a call waits for the holder of an oplock, though the open before it
    /// did not. After about a second it is ended (Microsoft Learn, CancelSynchronousIo) and the error is <see cref="StillHeld"/>.
    /// </summary>
    /// <param name="call">One Windows call and nothing else, because ending it ends whatever this thread waits for. It gives 0 or the Win32
    /// error.</param>
    /// <param name="givesStatus">It gives an NTSTATUS instead, made a Win32 error once the call can no longer be ended.</param>
    private static int WithoutWaiting(Func<int> call, bool givesStatus = false)
    {
        const uint ThreadTerminate = 0x0001;   // the right CancelSynchronousIo asks for; the thread is not ended
        using SafeWaitHandle thread = Faults.Fails(NativeCall.OpenThread) ? new SafeWaitHandle(IntPtr.Zero, ownsHandle: false)
            : Faults.Seen(NativeMethods.OpenThread(ThreadTerminate, false, NativeMethods.GetCurrentThreadId()));
        if (thread.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            throw new IOException($"Cannot open the thread (error {error}).", new Win32Exception(error));
        }
        Lock gate = new();
        bool over = false, ended = false;
        // Repeated, because the first may come just before the call starts to wait. Never after it: the next call on this thread is not
        // this one's.
        using Timer timer = new(_ =>
        {
            lock (gate)
            {
                if (over) { return; }
                ended = true;
                _ = NativeMethods.CancelSynchronousIo(thread);
            }
        }, null, HeldTries * HeldWait, HeldWait);
        int result;
        try
        {
            result = call();
        }
        finally
        {
            lock (gate) { over = true; }
        }
        if (givesStatus) { result = ErrorOf(result); }
        return ended && result == OperationAborted ? StillHeld : result;
    }

    /// <summary>The Win32 error for an NTSTATUS, 0 for success (NT_SUCCESS in ntdef.h: any status that is not negative).</summary>
    internal static int ErrorOf(int status) => status >= 0 ? 0 : NativeMethods.RtlNtStatusToDosError(status);
}
