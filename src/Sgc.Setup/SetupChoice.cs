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
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;
using Sgc.Core;

namespace Sgc.Setup;

/// <summary>
/// A setting the person may turn off before a first install: a tick box under the setup window's Options (<see cref="SetupOptions"/>), ticked unless they turned it off.
/// The window shows the stored choice and saves it only when the job succeeds. Updates, repairs, removals and quiet or passive runs neither read nor save it.
/// Stored as the DWORD <see cref="Value"/> under <see cref="Key"/> in HKEY_CURRENT_USER: 0 is off, no value is on.
/// </summary>
public sealed record SetupChoice
{
    /// <summary>The tick box's words.</summary>
    public required string Label { get; init; }

    /// <summary>One short line under the words (aim for eight words) saying what it does; empty when the words say it all.</summary>
    public string Line { get; init; } = string.Empty;

    /// <summary>
    /// For a choice that is more than a value the app reads: turning it on is something the installed program does, such as opening when the person signs in.
    /// Setup never writes "on" itself. When it changed, and on every first install where it stands ticked, setup starts the program with the choice's
    /// arguments, and the program does it and writes the value: 1 for on, 0 for off. "Off" a setup that runs as the person, without administrator rights,
    /// writes itself first, so that it holds even if the program cannot be started.
    /// </summary>
    public bool DoneByProgram { get; init; }

    /// <summary>
    /// For a <see cref="DoneByProgram"/> choice that opens the program when the person signs in: the name of its value in their Run key. The choice's own value
    /// can be left from an earlier install while the Run value is not, so "on" is saved only once this one is there too. Windows' own Startup apps switch goes by the same name.
    /// Null when there is none.
    /// </summary>
    public string? RunValue { get; init; }

    /// <summary>The key under the person's HKEY_CURRENT_USER, such as <c>Software\SGC Labs\App</c>.</summary>
    public required string Key { get; init; }

    /// <summary>The name of the value under <see cref="Key"/> that holds the choice: 1 for on, 0 for off.</summary>
    public required string Value { get; init; }

    /// <summary>
    /// The installed program's arguments that make it save "on" and end, showing nothing: for a setup that runs with other rights than the person's, which
    /// never writes into their part of the registry itself.
    /// </summary>
    public required string OnArguments { get; init; }

    /// <summary>As <see cref="OnArguments"/>, for "off".</summary>
    public required string OffArguments { get; init; }

    /// <summary>One short line (aim for eight words) for the last page when the choice could not be saved: where to set it instead.</summary>
    public required string NotSaved { get; init; }

    // a wrong one is a mistake in the app's setup program, found as it starts and not on the last page of a person's install. No tuples and no
    // newer helpers: this runs in the setup's constructor, on .NET Framework 4.6.2 too
    internal void Check()
    {
        foreach (string? said in new[] { Label, Value, OnArguments, OffArguments, NotSaved, Key })
        {
            if (string.IsNullOrWhiteSpace(said)) { throw new InvalidOperationException("SetupChoice has a blank part."); }
        }
        string[] parts = Key.Split('\\');
        bool blank = parts.Length < 2;   // a key of the app's own, never one directly under HKEY_CURRENT_USER: an empty one is removed as the choice is saved
        foreach (string part in parts) { blank |= string.IsNullOrWhiteSpace(part); }
        if (RunValue is not null && (string.IsNullOrWhiteSpace(RunValue) || !DoneByProgram)) { throw new InvalidOperationException("SetupChoice.RunValue names a value the program writes, or is null."); }
        if (Line is null) { throw new InvalidOperationException("SetupChoice.Line may be empty, not null."); }
        if (blank) { throw new InvalidOperationException("SetupChoice.Key must be a registry key's path under HKEY_CURRENT_USER, of two parts or more, none blank."); }
        if (string.Equals(OnArguments, OffArguments, StringComparison.Ordinal)) { throw new InvalidOperationException("SetupChoice.OnArguments and OffArguments must differ."); }
    }
}

/// <summary>What became of a save of a <see cref="SetupChoice"/>: whether it was saved, and words for the log. Not a tuple: .NET Framework 4.6.2 has none.</summary>
/// <param name="Saved">Whether it was saved.</param>
/// <param name="Said">What was done, or why not.</param>
internal sealed record ChoiceSave(bool Saved, string Said);

