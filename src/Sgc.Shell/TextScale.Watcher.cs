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
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Shell;

public static partial class TextScale
{
    /// <summary>Hears Windows change the setting: its registry key, and its general "settings changed" message.</summary>
    internal sealed class Watcher : IDisposable
    {
        private const uint NotifyLastSet = 0x4;
        private const uint NotifyName = 0x1;

        private static Watcher? s_instance;

        private readonly string _keyPath;
        private readonly Action _changed;
        private readonly TimeSpan _retry;
        private readonly ManualResetEvent _stop = new(false);
        private readonly Thread _thread;

        /// <summary>
        /// Watches <paramref name="keyPath"/> under the current user; the key may not exist until the person first changes an Accessibility
        /// setting, and is then looked for about every <paramref name="retry"/>. <paramref name="changed"/> runs on a worker thread.
        /// </summary>
        internal Watcher(string keyPath, Action changed, TimeSpan retry)
        {
            (_keyPath, _changed, _retry) = (keyPath, changed, retry);
            _thread = new Thread(Run) { IsBackground = true, Name = "Text size watcher" };
            _thread.Start();
        }

        internal static void Start()
        {
            lock (s_lock)
            {
                if (s_instance is not null) { return; }
                s_instance = new Watcher(KeyPath, Refresh, TimeSpan.FromSeconds(5));
                SystemEvents.UserPreferenceChanged += (_, _) => Refresh();
            }
        }

        /// <summary>Stops watching and waits for the worker to end.</summary>
        public void Dispose()
        {
            _ = _stop.Set();
            _ = _thread.Join(TimeSpan.FromSeconds(5));
            _stop.Dispose();
        }

        private void Run()
        {
            using ManualResetEvent changed = new(false);
            while (!_stop.WaitOne(0))
            {
                try
                {
                    using RegistryKey? key = Registry.CurrentUser.OpenSubKey(_keyPath);
                    if (key is null)
                    {
                        _changed();   // not there yet: look at the setting anyway, then try the key again
                        if (_stop.WaitOne(_retry)) { return; }
                        continue;
                    }
                    _ = changed.Reset();
                    if (NativeMethods.RegNotifyChangeKeyValue(key.Handle, false, NotifyLastSet | NotifyName,
                        changed.SafeWaitHandle, true) != 0)
                    {
                        if (_stop.WaitOne(_retry)) { return; }
                        continue;
                    }
                    _changed();   // after the request is in, so a change between the last look and now is not missed
                    if (WaitHandle.WaitAny([changed, _stop]) == 1) { return; }
                    _changed();
                }
                catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException or ObjectDisposedException)
                {
                    if (_stop.WaitOne(_retry)) { return; }
                }
            }
        }

        private static class NativeMethods
        {
            [DllImport("advapi32.dll", ExactSpelling = true)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            internal static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
                uint filter, SafeWaitHandle eventHandle, [MarshalAs(UnmanagedType.Bool)] bool asynchronous);
        }
    }
}
