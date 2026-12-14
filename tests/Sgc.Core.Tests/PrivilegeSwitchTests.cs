// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

public sealed class PrivilegeSwitchTests
{
    private readonly List<bool> _set = [];

    private SafeFs.PrivilegeSwitch Switch() => new(_set.Add);

    [Fact]
    public void OverlappingScopesKeepThePrivilegesOffUntilTheLastCloses()
    {
        SafeFs.PrivilegeSwitch privileges = Switch();
        privileges.On();
        IDisposable first = privileges.Off();
        IDisposable second = privileges.Off();
        first.Dispose();
        Assert.Equal([true, false], _set);
        first.Dispose();   // closing one twice never counts for the other
        Assert.Equal([true, false], _set);
        second.Dispose();
        Assert.Equal([true, false, true], _set);
    }

    [Fact]
    public void AskingForThemWhileAScopeIsOpenDoesNotSwitchThemOnEarly()
    {
        SafeFs.PrivilegeSwitch privileges = Switch();
        privileges.On();
        using (privileges.Off())
        {
            privileges.On();
            Assert.Equal([true, false], _set);
        }
        Assert.Equal([true, false, true], _set);
    }

    [Fact]
    public void ScopesDoNothingWhenTheyWereNeverSwitchedOn()
    {
        SafeFs.PrivilegeSwitch privileges = Switch();
        privileges.Off().Dispose();
        Assert.Empty(_set);
    }
}
