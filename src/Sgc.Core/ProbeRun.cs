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
/// One leg of a check: the probes sent, each the time in ms its answer took, or below 0 (or not a
/// finite number) for none, in the order they were sent.
/// </summary>
public sealed class ProbeRun
{
    /// <summary>
    /// From this many sent, one lost reply alone rates no worse than fair: with 20 probes it is already 5%, which the tooltip calls poor.
    /// </summary>
    public const int OneLostFrom = 10;

    /// <summary>Counts the probes and works out the median, slowest and jitter of those answered.</summary>
    public ProbeRun(IEnumerable<double> times)
    {
        ArgumentNullException.ThrowIfNull(times);
        Times = times.ToList();
        List<double> ok = Times.Where(t => double.IsFinite(t) && t >= 0).ToList();
        Sent = Times.Count;
        Lost = Sent - ok.Count;
        LossPercent = Sent == 0 ? 0 : 100.0 * Lost / Sent;
        RatedLoss = Lost == 1 && Sent >= OneLostFrom ? Math.Min(LossPercent, 1.0) : LossPercent;
        if (ok.Count == 0)
        {
            Median = -1;
            Slowest = -1;
            Jitter = -1;
            return;
        }
        List<double> sorted = ok.Order().ToList();
        Median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        Slowest = sorted[^1];
        double j = 0;
        for (int i = 1; i < ok.Count; i++) { j += Math.Abs(ok[i] - ok[i - 1]); }
        Jitter = ok.Count > 1 ? j / (ok.Count - 1) : 0.0;
    }

    /// <summary>Each probe's time in ms, below 0 (or not a finite number) for no answer.</summary>
    public IReadOnlyList<double> Times { get; }

    /// <summary>Probes sent.</summary>
    public int Sent { get; }

    /// <summary>Probes that got no answer.</summary>
    public int Lost { get; }

    /// <summary>Lost as a percentage of sent; 0 with none sent.</summary>
    public double LossPercent { get; }

    /// <summary>
    /// The loss the level is rated on: <see cref="LossPercent"/>, except that one lost reply of <see cref="OneLostFrom"/> or more sent
    /// counts as 1% (fair).
    /// </summary>
    public double RatedLoss { get; }

    /// <summary>The median answer in ms; -1 when nothing answered.</summary>
    public double Median { get; }

    /// <summary>The slowest answer in ms; -1 when nothing answered.</summary>
    public double Slowest { get; }

    /// <summary>Jitter as the tooltip has it (the average change between answers in a row), in ms; -1 when nothing answered.</summary>
    public double Jitter { get; }

    /// <summary>Probes were sent and none was answered.</summary>
    public bool Silent => Sent > 0 && Lost == Sent;

    /// <summary>'good', 'fair' or 'poor', by the tooltip's rules (<see cref="Quality.Summary"/>) on <see cref="RatedLoss"/>.</summary>
    public string Level => Quality.Summary(new LegStats(Sent, Median, Jitter, RatedLoss), null);
}
