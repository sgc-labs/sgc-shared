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
using System.Text;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// What the elevated helper tells its support log (issue sgc-labs/Chappaai#180). Every parameter is a number or a member of a closed enum
/// (<see cref="SupportOp"/>, <see cref="SupportStep"/>, <see cref="SupportError"/>, <see cref="SupportOutcome"/>, <see cref="SupportRefusal"/>), so a
/// path, a user name, an account's SID, a machine name, an address or a port cannot be handed to it: the log is masked by construction, not by
/// looking for what to remove. An implementation never throws.
/// </summary>
public interface ISupportLog
{
    /// <summary>A run of an operation is starting.</summary>
    void RunStarted(SupportOp op);

    /// <summary>A step is about to be done (step <paramref name="number"/> of <paramref name="count"/>).</summary>
    void StepBegan(int number, int count, SupportStep name);

    /// <summary>A step is over: <see cref="SupportError.None"/> when it worked.</summary>
    void StepEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took);

    /// <summary>A step was put back after a failure: <see cref="SupportError.None"/> when it went back.</summary>
    void UndoEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took);

    /// <summary>The run is over: how it came to an end, the helper's exit code and the time the whole run took.</summary>
    void RunEnded(SupportOutcome outcome, int exitCode, TimeSpan took);

    /// <summary>
    /// The run is over, and when a check refused for a reason on the closed list (<see cref="SupportOutcome.Refused"/>) the log is told which one. A log that
    /// does not keep reasons ignores <paramref name="why"/> and writes what <see cref="RunEnded(SupportOutcome, int, TimeSpan)"/> does.
    /// </summary>
    void RunEnded(SupportOutcome outcome, ElevatedWhy why, int exitCode, TimeSpan took) => RunEnded(outcome, exitCode, took);

    /// <summary>The helper did nothing, and why.</summary>
    void Refused(SupportRefusal why);
}

/// <summary>A log that keeps nothing (the helper's folder was not one it may write to, or the log could not be written).</summary>
public sealed class NoSupportLog : ISupportLog
{
    /// <summary>The one instance.</summary>
    public static readonly NoSupportLog Instance = new();

    private NoSupportLog()
    {
    }

    /// <inheritdoc />
    public void RunStarted(SupportOp op)
    {
    }

    /// <inheritdoc />
    public void StepBegan(int number, int count, SupportStep name)
    {
    }

    /// <inheritdoc />
    public void StepEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took)
    {
    }

    /// <inheritdoc />
    public void UndoEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took)
    {
    }

    /// <inheritdoc />
    public void RunEnded(SupportOutcome outcome, int exitCode, TimeSpan took)
    {
    }

    /// <inheritdoc />
    public void RunEnded(SupportOutcome outcome, ElevatedWhy why, int exitCode, TimeSpan took)
    {
    }

    /// <inheritdoc />
    public void Refused(SupportRefusal why)
    {
    }
}

/// <summary>Where the log's bytes are kept, so the log can be tested without a disk.</summary>
public interface ISupportStore : IDisposable
{
    /// <summary>The bytes now kept, or null when there are none (or more than the log ever keeps).</summary>
    byte[]? Read();

    /// <summary>Replaces the bytes kept. Throws when it cannot.</summary>
    void Write(byte[] bytes);

    /// <summary>
    /// Keeps every other writer of the same log out until disposed, so a line is added to what the log holds now (sgc-shared#19); null when another
    /// writer kept it for longer than a short wait. A store only one writer ever has needs none.
    /// </summary>
    IDisposable? Guard() => NoGuard.Instance;
}

/// <summary>The guard of a store that has one writer: nothing to hold.</summary>
internal sealed class NoGuard : IDisposable
{
    public static readonly NoGuard Instance = new();

    private NoGuard()
    {
    }

    public void Dispose()
    {
    }
}

/// <summary>What kind of line an entry is.</summary>
internal enum SupportEntryKind
{
    Run,
    Begin,
    Step,
    Undo,
    End,
    Refused,
}

/// <summary>One line of the log, as values from the closed vocabulary and numbers: nothing else can be written or read back.</summary>
internal readonly record struct SupportEntry(SupportEntryKind Kind, DateTime At, SupportOp Op, int Step, int Of, SupportStep Name, SupportError Error,
    SupportOutcome Outcome, int ExitCode, SupportRefusal Refusal, long Millis, ElevatedWhy Why = ElevatedWhy.None);

