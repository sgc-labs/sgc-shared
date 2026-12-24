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
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>A request to the elevated helper for one operation from its allowlist (docs/elevated-helper.md).</summary>
/// <param name="Op">Lowercase letters, digits and hyphens.</param>
/// <param name="Args">Checked against its ranges by the operation itself.</param>
/// <param name="Id">A GUID naming this run.</param>
public sealed record ElevatedRequest(string Op, IReadOnlyDictionary<string, JsonElement> Args, string Id);

/// <summary>
/// One step of progress for the app's progress window. <paramref name="Say"/> is one plain sentence, never a path, name or error code.
/// </summary>
/// <param name="Step">Counts from 1; 0 only in <see cref="Approved"/>.</param>
/// <param name="Of">The total number of steps.</param>
public sealed record ElevatedProgress(int Step, int Of, string Say)
{
    /// <summary>
    /// What <see cref="ElevatedLauncher"/> reports, through the same callback, the moment Windows' permission step is answered yes. Step 0
    /// is reserved for it: a line on the pipe can never pass for it, since <see cref="ElevatedMessage.TryReadProgress"/> refuses a step
    /// below 1.
    /// </summary>
    public static ElevatedProgress Approved { get; } = new(0, 1, "Approved.");

    /// <summary>True for <see cref="Approved"/>, which is not a step.</summary>
    public bool IsApproval => Step == 0;
}

/// <summary>How a run ended.</summary>
/// <param name="Done">True when every step worked.</param>
/// <param name="Reason">When not done, one plain sentence on why.</param>
/// <param name="Undone">When not done, whether every step already taken was put back.</param>
/// <param name="Why">When a check refused to go ahead, the reason from the closed list (<see cref="ElevatedReasons"/>); the
/// <paramref name="Reason"/> is then the app's own sentence for it.</param>
public sealed record ElevatedResult(bool Done, string? Reason, bool Undone, ElevatedWhy Why = ElevatedWhy.None);

/// <summary>
/// The messages between an app and the elevated helper: JSON, one object per line, UTF-8, at most 64 KB. An unknown field, a wrong type or
/// a line with a control character is refused, because the other end of the pipe is a different program.
/// </summary>
public static partial class ElevatedMessage
{
    /// <summary>The most bytes a line may have.</summary>
    public const int MostBytes = 64 * 1024;

    private const int MostSteps = 100, MostSayCharacters = 200, MostArgs = 32;

    /// <summary>A request as one line.</summary>
    public static string ToLine(ElevatedRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Line(new Dictionary<string, object?> { ["op"] = request.Op, ["args"] = request.Args, ["id"] = request.Id });
    }

    /// <summary>A progress message as one line.</summary>
    public static string ToLine(ElevatedProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (progress.Of is < 1 or > MostSteps || progress.Step < 1 || progress.Step > progress.Of || !Sentence(progress.Say))
        {
            throw new ArgumentException("Not a progress message the app would accept.");
        }
        return Line(new Dictionary<string, object?> { ["step"] = progress.Step, ["of"] = progress.Of, ["say"] = progress.Say });
    }

