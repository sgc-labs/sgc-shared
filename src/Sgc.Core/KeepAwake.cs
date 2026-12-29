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
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Sgc.Core;

/// <summary>What came of changing when the PC goes to sleep.</summary>
public enum KeepAwakeResult
{
    /// <summary>It is as it was asked to be.</summary>
    Done,

    /// <summary>An organisation sets the time, so nothing was changed.</summary>
    SetByOrganisation,

    /// <summary>Windows did not change it.</summary>
    Failed,
}

/// <summary>
/// Keeps the PC from going to sleep by itself while it is plugged in, and puts back the time it had. This is the setting of the power plan
/// itself, so it holds with the app closed. On battery, and for the screen, nothing changes. Every signed-in account may change a power
/// plan (Microsoft Learn, "Administrator Overrides"), so an app and its setup do this as the person, never as an administrator.
/// </summary>
/// <remarks>The time before is noted in the person's own registry, one value for each plan it was changed in.</remarks>
public sealed class KeepAwake
{
    private const uint Never = 0;

    private readonly string _notes;
    private readonly IPowerPlans _plans;
    private readonly RegistryKey _person;

    /// <summary>For the account this runs as.</summary>
    /// <param name="keyPath">A key of the app's own for the notes and nothing else, as in <c>Software\Maker\App\SleepBefore</c>. It is
    /// deleted once empty, and so are the app's and the maker's keys above it.</param>
    public KeepAwake(string keyPath) : this(keyPath, new WindowsPowerPlans(), Registry.CurrentUser) { }

