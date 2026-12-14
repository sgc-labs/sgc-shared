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
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;
using Sgc.Core;

namespace Sgc.Setup;

/// <summary>
/// One thing the person signed in may turn off before a first install: a switch, on unless they turned it off. The setup window shows their choice as it is,
/// and saves it only when they changed it and the job then ended well. An update, a repair, a removal and a quiet or passive run neither read nor save it.
/// <para>
/// The choice is the person's own registry value: <see cref="Value"/>, a DWORD under <see cref="Key"/> in HKEY_CURRENT_USER. 0 is off; no value is on.
/// </para>
/// </summary>
public sealed record SetupChoice
{
    /// <summary>The switch's words.</summary>
    public required string Label { get; init; }

    /// <summary>One short line under the switch (eight words or fewer): what it does.</summary>
    public required string Line { get; init; }

    /// <summary>The key under the person's HKEY_CURRENT_USER, such as <c>Software\SGC Labs\App</c>.</summary>
    public required string Key { get; init; }

    /// <summary>The value's name.</summary>
    public required string Value { get; init; }

    /// <summary>
    /// The installed program's arguments that make it save "on" and end, showing nothing: for a setup that runs with other rights than the person's, which
    /// never writes into their part of the registry itself.
    /// </summary>
    public required string OnArguments { get; init; }

    /// <summary>As <see cref="OnArguments"/>, for "off".</summary>
    public required string OffArguments { get; init; }

    /// <summary>One short line (eight words or fewer) for the last page when the choice could not be saved: where to set it instead.</summary>
    public required string NotSaved { get; init; }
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
    internal static bool? Read(SetupChoice choice)
    {
        if (SignedIn() is not { } person) { return null; }
        try
        {
            using RegistryKey? hive = Registry.Users.OpenSubKey(person.Value);
            return hive is null ? null : Read(hive, choice);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>The rule of <see cref="Read(SetupChoice)"/>, on the person's part of the registry.</summary>
    internal static bool Read(RegistryKey user, SetupChoice choice)
    {
        using RegistryKey? key = user.OpenSubKey(choice.Key);
        return key?.GetValue(choice.Value) is not int value || value != 0;
    }

    /// <summary>
    /// Saves the choice for the person signed in, and says whether that was done, with words for the log. A setup that runs as them, without administrator rights,
    /// writes the value itself. Any other setup starts the installed <paramref name="program"/> as them, through the desktop's shell, with the choice's
    /// arguments: an elevated process writes nothing where a person can plant a registry link, and nothing into another account's part of the registry.
    /// </summary>
    /// <param name="choice">The choice.</param>
    /// <param name="on">What the person chose.</param>
    /// <param name="program">The installed program, by its full path.</param>
    /// <param name="restartRequired">True when the job is finished only by a restart: the program may still be the one from before.</param>
    internal static ChoiceSave Save(SetupChoice choice, bool on, string program, bool restartRequired)
    {
        using WindowsIdentity runsAs = WindowsIdentity.GetCurrent();
        bool itself = ProcessToken.OfThisProcess() is { Elevated: false } && SignedIn() is { } person && runsAs.User is { } own && person.Equals(own);
        return Save(choice, on, restartRequired, itself ? Registry.CurrentUser : null,
            arguments => UnelevatedShell.ThroughDesktop(program, arguments, string.Empty));
    }

    /// <summary>
    /// The rule of <see cref="Save(SetupChoice, bool, string, bool)"/>. <paramref name="own"/> is the person's part of the registry when the setup may write it
    /// itself, null when it may not; <paramref name="asThePerson"/> starts the installed program as them with these arguments.
    /// </summary>
    internal static ChoiceSave Save(SetupChoice choice, bool on, bool restartRequired, RegistryKey? own, Func<string, ShellStartResult> asThePerson)
    {
        if (own is not null)
        {
            Write(own, choice, on);
            return new(true, "saved");
        }
        if (restartRequired) { return new(false, "not saved: the PC must restart before the program can save it"); }
        // only a start that is known to have happened counts: one with no answer in time may never run
        ShellStartResult start = asThePerson(on ? choice.OnArguments : choice.OffArguments);
        return new(start.Started, start.Detail);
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
        DeleteIfEmpty(user, choice.Key);
        if (Path.GetDirectoryName(choice.Key) is { Length: > 0 } family && family.Split('\\').Length > 1) { DeleteIfEmpty(user, family); }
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
        // the setup usually runs as the person: then Windows has their account's number at hand, and no name is looked up (a cloud account's may not be found)
        using (WindowsIdentity runsAs = WindowsIdentity.GetCurrent())
        {
            if (runsAs.User is { } own && string.Equals(runsAs.Name, string.IsNullOrEmpty(domain) ? name : domain + "\\" + name, StringComparison.OrdinalIgnoreCase)) { return own; }
        }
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
