// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sgc.Core.Tests;

/// <summary>A removal that runs as the system meets registry links a person put in their own part of the registry: what they lead to is
/// never changed. Real links, in this account's own registry.</summary>
public sealed class UnlinkedKeysTests : IDisposable
{
    private const string App = @"Software\Maker\App", One = @"S-1-5-21-1-2-3-1001\", Two = @"S-1-5-21-1-2-3-1002\";
    private const string Program = @"C:\Program Files\Fake\current\Fake.App.exe";
    private readonly string _root = @"Software\SgcLinkTest-" + Guid.NewGuid().ToString("N")[..8];
    private readonly RegistryKey _users;
    private readonly List<string> _links = [];

    public UnlinkedKeysTests() => _users = Registry.CurrentUser.CreateSubKey(_root, writable: true);

    public void Dispose()
    {
        foreach (string link in _links) { DeleteLink(link); }   // first, and as links: a delete of the tree would go through them
        _users.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
    }

    private void Put(string path, string name, object value)
    {
        using RegistryKey key = _users.CreateSubKey(path, writable: true);
        key.SetValue(name, value);
    }

    private object? Value(string path, string name)
    {
        using RegistryKey? key = _users.OpenSubKey(path);
        return key?.GetValue(name);
    }

    [Fact]
    public void TheLinkTheseTestsMakeIsOneThatWindowsFollows()
    {
        Put(Two + App, "Start", 1);
        Link(One + App, Two + App);
        Assert.Equal(1, Value(One + App, "Start"));
    }

