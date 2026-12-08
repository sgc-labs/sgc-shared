// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core;

/// <summary>
/// The name of the app the library is running in. The library names no app: a sentence it shows that must say which app it is about is written with
/// <see cref="Placeholder"/> where the name goes, and the app says its name once, when it starts (the elevated helper does the same), by setting <see cref="Name"/>.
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

    /// <summary>The sentence with the app's name where <see cref="Placeholder"/> stands.</summary>
    /// <param name="template">A sentence that holds <see cref="Placeholder"/> where the name goes.</param>
    public static string Fill(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Replace(Placeholder, _name, StringComparison.Ordinal);
    }

    /// <summary>The sentence with the app's name turned back into <see cref="Placeholder"/>: the same sentence whatever the app is called, so it can be looked up.</summary>
    /// <param name="sentence">A sentence that may hold the app's name.</param>
    public static string Neutral(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return sentence.Replace(_name, Placeholder, StringComparison.Ordinal);
    }
}
