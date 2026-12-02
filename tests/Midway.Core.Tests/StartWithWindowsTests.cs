// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace Midway.Core.Tests;

/// <summary>Starting with Windows (issue #170): a value in the person's own Run key, off until chosen, honouring Windows' Startup apps switch. Tested in keys of their own, never the real ones.</summary>
public sealed class StartWithWindowsTests : IDisposable
{
    private readonly string _key = @"Software\MidwayTest-" + Guid.NewGuid().ToString("N")[..8];

    private string Approved => _key + @"\Approved";

    private StartWithWindows Make() => new("PjTest", _key, Approved);

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);

    private void WindowsSwitch(byte first)
    {
        using RegistryKey approved = Registry.CurrentUser.CreateSubKey(Approved);
        approved.SetValue("PjTest", new byte[] { first, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
    }

    [Fact]
    public void ItIsOffUntilTheyChooseItAndThenOnAndOffAgain()
    {
        StartWithWindows s = Make();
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
        StartWithWindows s = Make();
        s.Set(on: true, @"C:\Program Files\Puddle Jumper\PuddleJumper.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal("\"C:\\Program Files\\Puddle Jumper\\PuddleJumper.exe\" --tray", key.GetValue("PjTest"));
        Assert.Equal(RegistryValueKind.String, key.GetValueKind("PjTest"));
    }

    [Fact]
    public void RefreshingPointsAnOnSwitchAtTheProgramNowRunningAndLeavesAnOffOneOff()
    {
        StartWithWindows s = Make();
        s.Refresh(@"C:\New\PuddleJumper.exe", "PuddleJumper.exe");
        Assert.False(s.IsOn());
        s.Set(on: true, @"C:\Old\PuddleJumper.exe");
        s.Refresh(@"C:\New\PuddleJumper.exe", "PuddleJumper.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal(StartWithWindows.CommandFor(@"C:\New\PuddleJumper.exe"), key.GetValue("PjTest"));
    }

    [Fact]
    public void RefreshingLeavesTheValueAloneWhenThePersonRunsItThroughAnotherHost()
    {
        StartWithWindows s = Make();
        s.Set(on: true, @"C:\Apps\PuddleJumper.exe");
        s.Refresh(@"C:\Program Files\dotnet\dotnet.exe", "PuddleJumper.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal(StartWithWindows.CommandFor(@"C:\Apps\PuddleJumper.exe"), key.GetValue("PjTest"));
    }

    [Fact]
    public void ItWillNotTouchAnotherAppsValue()
    {
        using (RegistryKey other = Registry.CurrentUser.CreateSubKey(_key)) { other.SetValue("Other", "x"); }
        StartWithWindows s = Make();
        s.Set(on: true, @"C:\a.exe");
        s.Set(on: false, @"C:\a.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal("x", key.GetValue("Other"));
    }

    [Theory]
    [InlineData(0x03, false)]   // switched off in Task Manager or Settings
    [InlineData(0x02, true)]    // switched on there
    [InlineData(0x06, true)]
    public void WindowsOwnStartupSwitchDecidesWhetherItIsOn(byte flag, bool on)
    {
        StartWithWindows s = Make();
        s.Set(on: true, @"C:\a.exe");
        WindowsSwitch((byte)flag);
        Assert.Equal(on, s.IsOn());
    }

    [Fact]
    public void TurningItOnAgainClearsWindowsOffSwitchSoItReallyStarts()
    {
        StartWithWindows s = Make();
        s.Set(on: true, @"C:\a.exe");
        WindowsSwitch(0x03);
        Assert.False(s.IsOn());
        s.Set(on: true, @"C:\a.exe");
        Assert.True(s.IsOn());
        using RegistryKey approved = Registry.CurrentUser.OpenSubKey(Approved)!;
        Assert.Null(approved.GetValue("PjTest"));
    }

    [Fact]
    public void ABadPathChangesNothing()
    {
        StartWithWindows s = Make();
        Assert.Throws<ArgumentException>(() => s.Set(on: true, string.Empty));
        Assert.False(s.IsOn());
    }
}
