// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace Midway.Core.Tests;

/// <summary>Starting with Windows (issue #170): a value in the person's own Run key, off until chosen. Tested in a key of its own, never the real Run key.</summary>
public sealed class StartWithWindowsTests : IDisposable
{
    private readonly string _key = @"Software\MidwayTest-" + Guid.NewGuid().ToString("N")[..8];

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);

    [Fact]
    public void ItIsOffUntilTheyChooseItAndThenOnAndOffAgain()
    {
        StartWithWindows s = new("PjTest", _key);
        Assert.False(s.IsOn());
        s.Set(on: true, @"C:\Apps\PuddleJumper.exe");
        Assert.True(s.IsOn());
        s.Set(on: false, @"C:\Apps\PuddleJumper.exe");
        Assert.False(s.IsOn());
        s.Set(on: false, @"C:\Apps\PuddleJumper.exe");   // off again: nothing to take away, not a failure
        Assert.False(s.IsOn());
    }

    [Fact]
    public void WindowsRunsTheProgramQuotedWithTheTrayArgument()
    {
        StartWithWindows s = new("PjTest", _key);
        s.Set(on: true, @"C:\Program Files\Puddle Jumper\PuddleJumper.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal("\"C:\\Program Files\\Puddle Jumper\\PuddleJumper.exe\" --tray", key.GetValue("PjTest"));
        Assert.Equal(RegistryValueKind.String, key.GetValueKind("PjTest"));
    }

    [Fact]
    public void RefreshingPointsAnOnSwitchAtTheProgramNowRunningAndLeavesAnOffOneOff()
    {
        StartWithWindows s = new("PjTest", _key);
        s.Refresh(@"C:\New\PuddleJumper.exe");
        Assert.False(s.IsOn());
        s.Set(on: true, @"C:\Old\PuddleJumper.exe");
        s.Refresh(@"C:\New\PuddleJumper.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal(StartWithWindows.CommandFor(@"C:\New\PuddleJumper.exe"), key.GetValue("PjTest"));
    }

    [Fact]
    public void ItWillNotTouchAnotherAppsValue()
    {
        using (RegistryKey other = Registry.CurrentUser.CreateSubKey(_key)) { other.SetValue("Other", "x"); }
        StartWithWindows s = new("PjTest", _key);
        s.Set(on: true, @"C:\a.exe");
        s.Set(on: false, @"C:\a.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal("x", key.GetValue("Other"));
    }
}
