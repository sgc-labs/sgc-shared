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
/// The check's answer: where a problem starts, 'good', 'fair' or 'poor' ('' when nothing was
/// measured), the verdict in plain words, and the next step ('' with none).
/// </summary>
public sealed record CheckVerdict(ProblemPlace Place, string Level, string Text, string Next);
