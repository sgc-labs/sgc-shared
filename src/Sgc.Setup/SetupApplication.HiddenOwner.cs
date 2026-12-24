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
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.Shell;
using Sgc.Shell.Design;
using WixToolset.BootstrapperApplicationApi;

namespace Sgc.Setup;

public sealed partial class SetupApplication
{
    /// <summary>
    /// A hidden window of Windows' own STATIC class, for Burn to apply under when the setup window is not there. A background thread
    /// answers its messages for as long as the program runs (Microsoft Learn, "Using Messages and Message Queues").
    /// </summary>
    private static class HiddenOwner
    {
        private static readonly object s_gate = new();
        private static IntPtr s_handle;

        internal static IntPtr Get()
        {
            lock (s_gate)
            {
                if (s_handle != IntPtr.Zero && NativeMethods.IsWindow(s_handle)) { return s_handle; }
                TaskCompletionSource<IntPtr> made = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Thread thread = new(() =>
                {
                    IntPtr window = NativeMethods.CreateWindowExW(0, "STATIC", string.Empty, NativeMethods.WsPopup, 0, 0, 0, 0, IntPtr.Zero,
                        IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    _ = made.TrySetResult(window);
                    if (window == IntPtr.Zero) { return; }
                    while (NativeMethods.GetMessageW(out NativeMethods.Msg message, IntPtr.Zero, 0, 0) > 0)
                    {
                        _ = NativeMethods.TranslateMessage(ref message);
                        _ = NativeMethods.DispatchMessageW(ref message);
                    }
                }) { IsBackground = true, Name = "Setup's hidden owner window" };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                s_handle = made.Task.Wait(TimeSpan.FromSeconds(10)) ? made.Task.Result : IntPtr.Zero;
                return s_handle;
            }
        }
    }
}
