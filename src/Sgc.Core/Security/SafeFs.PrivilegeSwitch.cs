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

public static partial class SafeFs
{
    /// <summary>The rule for the three privileges, apart from Windows so a test can follow it: held off while any scope is open.</summary>
    /// <param name="set">Switches them on (true) or off.</param>
    internal sealed class PrivilegeSwitch(Action<bool> set)
    {
        private readonly object _lock = new();
        private bool _wanted;
        private int _held;

        public void On()
        {
            lock (_lock)
            {
                if (_held == 0) { set(true); }
                _wanted = true;
            }
        }

        public IDisposable Off()
        {
            lock (_lock)
            {
                if (!_wanted) { return new Scope(null); }
                if (_held == 0) { set(false); }
                _held++;
                return new Scope(this);
            }
        }

        private void Release()
        {
            lock (_lock)
            {
                if (--_held == 0) { set(true); }
            }
        }

        private sealed class Scope(PrivilegeSwitch? owner) : IDisposable
        {
            private PrivilegeSwitch? _owner = owner;

            public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release();
        }
    }
}
