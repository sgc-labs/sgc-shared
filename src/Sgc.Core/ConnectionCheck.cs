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
using System.Globalization;

namespace Sgc.Core;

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

    /// <summary>
    /// This PC's network adapter: not connected, or its link to the first router out (the default
    /// gateway) when that link is not Wi-Fi or a cable: mobile broadband, another kind, or a kind not known.
    /// </summary>
    Adapter,

    /// <summary>The Wi-Fi between this PC and the router.</summary>
    WiFi,

    /// <summary>The cable between this PC and the router.</summary>
    Cable,

    /// <summary>
    /// The first router out (the default gateway) itself: the home router on Wi-Fi, a cable or a link
    /// kind not known, or the far end of another kind of link. Never mobile broadband, whose first
    /// router is the mobile network's (<see cref="Provider"/>).
    /// </summary>
    Router,

    /// <summary>
    /// The line from the router to the provider, or the provider's first router; on mobile broadband,
    /// the mobile network itself, from its first router on.
    /// </summary>
    Provider,

    /// <summary>The wider internet, past the provider.</summary>
    Internet,

    /// <summary>Looking up website names (DNS), with every measured leg answering.</summary>
    NameLookup,
}

/// <summary>
/// One leg of a check: the probes sent, each the time in ms its answer took, or below 0 (or not a
/// finite number) for none, in the order they were sent (issue sgc-labs/MALP#5).
/// </summary>
public sealed class ProbeRun
{
    /// <summary>
    /// With at least this many sent, one lost reply alone rates no worse than fair: with 20 probes it
    /// is already 5%, which the tooltip calls poor, and a sound line can lose one.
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
        if (ok.Count == 0) { Median = -1; Slowest = -1; Jitter = -1; return; }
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

    /// <summary>The loss the level is rated on: <see cref="LossPercent"/>, except that one lost reply of <see cref="OneLostFrom"/> or more sent counts as 1% (fair).</summary>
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

/// <summary>
/// What "Check connection" measured (issue sgc-labs/MALP#5): the adapter, then 20 probes to the router, 20 to
/// the provider's first router, 20 to a public address only when one was chosen, and one name
/// lookup. A leg that was not measured is null.
/// </summary>
public sealed record CheckInput
{
    /// <summary>The adapter that reaches the internet is connected.</summary>
    public bool AdapterUp { get; init; }

    /// <summary>How this PC reaches the router: Wi-Fi, a cable (Wired), mobile broadband, or another kind or not known.</summary>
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

    /// <summary>
    /// The probes to the provider's first router: pings, or where it ignores pings, probes whose TTL
    /// runs out there (as the meter does), so a silent run means it answered neither.
    /// </summary>
    public ProbeRun? HopRun { get; init; }

    /// <summary>The public address the person chose; null or empty with none.</summary>
    public string? Target { get; init; }

    /// <summary>The probes to that address.</summary>
    public ProbeRun? TargetRun { get; init; }

    /// <summary>The name lookup: one that reached a DNS server, not this PC's own cache.</summary>
    public DnsResult Dns { get; init; }

    /// <summary>
    /// The DNS server the lookup asked; null or empty when not known. A name found shows the path
    /// past the router works only when this is a public IPv4 address: the router's own DNS can
    /// answer from its cache with the line down. An IPv6 server proves nothing, even a public one:
    /// many routers hand out their own global IPv6 address as the DNS server, so it cannot be told
    /// apart from the router.
    /// </summary>
    public string? DnsServer { get; init; }
}

/// <summary>
/// The check's answer: where a problem starts, 'good', 'fair' or 'poor' ('' when nothing was
/// measured), the verdict in plain words, and the next step ('' with none).
/// </summary>
public sealed record CheckVerdict(ProblemPlace Place, string Level, string Text, string Next);

/// <summary>
/// "Check connection" (issue sgc-labs/MALP#5): says where a problem starts. Loss, jitter or delay on the path
/// shows on every leg after it, so a poor leg's problem begins at the nearest leg with the same
/// trouble (loss with loss, jitter with jitter, delay with delay; one lost reply alone is not
/// loss), or at the poor leg itself; any nearer leg with another trouble is named as a separate,
/// smaller problem. A poor leg further out is named too ("Further out it is worse"), with its own
/// next step unless it is out on the internet, when it adds trouble of its own: another trouble,
/// loss clearly more than the legs nearer in (the path would hardly lose so many at their rate,
/// where again one lost reply alone is not loss), or jitter or delay at least the fair limit more
/// than theirs; the trouble that began nearer in is said first, then loss of its own. Otherwise
/// its figure is put down to the leg nearer in. A line that is down further out (to the provider,
/// or past the router with no provider router found) leads, as no poor leg nearer in can explain
/// every reply lost: that leg follows as the smaller problem, its step after the line's; an
/// address on the internet that does not answer is named after the poor leg. A leg whose trouble
/// a later good leg clearly does not share (for loss, the later legs would hardly lose nothing if
/// the path lost replies at that rate) is only that device putting pings to itself last (provider
/// routers often do), and is set aside. A leg that answers nothing while a leg after it answers,
/// or a public DNS server finds a name, only ignores the probes and is left out. Levels follow the
/// tooltip's rules (<see cref="Quality.Summary"/>), except that one lost reply alone rates fair
/// (<see cref="ProbeRun.RatedLoss"/>).
/// </summary>
public static class ConnectionCheck
{
    /// <summary>Where the internet side is measured against a public address, in a connection monitor's Settings.</summary>
    public const string TargetSetting = "Settings > Connection quality > Measure the internet side against";

