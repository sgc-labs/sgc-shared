// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using Microsoft.Win32;

namespace Sgc.Core.Tests;

public sealed class KeepAwakeTests : IDisposable
{
    private const string Notes = @"Software\Maker\App\SleepBefore";
    private static readonly Guid Balanced = Guid.NewGuid(), Saver = Guid.NewGuid();

    private readonly string _root = @"Software\ChappaaiTest-" + Guid.NewGuid().ToString("N")[..8];
    private readonly RegistryKey _person;
    private readonly Plans _plans = new() { InUse = Balanced, Times = { [Balanced] = 1800, [Saver] = 900 } };

    public KeepAwakeTests() => _person = Registry.CurrentUser.CreateSubKey(_root, writable: true);

    public void Dispose()
    {
        _person.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
    }

    private KeepAwake Awake() => new(Notes, _plans, _person);

    private bool HasNotes()
    {
        using RegistryKey? key = _person.OpenSubKey("Software");
        return key is not null && key.SubKeyCount > 0;
    }

    [Fact]
    public void ItNeverSleepsAndThenHasItsOwnTimeAgain()
    {
        Assert.Equal((TimeSpan.FromMinutes(30), false), (Awake().SleepsAfter, Awake().IsTaken));
        Assert.Equal(KeepAwakeResult.Done, Awake().Take());
        Assert.Equal((TimeSpan.Zero, true), (Awake().SleepsAfter, Awake().IsTaken));
        Assert.Equal(KeepAwakeResult.Done, Awake().Take());   // again is no fault, and keeps the first note
        Assert.Equal(KeepAwakeResult.Done, Awake().PutBack());
        Assert.Equal((TimeSpan.FromMinutes(30), false), (Awake().SleepsAfter, Awake().IsTaken));
        Assert.Equal((900u, 2), (_plans.Times[Saver], _plans.Applied));
        Assert.False(HasNotes());
    }

    [Fact]
    public void ATimeChosenSinceStays()
    {
        _ = Awake().Take();
        _plans.Times[Balanced] = 3600;
        Assert.False(Awake().IsTaken);
        Assert.Equal(KeepAwakeResult.Done, Awake().PutBack());
        Assert.Equal(3600u, _plans.Times[Balanced]);
        Assert.False(HasNotes());
        _plans.Times[Balanced] = 0;   // and what was noted once is not put back later
        _ = Awake().PutBack();
        Assert.Equal(0u, _plans.Times[Balanced]);
    }

    [Fact]
    public void TakenAgainAfterAnotherTimeWasChosenTheNewerOneComesBack()
    {
        _ = Awake().Take();
        _plans.Times[Balanced] = 3600;
        _ = Awake().Take();
        _ = Awake().PutBack();
        Assert.Equal(3600u, _plans.Times[Balanced]);
    }

    [Fact]
    public void APcThatNeverSleptIsLeftAlone()
    {
        _plans.Times[Balanced] = 0;
        Assert.Equal(KeepAwakeResult.Done, Awake().Take());
        Assert.False(Awake().IsTaken);
        Assert.False(HasNotes());
        Assert.Equal((KeepAwakeResult.Done, 0u, 0), (Awake().PutBack(), _plans.Times[Balanced], _plans.Written));
    }

    [Fact]
    public void EachPlanGetsItsOwnTimeBackAndTheOneInUseStaysInUse()
    {
        _ = Awake().Take();
        _plans.InUse = Saver;
        Assert.False(Awake().IsTaken);
        _ = Awake().Take();
        Assert.Equal(KeepAwakeResult.Done, Awake().PutBack());
        Assert.Equal((1800u, 900u, Saver), (_plans.Times[Balanced], _plans.Times[Saver], _plans.InUse));
        Assert.False(HasNotes());
    }

    [Fact]
    public void ThePlanOfANoteMayBeGone()
    {
        _ = Awake().Take();
        _plans.InUse = Saver;
        _ = _plans.Times.Remove(Balanced);
        Assert.Equal(KeepAwakeResult.Done, Awake().PutBack());
        Assert.False(HasNotes());
    }

    [Fact]
    public void WhatAnOrganisationSetsIsLeftAlone()
    {
        Assert.False(Awake().IsSetByOrganisation);
        _plans.Organisation = true;
        Assert.True(Awake().IsSetByOrganisation);
        Assert.Equal(KeepAwakeResult.SetByOrganisation, Awake().Take());
        Assert.False(HasNotes());
        _plans.Organisation = false;
        _ = Awake().Take();
        _plans.Organisation = true;
        Assert.Equal((KeepAwakeResult.SetByOrganisation, 1), (Awake().PutBack(), _plans.Written));
        Assert.True(HasNotes());   // for when it no longer does
    }

