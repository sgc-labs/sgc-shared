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
namespace Sgc.Setup;

/// <summary>
/// What an app lets the person decide before a first install, beyond installing it: tick boxes under one "Options" link on that page, closed until the person
/// opens it. An update, a repair, a removal and a quiet or passive run show nothing of it, change nothing and keep what is there.
/// </summary>
public sealed record SetupOptions
{
    /// <summary>The words of the link that opens them, such as "Options".</summary>
    public required string Button { get; init; }

    /// <summary>The step shown under the full progress bar while a job that has ended well saves what the person chose.</summary>
    public required string Saving { get; init; }

    /// <summary>What the person may turn off: ticked unless they turned it off, saved as their own. Shown first, in this order.</summary>
    public IReadOnlyList<SetupChoice> Choices { get; init; } = [];

    /// <summary>What the person may add to the install: not ticked, done by the app's installer. Shown after the choices, in this order.</summary>
    public IReadOnlyList<SetupAddition> Additions { get; init; } = [];

    /// <summary>The words of the link to the app's privacy policy, under the tick boxes; empty for no link.</summary>
    public string PrivacyLabel { get; init; } = string.Empty;

    /// <summary>The privacy policy's address, an https page, opened as the person signed in; empty for no link.</summary>
    public string PrivacyPage { get; init; } = string.Empty;

    // as SetupChoice.Check: an app's mistake is found as its setup starts
    internal void Check()
    {
        if (string.IsNullOrWhiteSpace(Button) || string.IsNullOrWhiteSpace(Saving)) { throw new InvalidOperationException("SetupOptions has a blank part."); }
        if (Choices is null || Additions is null || Choices.Count + Additions.Count == 0) { throw new InvalidOperationException("SetupOptions has nothing to choose."); }
        foreach (SetupChoice choice in Choices) { choice.Check(); }
        foreach (SetupAddition addition in Additions) { addition.Check(); }
        if (string.IsNullOrWhiteSpace(PrivacyLabel) != string.IsNullOrWhiteSpace(PrivacyPage)) { throw new InvalidOperationException("SetupOptions needs both the privacy link's words and its page, or neither."); }
        if (!string.IsNullOrWhiteSpace(PrivacyPage) && !PrivacyPage.StartsWith("https://", StringComparison.Ordinal)) { throw new InvalidOperationException("SetupOptions.PrivacyPage must be an https address."); }
    }
}

/// <summary>
/// One thing the person may add to a first install, such as a shortcut on the desktop: a tick box, not ticked. When it is ticked, setup sets the bundle's
/// variable to "1" before the install is planned; the bundle passes it to the app's MSI, which does the work, keeps it over an update or a repair, and takes
/// it away when the app is removed. A quiet or passive run never sets it.
/// </summary>
public sealed record SetupAddition
{
    /// <summary>The tick box's words.</summary>
    public required string Label { get; init; }

    /// <summary>One short line under the words (eight words or fewer); empty when the words say it all.</summary>
    public string Line { get; init; } = string.Empty;

    /// <summary>The bundle's variable, declared in the app's bundle with an empty value.</summary>
    public required string Variable { get; init; }

    internal void Check()
    {
        if (string.IsNullOrWhiteSpace(Label) || Line is null || string.IsNullOrWhiteSpace(Variable)) { throw new InvalidOperationException("SetupAddition has a blank part."); }
    }
}

/// <summary>Where the tick boxes of <see cref="SetupOptions"/> stand, each list in the order of the app's own.</summary>
/// <param name="Choices">Whether each choice is ticked.</param>
/// <param name="Additions">Whether each addition is ticked.</param>
public sealed record SetupPicks(IReadOnlyList<bool> Choices, IReadOnlyList<bool> Additions);