    private const string ProviderNote = "contact your provider and give them this check (Copy for your provider)";

    // the first router out of another kind of link (not Wi-Fi, a cable or mobile broadband), which need not be a home router
    private const string OtherEnd = "the far end of this PC's link";

    // a mobile link that has no way out: there is no home router to restart, only the link, the signal, the PC and its modem
    private const string MobileAgain = "disconnect mobile broadband and connect it again; if that does not help, move this PC or its modem to where the signal is stronger, or restart them.";

    // below this chance that the later legs lost so few replies were the path itself losing them, a leg's loss is its own
    private const double SetAsideChance = 0.05;

    // the tooltip's fair limits for jitter and delay (Quality.Summary), and its poor ones
    private const double FairJitter = 20;
    private const double FairDelay = 50;
    private const double PoorJitter = 50;
    private const double PoorDelay = 150;

    private enum LegKind { Router, Hop, Target }

    // what is wrong with a leg, in the order the tooltip's limits are checked
    [Flags]
    private enum Trouble { None = 0, Loss = 1, Jitter = 2, Delay = 4 }

    private sealed record Leg(LegKind Kind, ProblemPlace Place, ProbeRun Run);

    /// <summary>The verdict for what was measured.</summary>
    public static CheckVerdict Judge(CheckInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!input.AdapterUp)
        {
            // Wired also covers the virtual adapters Windows reports as Ethernet, such as TAP-based VPNs
            // and Hyper-V's vEthernet (LinkKind.Wired), so the advice may name a cable for them
            string next = input.Link switch
            {
                LinkKind.WiFi => "turn Wi-Fi on and join your network.",
                LinkKind.Wired => "check the network cable is plugged in at both ends.",
                LinkKind.Mobile => "check flight mode is off, mobile broadband is turned on and there is a signal.",
                LinkKind.Other => "connect to your network again.",
                _ => "turn Wi-Fi on, or plug in the network cable.",
            };
            return new(ProblemPlace.Adapter, "poor", "This PC is not connected to a network.", next);
        }
        if (string.IsNullOrEmpty(input.Router))
        {
            // point-to-point links (PPP, tunnels, perhaps some mobile broadband adapters) can work with no
            // router address at all, and are then wrongly told they have no way out: issue sgc-labs/MALP#1
            switch (input.Link)
            {
                // a mobile link has no home router to restart: its way out is the mobile network's
                case LinkKind.Mobile:
                    return new(ProblemPlace.Provider, "poor", "This PC is connected, but the mobile network gave it no way to the internet (no router address).", MobileAgain);
                // nor need another kind of link have one: its way out is the far end of that link
                case LinkKind.Other:
                    return new(ProblemPlace.Router, "poor", "This PC is connected, but " + OtherEnd + " gave it no way to the internet (no router address).", "disconnect and connect again.");
            }
            // Wired includes TAP VPNs and Hyper-V's vEthernet (see above), so they are told about a cable too
            string again = input.Link switch
            {
                LinkKind.WiFi => "turn Wi-Fi off and on again",
                LinkKind.Wired => "unplug the cable and plug it in again",
                _ => "disconnect and connect again",
            };
            return new(ProblemPlace.Router, "poor", "This PC is connected, but the router gave it no way to the internet (no router address).", again + "; if that does not help, restart the router.");
        }