/// <summary>
/// The log's text: one line per entry, ASCII, <c>run 2026-12-02T10:15Z SnowflakeSetup</c>, <c>begin 3/8 MakeService</c>,
/// <c>step 3/8 MakeService ok 41</c> (or the kind of failure in place of ok), <c>undo 3/8 MakeService ok 3</c>, <c>end PutBack exit=1 1250</c> (a run that a check refused ends <c>end Refused exit=1 40 why=ProxyExists</c>),
/// <c>refused 2026-12-02T10:15Z NotTheApp</c>. Reading is strict: a line that is not exactly one of these is dropped, so what a file holds,
/// even one someone edited, can never carry text through into a report.
/// </summary>
internal static partial class SupportLogFormat
{
    /// <summary>The most bytes the log keeps; the oldest runs are dropped whole to stay under it.</summary>
    public const int MaxBytes = 32 * 1024;

    private const int MostSteps = 100;
    private const string UnknownWhy = "Unknown";
    private const long MostMillis = 86_400_000;   // a day: anything longer is a clock gone wrong
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm'Z'";

    /// <summary>The line for an entry, without its end of line.</summary>
    public static string Render(SupportEntry e) => e.Kind switch
    {
        SupportEntryKind.Run => $"run {Time(e.At)} {Word(e.Op, SupportOp.Other)}",
        SupportEntryKind.Begin => $"begin {Count(e.Step)}/{Count(e.Of)} {Word(e.Name, SupportStep.Unnamed)}",
        SupportEntryKind.Step => $"step {Count(e.Step)}/{Count(e.Of)} {Word(e.Name, SupportStep.Unnamed)} {Result(e.Error)} {Millis(e.Millis)}",
        SupportEntryKind.Undo => $"undo {Count(e.Step)}/{Count(e.Of)} {Word(e.Name, SupportStep.Unnamed)} {Result(e.Error)} {Millis(e.Millis)}",
        SupportEntryKind.End => $"end {Word(e.Outcome, SupportOutcome.Other)} exit={Exit(e.ExitCode)} {Millis(e.Millis)}" + (Enum.IsDefined(e.Outcome) && e.Outcome == SupportOutcome.Refused ? " why=" + WhyWord(e.Why) : string.Empty),
        SupportEntryKind.Refused => $"refused {Time(e.At)} {Word(e.Refusal, SupportRefusal.Unexpected)}",
        _ => throw new ArgumentOutOfRangeException(nameof(e)),
    };

