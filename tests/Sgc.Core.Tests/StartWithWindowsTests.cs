// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace Sgc.Core.Tests;

/// <summary>Starting with Windows: a value in the person's own Run key, off until chosen, honouring Windows' Startup apps switch.
/// Tested in keys of their own, never the real ones.</summary>
public sealed class StartWithWindowsTests : IDisposable
{
    private readonly string _key = @"Software\ChappaaiTest-" + Guid.NewGuid().ToString("N")[..8];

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
    public void TurningItOffTakesWindowsOwnSwitchForItTooAndNoOtherApps()
    {
        // left behind, an off from before would outlive the app's removal, which finds the switch by the sign-in entry
        StartWithWindows s = Make();
        s.Set(on: true, @"C:\Apps\PuddleJumper.exe");
        WindowsSwitch(3);
        using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(Approved, writable: true)!)
        {
            approved.SetValue("Another", new byte[] { 3 }, RegistryValueKind.Binary);
        }
        s.Set(on: false, @"C:\Apps\PuddleJumper.exe");
        using RegistryKey after = Registry.CurrentUser.OpenSubKey(Approved)!;
        Assert.Equal(["Another"], after.GetValueNames());
    }

    [Fact]
    public void WindowsRunsTheProgramQuotedWithTheTrayArgument()
    {
        StartWithWindows s = Make();
        s.Set(on: true, @"C:\Program Files\Sample App\SampleApp.exe");
        using RegistryKey key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal("\"C:\\Program Files\\Sample App\\SampleApp.exe\" --tray", key.GetValue("PjTest"));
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

    // The removal by the installer: a key of the test's own stands for HKEY_USERS, one subkey per account, as Windows loads them.
    private const string Removed = @"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe";

    private string Users => _key + @"\Users";

    private void Account(string sid, string? value, object? data = null,
        RegistryValueKind kind = RegistryValueKind.String, byte? approvedFlag = null)
    {
        using RegistryKey run = Registry.CurrentUser.CreateSubKey(Users + @"\" + sid + @"\" + StartWithWindows.RunKeyPath);
        if (value is not null) { run.SetValue(value, data ?? StartWithWindows.CommandFor(Removed), kind); }
        // another app's value, even one naming the same program, is never touched
        run.SetValue("SomethingElse", StartWithWindows.CommandFor(Removed));
        if (approvedFlag is byte flag)
        {
            using RegistryKey approved = Registry.CurrentUser.CreateSubKey(Users + @"\" + sid + @"\" + StartWithWindows.ApprovedKeyPath);
            approved.SetValue(value ?? "PjTest", new byte[] { flag, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        }
    }

    private object? Read(string sid, string path, string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(Users + @"\" + sid + @"\" + path);
        return key?.GetValue(name);
    }

    private int Sweep(string exe = Removed)
    {
        using RegistryKey users = Registry.CurrentUser.OpenSubKey(Users, writable: true)!;
        return StartWithWindows.RemoveFromLoadedAccounts("PjTest", exe, users);
    }

    [Fact]
    public void RemovalClearsTheStartValueInEverySignedInAccount()
    {
        // the person removing it, who had also switched it off in Task Manager
        Account("S-1-5-21-1-2-3-1001", "PjTest", approvedFlag: 0x03);
        // another account, another spelling
        Account("S-1-5-21-1-2-3-1002", "PjTest", "\"c:\\program files\\puddlejumper\\CURRENT\\PuddleJumper.App.exe\" --tray");
        Account("S-1-12-1-11-22-33-44", "PjTest", "\"" + Removed + "\"", RegistryValueKind.ExpandString);   // a work account's kind of SID
        Assert.Equal(3, Sweep());
        foreach (string sid in new[] { "S-1-5-21-1-2-3-1001", "S-1-5-21-1-2-3-1002", "S-1-12-1-11-22-33-44" })
        {
            Assert.Null(Read(sid, StartWithWindows.RunKeyPath, "PjTest"));
            Assert.NotNull(Read(sid, StartWithWindows.RunKeyPath, "SomethingElse"));
        }
        Assert.Null(Read("S-1-5-21-1-2-3-1001", StartWithWindows.ApprovedKeyPath, "PjTest"));
    }

    [Fact]
    public void ARemovalWithAPersonsOwnRightsClearsTheirAccountOnly()
    {
        Account("S-1-5-21-1-2-3-1001", "PjTest", approvedFlag: 0x03);
        Account("S-1-5-21-1-2-3-1002", "PjTest");
        Account("S-1-5-21-1-2-3-1003", "PjTest", "\"D:\\tools\\PuddleJumper.App.exe\" --tray");
        List<string> log = [];
        using RegistryKey users = Registry.CurrentUser.OpenSubKey(Users, writable: true)!;
        foreach (string sid in new[] { "S-1-5-21-1-2-3-1001", "S-1-5-21-1-2-3-1003", "S-1-5-21-1-2-3-1004" })
        {
            StartWithWindows.RemoveFromAccount("PjTest", Removed, log.Add, users, sid);
        }
        Assert.Null(Read("S-1-5-21-1-2-3-1001", StartWithWindows.RunKeyPath, "PjTest"));
        Assert.Null(Read("S-1-5-21-1-2-3-1001", StartWithWindows.ApprovedKeyPath, "PjTest"));
        Assert.NotNull(Read("S-1-5-21-1-2-3-1001", StartWithWindows.RunKeyPath, "SomethingElse"));
        Assert.NotNull(Read("S-1-5-21-1-2-3-1002", StartWithWindows.RunKeyPath, "PjTest"));
        Assert.NotNull(Read("S-1-5-21-1-2-3-1003", StartWithWindows.RunKeyPath, "PjTest"));
        Assert.Equal(["start at sign-in: removed PjTest", "start at sign-in: no PjTest that starts " + Removed,
            "start at sign-in: no PjTest that starts " + Removed], log);
    }

    /// <summary>On this account's real keys, so with a name nobody has:
    /// Windows would tell the person of a new entry there.</summary>
    [Fact]
    public void ARemovalFromThisAccountLeavesItsOtherEntriesAloneAndNeverThrows()
    {
        static string[] Entries()
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(StartWithWindows.RunKeyPath);
            return run?.GetValueNames() ?? [];
        }

        string[] before = Entries();
        string name = "SgcTest-" + Guid.NewGuid().ToString("N");
        List<string> log = [];
        StartWithWindows.RemoveFromThisAccount(name, Removed, log.Add);
        StartWithWindows.RemoveFromThisAccount(name, "", log.Add);
        Assert.Equal($"start at sign-in: no {name} that starts {Removed}", log[0]);
        Assert.StartsWith($"start at sign-in: {name} not wholly removed (ArgumentException", log[1], StringComparison.Ordinal);
        Assert.Equal(2, log.Count);
        Assert.Equal(before, Entries());
    }

    /// <summary>A value Windows will not let go is said in the log, and nothing is thrown.</summary>
    [Fact]
    public void AnEntryThatCannotBeRemovedIsSaidInTheLog()
    {
        Account("S-1-5-21-1-2-3-1001", "PjTest");
        List<string> log = [];
        RegistryKey users = Registry.CurrentUser.OpenSubKey(Users, writable: true)!;
        users.Dispose();
        StartWithWindows.RemoveFromAccount("PjTest", Removed, log.Add, users, "S-1-5-21-1-2-3-1001");
        Assert.StartsWith("start at sign-in: PjTest not wholly removed (ObjectDisposedException",
            Assert.Single(log), StringComparison.Ordinal);
        Assert.NotNull(Read("S-1-5-21-1-2-3-1001", StartWithWindows.RunKeyPath, "PjTest"));
    }

    [Fact]
    public void AValueIsComparedFromItsTextAndNothingItNamesIsLookedAt()
    {
        // The value names the app by a short name. A look on disk would spell it in full, and find it is the app's; the text alone does
        // not, except by the short names of the app's own path.
        using TestFolder folder = new();
        _ = folder.MakeDirectory("a long folder name");
        string app = folder.MakeFile(Path.Join("a long folder name", "App.exe"));
        Host.MakeJunction(folder.Combine("link"), folder.Combine("a long folder name"));
        string viaLink = folder.Combine("link", "App.exe");
        Account("S-1-5-21-1-2-3-1001", "PjTest", $"\"{viaLink}\" --tray");
        Assert.Equal(0, Sweep(app));
        Account("S-1-5-21-1-2-3-1002", "PjTest", $"\"{Host.ShortPath(app)}\" --tray");
        Assert.Equal(1, Sweep(app));
        // This app's file is gone, so its own path has no short names to go by.
        // The value's folder is still there: only looking it up would match it.
        Account("S-1-5-21-1-2-3-1003", "PjTest", $"\"{Path.Combine(Path.GetDirectoryName(Host.ShortPath(app))!, "Gone.exe")}\" --tray");
        Assert.Equal(0, Sweep(Path.Combine(Path.GetDirectoryName(app)!, "Gone.exe")));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\PuddleJumper\\other\\PuddleJumper.App.exe\" --tray")]   // another copy's program
    [InlineData("\"C:\\Program Files\\PuddleJumper\\current\\PuddleJumper.App.exe.bak\" --tray")]
    [InlineData("C:\\Program Files\\PuddleJumper\\current\\PuddleJumper.App.exe --tray")]   // not as the app writes it
    [InlineData("\"C:\\Program Files\\PuddleJumper\\current\\PuddleJumper.App.exe\"x --tray")]
    [InlineData("\"PuddleJumper.App.exe\" --tray")]
    [InlineData("\"C:\\Program Files\\PuddleJumper\\current\\PuddleJumper.App.exe")]
    [InlineData("")]
    public void AValueThatDoesNotStartExactlyTheRemovedProgramIsLeftAlone(string command)
    {
        Account("S-1-5-21-1-2-3-1001", "PjTest", command, approvedFlag: 0x03);
        Assert.Equal(0, Sweep());
        Assert.Equal(command, Read("S-1-5-21-1-2-3-1001", StartWithWindows.RunKeyPath, "PjTest"));
        Assert.NotNull(Read("S-1-5-21-1-2-3-1001", StartWithWindows.ApprovedKeyPath, "PjTest"));
    }

    [Theory]
    [InlineData("string")]
    [InlineData("13-bytes")]
    [InlineData("11-bytes")]
    public void AValueBesideItUnderWindowsSwitchesNameIsTakenOnlyWhenItIsWhatWindowsWritesThere(string kind)
    {
        // The Run value goes (it starts the removed program); a value of the same name under StartupApproved\Run that is not Windows' own
        // switch (binary, 12 bytes) stays, so the system can be led to delete nothing there but that switch.
        Account("S-1-5-21-1-2-3-1001", "PjTest");
        using (RegistryKey approved = Registry.CurrentUser.CreateSubKey(Users + @"\S-1-5-21-1-2-3-1001\"
            + StartWithWindows.ApprovedKeyPath))
        {
            switch (kind)
            {
                case "string":
                    approved.SetValue("PjTest", "not a switch");
                    break;
                case "13-bytes":
                    approved.SetValue("PjTest", new byte[13], RegistryValueKind.Binary);
                    break;
                default:
                    approved.SetValue("PjTest", new byte[11], RegistryValueKind.Binary);
                    break;
            }
        }
        Assert.Equal(1, Sweep());
        Assert.Null(Read("S-1-5-21-1-2-3-1001", StartWithWindows.RunKeyPath, "PjTest"));
        Assert.NotNull(Read("S-1-5-21-1-2-3-1001", StartWithWindows.ApprovedKeyPath, "PjTest"));
    }

    [Fact]
    public void APathWithATrailingDotIsTheSameProgramToWindowsSoItsValueIsTakenToo()
    {
        // Windows drops a trailing dot from a file name when it opens it,
        // so "...PuddleJumper.App.exe." starts the removed program: it is taken.
        Account("S-1-5-21-1-2-3-1001", "PjTest", "\"" + Removed + ".\" --tray");
        Assert.Equal(1, Sweep());
        Assert.Null(Read("S-1-5-21-1-2-3-1001", StartWithWindows.RunKeyPath, "PjTest"));
    }

    [Fact]
    public void ValuesOfAnotherKindAccountsWithoutTheKeyAndAccountsFileTypesAreLeftAloneAndNothingThrows()
    {
        Account("S-1-5-21-1-2-3-1001", "PjTest",
            System.Text.Encoding.Unicode.GetBytes(StartWithWindows.CommandFor(Removed)), RegistryValueKind.Binary);
        Account("S-1-5-21-1-2-3-1002_Classes", "PjTest");   // an account's file types: not its own keys
        Account("S-1-5-21-1-2-3-1003", value: null);
        using (RegistryKey _ = Registry.CurrentUser.CreateSubKey(Users + @"\.DEFAULT")) { }
        Assert.Equal(0, Sweep());
        Assert.IsType<byte[]>(Read("S-1-5-21-1-2-3-1001", StartWithWindows.RunKeyPath, "PjTest"));
        Assert.NotNull(Read("S-1-5-21-1-2-3-1002_Classes", StartWithWindows.RunKeyPath, "PjTest"));
        Assert.Equal(0, Sweep(@"relative\PuddleJumper.App.exe"));   // a path that is not a full one names nothing
        Assert.Equal(0, Sweep(string.Empty));
    }
}
