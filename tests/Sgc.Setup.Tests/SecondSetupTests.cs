// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace Sgc.Setup.Tests;

/// <summary>When a removal starts the setup once more as the person, from which file, and what the two say to each other.</summary>
public sealed class SecondSetupTests
{
    private static readonly RemovalRun Wanted =
        new() { EntryGoes = true, Job = SetupJob.Remove, WithQuestions = true, Administrator = true };

    private const string Cache = @"C:\ProgramData\Package Cache", File = Cache + @"\{0F1}\setup.exe";

    [Fact]
    public void OnlyARemovalWithQuestionsAndAnAdministratorsRightsStartsASecondSetup()
    {
        Assert.True(SecondSetup.IsWanted(Wanted));
        Assert.False(SecondSetup.IsWanted(Wanted with { EntryGoes = false }));
        Assert.False(SecondSetup.IsWanted(Wanted with { Job = SetupJob.Update }));
        Assert.False(SecondSetup.IsWanted(Wanted with { WithQuestions = false }));
        Assert.False(SecondSetup.IsWanted(Wanted with { ForAnUpdate = true }));
        Assert.False(SecondSetup.IsWanted(Wanted with { Administrator = false }));
        Assert.False(SecondSetup.IsWanted(Wanted with { System = true }));
        Assert.False(SecondSetup.IsWanted(Wanted with { OtherVersion = true }));
    }

    [Theory]
    [InlineData(File, File, true)]
    [InlineData(File, @"c:\programdata\package cache\{0f1}\SETUP.exe", true)]
    [InlineData(File, @"C:\Elsewhere\setup.exe", false)]
    [InlineData(@"C:\Elsewhere\setup.exe", @"C:\Elsewhere\setup.exe", false)]
    [InlineData(Cache + @"\setup.exe", Cache + @"\setup.exe", false)]
    [InlineData(Cache + @"\{0F1}\more\setup.exe", Cache + @"\{0F1}\more\setup.exe", false)]
    [InlineData(Cache + @"\{0F1}\..\..\x\setup.exe", Cache + @"\{0F1}\..\..\x\setup.exe", false)]
    [InlineData(@"\\server\Package Cache\{0F1}\setup.exe", @"\\server\Package Cache\{0F1}\setup.exe", false)]
    [InlineData(null, File, false)]
    [InlineData(File, "", false)]
    public void OnlyTheFileWindowsKeepsAndThisRunIsFromIsStarted(string? registered, string startedFrom, bool taken) =>
        Assert.Equal(taken, SecondSetup.KeptFile(registered, startedFrom, Cache) is not null);

    [Theory]
    [InlineData("/afterremoval", true)]
    [InlineData("\"/AfterRemoval\" /log x", true)]
    [InlineData("/afterremovals", false)]
    [InlineData("/uninstall", false)]
    [InlineData(null, false)]
    public void TheSecondSetupIsKnownByItsSwitch(string? line, bool second) => Assert.Equal(second, SecondSetup.IsSecond(line));

    [Fact]
    public void AWaitEndsWhenItComesTrueOrWhenItsTimeIsUp()
    {
        TimeSpan now = TimeSpan.Zero;
        void Pause() => now += TimeSpan.FromSeconds(1);
        Assert.True(SecondSetup.Until(() => now.TotalSeconds >= 3, TimeSpan.FromSeconds(10), () => now, Pause));
        Assert.Equal(3, now.TotalSeconds);
        Assert.False(SecondSetup.Until(() => false, TimeSpan.FromSeconds(10), () => now, Pause));
        Assert.Equal(13, now.TotalSeconds);
    }

    [Fact]
    public void ASignIsSeenOnlyWhileItIsHeldAndOnlyForItsOwnApp()
    {
        SetupSigns ours = new("test-" + Guid.NewGuid()), others = new("test-" + Guid.NewGuid());
        using (ours.Give(SetupSign.Up))
        {
            Assert.True(ours.Sees(SetupSign.Up));
            Assert.False(ours.Sees(SetupSign.OnScreen));
            Assert.False(others.Sees(SetupSign.Up));
        }
        Assert.False(ours.Sees(SetupSign.Up));
    }

    [Fact]
    public void KeepIsTheAnswerOfEnterAndEscapeAndDeleteHasAButtonOfItsOwn()
    {
        SetupAfterwards words = new()
        {
            Question = SetupPage.Plain("Delete?", "They are here."),
            Deleted = SetupPage.Plain("Gone"),
            SomeLeft = SetupPage.Plain("Some left", "Look there."),
            NotAsked = "They stay.",
        };
        SetupScreen ask = SetupScreens.AskAfterwards(words);
        Assert.Equal((SetupButton.Keep, SetupButton.Delete, SetupButton.None), (ask.Primary, ask.Secondary, ask.Danger));
        Assert.Equal(("Keep", "Delete"), (ask.Label(ask.Primary, SampleSetup.Words), ask.Label(ask.Secondary, SampleSetup.Words)));
        SetupScreen gone = SetupScreens.Afterwards(words, someLeft: false), left = SetupScreens.Afterwards(words, someLeft: true);
        Assert.Equal(("Gone", SetupButton.Close, SetupButton.None), (gone.Page.Headline, gone.Primary, gone.Secondary));
        Assert.Equal(("Some left", SetupButton.Close, SetupButton.TryAgain), (left.Page.Headline, left.Primary, left.Secondary));
    }
}