    /// <summary>Reads one line; false when it is not exactly a line <see cref="Render"/> makes.</summary>
    public static bool TryParse(string line, out SupportEntry entry)
    {
        entry = default;
        if (line.Length is 0 or > 120) { return false; }
        Match m = LinePattern().Match(line);
        if (!m.Success) { return false; }
        string[] w = m.Groups["rest"].Value.Split(' ');
        switch (m.Groups["kind"].Value)
        {
            case "run" when w.Length == 2 && TryTime(w[0], out DateTime at) && TryEnum(w[1], out SupportOp op):
                entry = new SupportEntry(SupportEntryKind.Run, at, op, 0, 0, default, default, default, 0, default, 0);
                return true;
            case "begin" when w.Length == 2 && TryStep(w[0], out int s, out int of) && TryEnum(w[1], out SupportStep name):
                entry = new SupportEntry(SupportEntryKind.Begin, default, default, s, of, name, default, default, 0, default, 0);
                return true;
            case "step" or "undo" when w.Length == 4 && TryStep(w[0], out int s2, out int of2) && TryEnum(w[1], out SupportStep name2) && TryResult(w[2], out SupportError error) && TryMillis(w[3], out long ms):
                entry = new SupportEntry(m.Groups["kind"].Value == "step" ? SupportEntryKind.Step : SupportEntryKind.Undo, default, default, s2, of2, name2, error, default, 0, default, ms);
                return true;
            case "end" when w.Length is 3 or 4 && TryEnum(w[0], out SupportOutcome outcome) && TryExit(w[1], out int exit) && TryMillis(w[2], out long ms2)
                && TryWhy(w.Length == 4 ? w[3] : null, outcome, out ElevatedWhy why2):
                entry = new SupportEntry(SupportEntryKind.End, default, default, 0, 0, default, default, outcome, exit, default, ms2, why2);
                return true;
            case "refused" when w.Length == 2 && TryTime(w[0], out DateTime at2) && TryEnum(w[1], out SupportRefusal why):
                entry = new SupportEntry(SupportEntryKind.Refused, at2, default, 0, 0, default, default, default, 0, why, 0);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The text read back as lines: only those that read as entries, each written afresh from what it read (never kept as it was found). A file
    /// that is not ASCII, or holds anything else, loses those lines.
    /// </summary>
    public static List<SupportEntry> Read(byte[]? bytes)
    {
        List<SupportEntry> entries = [];
        if (bytes is null || bytes.Length == 0 || bytes.Length > MaxBytes * 2) { return entries; }
        string text = Encoding.Latin1.GetString(bytes);   // a byte is a character: nothing is decoded as anything wider
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.EndsWith('\r') ? raw[..^1] : raw;
            if (TryParse(line, out SupportEntry entry)) { entries.Add(entry); }
        }
        return entries;
    }

    /// <summary>The bytes for these entries, the oldest runs dropped whole until they fit in <paramref name="maxBytes"/>.</summary>
    public static byte[] Write(List<SupportEntry> entries, int maxBytes = MaxBytes)
    {
        List<string> lines = [.. entries.Select(Render)];
        bool[] starts = BlockStarts(entries);
        int total = lines.Sum(l => l.Length + 1);
        int first = 0;
        while (total > maxBytes && first < lines.Count - 1)
        {
            // drop a whole run (or one refusal): from the first entry up to the next one that starts something
            int next = first + 1;
            while (next < lines.Count && !starts[next]) { next++; }
            if (next >= lines.Count) { next = first + 1; }   // the newest block alone is too big: drop from its front a line at a time, never the newest line
            for (int i = first; i < next; i++) { total -= lines[i].Length + 1; }
            first = next;
        }
        StringBuilder text = new(total);
        for (int i = first; i < lines.Count; i++) { _ = text.Append(lines[i]).Append('\n'); }
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>
    /// Which entries start something the cut may drop whole: every run, and every refusal except one refused as busy while a run is open. That
    /// one was made while another helper's run was under way (sgc-shared#19), is written in the middle of that run and belongs to it, so the cut
    /// never leaves the rest of the run at the front without its start. Only a busy refusal can be: a run whose helper was killed has no end,
    /// and the refusals after it (no busy one, since its lock went with it) still each start their own.
    /// </summary>
    private static bool[] BlockStarts(List<SupportEntry> entries)
    {
        bool[] starts = new bool[entries.Count];
        bool inRun = false;
        for (int i = 0; i < entries.Count; i++)
        {
            SupportEntryKind kind = entries[i].Kind;
            starts[i] = kind == SupportEntryKind.Run || (kind == SupportEntryKind.Refused && !(inRun && IsBusy(entries[i])));
            if (kind == SupportEntryKind.Run) { inRun = true; }
            else if (kind == SupportEntryKind.End) { inRun = false; }
        }
        return starts;
    }

    /// <summary>A refusal made because another helper held the lock: the one kind written in the middle of another helper's run.</summary>
    internal static bool IsBusy(SupportEntry e) => e.Kind == SupportEntryKind.Refused && e.Refusal == SupportRefusal.Busy;

    // A number cast to an enum that is not a member of it is written as the enum's own "something else", never as the number.
    private static string Word<T>(T value, T fallback) where T : struct, Enum => Enum.IsDefined(value) ? value.ToString() : fallback.ToString();

    private static string Time(DateTime at) => (at.Kind == DateTimeKind.Utc ? at : at.ToUniversalTime()).ToString(TimeFormat, CultureInfo.InvariantCulture);

    // Not clamped: a step number the run cannot have does not read back, so the log drops it rather than write a different one.
    private static int Count(int n) => n;

    private static string Result(SupportError error) => error == SupportError.None ? "ok" : Word(error, SupportError.Other);

    private static long Millis(long ms) => Math.Clamp(ms, 0, MostMillis);

    private static int Exit(int code) => code is >= 0 and <= 2 ? code : 1;

    private static bool TryTime(string text, out DateTime at) =>
        DateTime.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at);

    private static bool TryStep(string text, out int step, out int of)
    {
        step = of = 0;
        string[] parts = text.Split('/');
        return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out step) && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out of)
            && of is >= 1 and <= MostSteps && step >= 1 && step <= of;
    }

    private static bool TryEnum<T>(string text, out T value) where T : struct, Enum =>
        Enum.TryParse(text, ignoreCase: false, out value) && Enum.IsDefined(value) && string.Equals(value.ToString(), text, StringComparison.Ordinal);

    private static bool TryResult(string text, out SupportError error)
    {
        if (text == "ok") { error = SupportError.None; return true; }
        return TryEnum(text, out error) && error != SupportError.None;
    }

    private static bool TryMillis(string text, out long ms) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ms) && ms <= MostMillis;

    // The reason a check refused for is the closed list's own member name. A word that is not one of them (a reason a newer version knows) reads as "unknown"
    // (ElevatedWhy.None) and is written back as Unknown: the word itself is never kept. Only a run that ended Refused has one, and it always has the field.
    private static string WhyWord(ElevatedWhy why) => why != ElevatedWhy.None && Enum.IsDefined(why) ? why.ToString() : UnknownWhy;

    private static bool TryWhy(string? text, SupportOutcome outcome, out ElevatedWhy why)
    {
        why = ElevatedWhy.None;
        if (text is null) { return true; }   // a record from before reasons were kept, or a refusal with none
        if (outcome != SupportOutcome.Refused || !text.StartsWith("why=", StringComparison.Ordinal)) { return false; }
        string word = text[4..];
        if (word.Length is < 1 or > 40 || !word.All(char.IsAsciiLetter)) { return false; }
        if (TryEnum(word, out ElevatedWhy known)) { why = known; }
        return true;
    }

    private static bool TryExit(string text, out int exit)
    {
        exit = 0;
        return text.Length == 6 && text.StartsWith("exit=", StringComparison.Ordinal) && int.TryParse(text.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out exit) && exit <= 2;
    }

    // Only letters, digits and the few marks the lines use, in the shapes above: anything with another character fails here.
    [GeneratedRegex("^(?<kind>run|begin|step|undo|end|refused) (?<rest>[A-Za-z0-9=/:\\- ]{1,100})\\z", RegexOptions.CultureInvariant)]
    private static partial Regex LinePattern();
}