        ProbeRun? router = Measured(input.RouterRun);
        ProbeRun? hop = Measured(input.HopRun);
        ProbeRun? target = Measured(input.TargetRun);
        bool anyMeasured = router is not null || hop is not null || target is not null;
        bool found = input.Dns == DnsResult.Resolved;
        // only a public DNS server shows the path past the router works; the router's own answers from its cache
        bool foundPast = found && NetworkAddress.IsPublicIPv4(input.DnsServer);
        bool foundAtRouter = foundPast || (found && string.Equals(input.DnsServer, input.Router, StringComparison.OrdinalIgnoreCase));
        // no ping answered at all while a public DNS server answers: pings are blocked (a firewall or VPN), not the line
        if (foundPast && (router is null || router.Silent) && (hop is null || hop.Silent) && (target is null || target.Silent)) { router = null; hop = null; target = null; }
        // a leg that answers nothing while a later one answers only ignores the probes
        if (hop is { Silent: true } && (target is { Silent: false } || foundPast)) { hop = null; }
        if (router is { Silent: true } && (hop is { Silent: false } || target is { Silent: false } || foundAtRouter)) { router = null; }
        bool routerAnswers = router is { Silent: false } || foundAtRouter;
        bool hopKnown = hop is not null;

        var legs = new List<Leg>();
        if (router is not null) { legs.Add(new(LegKind.Router, LocalPlace(input.Link), router)); }
        if (hop is not null) { legs.Add(new(LegKind.Hop, ProblemPlace.Provider, hop)); }
        if (target is not null) { legs.Add(new(LegKind.Target, hopKnown ? ProblemPlace.Internet : ProblemPlace.Provider, target)); }
        if (legs.Count == 0)
        {
            if (input.Dns == DnsResult.Failed) { return new(ProblemPlace.NameLookup, "poor", "Website names are not being found (DNS).", DnsNext(input.Link)); }
            if (!found) { return new(ProblemPlace.None, string.Empty, "Nothing could be measured.", "check again in a minute."); }
            if (!anyMeasured) { return new(ProblemPlace.None, string.Empty, "Website names are found, but nothing was timed.", "check again in a minute."); }
            string unanswered = foundPast
                ? "Website names are found, so the connection works, but no ping was answered, so its quality could not be measured."
                : "Website names are found, but no ping was answered, so the connection could not be measured.";
            return new(ProblemPlace.None, string.Empty, unanswered, "if this PC uses a firewall or VPN, check that it lets pings through.");
        }

        // trouble that the good legs after it clearly do not share belongs to that device, not the path
        var counted = new List<Leg>();
        var asides = new List<Leg>();
        for (int i = 0; i < legs.Count; i++)
        {
            (IsAside(legs[i], legs.Skip(i + 1).Where(l => l.Run.Level == "good").ToList()) ? asides : counted).Add(legs[i]);
        }
        string notes = string.Concat(asides.Select(a => " " + Device(input, a) + " " + Aspect(a.Run, a.Run.Level == "poor") + ", but replies from further out are fine, so it only puts pings to itself last, which is normal."));

