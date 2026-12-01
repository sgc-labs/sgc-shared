// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Midway contributors
using System.Globalization;

namespace Midway.Core;

/// <summary>How this PC reaches the router.</summary>
public enum LinkKind
{
    /// <summary>Not known.</summary>
    Unknown,

    /// <summary>Wi-Fi.</summary>
    WiFi,

    /// <summary>A network cable.</summary>
    Cable,
}

/// <summary>Whether a website's name was looked up during the check.</summary>
public enum DnsResult
{
    /// <summary>No name was looked up.</summary>
    NotTried,

    /// <summary>The name was found.</summary>
    Resolved,

    /// <summary>The lookup failed or timed out.</summary>
    Failed,
}

/// <summary>Where a problem starts, nearest to this PC first.</summary>
public enum ProblemPlace
{
    /// <summary>No problem was found in what was measured.</summary>
    None,

    /// <summary>This PC's network adapter: not connected, or (with the link kind unknown) its link to the router.</summary>
    Adapter,

    /// <summary>The Wi-Fi between this PC and the router.</summary>
    WiFi,

    /// <summary>The cable between this PC and the router.</summary>
    Cable,

    /// <summary>The home router itself.</summary>
    Router,

    /// <summary>The line from the router to the provider, or the provider's first router.</summary>
    Provider,

    /// <summary>The wider internet, past the provider.</summary>
    Internet,

    /// <summary>Looking up website names (DNS), with every measured leg answering.</summary>
    NameLookup,
}

/// <summary>
/// One leg of a check: the probes sent, each the time in ms its answer took, or below 0 for none,
/// in the order they were sent (issue #117).
/// </summary>
public sealed class ProbeRun
{
    /// <summary>Counts the probes and works out the median, slowest and jitter of those answered.</summary>
    public ProbeRun(IEnumerable<double> times)
    {
        ArgumentNullException.ThrowIfNull(times);
        Times = times.ToList();
        List<double> ok = Times.Where(t => t >= 0).ToList();
        Sent = Times.Count;
        Lost = Sent - ok.Count;
        LossPercent = Sent == 0 ? 0 : 100.0 * Lost / Sent;
        if (ok.Count == 0) { Median = -1; Slowest = -1; Jitter = -1; return; }
        List<double> sorted = ok.Order().ToList();
        Median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        Slowest = sorted[^1];
        double j = 0;
        for (int i = 1; i < ok.Count; i++) { j += Math.Abs(ok[i] - ok[i - 1]); }
        Jitter = ok.Count > 1 ? j / (ok.Count - 1) : 0.0;
    }

    /// <summary>Each probe's time in ms, below 0 for no answer.</summary>
    public IReadOnlyList<double> Times { get; }

    /// <summary>Probes sent.</summary>
    public int Sent { get; }

    /// <summary>Probes that got no answer.</summary>
    public int Lost { get; }

    /// <summary>Lost as a percentage of sent; 0 with none sent.</summary>
    public double LossPercent { get; }

    /// <summary>The median answer in ms; -1 when nothing answered.</summary>
    public double Median { get; }

    /// <summary>The slowest answer in ms; -1 when nothing answered.</summary>
    public double Slowest { get; }

    /// <summary>Jitter as the tooltip has it (the average change between answers in a row), in ms; -1 when nothing answered.</summary>
    public double Jitter { get; }

    /// <summary>Probes were sent and none was answered.</summary>
    public bool Silent => Sent > 0 && Lost == Sent;

    /// <summary>'good', 'fair' or 'poor', by the tooltip's rules (<see cref="Quality.Summary"/>).</summary>
    public string Level => Quality.Summary(new LegStats(Sent, Median, Jitter, LossPercent), null);
}

/// <summary>
/// What "Check connection" measured (issue #117): the adapter, then 20 probes to the router, 20 to
/// the provider's first router, 20 to a public address only when one was chosen, and one name
/// lookup. A leg that was not measured is null.
/// </summary>
public sealed record CheckInput
{
    /// <summary>The adapter that reaches the internet is connected.</summary>
    public bool AdapterUp { get; init; }

    /// <summary>Wi-Fi or cable.</summary>
    public LinkKind Link { get; init; }

    /// <summary>The Wi-Fi band, such as '5 GHz'; null or empty for a cable or when not known.</summary>
    public string? WiFiBand { get; init; }