/// <summary>
/// The helper's support log: a short record of what each run did (the operation, each step by name, how long it took, what kind of failure it had,
/// how it ended, and when the helper refused to run), kept in one small file and cut from the front when it passes
/// <see cref="SupportLogFormat.MaxBytes"/>. It holds only values of the closed vocabulary (see <see cref="ISupportLog"/>). It never throws; when the
/// file cannot be written it stops writing for the rest of the run. Each line is added to what the file holds at that moment, under the store's guard,
/// never to a copy read earlier: a second helper (one refused as busy) can no longer write back an old copy over the running helper's lines
/// (sgc-shared#19).
/// </summary>
public sealed class SupportLogFile : ISupportLog, IDisposable
{
    private readonly ISupportStore _store;
    private readonly Func<DateTime> _utcNow;
    private readonly object _gate = new();
    private bool _broken;

    /// <summary>The most bytes the file keeps: 32 KB.</summary>
    public const int MaxBytes = SupportLogFormat.MaxBytes;

    /// <summary>Opens the log over a store, keeping what it already holds that reads as entries.</summary>
    /// <param name="store">Where the bytes are kept; disposed with the log.</param>
    /// <param name="utcNow">The time (UTC); the system clock when left out.</param>
    public SupportLogFile(ISupportStore store, Func<DateTime>? utcNow = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <inheritdoc />
    public void RunStarted(SupportOp op) => Add(new SupportEntry(SupportEntryKind.Run, _utcNow(), op, 0, 0, default, default, default, 0, default, 0));

    /// <inheritdoc />
    public void StepBegan(int number, int count, SupportStep name) => Add(new SupportEntry(SupportEntryKind.Begin, default, default, number, count, name, default, default, 0, default, 0));

    /// <inheritdoc />
    public void StepEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took) =>
        Add(new SupportEntry(SupportEntryKind.Step, default, default, number, count, name, kind, default, 0, default, (long)took.TotalMilliseconds));

    /// <inheritdoc />
    public void UndoEnded(int number, int count, SupportStep name, SupportError kind, TimeSpan took) =>
        Add(new SupportEntry(SupportEntryKind.Undo, default, default, number, count, name, kind, default, 0, default, (long)took.TotalMilliseconds));

    /// <inheritdoc />
    public void RunEnded(SupportOutcome outcome, int exitCode, TimeSpan took) =>
        Add(new SupportEntry(SupportEntryKind.End, default, default, 0, 0, default, default, outcome, exitCode, default, (long)took.TotalMilliseconds));

    /// <inheritdoc />
    public void RunEnded(SupportOutcome outcome, ElevatedWhy why, int exitCode, TimeSpan took) =>
        Add(new SupportEntry(SupportEntryKind.End, default, default, 0, 0, default, default, outcome, exitCode, default, (long)took.TotalMilliseconds, why));

    /// <inheritdoc />
    public void Refused(SupportRefusal why) => Add(new SupportEntry(SupportEntryKind.Refused, _utcNow(), default, 0, 0, default, default, default, 0, why, 0));

    /// <inheritdoc />
    public void Dispose() => _store.Dispose();

    private void Add(SupportEntry entry)
    {
        lock (_gate)
        {
            if (_broken) { return; }
            try
            {
                // Written as the file would read it back (every value defined, every number in range). A value the run cannot have, such as a
                // step number of 0, is dropped: it is never written as it came.
                if (!SupportLogFormat.TryParse(SupportLogFormat.Render(entry), out SupportEntry clean)) { return; }
                // read again under the guard and added to, so what another helper wrote since is kept
                using IDisposable? guard = _store.Guard();
                if (guard is null) { return; }   // another helper kept the log for longer than the wait: this line is dropped, never the file's lines
                List<SupportEntry> entries = SupportLogFormat.Read(_store.Read());
                entries.Add(clean);
                _store.Write(SupportLogFormat.Write(entries));
            }
            catch (Exception)
            {
                _broken = true;   // a log that cannot be written is silent: it never stops the helper
            }
        }
    }
}