    /// <summary>A result as one line.</summary>
    public static string ToLine(ElevatedResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Done && (result.Reason is null || !Sentence(result.Reason)))
        {
            throw new ArgumentException("A failed result needs a plain sentence as its reason.");
        }
        if (result.Done && result.Why != ElevatedWhy.None)
        {
            throw new ArgumentException("A result that worked has no reason for refusing.");
        }
        if (result.Why != ElevatedWhy.None && ElevatedReasons.NameOf(result.Why).Length == 0)
        {
            throw new ArgumentException("Not a reason on the list.");
        }
        if (result.Why != ElevatedWhy.None && !result.Undone)
        {
            throw new ArgumentException("A named refusal says nothing was changed, so everything must have been put back.");
        }
        Dictionary<string, object?> fields = new() { ["done"] = result.Done };
        if (!result.Done)
        {
            fields["reason"] = result.Reason;
            fields["undone"] = result.Undone;
            if (result.Why != ElevatedWhy.None) { fields["why"] = ElevatedReasons.NameOf(result.Why); }
        }
        return Line(fields);
    }

    /// <summary>Reads a request, refusing anything not on <paramref name="allowed"/>.</summary>
    public static bool TryReadRequest(string? line, IReadOnlySet<string> allowed, out ElevatedRequest? request, out string why)
    {
        request = null;
        if (!Open(line, out JsonElement root, out why)) { return false; }
        if (!OnlyKeys(root, ["op", "args", "id"], out why)) { return false; }
        if (!Text(root, "op", out string? op) || !OpName().IsMatch(op!))
        {
            why = "op is not a name";
            return false;
        }
        if (!allowed.Contains(op!))
        {
            why = "op is not one the helper does";
            return false;
        }
        if (!Text(root, "id", out string? id) || !Guid.TryParseExact(id, "D", out _))
        {
            why = "id is not a GUID";
            return false;
        }
        if (!root.TryGetProperty("args", out JsonElement args) || args.ValueKind != JsonValueKind.Object)
        {
            why = "args is not an object";
            return false;
        }
        Dictionary<string, JsonElement> map = [];
        foreach (JsonProperty p in args.EnumerateObject())
        {
            if (map.Count >= MostArgs || !ArgName().IsMatch(p.Name))
            {
                why = "args has too many or oddly named entries";
                return false;
            }
            map[p.Name] = p.Value.Clone();
        }
        request = new ElevatedRequest(op!, map, id!);
        why = string.Empty;
        return true;
    }

    /// <summary>Reads a progress message.</summary>
    public static bool TryReadProgress(string? line, out ElevatedProgress? progress)
    {
        progress = null;
        if (!Open(line, out JsonElement root, out _) || !OnlyKeys(root, ["step", "of", "say"], out _)) { return false; }
        if (!Whole(root, "step", out int step) || !Whole(root, "of", out int of) || of is < 1 or > MostSteps || step < 1 || step > of)
        {
            return false;
        }
        if (!Text(root, "say", out string? say) || !Sentence(say!)) { return false; }
        progress = new ElevatedProgress(step, of, say!);
        return true;
    }

    /// <summary>Reads a result.</summary>
    public static bool TryReadResult(string? line, out ElevatedResult? result)
    {
        result = null;
        if (!Open(line, out JsonElement root, out _)) { return false; }
        if (!root.TryGetProperty("done", out JsonElement done) || done.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }
        if (done.GetBoolean())
        {
            if (!OnlyKeys(root, ["done"], out _)) { return false; }
            result = new ElevatedResult(true, null, false);
            return true;
        }
        if (!OnlyKeys(root, ["done", "reason", "undone", "why"], out _) || !Text(root, "reason", out string? reason) || !Sentence(reason!))
        {
            return false;
        }
        if (!root.TryGetProperty("undone", out JsonElement undone) || undone.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }
        ElevatedWhy why = ElevatedWhy.None;
        if (root.TryGetProperty("why", out _))
        {
            // Only a name on the closed list is accepted, and the app then says its own sentence for it, never the helper's.
            if (!Text(root, "why", out string? name) || !ElevatedReasons.TryParse(name, out why)) { return false; }
            // Every named sentence says nothing was changed, so a name with something left changed is not believed
            if (!undone.GetBoolean()) { return false; }
            reason = ElevatedReasons.Say(why);
        }
        result = new ElevatedResult(false, reason, undone.GetBoolean(), why);
        return true;
    }

    private static string Line(Dictionary<string, object?> fields)
    {
        string line = JsonSerializer.Serialize(fields);
        if (System.Text.Encoding.UTF8.GetByteCount(line) > MostBytes) { throw new ArgumentException("A message is over 64 KB."); }
        return line;   // System.Text.Json writes no raw newline: a newline in a string is \n
    }

    private static bool Open(string? line, out JsonElement root, out string why)
    {
        root = default;
        why = "not a message";
        if (string.IsNullOrEmpty(line) || System.Text.Encoding.UTF8.GetByteCount(line) > MostBytes)
        {
            why = "empty or over 64 KB";
            return false;
        }
        if (line.Any(char.IsControl))
        {
            why = "has a control character (a message is one line)";
            return false;
        }
        try
        {
            using JsonDocument doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                why = "not an object";
                return false;
            }
            if (!AllTextReadable(doc.RootElement))
            {
                why = "has text that is not valid";
                return false;
            }
            root = doc.RootElement.Clone();
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            // InvalidOperationException: a property name that is a lone surrogate parses, but reading it (as the check for a key given
            // twice does) throws.
            why = "not JSON";
            return false;
        }
    }

    /// <summary>
    /// True when every name and every piece of text in the message can be read as text. A lone surrogate written as an escape parses as
    /// JSON but throws when it is read.
    /// </summary>
    private static bool AllTextReadable(JsonElement element)
    {
        try
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    _ = element.GetString();
                    return true;
                case JsonValueKind.Object:
                    foreach (JsonProperty p in element.EnumerateObject())
                    {
                        _ = p.Name;
                        if (!AllTextReadable(p.Value)) { return false; }
                    }
                    return true;
                case JsonValueKind.Array:
                    foreach (JsonElement item in element.EnumerateArray()) { if (!AllTextReadable(item)) { return false; } }
                    return true;
                default:
                    return true;
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool OnlyKeys(JsonElement root, string[] keys, out string why)
    {
        why = string.Empty;
        foreach (JsonProperty p in root.EnumerateObject())
        {
            if (!keys.Contains(p.Name, StringComparer.Ordinal))
            {
                why = "has a field that is not expected";
                return false;
            }
        }
        return true;
    }

    private static bool Text(JsonElement root, string name, out string? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out JsonElement e) || e.ValueKind != JsonValueKind.String) { return false; }
        value = e.GetString();
        return value is not null;
    }

    private static bool Whole(JsonElement root, string name, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value);
    }

    /// <summary>True when the text is one the app accepts as a plain sentence.</summary>
    internal static bool IsSentence(string text) => Sentence(text);

    /// <summary>A plain sentence: some text, not long, no control characters, and no backslash (so no path).</summary>
    private static bool Sentence(string text) =>
        text.Length is > 0 and <= MostSayCharacters && !text.Any(char.IsControl) && !text.Contains('\\', StringComparison.Ordinal);

    [GeneratedRegex("^[a-z][a-z0-9-]{0,39}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpName();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]{0,39}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ArgName();
}