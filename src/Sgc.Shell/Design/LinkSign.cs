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
using System.Windows;

namespace Sgc.Shell.Design;

/// <summary>What a link wears after its words, to say what a press does.</summary>
public enum LinkSignKind
{
    None,

    /// <summary>A chevron, for a link that opens text on the page: down while it is closed, up while it is open.</summary>
    Unfolds,

    /// <summary>An arrow leaving a box, for a link that opens a page in the browser.</summary>
    OpensOutside,
}

/// <summary>The sign of a link button (<c>Brand.Style.Button.Link</c>).</summary>
public static class LinkSign
{
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.RegisterAttached("Kind", typeof(LinkSignKind), typeof(LinkSign), new PropertyMetadata(LinkSignKind.None));

    /// <summary>Whether what the link unfolds is on show.</summary>
    public static readonly DependencyProperty OpenProperty =
        DependencyProperty.RegisterAttached("Open", typeof(bool), typeof(LinkSign), new PropertyMetadata(false));

    public static LinkSignKind GetKind(DependencyObject link) =>
        (LinkSignKind)(link ?? throw new ArgumentNullException(nameof(link))).GetValue(KindProperty);

    public static void SetKind(DependencyObject link, LinkSignKind value) =>
        (link ?? throw new ArgumentNullException(nameof(link))).SetValue(KindProperty, value);

    public static bool GetOpen(DependencyObject link) => (bool)(link ?? throw new ArgumentNullException(nameof(link))).GetValue(OpenProperty);

    public static void SetOpen(DependencyObject link, bool value) =>
        (link ?? throw new ArgumentNullException(nameof(link))).SetValue(OpenProperty, value);
}