        Leg? poor = counted.FirstOrDefault(l => l.Run.Level == "poor");
        if (poor is { Run.Silent: true }) { return Poor(input, poor, hopKnown, routerAnswers, foundPast, notes); }   // a line that is down outweighs a fair leg nearer in
        // a line that is down further out leads too: a poor leg nearer in cannot explain every reply lost, so it follows
        // as the smaller problem, with its step after the line's (an address out on the internet that does not answer
        // is not the line, and is only named after the poor leg below)
        Leg? down = counted.FirstOrDefault(l => l.Run.Silent);
        if (poor is not null && down is not null && Poor(input, down, hopKnown, routerAnswers, foundPast, string.Empty) is { Place: not ProblemPlace.Internet } line)
        {
            List<Leg> before = counted.Take(counted.IndexOf(down)).Where(l => l.Run.Level == "poor").ToList();
            string lead = line.Text + string.Concat(before.Select(l => " " + Smaller(input, l, hopKnown)));
            var lineSteps = new List<string> { line.Next };
            foreach (string step in before.Select(l => NextFor(input, l))) { AddStep(input.Link, lineSteps, step); }
            return new(line.Place, "poor", lead + notes, JoinSteps(lineSteps, "nearer in"));
        }
        if (poor is not null)
        {
            int at = counted.IndexOf(poor);
            Trouble trouble = Troubles(poor.Run, true);
            List<Leg> nearer = counted.Take(at).Where(l => l.Run.Level != "good").ToList();   // only fair: the first poor leg is this one
            // the problem begins at the nearest leg with the same trouble; one with another trouble is a separate, smaller one
            Leg begin = nearer.FirstOrDefault(l => (PathTrouble(l.Run) & trouble) != Trouble.None) ?? poor;
            Trouble same = PathTrouble(begin.Run) & trouble;
            string said = Subject(input, begin, hopKnown) + " " + (begin == poor ? Aspect(poor.Run, true) : Aspect(begin.Run, false, same)) + ".";
            // legs further out that are poor with trouble of their own (or down), each named, nearest first
            var further = new List<Leg>();
            foreach (Leg l in counted.Skip(counted.IndexOf(begin) + 1))
            {
                if (l.Run.Level != "poor") { continue; }
                Trouble own = l.Run.Silent ? Trouble.Loss : Own(l, counted.TakeWhile(n => n != l));
                if (own == Trouble.None)
                {
                    // the poor leg's figure comes from the trouble that begins nearer in, not from its own part of the path
                    if (l == poor) { said += " That makes replies from " + From(input, l) + " " + Too(l.Run, same) + "."; }
                    continue;
                }
                // a leg here that answers nothing is an address out on the internet: a line that is down led above
                string part = l.Run.Silent ? Address(input.Target, "the address you chose") + " does not answer" : Lower(Subject(input, l, hopKnown)) + " " + Further(l.Run, own, l == poor ? own & same : Trouble.None);
                said += (further.Count == 0 ? " Further out it is worse: " : " Beyond that, ") + part + ".";
                further.Add(l);
                if (l.Run.Silent) { break; }   // nothing past a leg that answers nothing answered
            }
            // every fair leg nearer in than where it begins, which does not share its trouble (the poor leg is never among them)
            said += string.Concat(nearer.TakeWhile(l => l != begin).Select(l => " " + Smaller(input, l, hopKnown)));
            var steps = new List<string> { NextFor(input, begin) };
            // each further leg's own step too, unless it is out on the internet (nothing to do at home), already given,
            // or another way of reconnecting (merged into the step that already says so, issue sgc-labs/Chappaai#140)
            foreach (Leg l in further)
            {
                if (Poor(input, l, hopKnown, routerAnswers, foundPast, string.Empty) is { Place: not ProblemPlace.Internet } f) { AddStep(input.Link, steps, f.Next); }
            }
            string next = JoinSteps(steps, "further out");
            if (steps.Count == 1 && further.Any(l => !l.Run.Silent)) { next += " Then check again."; }
            return new(begin.Place, "poor", said + notes, next);
        }
        if (input.Dns == DnsResult.Failed)
        {
            return new(ProblemPlace.NameLookup, "poor", "Your connection answers, but website names are not being found (DNS)." + notes, DnsNext(input.Link));
        }
        // only fair from here: a leg with real trouble comes before one that only lost one reply
        Leg? start = counted.FirstOrDefault(l => PathTrouble(l.Run) != Trouble.None) ?? counted.FirstOrDefault(l => l.Run.Level != "good");
        if (start is not null)
        {
            string said = Subject(input, start, hopKnown) + " " + Aspect(start.Run, false, PathTrouble(start.Run)) + ".";
            said += string.Concat(counted.Take(counted.IndexOf(start)).Where(l => l.Run.Level != "good").Select(l => " " + Smaller(input, l, hopKnown)));
            // one lost reply is no reason yet to move the PC, change cables or call the provider
            string next = PathTrouble(start.Run) == Trouble.None && start.Place != ProblemPlace.Internet
                ? "nothing to do yet: check again later, and if replies keep being lost, " + NextFor(input, start)
                : NextFor(input, start);
            return new(start.Place, "fair", said + notes, next);
        }

        string text = "Your connection is good: " + Answered(input, counted) + "." + notes;
        if (hop is null && target is null)
        {
            text += input.Link == LinkKind.Mobile
                ? " The internet side was not measured: the mobile network's routers past the first one do not answer."
                : " The internet side was not measured: your provider's routers do not answer.";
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
        lines.Add(LegLine(Upper(Gateway(input.Link, "the router")), input.Router, input.RouterRun));
        lines.Add(LegLine(input.Link == LinkKind.Mobile ? "The mobile network's next router" : "Your provider's first router", input.Hop, input.HopRun));
        if (!string.IsNullOrEmpty(input.Target) || input.TargetRun is not null) { lines.Add(LegLine("The address you chose", input.Target, input.TargetRun)); }
        if (input.Dns != DnsResult.NotTried) { lines.Add("Website names (DNS): " + (input.Dns == DnsResult.Resolved ? "found" : "not found")); }
        lines.Add("This PC's connection: " + Connection(input));
        return lines;
    }

    /// <summary>The report as one text for the clipboard, a line each.</summary>
    public static string CopyText(CheckInput input, CheckVerdict verdict) => string.Join("\r\n", Report(input, verdict));

