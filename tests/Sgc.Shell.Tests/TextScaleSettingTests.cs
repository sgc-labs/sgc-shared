// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Controls;
using Microsoft.Win32;

namespace Sgc.Shell.Tests;

/// <summary>
/// Windows' Settings &gt; Accessibility &gt; Text size (issue sgc-labs/PuddleJumper#27): the setting is read the way Windows keeps it (never written), held to what
/// Windows offers, and an element's text and boxes follow it, at once, while the app runs. Every app's windows follow it too; each app's tests check that.
/// </summary>
[Collection("TextScale")]
public sealed class TextScaleSettingTests
{
    /// <summary>A key of the tests' own under the current user, gone when the test ends. Never Windows' real Accessibility key.</summary>
    private sealed class Scratch : IDisposable
    {
        internal string Path { get; } = @"Software\SGCLabsTests\TextScale-" + Guid.NewGuid().ToString("N");

        internal void Set(object value, RegistryValueKind kind = RegistryValueKind.DWord)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(Path);
            key.SetValue(TextScale.ValueName, value, kind);
        }

        internal void Create() => Registry.CurrentUser.CreateSubKey(Path).Dispose();

        public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);
    }

    // ---- reading the setting ----

    [Theory]
    [InlineData(100, 100)]
    [InlineData(125, 125)]
    [InlineData(150, 150)]
    [InlineData(225, 225)]
    [InlineData(99, 100)]
    [InlineData(0, 100)]
    [InlineData(-40, 100)]
    [InlineData(226, 225)]
    [InlineData(1000, 225)]
    public void TheSettingIsHeldToWhatWindowsOffers(int stored, int expected) => Assert.Equal(expected, TextScale.Parse(stored));

    [Fact]
    public void NothingOrTextInTheRegistryMeansTheTextAsDesigned()
    {
        Assert.Equal(100, TextScale.Parse(null));
        Assert.Equal(100, TextScale.Parse("150"));
        Assert.Equal(100, TextScale.Parse(1.5));
    }

    [Fact]
    public void TheSettingIsReadFromWhereWindowsKeepsIt()
    {
        Assert.Equal(@"Software\Microsoft\Accessibility", TextScale.KeyPath);
        Assert.Equal("TextScaleFactor", TextScale.ValueName);
        using Scratch scratch = new();
        Assert.Equal(100, TextScale.ReadSetting(scratch.Path));   // no key at all: Windows never made one because the person never changed it
        scratch.Create();
        Assert.Equal(100, TextScale.ReadSetting(scratch.Path));   // a key but no value
        scratch.Set(175);
        Assert.Equal(175, TextScale.ReadSetting(scratch.Path));
        scratch.Set(400);
        Assert.Equal(225, TextScale.ReadSetting(scratch.Path));
        scratch.Set("150", RegistryValueKind.String);
        Assert.Equal(100, TextScale.ReadSetting(scratch.Path));
    }

    [Fact]
    public void ReadingTheRealSettingChangesNothingAndNeverFails()
    {
        // read only: the same value before and after, and in range, whatever this PC has
        object? before = Registry.CurrentUser.OpenSubKey(TextScale.KeyPath)?.GetValue(TextScale.ValueName);
        int percent = TextScale.ReadSetting();
        object? after = Registry.CurrentUser.OpenSubKey(TextScale.KeyPath)?.GetValue(TextScale.ValueName);
        Assert.InRange(percent, TextScale.MinPercent, TextScale.MaxPercent);
        Assert.Equal(before, after);
    }

    [Fact]
    public void AWindowGrowsByHalfOfWhatTheTextDoes()
    {
        Assert.Equal(1.0, TextScale.GrowthFor(1.0));
        Assert.Equal(1.25, TextScale.GrowthFor(1.5));
        Assert.Equal(1.625, TextScale.GrowthFor(2.25));
        Assert.Equal(1.0, TextScale.GrowthFor(0.5));    // never smaller than designed
        Assert.Equal(1.625, TextScale.GrowthFor(9));    // nor bigger than Windows' largest
    }

    // ---- elements follow it ----

    [Fact]
    public void TextIsTheDesignedSizeTimesTheSettingAndFollowsItWhileTheAppRuns() => Sta.Run(() =>
    {
        TextBlock text = new() { Text = "x" };
        TextScale.SetFontSize(text, 12);
        Assert.Equal(12, text.FontSize);
        using (TextScale.Force(150))
        {
            Assert.Equal(18, text.FontSize);
        }
        Assert.Equal(12, text.FontSize);   // back at once when the setting goes back
        using (TextScale.Force(225))
        {
            Assert.Equal(27, text.FontSize);
            TextBlock lines = new() { Text = "x" };
            TextScale.SetLineHeight(lines, 22);
            TextBox box = new();
            TextScale.SetWidth(box, 64);
            Assert.Equal(49.5, lines.LineHeight);
            Assert.Equal(144, box.Width);
        }
    });

    [Fact]
    public void AnElementThatStopsFollowingKeepsAPlainSize() => Sta.Run(() =>
    {
        TextBlock text = new() { Text = "x" };
        TextScale.SetFontSize(text, 12);
        TextScale.SetFontSize(text, 0);
        using (TextScale.Force(200)) { Assert.NotEqual(24, text.FontSize); }
    });

    // ---- hearing Windows ----

    [Fact]
    public void TheWatcherHearsTheKeyBeingChangedAndBeingMadeLater()
    {
        using Scratch scratch = new();
        int heard = 0;
        using TextScale.Watcher watcher = new(scratch.Path, () => Interlocked.Increment(ref heard), TimeSpan.FromMilliseconds(100));
        // the key is not there yet (Windows makes it when the person first changes anything in Accessibility): the watcher looks again and again
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref heard) >= 2, 3000), "it did not look again for a key that is not there");
        scratch.Set(150);   // the key appears with the value in it
        Assert.True(WaitFor(() => TextScale.ReadSetting(scratch.Path) == 150 && Volatile.Read(ref heard) >= 3), "it did not notice the key");
        int before = Volatile.Read(ref heard);
        scratch.Set(200);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref heard) > before, 3000), "it did not hear the value change");
    }

    [Fact]
    public void ADisposedWatcherHearsNothingMoreAndItsThreadEnds()
    {
        using Scratch scratch = new();
        scratch.Create();
        int heard = 0;
        TextScale.Watcher watcher = new(scratch.Path, () => Interlocked.Increment(ref heard), TimeSpan.FromMilliseconds(50));
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref heard) >= 1, 3000));
        watcher.Dispose();
        int after = Volatile.Read(ref heard);
        scratch.Set(125);
        Thread.Sleep(300);
        Assert.Equal(after, Volatile.Read(ref heard));
    }

    private static bool WaitFor(Func<bool> done) => SpinWait.SpinUntil(done, 3000);
}