    [Fact]
    public void WhenWindowsDoesNotChangeItNothingIsNoted()
    {
        _plans.WriteFails = true;
        Assert.Equal(KeepAwakeResult.Failed, Awake().Take());
        Assert.False(HasNotes());
        Assert.Equal(1800u, _plans.Times[Balanced]);
    }

    [Fact]
    public void WhenTheChangeDoesNotTakeEffectTheTimeIsPutBack()
    {
        _plans.ApplyFails = 1;
        Assert.Equal(KeepAwakeResult.Failed, Awake().Take());
        Assert.False(HasNotes());
        Assert.Equal(1800u, _plans.Times[Balanced]);
    }

    [Fact]
    public void AChangeThatFailsLeavesTheOtherPlansAsTheyAre()
    {
        _ = Awake().Take();
        _plans.InUse = Saver;
        _plans.ApplyFails = 1;
        Assert.Equal(KeepAwakeResult.Failed, Awake().Take());
        Assert.Equal((0u, 900u), (_plans.Times[Balanced], _plans.Times[Saver]));
        _plans.InUse = Balanced;
        Assert.True(Awake().IsTaken);
    }

    [Fact]
    public void ANoteIsKeptWhileItsTimeCannotBePutBack()
    {
        _ = Awake().Take();
        _plans.WriteFails = true;
        Assert.Equal(KeepAwakeResult.Failed, Awake().PutBack());
        _plans.WriteFails = false;
        Assert.Equal(KeepAwakeResult.Done, Awake().PutBack());
        Assert.Equal(1800u, _plans.Times[Balanced]);
    }

    [Fact]
    public void WhatIsNoNoteOfItsOwnChangesNothing()
    {
        using (RegistryKey notes = _person.CreateSubKey(Notes))
        {
            notes.SetValue("not a plan", 5);
            notes.SetValue(Balanced.ToString("D"), "text");
            notes.SetValue(Saver.ToString("D"), 0);
        }
        _plans.Times[Balanced] = _plans.Times[Saver] = 0;
        Assert.Equal((KeepAwakeResult.Done, 0), (Awake().PutBack(), _plans.Written));
        Assert.False(HasNotes());
    }

    [Fact]
    public void WhatElseTheAppAndTheMakerKeepStays()
    {
        _ = Awake().Take();
        using (RegistryKey app = _person.CreateSubKey(@"Software\Maker\App")) { app.SetValue("Other", 1); }
        _ = Awake().PutBack();
        using RegistryKey? left = _person.OpenSubKey(@"Software\Maker\App");
        Assert.Equal((1, 0), (left?.GetValue("Other"), left?.SubKeyCount));
    }

    [Theory]
    [InlineData(@"Software\Maker\App")]
    [InlineData(@"Software\Maker\App\Notes\More")]
    [InlineData(@"Control Panel\Maker\App\Notes")]
    [InlineData(@"Software\\App\Notes")]
    public void OnlyAKeyOfTheAppsOwnIsTaken(string path) => Assert.Throws<ArgumentException>(() => new KeepAwake(path));

    [Fact]
    public void WindowsSaysWhichPlanIsInUseAndWhenItSleeps()   // looked at only
    {
        WindowsPowerPlans windows = new();
        _ = Assert.NotNull(windows.Read(windows.Active()));
        Assert.Null(windows.Read(Guid.NewGuid()));
        _ = windows.IsSetByOrganisation();
    }

    internal sealed class Plans : IPowerPlans
    {
        public Guid InUse { get; set; }

        public Dictionary<Guid, uint> Times { get; } = [];

        public bool Organisation { get; set; }

        public bool WriteFails { get; set; }

        public int ApplyFails { get; set; }

        public int Written { get; private set; }

        public int Applied { get; private set; }

        public Guid Active() => InUse;

        public bool IsSetByOrganisation() => Organisation;

        public uint? Read(Guid plan) => Times.TryGetValue(plan, out uint seconds) ? seconds : null;

        public void Write(Guid plan, uint seconds)
        {
            if (WriteFails) { throw new Win32Exception(5); }
            Written++;
            Times[plan] = seconds;
        }

        public void Apply(Guid plan)
        {
            if (ApplyFails-- > 0) { throw new Win32Exception(5); }
            if (plan == InUse) { Applied++; }
        }
    }
}