    /// <summary>The app's own key, or any key above it, may be the link.</summary>
    [Theory]
    [InlineData("App", App)]
    [InlineData("Maker", @"Software\Maker")]
    [InlineData("Software", "Software")]
    public void NoValueGoesFromWhereALinkLeads(string which, string linked)
    {
        Assert.EndsWith(which, linked, StringComparison.Ordinal);
        string elsewhere = Two + @"Elsewhere\" + linked;
        Put(Two + @"Elsewhere\" + App, "Start", 1);
        Link(One + linked, elsewhere);
        Assert.Equal(1, Value(One + App, "Start"));   // an ordinary open does get there
        Assert.Equal(0, new PersonalValues(App, "Start").RemoveFromLoadedAccounts(_users));
        Assert.Equal(1, Value(Two + @"Elsewhere\" + App, "Start"));
    }

    [Fact]
    public void ALinkRightBelowTheStartIsNotFollowedEither()
    {
        Put(Two + App, "Start", 1);
        Link(One + App, Two + App);
        using RegistryKey maker = _users.OpenSubKey(One + @"Software\Maker", writable: true)!;
        using RegistryKey? link = UnlinkedKeys.Open(maker, "App");
        Assert.Null(link?.GetValue("Start"));
    }

    [Fact]
    public void AnEmptyKeyWhereALinkLeadsStays()
    {
        _users.CreateSubKey(Two + "Empty").Dispose();
        Link(One + App, Two + "Empty");
        Assert.False(UnlinkedKeys.DeleteIfEmpty(_users, One + App + @"\Below"));
        _ = new PersonalValues(App, "Start").RemoveFromLoadedAccounts(_users);
        using RegistryKey? empty = _users.OpenSubKey(Two + "Empty");
        Assert.NotNull(empty);
        _users.CreateSubKey(Two + @"Elsewhere\App").Dispose();
        Link(@"S-1-5-21-1-2-3-1003\Software\Maker", Two + "Elsewhere");
        Assert.False(UnlinkedKeys.DeleteIfEmpty(_users, @"S-1-5-21-1-2-3-1003\" + App));   // nor one below a link
        using RegistryKey? below = _users.OpenSubKey(Two + @"Elsewhere\App");
        Assert.NotNull(below);
    }

    /// <summary>Windows takes a name in any case, and a longer one than the first answer has room for.</summary>
    [Fact]
    public void AKeyIsFoundInAnyCaseAndHoweverLongItsNameIs()
    {
        string deep = App + @"\" + string.Join('\\', Enumerable.Repeat(new string('k', 200), 4));
        Put(One + deep, "Start", 1);
        using RegistryKey? key = UnlinkedKeys.Open(_users, (One + deep).ToUpperInvariant());
        Assert.Equal(1, key?.GetValue("Start"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheStartEntryWhereALinkLeadsStays(bool run)
    {
        string command = StartWithWindows.CommandFor(Program);
        Put(Two + StartWithWindows.RunKeyPath, "Fake", "\"C:\\Other\\Other.exe\"");   // that account's own is another program's
        Put(@"Elsewhere\Run", "Fake", command);
        Put(@"Elsewhere\Approved", "Fake", new byte[12]);
        if (run) { Link(One + StartWithWindows.RunKeyPath, @"Elsewhere\Run"); }
        else
        {
            Put(One + StartWithWindows.RunKeyPath, "Fake", command);
            Link(One + StartWithWindows.ApprovedKeyPath, @"Elsewhere\Approved");
        }
        Assert.Equal(run ? 0 : 1, StartWithWindows.RemoveFromLoadedAccounts("Fake", Program, _users));
        Assert.Equal(command, Value(@"Elsewhere\Run", "Fake"));
        Assert.NotNull(Value(@"Elsewhere\Approved", "Fake"));
    }

    /// <summary>Below Windows' own HKEY_USERS, as the removal does it.
    /// The key has a name of this test's own, so no other account has it.</summary>
    [Fact]
    public void AnAccountsOwnPartIsReachedFromAllUsers()
    {
        string maker = _root[(_root.IndexOf('\\') + 1)..];
        Put("App", "Start", 1);
        Assert.Equal(1, new PersonalValues($@"Software\{maker}\App", "Start").RemoveFromLoadedAccounts(Registry.Users));
        using RegistryKey? app = _users.OpenSubKey("App");
        Assert.Null(app);
    }

    [Fact]
    public void AKeyThatIsNotThereIsNullAndOneWithAnythingInItStays()
    {
        Assert.Null(UnlinkedKeys.Open(_users, One + App));
        Assert.False(UnlinkedKeys.DeleteIfEmpty(_users, One + App));
        Put(One + App, "Start", 1);
        Assert.False(UnlinkedKeys.DeleteIfEmpty(_users, One + App));
        Assert.False(UnlinkedKeys.DeleteIfEmpty(_users, One + @"Software\Maker"));   // a key in it
        using (RegistryKey key = UnlinkedKeys.Open(_users, One + App)!) { key.DeleteValue("Start"); }
        Assert.True(UnlinkedKeys.DeleteIfEmpty(_users, One + App));
        Assert.Null(UnlinkedKeys.Open(_users, One + App));
    }

    // ---- real links

    private const uint CreateLinkOption = 0x2, OpenLinkOption = 0x8, CreateLinkAccess = 0x20, SetValueAccess = 0x2, DeleteAccess = 0x10000;
    private const uint LinkType = 6;   // REG_LINK

    /// <summary>Makes <paramref name="path"/> a link to <paramref name="target"/>, both below this test's own key.</summary>
    private void Link(string path, string target)
    {
        int above = path.LastIndexOf('\\');
        _users.CreateSubKey(path[..above]).Dispose();
        string full = _root + @"\" + path;
        int error = NativeMethods.RegCreateKeyExW(Registry.CurrentUser.Handle, full, 0, null, CreateLinkOption,
            CreateLinkAccess | SetValueAccess, IntPtr.Zero, out SafeRegistryHandle link, out _);
        using (link)
        {
            Assert.Equal(0, error);
            _links.Add(full);
            // no zero at its end, as Windows wants it
            byte[] to = Encoding.Unicode.GetBytes($@"\REGISTRY\USER\{WindowsIdentity.GetCurrent().User!.Value}\{_root}\{target}");
            Assert.Equal(0, NativeMethods.RegSetValueExW(link, "SymbolicLinkValue", 0, LinkType, to, to.Length));
        }
    }

    [Theory]
    [InlineData(@"Software\Maker\App")]
    [InlineData(@"Software\Maker\App\SleepBefore")]   // Windows lets no value be set on the link itself
    public void ANoteOfTheSleepTimeNeverGoesBehindALink(string link)
    {
        _users.CreateSubKey(@"Elsewhere\SleepBefore").Dispose();
        Link(link, "Elsewhere");
        Guid plan = Guid.NewGuid();
        KeepAwakeTests.Plans plans = new() { InUse = plan, Times = { [plan] = 1800 } };
        KeepAwake awake = new(@"Software\Maker\App\SleepBefore", plans, _users);
        Assert.Equal(KeepAwakeResult.Failed, awake.Take());
        Assert.Equal((1800u, 0), (plans.Times[plan], plans.Written));
        using RegistryKey elsewhere = _users.OpenSubKey("Elsewhere")!, below = elsewhere.OpenSubKey("SleepBefore")!;
        Assert.Equal((0, 0), (elsewhere.ValueCount, below.ValueCount));
    }

    private static void DeleteLink(string full)
    {
        if (NativeMethods.RegOpenKeyExW(Registry.CurrentUser.Handle, full, OpenLinkOption, DeleteAccess, out SafeRegistryHandle link) == 0)
        {
            _ = NativeMethods.NtDeleteKey(link);
        }
        link.Dispose();
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegCreateKeyExW(SafeRegistryHandle key, string subKey, int reserved, string? type, uint options,
            uint access, IntPtr security, out SafeRegistryHandle result, out uint disposition);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegSetValueExW(SafeRegistryHandle key, string name, int reserved, uint type, byte[] data, int size);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegOpenKeyExW(SafeRegistryHandle key, string subKey, uint options, uint access,
            out SafeRegistryHandle result);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int NtDeleteKey(SafeRegistryHandle key);
    }
}
