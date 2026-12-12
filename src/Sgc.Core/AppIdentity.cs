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
namespace Sgc.Core;

/// <summary>
/// The name of the app the library is running in. The library names no app: a sentence it shows that must say which app it is about is written with
/// <see cref="Placeholder"/> where the name goes, and the app says its name once, when it starts (the elevated helper does the same), by setting <see cref="Name"/>.
/// The same goes for the name of the Windows speed limit the app's proxy is held to (<see cref="SpeedLimitName"/>, sgc-labs/sgc-shared#85).
/// </summary>
public static class AppIdentity
{
    /// <summary>What stands for the app's name in a sentence the library holds.</summary>
    public const string Placeholder = "{app}";

    private static string _name = "This app";

    /// <summary>The app's name as a person knows it. Set once at start-up; never blank. Until it is set, sentences say "This app".</summary>
    public static string Name
    {
        get => _name;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _name = value;
        }
    }

    /// <summary>What stands for the name of the Windows speed limit the app's proxy is held to, in a sentence the library holds; always written "named {limit}".</summary>
    public const string SpeedLimitPlaceholder = "{limit}";

    private static string _speedLimitName = string.Empty;

    /// <summary>
    /// The name of the Windows speed limit (a QoS policy) the app's proxy is held to, as Windows lists it. Set once at start-up by an app that has one; never blank.
    /// Until it is set, a sentence that would name it says "with the name {app} uses" instead.
    /// </summary>
    public static string SpeedLimitName
    {
        get => _speedLimitName;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _speedLimitName = value;
        }
    }

    /// <summary>The sentence with the app's name where <see cref="Placeholder"/> stands and the speed limit's where <see cref="SpeedLimitPlaceholder"/> does.</summary>
    /// <param name="template">A sentence that holds <see cref="Placeholder"/> where the name goes.</param>
    public static string Fill(string template) => Fill(template, _name, _speedLimitName);

    /// <summary>The sentence filled with the names given: <see cref="Fill(string)"/> with no shared state, so a test can try a speed limit that is not set.</summary>
    /// <param name="template">A sentence that may hold <see cref="Placeholder"/> and "named " <see cref="SpeedLimitPlaceholder"/>.</param>
    /// <param name="name">The app's name.</param>
    /// <param name="speedLimitName">The speed limit's name; empty when the app has none set.</param>
    internal static string Fill(string template, string name, string speedLimitName)
    {
        ArgumentNullException.ThrowIfNull(template);
        string limited = speedLimitName.Length > 0
            ? template.Replace(SpeedLimitPlaceholder, speedLimitName, StringComparison.Ordinal)
            : template.Replace("named " + SpeedLimitPlaceholder, "with the name " + Placeholder + " uses", StringComparison.Ordinal);
        return limited.Replace(Placeholder, name, StringComparison.Ordinal);
    }

    /// <summary>The sentence with the app's name turned back into <see cref="Placeholder"/>: the same sentence whatever the app is called, so it can be looked up.</summary>
    /// <param name="sentence">A sentence that may hold the app's name.</param>
    public static string Neutral(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return sentence.Replace(_name, Placeholder, StringComparison.Ordinal);
    }
}