    /// <summary>A link speed in words: '866 Mbps', '2.5 Gbps'; '' when not known.</summary>
    public static string FormatLinkSpeed(long bitsPerSecond)
    {
        if (bitsPerSecond <= 0) { return string.Empty; }
        CultureInfo c = CultureInfo.CurrentCulture;
        // the unit is chosen after rounding, so 999,999,999 is '1 Gbps', not '1,000 Mbps'
        if (Math.Round(bitsPerSecond / 1e6, MidpointRounding.AwayFromZero) >= 1000) { return FrameworkNumber.Format(bitsPerSecond / 1e9, "0.#", c) + " Gbps"; }
        if (Math.Round(bitsPerSecond / 1e3, MidpointRounding.AwayFromZero) >= 1000) { return FrameworkNumber.Format(bitsPerSecond / 1e6, "N0", c) + " Mbps"; }
        return FrameworkNumber.Format(bitsPerSecond / 1e3, "N0", c) + " kbps";
    }

    private static ProbeRun? Measured(ProbeRun? run) => run is { Sent: > 0 } ? run : null;

    // Wired includes TAP VPNs and Hyper-V's vEthernet (LinkKind.Wired), so trouble on them is put on the cable;
    // mobile broadband and other kinds have no place of their own, and their wording follows input.Link
    private static ProblemPlace LocalPlace(LinkKind link) => link switch
    {
        LinkKind.WiFi => ProblemPlace.WiFi,
        LinkKind.Wired => ProblemPlace.Cable,
        _ => ProblemPlace.Adapter,
    };

    private static CheckVerdict Poor(CheckInput input, Leg leg, bool hopKnown, bool routerAnswers, bool foundPast, string notes)
    {
        if (leg.Run.Silent)
        {
            LinkKind link = input.Link;
            bool home = link is not (LinkKind.Mobile or LinkKind.Other);
            string gateway = Gateway(link, "your router");
            string past = routerAnswers ? Upper(gateway) + " answers, but nothing past it does" : "Nothing past " + gateway + " answers";
            string line = link == LinkKind.Mobile ? "the mobile network's way to the internet" : "the line to your provider";
            string target = Address(input.Target, "the address you chose");
            string further = NothingToFix(link) + ". Check again later, or choose another address in " + TargetSetting + ".";
            switch (leg.Kind)
            {
                case LegKind.Router:
                    return link switch
                    {
                        LinkKind.Mobile => new(ProblemPlace.Provider, "poor", "The mobile network's first router is not answering." + notes, MobileAgain),
                        LinkKind.Other => new(ProblemPlace.Router, "poor", Upper(OtherEnd) + " is not answering." + notes, "disconnect and connect again."),
                        _ => new(ProblemPlace.Router, "poor", "Your router is not answering." + notes, "restart the router: turn it off, wait 30 seconds and turn it on again."),
                    };
                case LegKind.Hop:
                    return new(ProblemPlace.Provider, "poor", past + ": " + line + " is down." + notes, (home ? "check the router's internet light and restart the router and modem" : Reconnect(link)) + "; if it stays down, " + Contact(link) + ".");
                default:
                    if (hopKnown)
                    {
                        string who = link == LinkKind.Mobile ? "The mobile network answers" : routerAnswers ? Upper(gateway) + " and your provider answer" : "Your provider answers";
                        return new(ProblemPlace.Internet, "poor", who + ", but " + target + " does not: the problem is further out on the internet." + notes, further);
                    }
                    if (foundPast)
                    {
                        return new(ProblemPlace.Internet, "poor", "Website names are found, so " + line + " works, but " + target + " does not answer: the problem is further out on the internet." + notes, further);
                    }
                    return new(ProblemPlace.Provider, "poor", past + ": " + line + ", or the internet past it, is down." + notes, (home ? "restart the router and modem" : Reconnect(link)) + "; if it stays down, " + Contact(link) + ".");
            }
        }
        return new(leg.Place, "poor", Subject(input, leg, hopKnown) + " " + Aspect(leg.Run, true) + "." + notes, NextFor(input, leg));
    }