    /// <summary>The adapter's link speed in bits a second; 0 when not known.</summary>
    public long LinkBitsPerSecond { get; init; }

    /// <summary>The router's address (the default gateway); null or empty with none.</summary>
    public string? Router { get; init; }

    /// <summary>The probes to the router.</summary>
    public ProbeRun? RouterRun { get; init; }

    /// <summary>The provider's first router (found with a probe whose TTL runs out there); null or empty when not found.</summary>
    public string? Hop { get; init; }

    /// <summary>The probes to the provider's first router.</summary>
    public ProbeRun? HopRun { get; init; }

    /// <summary>The public address the person chose; null or empty with none.</summary>
    public string? Target { get; init; }

    /// <summary>The probes to that address.</summary>
    public ProbeRun? TargetRun { get; init; }

    /// <summary>The name lookup: one that reached a DNS server, not this PC's own cache.</summary>
    public DnsResult Dns { get; init; }
}

/// <summary>
/// The check's answer: where a problem starts, 'good', 'fair' or 'poor' ('' when nothing was
/// measured), the verdict in plain words, and the next step ('' with none).
/// </summary>
public sealed record CheckVerdict(ProblemPlace Place, string Level, string Text, string Next);

/// <summary>
/// "Check connection" (issue #117): says where a problem starts, from the nearest leg that is poor.
/// Loss on one leg is seen on every leg after it, so the first leg that goes wrong is where it
/// begins. A leg that answers nothing while a leg after it answers only ignores the probes (some
/// routers do), and is left out. Levels follow the tooltip's rules (<see cref="Quality.Summary"/>).
/// </summary>
public static class ConnectionCheck
{
    /// <summary>Where the internet side is measured against a public address, in MALP's Settings.</summary>
    public const string TargetSetting = "Settings > Connection quality > Measure the internet side against";

    private const string ProviderNote = "contact your provider and give them this check (Copy for your provider)";

    /// <summary>The verdict for what was measured.</summary>
    public static CheckVerdict Judge(CheckInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!input.AdapterUp)
        {
            string next = input.Link switch
            {
                LinkKind.WiFi => "turn Wi-Fi on and join your network.",
                LinkKind.Cable => "check the network cable is plugged in at both ends.",
                _ => "turn Wi-Fi on, or plug in the network cable.",
            };
            return new(ProblemPlace.Adapter, "poor", "This PC is not connected to a network.", next);
        }
        if (string.IsNullOrEmpty(input.Router))
        {
            string again = input.Link == LinkKind.Cable ? "unplug the cable and plug it in again" : "turn Wi-Fi off and on again";
            return new(ProblemPlace.Router, "poor", "This PC is connected, but the router gave it no way to the internet (no router address).", again + "; if that does not help, restart the router.");
        }

        ProbeRun? router = Measured(input.RouterRun);
        ProbeRun? hop = Measured(input.HopRun);
        ProbeRun? target = Measured(input.TargetRun);
        // a leg that answers nothing while a later one answers (or a name is found) only ignores the probes
        bool named = input.Dns == DnsResult.Resolved;
        if (hop is { Silent: true } && (target is { Silent: false } || named)) { hop = null; }
        if (router is { Silent: true } && (hop is { Silent: false } || target is { Silent: false } || named)) { router = null; }

        var legs = new List<(ProblemPlace Place, ProbeRun Run)>();
        if (router is not null) { legs.Add((LocalPlace(input.Link), router)); }
        if (hop is not null) { legs.Add((ProblemPlace.Provider, hop)); }
        if (target is not null) { legs.Add((ProblemPlace.Internet, target)); }
        if (legs.Count == 0 && input.Dns == DnsResult.NotTried) { return new(ProblemPlace.None, string.Empty, "Nothing could be measured.", "check again in a minute."); }

        foreach ((ProblemPlace place, ProbeRun run) in legs)
        {
            if (run.Level == "poor") { return Poor(input, place, run, hop is null); }
        }
        if (input.Dns == DnsResult.Failed)
        {
            string text0 = legs.Count > 0 ? "Your connection answers, but website names are not being found (DNS)." : "Website names are not being found (DNS).";
            return new(ProblemPlace.NameLookup, "poor", text0,"restart the router; if it keeps happening, " + ProviderNote + ".");
        }
        foreach ((ProblemPlace place, ProbeRun run) in legs)
        {
            if (run.Level == "fair") { return new(place, "fair", Subject(input, place) + " " + Aspect(run, false) + ".", NextFor(input, place, run)); }
        }