/// <summary>
/// The <see cref="SetupChoice"/> of the person signed in to this Windows session, who is not always the account the setup runs as: a setup started with
/// another administrator's password runs as that administrator.
/// </summary>
internal static class PersonChoice
{
    /// <summary>The person's choice; null when Windows will not say who they are or what they chose, and then nothing is offered.</summary>
    internal static bool? Read(SetupChoice choice) => SignedIn() is { } person ? In(person, hive => Read(hive, choice)) : null;

    private static bool? In(SecurityIdentifier person, Func<RegistryKey, bool?> read)
    {
        try
        {
            using RegistryKey? hive = Registry.Users.OpenSubKey(person.Value);
            return hive is null ? null : read(hive);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>How long a save by the installed program is waited for before it is taken as not done.</summary>
    internal static readonly TimeSpan SaveWait = TimeSpan.FromSeconds(10);

    /// <summary>The rule of <see cref="Read(SetupChoice)"/>, on the person's part of the registry.</summary>
    internal static bool Read(RegistryKey user, SetupChoice choice)
    {
        if (SwitchedOff(user, choice)) { return false; }
        using RegistryKey? key = user.OpenSubKey(choice.Key);
        return key?.GetValue(choice.Value) is not int value || value != 0;
    }

    /// <summary>The person's Run key: what Windows starts when they sign in.</summary>
    internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Where Windows' own Startup apps switch (Settings, Task Manager) keeps what the person chose there.</summary>
    internal const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>
    /// Whether the person turned the program off in Windows' own Startup apps: an odd first byte in the value of the Run value's name, as the app itself reads it
    /// (<c>Sgc.Core.StartWithWindows.IsOn</c>). A tick would then promise something Windows does not do.
    /// </summary>
    private static bool SwitchedOff(RegistryKey user, SetupChoice choice)
    {
        if (choice.RunValue is null) { return false; }
        using RegistryKey? approved = user.OpenSubKey(ApprovedKey);
        return approved?.GetValue(choice.RunValue) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1;
    }

    /// <summary>
    /// The choice as a save confirms it: as <see cref="Read(RegistryKey, SetupChoice)"/>, but a <see cref="SetupChoice.DoneByProgram"/> choice counts only once written,
    /// on or off, and one with a <see cref="SetupChoice.RunValue"/> is on only once that value is in the Run key, with Windows' own Startup apps switch not off, and off only once it is gone.
    /// </summary>
    internal static bool? Stands(RegistryKey user, SetupChoice choice)
    {
        using RegistryKey? key = user.OpenSubKey(choice.Key);
        if (key?.GetValue(choice.Value) is not int value) { return choice.DoneByProgram ? null : true; }
        bool on = value != 0;
        if (choice.RunValue is null) { return on; }
        using RegistryKey? run = user.OpenSubKey(RunKey);
        return (run?.GetValue(choice.RunValue) is not null) == on && !(on && SwitchedOff(user, choice)) ? on : null;
    }

    /// <summary>
    /// Saves the choice for the signed-in person and returns whether it worked, with words for the log. A setup running as them without administrator rights
    /// writes the value itself, but only "off" for a <see cref="SetupChoice.DoneByProgram"/> choice. Otherwise it starts the installed <paramref name="program"/>
    /// (full path) as them through the desktop's shell with the choice's arguments: an elevated process writes nothing where a person can plant a registry link,
    /// nor into another account's registry. Windows only reports that the start was asked for, so the choice is read until it stands as chosen.
    /// The start and that wait share <see cref="SaveWait"/>; if the start alone took that long, the choice is read once.
    /// </summary>
    /// <param name="restartRequired">True when the job needs a restart to finish: the program may still be the old one.</param>
    internal static ChoiceSave Save(SetupChoice choice, bool on, string program, bool restartRequired)
    {
        // who is signed in is asked once: the answer takes a walk through every sign-in on the PC, and the wait below reads the choice many times over
        if (SignedIn() is not { } person) { return new(false, "not saved: Windows does not say who is signed in"); }
        using WindowsIdentity runsAs = WindowsIdentity.GetCurrent();
        bool itself = ProcessToken.OfThisProcess() is { Elevated: false } && runsAs.User is { } own && person.Equals(own);
        return Save(choice, on, restartRequired, itself ? Registry.CurrentUser : null,
            arguments => UnelevatedShell.ThroughDesktopUnseen(program, arguments), () => In(person, hive => Stands(hive, choice)), SaveWait);
    }

    /// <summary>
    /// The rule of <see cref="Save(SetupChoice, bool, string, bool)"/>. <paramref name="own"/> is the person's part of the registry when the setup may write it
    /// itself, null when it may not; <paramref name="asThePerson"/> starts the installed program as them with these arguments; <paramref name="read"/> is
    /// their choice as it stands, asked until it is <paramref name="on"/> or <paramref name="wait"/> has passed since the start was asked for.
    /// </summary>
    internal static ChoiceSave Save(SetupChoice choice, bool on, bool restartRequired, RegistryKey? own, Func<string, ShellStartResult> asThePerson,
        Func<bool?> read, TimeSpan wait)
    {
        if (own is not null && (!choice.DoneByProgram || !on))
        {
            Write(own, choice, on);
            // for a choice the program carries out, "off" is done by this alone, unless a Run value is left for the program to take away
            if (!choice.DoneByProgram || read() == false) { return new(true, "saved"); }
        }
        if (restartRequired) { return new(false, "not saved: the PC must restart before the program can save it"); }
        Stopwatch waited = Stopwatch.StartNew();   // one limit for the start and for what follows it: the setup window is waiting
        ShellStartResult start = asThePerson(on ? choice.OnArguments : choice.OffArguments);
        // a start with no answer in time may still run; one that was refused will not
        if (start.Outcome is not (ShellStartOutcome.Started or ShellStartOutcome.TimedOut)) { return new(false, start.Detail); }
        // the shell's yes is for the start, not for what the program then does: only the value standing as chosen is a save
        while (read() != on)
        {
            if (waited.Elapsed >= wait) { return new(false, "not saved: " + start.Detail + ", and the choice did not change"); }
            Thread.Sleep(100);
        }
        return new(true, start.Detail + ", and the choice stands");
    }

    /// <summary>The direct write. On leaves nothing behind: the value goes, and its key and the key above it when they are empty.</summary>
    internal static void Write(RegistryKey user, SetupChoice choice, bool on)
    {
        if (!on)
        {
            using RegistryKey made = user.CreateSubKey(choice.Key);
            made.SetValue(choice.Value, 0, RegistryValueKind.DWord);
            return;
        }
        using (RegistryKey? key = user.OpenSubKey(choice.Key, writable: true))
        {
            if (key is null) { return; }
            key.DeleteValue(choice.Value, throwOnMissingValue: false);
        }
        // tidying only: the value is gone, so the choice is saved whatever becomes of the empty keys (one may gain something between the look and the removal,
        // or be one this account may not remove). The key above is the family's, and holds one key for each app and never a value of its own: Windows refuses
        // to remove a key with keys under it, but would take a value written into it at that moment
        try
        {
            DeleteIfEmpty(user, choice.Key);
            // the key above it too, but never one directly under HKEY_CURRENT_USER, such as Software
            int last = choice.Key.LastIndexOf('\\');
            if (last > 0 && choice.Key.LastIndexOf('\\', last - 1) > 0) { DeleteIfEmpty(user, choice.Key.Substring(0, last)); }
        }
        catch (Exception e) when (e is InvalidOperationException or SecurityException or UnauthorizedAccessException or IOException)
        {
            // the empty key stays
        }
    }

    private static void DeleteIfEmpty(RegistryKey user, string path)
    {
        using (RegistryKey? key = user.OpenSubKey(path))
        {
            if (key is null || key.SubKeyCount > 0 || key.ValueCount > 0) { return; }
        }
        user.DeleteSubKey(path, throwOnMissingSubKey: false);
    }

    /// <summary>The account signed in to this process's session; null when Windows will not say.</summary>
    internal static SecurityIdentifier? SignedIn()
    {
        string? name = SessionText(WtsUserName);
        if (string.IsNullOrEmpty(name)) { return null; }
        string? domain = SessionText(WtsDomainName);
        // the setup usually runs as the person: then Windows has their account's number at hand, and nothing is looked up
        using (WindowsIdentity runsAs = WindowsIdentity.GetCurrent())
        {
            if (runsAs.User is { } own && string.Equals(runsAs.Name, string.IsNullOrEmpty(domain) ? name : domain + "\\" + name, StringComparison.OrdinalIgnoreCase)) { return own; }
        }
        // With another administrator's password it does not. Take the number from the sign-in
        // Windows holds for that account in this session; a name lookup may miss it (a cloud account's).
        int session;
        using (Process self = Process.GetCurrentProcess()) { session = self.SessionId; }
        if (FromSignIns(name!, domain, session) is { } signedIn) { return signedIn; }
        try
        {
            NTAccount account = string.IsNullOrEmpty(domain) ? new NTAccount(name!) : new NTAccount(domain!, name!);
            return (SecurityIdentifier)account.Translate(typeof(SecurityIdentifier));
        }
        catch (Exception e) when (e is IdentityNotMappedException or SystemException)
        {
            return null;
        }
    }

    /// <summary>
    /// The account's number as Windows holds it for a sign-in by that name in that session (<c>LsaEnumerateLogonSessions</c>, <c>LsaGetLogonSessionData</c>);
    /// null when there is none to be read. Only the sign-in's owner or an administrator may read one.
    /// </summary>
    internal static SecurityIdentifier? FromSignIns(string name, string? domain, int session)
    {
        try
        {
            if (LsaEnumerateLogonSessions(out uint count, out IntPtr list) != 0 || list == IntPtr.Zero) { return null; }
            try
            {
                for (uint i = 0; i < count; i++)
                {
                    // each entry is a LUID, 8 bytes; one that this account may not read, or that has ended, answers with a failure and is passed over
                    if (LsaGetLogonSessionData(new IntPtr(list.ToInt64() + i * 8L), out IntPtr data) != 0 || data == IntPtr.Zero) { continue; }
                    try
                    {
                        LogonData one = Marshal.PtrToStructure<LogonData>(data);
                        if (one.Session == (uint)session && one.Sid != IntPtr.Zero && Same(one.UserName, name) && Same(one.LogonDomain, domain ?? string.Empty))
                        {
                            return new SecurityIdentifier(one.Sid);
                        }
                    }
                    finally { _ = LsaFreeReturnBuffer(data); }
                }
                return null;
            }
            finally { _ = LsaFreeReturnBuffer(list); }
        }
        // an account number Windows cannot make sense of: the name lookup is tried instead
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or ArgumentException)
        {
            return null;
        }
    }

    // an LSA_UNICODE_STRING's length is in bytes, and its text need not end in a null
    private static bool Same(LsaText text, string said) =>
        string.Equals(text.Buffer == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUni(text.Buffer, text.Length / 2), said, StringComparison.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential)]
    private struct LsaText
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    // SECURITY_LOGON_SESSION_DATA, as far as its Sid (ntsecapi.h): Size, LogonId (a LUID, two 32-bit parts), three strings, LogonType, Session, Sid
    [StructLayout(LayoutKind.Sequential)]
    private struct LogonData
    {
        public uint Size;
        public uint LogonIdLow;
        public int LogonIdHigh;
        public LsaText UserName;
        public LsaText LogonDomain;
        public LsaText AuthenticationPackage;
        public uint LogonType;
        public uint Session;
        public IntPtr Sid;
    }

    [DllImport("secur32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int LsaEnumerateLogonSessions(out uint count, out IntPtr list);

    [DllImport("secur32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int LsaGetLogonSessionData(IntPtr logonId, out IntPtr data);

    [DllImport("secur32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int LsaFreeReturnBuffer(IntPtr buffer);

    private const int CurrentSession = -1;   // WTS_CURRENT_SESSION
    private const int WtsUserName = 5, WtsDomainName = 7;   // WTS_INFO_CLASS

    private static string? SessionText(int what)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, CurrentSession, what, out IntPtr text, out _)) { return null; }
        try { return Marshal.PtrToStringUni(text); }
        finally { WTSFreeMemory(text); }
    }

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void WTSFreeMemory(IntPtr memory);
}
