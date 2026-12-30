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
/// The app the library runs in. Library sentences use <see cref="Placeholder"/> where its name goes, and the app and its elevated helper
/// set <see cref="Name"/> once at start-up. <see cref="SpeedLimitName"/> works the same way.
/// </summary>
public static class AppIdentity
{
    public const string Placeholder = "{app}";

    private static string _name = "This app";

    /// <summary>As a person knows it, never blank. "This app" until it is set.</summary>
    public static string Name
    {
        get => _name;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _name = value;
        }
    }

    /// <summary>Always written "named {limit}" in a sentence.</summary>
    public const string SpeedLimitPlaceholder = "{limit}";

    private static string _speedLimitName = string.Empty;

    /// <summary>
    /// The Windows speed limit (a QoS policy) the app's proxy is held to. Until an app sets it, a sentence that would name it says "with
    /// the name {app} uses" instead.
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

    /// <summary>The sentence with the names in place of <see cref="Placeholder"/> and <see cref="SpeedLimitPlaceholder"/>.</summary>
    public static string Fill(string template) => Fill(template, _name, _speedLimitName);

    /// <summary>The same with no shared state, so a test can try a speed limit that is not set (empty).</summary>
    internal static string Fill(string template, string name, string speedLimitName)
    {
        ArgumentNullException.ThrowIfNull(template);
        string limited = speedLimitName.Length > 0
            ? template.Replace(SpeedLimitPlaceholder, speedLimitName, StringComparison.Ordinal)
            : template.Replace("named " + SpeedLimitPlaceholder, "with the name " + Placeholder + " uses", StringComparison.Ordinal);
        return limited.Replace(Placeholder, name, StringComparison.Ordinal);
    }

    /// <summary>
    /// The sentence with the app's name turned back into <see cref="Placeholder"/>, so it can be looked up whatever the app is called.
    /// </summary>
    public static string Neutral(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return sentence.Replace(_name, Placeholder, StringComparison.Ordinal);
    }
}