    private static string Subject(CheckInput input, Leg leg, bool hopKnown) => leg.Kind switch
    {
        LegKind.Router => leg.Place switch
        {
            ProblemPlace.WiFi => "Your Wi-Fi to the router",
            ProblemPlace.Cable => "Your cable to the router",
            _ => input.Link switch
            {
                LinkKind.Mobile => "Your mobile broadband connection",
                LinkKind.Other => "This PC's link to its far end",
                _ => "The link between this PC and the router",
            },
        },
        // a mobile network's own routers often have private addresses, so a private one is no second home router there
        LegKind.Hop => input.Link switch
        {
            LinkKind.Mobile => "The mobile network past its first router",
            LinkKind.Other => NetworkAddress.HopKind(input.Hop) == "private"
                ? "The line from " + OtherEnd + " to the next router"
                : "The line from " + OtherEnd + " to your provider",
            _ => NetworkAddress.HopKind(input.Hop) == "private"
                ? "The link from your router to the next router (a second router, or your provider's modem)"
                : "The line from your router to your provider",
        },
        _ => hopKnown
            ? "The internet past " + (input.Link == LinkKind.Mobile ? "the mobile network" : "your provider") + " (to " + Address(input.Target, "the address you chose") + ")"
            : "The connection past " + Gateway(input.Link, "your router") + " (to " + Address(input.Target, "the address you chose") + ")",
    };

    // the device itself, for a leg set aside (only the router or the provider's router can be: the target has nothing after it)
    private static string Device(CheckInput input, Leg leg) => leg.Kind == LegKind.Router
        ? Upper(Gateway(input.Link, "the router"))
        : input.Link switch
        {
            LinkKind.Mobile => "The mobile network's next router",
            LinkKind.Other => NetworkAddress.HopKind(input.Hop) == "private" ? "The next router" : "Your provider's first router",
            _ => NetworkAddress.HopKind(input.Hop) == "private" ? "The next router (a second router, or your provider's modem)" : "Your provider's first router",
        };

    // the first router out of this PC (its default gateway) as the texts name it: 'home' (the home router) on Wi-Fi, a
    // cable or a link kind not known; the mobile network's first router on mobile broadband; the far end of another kind
    private static string Gateway(LinkKind link, string home) => link switch
    {
        LinkKind.Mobile => "the mobile network's first router",
        LinkKind.Other => OtherEnd,
        _ => home,
    };

    // the first step for a mobile or other link whose line further out is down or lossy: there is no home router to restart
    private static string Reconnect(LinkKind link) => link == LinkKind.Mobile ? "disconnect mobile broadband and connect it again" : "disconnect and connect again";

    // who to give the check to: on mobile broadband, the mobile carrier (the button keeps its one name)
    private static string Contact(LinkKind link) => link == LinkKind.Mobile ? "contact your mobile carrier and give them this check (Copy for your provider)" : ProviderNote;

    // the step when names are not found: the home router often answers them, a mobile or other link gets its DNS from the far end
    private static string DnsNext(LinkKind link) => (link is LinkKind.Mobile or LinkKind.Other ? Reconnect(link) : "restart the router") + "; if it keeps happening, " + Contact(link) + ".";

    // nothing on this side of the problem to fix: away from home on a mobile or other link, 'at home' would not fit
    private static string NothingToFix(LinkKind link) => link is LinkKind.Mobile or LinkKind.Other ? "nothing to fix on your side" : "nothing to fix at home";