    internal KeepAwake(string keyPath, IPowerPlans plans, RegistryKey person)
    {
        ArgumentNullException.ThrowIfNull(keyPath);
        string[] parts = keyPath.Split('\\');
        if (parts.Length != 4 || parts.Any(string.IsNullOrWhiteSpace) || !parts[0].Equals("Software", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The key must be an app's own, such as Software\\Maker\\App\\Notes.", nameof(keyPath));
        }
        (_notes, _plans, _person) = (keyPath, plans, person);
    }

    /// <summary>
    /// How long the PC waits before it goes to sleep while plugged in: zero when it never does, null when Windows does not say.
    /// </summary>
    public TimeSpan? SleepsAfter
    {
        get
        {
            try { return _plans.Read(_plans.Active()) is { } seconds ? TimeSpan.FromSeconds(seconds) : null; }
            catch (Win32Exception) { return null; }
        }
    }

    /// <summary>Whether it never does because of <see cref="Take"/>, so that <see cref="PutBack"/> has something to put back.</summary>
    public bool IsTaken
    {
        get
        {
            try
            {
                Guid plan = _plans.Active();
                using RegistryKey? notes = UnlinkedKeys.Open(_person, _notes);
                return notes?.GetValue(NameOf(plan)) is int and not 0 && _plans.Read(plan) == Never;
            }
            catch (Exception e) when (Refused(e)) { return false; }
        }
    }

    /// <summary>Whether an organisation sets the time, so that nothing here can change it.</summary>
    public bool IsSetByOrganisation => _plans.IsSetByOrganisation();

    /// <summary>Has the plan in use never put the PC to sleep while it is plugged in. The time it had is noted first.</summary>
    public KeepAwakeResult Take()
    {
        Guid plan;
        try
        {
            if (_plans.IsSetByOrganisation()) { return KeepAwakeResult.SetByOrganisation; }
            plan = _plans.Active();
            if (_plans.Read(plan) is not { } before) { return KeepAwakeResult.Failed; }
            if (before == Never) { return KeepAwakeResult.Done; }
            if (!Note(plan, before)) { return KeepAwakeResult.Failed; }
        }
        catch (Exception e) when (Refused(e)) { return KeepAwakeResult.Failed; }
        try
        {
            _plans.Write(plan, Never);
            _plans.Apply(plan);
            if (_plans.Read(plan) == Never) { return KeepAwakeResult.Done; }
        }
        catch (Exception e) when (Refused(e)) { /* said below */ }
        _ = PutBack(NameOf(plan));   // or a note would be left of a change that was not made
        return KeepAwakeResult.Failed;
    }

    // Through the key itself: a link above it would lead to where PutBack does not look.
    private bool Note(Guid plan, uint seconds)
    {
        RegistryKey? notes = UnlinkedKeys.Open(_person, _notes);
        if (notes is null)
        {
            _person.CreateSubKey(_notes).Dispose();
            notes = UnlinkedKeys.Open(_person, _notes);
        }
        using (notes)
        {
            if (notes is null) { return false; }
            notes.SetValue(NameOf(plan), unchecked((int)seconds), RegistryValueKind.DWord);
            notes.Flush();   // on the disk before the plan is changed, or a power cut could leave the change without its note
            return true;
        }
    }

    /// <summary>
    /// Puts each noted time back where the PC still never sleeps, and drops the note. Any other time was chosen since, so it stays. Which
    /// plan is in use never changes. A note whose time could not be put back is kept.
    /// </summary>
    public KeepAwakeResult PutBack() => PutBack(null);

    // Of one plan alone, or of all.
    private KeepAwakeResult PutBack(string? only)
    {
        try
        {
            using (RegistryKey? notes = UnlinkedKeys.Open(_person, _notes))
            {
                if (notes is null) { return KeepAwakeResult.Done; }
                if (_plans.IsSetByOrganisation()) { return KeepAwakeResult.SetByOrganisation; }
                bool all = true;
                foreach (string name in notes.GetValueNames())
                {
                    if (only is not null && !name.Equals(only, StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (PutOneBack(name, notes.GetValue(name))) { notes.DeleteValue(name, throwOnMissingValue: false); }
                    else { all = false; }
                }
                if (!all) { return KeepAwakeResult.Failed; }
            }
            string[] parts = _notes.Split('\\');
            for (int last = parts.Length; last > 1 && UnlinkedKeys.DeleteIfEmpty(_person, string.Join(@"\", parts.Take(last))); last--) { }
            return KeepAwakeResult.Done;
        }
        catch (Exception e) when (Refused(e)) { return KeepAwakeResult.Failed; }
    }

    // True when nothing is left to do for this note. What is no note of ours is dropped too: the key holds nothing else.
    private bool PutOneBack(string name, object? value)
    {
        if (!Guid.TryParseExact(name, "D", out Guid plan) || value is not int before || before == 0) { return true; }
        try
        {
            if (_plans.Read(plan) != Never) { return true; }   // chosen since, or the plan has gone
            _plans.Write(plan, unchecked((uint)before));
            _plans.Apply(plan);
            return true;
        }
        catch (Win32Exception) { return false; }
    }

    private static string NameOf(Guid plan) => plan.ToString("D");

    private static bool Refused(Exception e) =>
        e is Win32Exception or IOException or UnauthorizedAccessException or System.Security.SecurityException;
}

/// <summary>Windows' power plans, as far as <see cref="KeepAwake"/> needs them.</summary>
internal interface IPowerPlans
{
    /// <summary>The plan in use.</summary>
    /// <exception cref="Win32Exception">Windows does not say.</exception>
    Guid Active();

    /// <summary>Whether a policy sets when the PC goes to sleep while plugged in.</summary>
    bool IsSetByOrganisation();

    /// <summary>After how many seconds the PC goes to sleep while plugged in, 0 for never; null when there is no such plan.</summary>
    /// <exception cref="Win32Exception">Windows does not say.</exception>
    uint? Read(Guid plan);

    /// <summary>Changes that time in the plan. <see cref="Apply"/> has Windows go by it.</summary>
    /// <exception cref="Win32Exception">Windows did not change it.</exception>
    void Write(Guid plan, uint seconds);

    /// <summary>Has Windows go by the plan as it is now, when it is the one in use. Another is left alone.</summary>
    /// <exception cref="Win32Exception">Windows did not.</exception>
    void Apply(Guid plan);
}

/// <summary>The real ones (Microsoft Learn, "Power Management Functions").</summary>
internal sealed class WindowsPowerPlans : IPowerPlans
{
    private const int FileNotFound = 2, DisabledByPolicy = 1260;
    private const int PluggedIn = 0;   // ACCESS_AC_POWER_SETTING_INDEX

    // GUID_SLEEP_SUBGROUP, and the setting STANDBYIDLE in it ("Sleep idle timeout")
    private static readonly Guid Sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20"), SleepAfter = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

    public Guid Active()
    {
        Check(NativeMethods.PowerGetActiveScheme(IntPtr.Zero, out IntPtr plan));
        try { return Marshal.PtrToStructure<Guid>(plan); }
        finally { Marshal.FreeHGlobal(plan); }   // LocalFree, as Windows asks for
    }

    public bool IsSetByOrganisation() => NativeMethods.PowerSettingAccessCheck(PluggedIn, SleepAfter) == DisabledByPolicy;

    public uint? Read(Guid plan)
    {
        int error = NativeMethods.PowerReadACValueIndex(IntPtr.Zero, plan, Sleep, SleepAfter, out uint seconds);
        if (error == FileNotFound) { return null; }
        Check(error);
        return seconds;
    }

    public void Write(Guid plan, uint seconds) => Check(NativeMethods.PowerWriteACValueIndex(IntPtr.Zero, plan, Sleep, SleepAfter, seconds));

    public void Apply(Guid plan)
    {
        if (Active() == plan) { Check(NativeMethods.PowerSetActiveScheme(IntPtr.Zero, plan)); }
    }

    private static void Check(int error)
    {
        if (error != 0) { throw new Win32Exception(error); }
    }

    private static class NativeMethods
    {
        [DllImport("powrprof.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int PowerGetActiveScheme(IntPtr root, out IntPtr plan);

        [DllImport("powrprof.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int PowerSetActiveScheme(IntPtr root, in Guid plan);

        [DllImport("powrprof.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int PowerSettingAccessCheck(int access, in Guid setting);

        [DllImport("powrprof.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int PowerReadACValueIndex(IntPtr root, in Guid plan, in Guid group, in Guid setting, out uint value);

        [DllImport("powrprof.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int PowerWriteACValueIndex(IntPtr root, in Guid plan, in Guid group, in Guid setting, uint value);
    }
}
