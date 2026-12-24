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
using System.Windows.Controls;

namespace Sgc.Shell.Design;

/// <summary>
/// How much of a limit is used, in percent: the progress bar's shape in <c>Accent</c>, in <c>Warning</c> from 80 and in <c>Problem</c> from 100, where it is full. The words
/// beside it say the same.
/// </summary>
public sealed class LimitBar : ProgressBar
{
    /// <summary>From here it is nearly used up.</summary>
    public const double Nearly = 80;

    private static readonly DependencyPropertyKey LevelKey =
        DependencyProperty.RegisterReadOnly(nameof(Level), typeof(LimitLevel), typeof(LimitBar), new PropertyMetadata(LimitLevel.Within));

    /// <summary>Where it stands.</summary>
    public static readonly DependencyProperty LevelProperty = LevelKey.DependencyProperty;

    /// <summary>Creates the bar with its own look.</summary>
    public LimitBar()
    {
        Maximum = 100;
        Style = BrandParts.Style("LimitBar", "TrafficParts.xaml");
    }

    /// <summary>Where it stands.</summary>
    public LimitLevel Level => (LimitLevel)GetValue(LevelProperty);

    /// <inheritdoc />
    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        SetValue(LevelKey, newValue >= Maximum ? LimitLevel.Reached : newValue >= Nearly ? LimitLevel.Nearly : LimitLevel.Within);
    }
}

/// <summary>How near a limit is.</summary>
public enum LimitLevel
{
    /// <summary>Under 80%.</summary>
    Within,

    /// <summary>From 80%.</summary>
    Nearly,

    /// <summary>All of it is used, or more.</summary>
    Reached,
}