    private static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static string Upper(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    // what is wrong with a run at the fair (or poor) limits of the tooltip; a run that answered nothing only loses
    private static Trouble Troubles(ProbeRun run, bool poor)
    {
        if (run.Silent) { return Trouble.Loss; }
        Trouble t = Trouble.None;
        if (run.RatedLoss >= (poor ? 5 : 1)) { t |= Trouble.Loss; }
        if (run.Jitter >= (poor ? PoorJitter : FairJitter)) { t |= Trouble.Jitter; }
        if (run.Median >= (poor ? PoorDelay : FairDelay)) { t |= Trouble.Delay; }
        return t;
    }

    private static bool OneLost(ProbeRun run) => run.Lost == 1 && run.Sent >= ProbeRun.OneLostFrom;

    // a run's fair trouble that would show on the path, where one lost reply alone is not loss (a sound line can lose one)
    private static Trouble PathTrouble(ProbeRun run) => OneLost(run) ? Troubles(run, false) & ~Trouble.Loss : Troubles(run, false);

    // a leg is set aside when the good legs after it clearly do not share its trouble: always for jitter and delay,
    // and for loss only when they would hardly have lost so few were the path losing replies at this leg's rate
    private static bool IsAside(Leg leg, List<Leg> laterGood)
    {
        if (leg.Run.Level == "good" || leg.Run.Silent || laterGood.Count == 0) { return false; }
        if ((Troubles(leg.Run, false) & Trouble.Loss) == Trouble.None) { return true; }
        return ChanceOfAtMost(laterGood.Sum(l => l.Run.Lost), laterGood.Sum(l => l.Run.Sent), leg.Run.LossPercent / 100) < SetAsideChance;
    }

    // what a poor leg adds of its own to the legs nearer in, which it measures through: loss clearly more than theirs
    // (the path would hardly lose so many were it losing replies at the worst of their rates), or jitter or delay at
    // least the tooltip's fair limit more than theirs, so that leg alone would rate at least fair. As on the path, one
    // lost reply alone nearer in is not loss, so it never hides loss further out
    private static Trouble Own(Leg leg, IEnumerable<Leg> nearer)
    {
        List<ProbeRun> runs = nearer.Select(l => l.Run).Where(r => !r.Silent).ToList();
        Trouble t = Troubles(leg.Run, true);
        double rate = runs.Where(r => !OneLost(r)).Select(r => r.LossPercent / 100).DefaultIfEmpty(0).Max();
        if (t.HasFlag(Trouble.Loss) && ChanceOfAtLeast(leg.Run.Lost, leg.Run.Sent, rate) >= SetAsideChance) { t &= ~Trouble.Loss; }
        if (t.HasFlag(Trouble.Jitter) && runs.Count > 0 && leg.Run.Jitter - runs.Max(r => r.Jitter) < FairJitter) { t &= ~Trouble.Jitter; }
        if (t.HasFlag(Trouble.Delay) && runs.Count > 0 && leg.Run.Median - runs.Max(r => r.Median) < FairDelay) { t &= ~Trouble.Delay; }
        return t;
    }

    // the chance of at least this many lost of so many sent, each lost with chance p
    private static double ChanceOfAtLeast(int lost, int sent, double p)
    {
        if (lost <= 0 || p >= 1) { return 1; }
        if (p <= 0) { return 0; }
        return Math.Max(0, 1 - ChanceOfAtMost(lost - 1, sent, p));
    }

    // the chance of at most this many lost of so many sent, each lost with chance p (0 < p < 1)
    private static double ChanceOfAtMost(int lost, int sent, double p)
    {
        double sum = 0;
        double term = Math.Pow(1 - p, sent);
        for (int k = 0; k <= lost && k <= sent; k++)
        {
            sum += term;
            term *= (sent - k) / (k + 1.0) * p / (1 - p);
        }
        return Math.Min(sum, 1);
    }

    // a poor leg further out, after its subject: the trouble that began nearer in first ('shared', of its own trouble),
    // then loss of its own that the nearer leg does not share, the more serious; otherwise its own trouble
    private static string Further(ProbeRun run, Trouble own, Trouble shared)
    {
        if (shared == Trouble.None) { return Aspect(run, true, own); }
        string said = Aspect(run, true, shared);
        return (own & ~shared).HasFlag(Trouble.Loss) ? said + " and " + Aspect(run, true, Trouble.Loss) : said;
    }

    // a fair leg nearer in than where the problem begins, which does not share its trouble, or a poor leg nearer in than
    // a line that is down
    private static string Smaller(CheckInput input, Leg leg, bool hopKnown)
    {
        string who = "Nearer in, " + Lower(Subject(input, leg, hopKnown));
        if (leg.Run.Level == "poor") { return who + " " + Aspect(leg.Run, true) + "; that is a separate, smaller problem."; }
        Trouble own = PathTrouble(leg.Run);
        return own == Trouble.None
            ? string.Format(CultureInfo.CurrentCulture, "{0} lost one reply of {1}, which a sound connection can do.", who, leg.Run.Sent)
            : who + " " + Aspect(leg.Run, false, own) + "; that is a separate, smaller problem.";
    }

    // where replies further out come from, after 'replies from'
    private static string From(CheckInput input, Leg leg) => leg.Kind switch
    {
        LegKind.Router => Gateway(input.Link, "the router"),
        LegKind.Hop when input.Link == LinkKind.Mobile => "the mobile network's next router",
        LegKind.Hop => NetworkAddress.HopKind(input.Hop) == "private" ? "the next router" : "your provider",
        _ => Address(input.Target, "the address you chose"),
    };

    // replies further out that have the same trouble only because of a leg nearer in (the first of 'which' that applies)
    private static string Too(ProbeRun run, Trouble which)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        if (which.HasFlag(Trouble.Loss)) { return string.Format(c, "go missing too ({0} of {1} lost)", run.Lost, run.Sent); }
        if (which.HasFlag(Trouble.Jitter)) { return "uneven too (they vary by " + Quality.FormatMs(run.Jitter) + " on average)"; }
        return "slow too (they take " + Quality.FormatMs(run.Median) + ")";
    }

