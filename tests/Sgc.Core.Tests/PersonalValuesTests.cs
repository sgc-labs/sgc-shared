// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace Sgc.Core.Tests;

/// <summary>What a removed app's own values in the signed-in accounts come to. Every key is below a fresh one of the test's own.</summary>
public sealed class PersonalValuesTests : IDisposable
{
    private const string Maker = @"Software\Maker", App = Maker + @"\App";
    private const string One = @"S-1-5-21-1-2-3-1001\", Two = @"S-1-5-21-1-2-3-1002\";

    private readonly string _root = @"Software\ChappaaiTest-" + Guid.NewGuid().ToString("N")[..8];
    private readonly RegistryKey _users;

    public PersonalValuesTests() => _users = Registry.CurrentUser.CreateSubKey(_root, writable: true);

    public void Dispose()
    {
        _users.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
    }

    private static PersonalValues Values() => new(App, "Start", "Check");

    private void Put(string path, string name, object value)
    {
        using RegistryKey key = _users.CreateSubKey(path, writable: true);
        key.SetValue(name, value);
    }

    private bool Has(string path)
    {
        using RegistryKey? key = _users.OpenSubKey(path);
        return key is not null;
    }

    private object? Value(string path, string name)
    {
        using RegistryKey? key = _users.OpenSubKey(path);
        return key?.GetValue(name);
    }

    [Fact]
    public void TheValuesGoFromEveryAccountAndSoDoTheKeysLeftEmpty()
    {
        Put(One + App, "Start", 0);
        Put(One + App, "Check", 0);
        Put(Two + App, "Start", 1);
        Assert.Equal(2, Values().RemoveFromLoadedAccounts(_users));
        foreach (string account in new[] { One, Two })
        {
            Assert.False(Has(account + Maker));
            Assert.True(Has(account + "Software"));
        }
        Assert.Equal(0, Values().RemoveFromLoadedAccounts(_users));
    }

    [Fact]
    public void WhatIsNotTheAppsStays()
    {
        Put(One + App, "Start", 0);
        Put(One + App, "Other", "kept");
        Put(Two + App, "Start", 0);
        Put(Two + Maker + @"\Another", "Start", 0);
        Assert.Equal(2, Values().RemoveFromLoadedAccounts(_users));
        Assert.Null(Value(One + App, "Start"));
        Assert.Equal("kept", Value(One + App, "Other"));
        Assert.False(Has(Two + App));
        Assert.Equal(0, Value(Two + Maker + @"\Another", "Start"));   // another app's value of the same name
    }

    [Fact]
    public void AnAccountsFileTypesAndAnAccountWithNoneAreLeftAlone()
    {
        Put(@"S-1-5-21-1-2-3-1001_Classes\" + App, "Start", 0);
        Put(Two + "Software", "Start", 0);
        Assert.Equal(0, Values().RemoveFromLoadedAccounts(_users));
        Assert.Equal(0, Value(@"S-1-5-21-1-2-3-1001_Classes\" + App, "Start"));
        Assert.Equal(0, Value(Two + "Software", "Start"));
    }

    [Theory]
    [InlineData("Software")]
    [InlineData(@"Software\Maker")]
    [InlineData(@"Software\\App")]
    [InlineData(@"System\Maker\App")]
    public void AKeyThatIsNotAnAppsOwnIsRefused(string path) => Assert.Throws<ArgumentException>(() => new PersonalValues(path, "Start"));

    [Fact]
    public void AValueNeedsAName()
    {
        Assert.Throws<ArgumentException>(() => new PersonalValues(App));
        Assert.Throws<ArgumentException>(() => new PersonalValues(App, "Start", " "));   // an empty name is the key's default value
    }
}