        string text = "Your connection is good: " + Answered(input, router, hop, target) + ".";
        if (hop is null && target is null)
        {
            text += " The internet side was not measured: your provider's routers do not answer.";
            return new(ProblemPlace.None, "good", text, "to measure it, choose a public server in " + TargetSetting + " (it then sees the pings).");
        }
        return new(ProblemPlace.None, "good", text, string.Empty);
    }

    /// <summary>
    /// The lines "Copy for your provider" copies, and the window shows: the verdict, each leg's sent,
    /// lost, slowest and jitter, the name lookup, and "This PC's connection". No MAC address and no
    /// public address of this PC.
    /// </summary>
    public static IReadOnlyList<string> Report(CheckInput input, CheckVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(verdict);
        var lines = new List<string> { verdict.Next.Length == 0 ? verdict.Text : verdict.Text + " Next: " + verdict.Next };
        lines.Add(LegLine("The router", input.Router, input.RouterRun));
        lines.Add(LegLine("Your provider's first router", input.Hop, input.HopRun));
        if (!string.IsNullOrEmpty(input.Target) || input.TargetRun is not null) { lines.Add(LegLine("The address you chose", input.Target, input.TargetRun)); }
        if (input.Dns != DnsResult.NotTried) { lines.Add("Website names (DNS): " + (input.Dns == DnsResult.Resolved ? "found" : "not found")); }
        lines.Add("This PC's connection: " + Connection(input));
        return lines;
    }

    /// <summary>The report as one text for the clipboard, a line each.</summary>
    public static string CopyText(CheckInput input, CheckVerdict verdict) => string.Join("\r\n", Report(input, verdict));

    /// <summary>A link speed in words: '866 Mbit/s', '2.5 Gbit/s'; '' when not known.</summary>
    public static string FormatLinkSpeed(long bitsPerSecond)
    {
        if (bitsPerSecond <= 0) { return string.Empty; }
        CultureInfo c = CultureInfo.CurrentCulture;
        if (bitsPerSecond >= 1_000_000_000) { return FrameworkNumber.Format(bitsPerSecond / 1e9, "0.#", c) + " Gbit/s"; }
        if (bitsPerSecond >= 1_000_000) { return FrameworkNumber.Format(bitsPerSecond / 1e6, "N0", c) + " Mbit/s"; }
        return FrameworkNumber.Format(bitsPerSecond / 1e3, "N0", c) + " kbit/s";
    }

    private static ProbeRun? Measured(ProbeRun? run) => run is { Sent: > 0 } ? run : null;

    private static ProblemPlace LocalPlace(LinkKind link) => link switch
    {
        LinkKind.WiFi => ProblemPlace.WiFi,
        LinkKind.Cable => ProblemPlace.Cable,
        _ => ProblemPlace.Adapter,
    };

    private static CheckVerdict Poor(CheckInput input, ProblemPlace place, ProbeRun run, bool hopUnknown)
    {
        if (run.Silent)
        {
            switch (place)
            {
                case ProblemPlace.WiFi or ProblemPlace.Cable or ProblemPlace.Adapter:
                    return new(ProblemPlace.Router, "poor", "Your router is not answering.", "restart the router: turn it off, wait 30 seconds and turn it on again.");
                case ProblemPlace.Provider:
                    return new(ProblemPlace.Provider, "poor", "Your router answers, but nothing past it does: the line to your provider is down.", "check the router's internet light and restart the router and modem; if it stays down, " + ProviderNote + ".");
                default:
                    if (hopUnknown)
                    {
                        return new(ProblemPlace.Provider, "poor", "Your router answers, but nothing past it does: the line to your provider, or the internet past it, is down.", "restart the router and modem; if it stays down, " + ProviderNote + ".");
                    }
                    return new(ProblemPlace.Internet, "poor", "Your router and your provider answer, but " + Address(input.Target, "the address you chose") + " does not: the problem is further out on the internet.", "nothing to fix at home. Check again later, or choose another address in " + TargetSetting + ".");
            }
        }
        return new(place, "poor", Subject(input, place) + " " + Aspect(run, true) + ".", NextFor(input, place, run));
    }

    private static string Subject(CheckInput input, ProblemPlace place) => place switch
    {
        ProblemPlace.WiFi => "Your Wi-Fi to the router",
        ProblemPlace.Cable => "Your cable to the router",
        ProblemPlace.Adapter => "The link between this PC and the router",
        ProblemPlace.Provider => NetworkAddress.HopKind(input.Hop) == "private"
            ? "The link from your router to the next router (a second router, or your provider's modem)"
            : "The line from your router to your provider",
        _ => "The internet past your provider (to " + Address(input.Target, "the address you chose") + ")",
    };

    // what is wrong, in the order the tooltip's limits are checked: loss, then jitter, then delay
    private static string Aspect(ProbeRun run, bool poor)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        if (run.LossPercent >= (poor ? 5 : 1)) { return string.Format(c, "is dropping replies ({0} of {1} lost)", run.Lost, run.Sent); }
        if (run.Jitter >= (poor ? 50 : 20)) { return "is uneven (replies vary by " + Quality.FormatMs(run.Jitter) + " on average)"; }
        return (poor ? "is slow" : "is a little slow") + " (replies take " + Quality.FormatMs(run.Median) + ")";
    }

    private static string NextFor(CheckInput input, ProblemPlace place, ProbeRun run) => place switch
    {
        ProblemPlace.WiFi => IsSlowBand(input.WiFiBand)
            ? "move closer to the router, join its 5 GHz network if it has one, or try a cable."
            : "move closer to the router or try a cable.",
        ProblemPlace.Cable => "try another cable, or another socket on the router.",
        ProblemPlace.Adapter => "if this PC uses Wi-Fi, move closer to the router; if it uses a cable, try another one.",
        ProblemPlace.Provider => NetworkAddress.HopKind(input.Hop) == "private"
            ? "restart both routers; if it keeps happening, " + ProviderNote + "."
            : "restart the router and modem; if it keeps happening, " + ProviderNote + ".",
        _ => run.Level == "poor"
            ? "nothing to fix at home. Check again later, or choose another address in " + TargetSetting + "."
            : "nothing to fix at home; it is often busier in the evening.",
    };

    private static bool IsSlowBand(string? band) => !string.IsNullOrEmpty(band) && band.StartsWith("2.4", StringComparison.Ordinal);

    private static string Answered(CheckInput input, ProbeRun? router, ProbeRun? hop, ProbeRun? target)
    {
        var parts = new List<string>();
        if (router is not null) { parts.Add("the router"); }
        if (hop is not null) { parts.Add("your provider"); }
        if (target is not null) { parts.Add(Address(input.Target, "the address you chose")); }
        if (parts.Count == 0) { return "website names are found"; }
        string who = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
        return who + " answered quickly, with no replies lost";
    }

    private static string Address(string? address, string none) => string.IsNullOrEmpty(address) ? none : address;

    private static string LegLine(string name, string? address, ProbeRun? run)
    {
        string head = string.IsNullOrEmpty(address) ? name : name + " (" + address + ")";
        if (run is null || run.Sent == 0) { return head + ": not measured"; }
        if (run.Silent) { return string.Format(CultureInfo.CurrentCulture, "{0}: sent {1}, lost {1}, no answer", head, run.Sent); }
        return string.Format(CultureInfo.CurrentCulture, "{0}: sent {1}, lost {2}, slowest {3}, jitter {4}", head, run.Sent, run.Lost, Quality.FormatMs(run.Slowest), Quality.FormatMs(run.Jitter));
    }

    private static string Connection(CheckInput input)
    {
        if (!input.AdapterUp) { return "not connected"; }
        var parts = new List<string>
        {
            input.Link switch
            {
                LinkKind.WiFi => string.IsNullOrEmpty(input.WiFiBand) ? "Wi-Fi" : "Wi-Fi (" + input.WiFiBand + ")",
                LinkKind.Cable => "cable",
                _ => "connected",
            },
        };
        string speed = FormatLinkSpeed(input.LinkBitsPerSecond);
        if (speed.Length > 0) { parts.Add("link speed " + speed); }
        parts.Add(string.IsNullOrEmpty(input.Router) ? "no router address" : "router " + input.Router);
        return string.Join(", ", parts);
    }
}