    // what is wrong, in the order the tooltip's limits are checked: loss, then jitter, then delay (of those in 'which', when any applies)
    private static string Aspect(ProbeRun run, bool poor, Trouble which = Trouble.Loss | Trouble.Jitter | Trouble.Delay)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        Trouble t = Troubles(run, poor) & which;
        if (t == Trouble.None) { t = Troubles(run, poor); }
        if (t.HasFlag(Trouble.Loss)) { return string.Format(c, "is dropping replies ({0} of {1} lost)", run.Lost, run.Sent); }
        if (t.HasFlag(Trouble.Jitter)) { return "is uneven (replies vary by " + Quality.FormatMs(run.Jitter) + " on average)"; }
        return (poor ? "is slow" : "is a little slow") + " (replies take " + Quality.FormatMs(run.Median) + ")";
    }

    private static string JoinSteps(List<string> steps, string where) =>
        steps[0] + string.Concat(steps.Skip(1).Select(t => " Then check again. If the problem " + where + " remains, " + t));

    // adds a step unless it is already there; two steps that both end in "disconnect and connect again" (the nearer one plain,
    // the other with "; if it keeps happening, ...") become one sentence, so the reconnect is not said twice (issue sgc-labs/Chappaai#140)
    private static void AddStep(LinkKind link, List<string> steps, string step)
    {
        string r = Reconnect(link);
        int ib = step.IndexOf(r, StringComparison.Ordinal);
        for (int i = 0; i < steps.Count; i++)
        {
            if (steps[i] == step) { return; }
            int ia = steps[i].IndexOf(r, StringComparison.Ordinal);
            if (ia < 0 || ib < 0) { continue; }
            string pa = steps[i][..ia], ta = steps[i][(ia + r.Length)..], pb = step[..ib], tb = step[(ib + r.Length)..];
            bool tailsFit = ta == tb || ta == "." || tb == ".";
            bool prefixesFit = pa.Length == 0 || pb.Length == 0 || pa == pb;
            if (!tailsFit || !prefixesFit) { continue; }
            steps[i] = (pa.Length >= pb.Length ? pa : pb) + r + (ta == "." ? tb : ta);
            return;
        }
        steps.Add(step);
    }

    private static string NextFor(CheckInput input, Leg leg) => leg.Place switch
    {
        ProblemPlace.WiFi => IsSlowBand(input.WiFiBand)
            ? "move closer to the router, join its 5 GHz network if it has one, or try a cable."
            : "move closer to the router or try a cable.",
        ProblemPlace.Cable => "try another cable, or another socket on the router.",
        ProblemPlace.Adapter => input.Link switch
        {
            LinkKind.Mobile => "check the signal: move this PC or its modem to where it is stronger, or disconnect mobile broadband and connect it again.",
            LinkKind.Other => "disconnect and connect again.",
            _ => "if this PC uses Wi-Fi, move closer to the router; if it uses a cable, try another one.",
        },
        // a mobile or other link has no home router or modem to restart, only the link itself
        ProblemPlace.Provider when input.Link is LinkKind.Mobile or LinkKind.Other => Reconnect(input.Link) + "; if it keeps happening, " + Contact(input.Link) + ".",
        ProblemPlace.Provider => leg.Kind == LegKind.Hop && NetworkAddress.HopKind(input.Hop) == "private"
            ? "restart both routers; if it keeps happening, " + ProviderNote + "."
            : "restart the router and modem; if it keeps happening, " + ProviderNote + ".",
        _ => leg.Run.Level == "poor"
            ? NothingToFix(input.Link) + ". Check again later, or choose another address in " + TargetSetting + "."
            : NothingToFix(input.Link) + "; it is often busier in the evening.",
    };

    private static bool IsSlowBand(string? band) => !string.IsNullOrEmpty(band) && band.StartsWith("2.4", StringComparison.Ordinal);

    private static string Answered(CheckInput input, List<Leg> legs)
    {
        List<string> parts = legs.Select(l => l.Kind switch
        {
            LegKind.Router => Gateway(input.Link, "the router"),
            LegKind.Hop => input.Link == LinkKind.Mobile ? "the mobile network's next router" : "your provider",
            _ => Address(input.Target, "the address you chose"),
        }).ToList();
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
                LinkKind.Wired => "cable",
                LinkKind.Mobile => "mobile broadband",
                LinkKind.Other => "another kind of connection (not Wi-Fi or a cable)",
                _ => "connected",
            },
        };
        string speed = FormatLinkSpeed(input.LinkBitsPerSecond);
        if (speed.Length > 0) { parts.Add("link speed " + speed); }
        parts.Add(string.IsNullOrEmpty(input.Router) ? "no router address" : "router " + input.Router);
        return string.Join(", ", parts);
    }
}
