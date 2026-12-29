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

/// <summary>How much of a limit is used, in percent, in the colour of its <see cref="Level"/>.</summary>
public sealed class LimitBar : ProgressBar
{
    public const double Nearly = 80;

    private static readonly DependencyPropertyKey LevelKey =
        DependencyProperty.RegisterReadOnly(nameof(Level), typeof(LimitLevel), typeof(LimitBar), new PropertyMetadata(LimitLevel.Within));

    public static readonly DependencyProperty LevelProperty = LevelKey.DependencyProperty;

    public LimitBar()
    {
        Maximum = 100;
        Style = BrandParts.Style("LimitBar", "TrafficParts.xaml");
    }

    public LimitLevel Level => (LimitLevel)GetValue(LevelProperty);

    /// <inheritdoc />
    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        SetValue(LevelKey, newValue >= Maximum ? LimitLevel.Reached : newValue >= Nearly ? LimitLevel.Nearly : LimitLevel.Within);
    }
}

public enum LimitLevel
{
    Within,

    /// <summary>From 80%.</summary>
    Nearly,

    /// <summary>From 100%.</summary>
    Reached,
}
