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
/// One thing a window has to tell the person, in one line with at most two presses (<see cref="NoticeLink"/>;
/// <c>DESIGN_SYSTEM.md</c> section 6). It holds the words and what a press does; the window only draws it.
/// </summary>
public interface INotice
{
    /// <summary>What it says now; null while there is nothing to say.</summary>
    NoticeWords? Words { get; }

    /// <summary>Raised after <see cref="Words"/> has changed.</summary>
    event EventHandler? Changed;

    /// <summary>The person pressed a link. One that is no longer offered, or has only just come, does nothing.</summary>
    /// <param name="link">The link, as <see cref="Words"/> gave it.</param>
    void Press(NoticeLink link);
}

/// <summary>What a notice says.</summary>
/// <param name="Text">The sentence, as it is shown.</param>
/// <param name="First">What the notice asks for; null when it asks for nothing.</param>
/// <param name="Second">The way out: Later or Cancel; null when there is none.</param>
public sealed record NoticeWords(string Text, NoticeLink? First = null, NoticeLink? Second = null)
{
    /// <summary>
    /// What counts as news: a screen reader announces the notice again only when this changes, so not at each percent of a download.
    /// </summary>
    public string News { get; init; } = Text;

    /// <summary>Which time in a row the same news came, from 0: a second try that fails like the first is announced too.</summary>
    public int Again { get; init; }

    /// <summary>How far on it is, from 0 to 1, for a bar that shows and is never spoken; null while nothing is counted.</summary>
    public double? Progress { get; init; }

    /// <summary>Whether it can wait while the window has something more pressing to say. Nothing the person started can.</summary>
    public bool CanWait { get; init; }

    /// <summary>What there is to say of it while it waits: not that a press just now failed.</summary>
    public string Waiting { get; init; } = Text;
}

/// <summary>Something to press in a notice: a small button, or a link where it opens a page in the browser.</summary>
/// <param name="Label">Its words.</param>
/// <param name="About">What it is about, for a screen reader, which can meet the link without its sentence; empty where the label says
/// it.</param>
/// <param name="Help">What the press does, where the label does not say it; empty otherwise.</param>
public sealed record NoticeLink(string Label, string About, string Help = "")
{
    /// <summary>Whether it opens a page in the browser.</summary>
    public bool Outside { get; init; }

    /// <summary>The link's spoken name. It starts with the label, so it can also be pressed by voice.</summary>
    public string Name => About.Length == 0 ? Label : $"{Label}, {About}";
}
