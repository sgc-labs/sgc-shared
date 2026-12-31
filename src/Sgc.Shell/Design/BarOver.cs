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

namespace Sgc.Shell.Design;

/// <summary>What a window's title bar stands over: the bar takes its colour.</summary>
public enum BarOver
{
    Page,

    /// <summary>The picture (<see cref="RingPicture"/>), in a main window and in setup.</summary>
    Picture,

    /// <summary>About's band, which has the picture's colour.</summary>
    Band,

    /// <summary>The strip with a notice (<see cref="NoticeStrip"/>), at the top of a main window.</summary>
    Notice,
}
