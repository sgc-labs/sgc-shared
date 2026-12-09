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
using System.Text.Json;

namespace Sgc.Core;

/// <summary>
/// Reads JSON the way the PowerShell app does. Stands in for ConvertFrom-Json and PowerShell's
/// [string] and [double] conversions of what it returns, which Read-CfgFile, ConvertTo-CfgValue
/// and Import-HistoryJson lean on.
/// </summary>
internal static class PsJson
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Parses the text; null when PowerShell would have $null (no text, only white space, or the
    /// JSON value null). Throws when the text is not JSON, or has two keys in one object that
    /// differ only by case, or a number too large to hold (ConvertFrom-Json refuses all three).
    /// </summary>
    public static JsonDocument? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) { return null; }
        JsonDocument doc = JsonDocument.Parse(text);
        try
        {
            if (doc.RootElement.ValueKind == JsonValueKind.Null) { doc.Dispose(); return null; }
            Check(doc.RootElement);
            return doc;
        }
        catch
        {
            doc.Dispose();
            throw;
        }
    }

    private static void Check(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (JsonProperty p in e.EnumerateObject())
                {
                    // ConvertFrom-Json refuses an empty name too, so such a file is never rewritten
                    if (p.Name.Length == 0) { throw new JsonException("Cannot process an empty property name."); }
                    if (seen.TryGetValue(p.Name, out string? first) && !string.Equals(first, p.Name, StringComparison.Ordinal))
                    {
                        throw new JsonException($"Cannot convert the JSON string because a dictionary that was converted from the string contains the duplicated keys '{first}' and '{p.Name}'.");
                    }
                    seen[p.Name] = p.Name;
                    Check(p.Value);
                }
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in e.EnumerateArray()) { Check(item); }
                break;
            case JsonValueKind.Number:
                if (!double.IsFinite(e.GetDouble())) { throw new JsonException($"Invalid JSON primitive: {e.GetRawText()}."); }
                break;
        }
    }

    /// <summary>
    /// An object's properties by name, without regard to case; the last of two with the same name
    /// wins. Empty when the element is not an object.
    /// </summary>
    public static Dictionary<string, JsonElement> Properties(JsonElement e)
    {
        var d = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (e.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in e.EnumerateObject()) { d[p.Name] = p.Value; }
        }
        return d;
    }

    /// <summary>A JSON number as the type ConvertFrom-Json gives it: int, long, decimal, then double.</summary>
    public static object Number(JsonElement e)
    {
        string raw = e.GetRawText();
        if (int.TryParse(raw, NumberStyles.Integer, Inv, out int i)) { return i; }
        if (long.TryParse(raw, NumberStyles.Integer, Inv, out long l)) { return l; }
        if (decimal.TryParse(raw, NumberStyles.Number, Inv, out decimal m)) { return m; }
        return e.GetDouble();
    }

    /// <summary>PowerShell's [string] of a value read from JSON.</summary>
    public static string ToPsString(JsonElement e) => ToPsString(e, inArray: false);

    private static string ToPsString(JsonElement e, bool inArray)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.String: return e.GetString() ?? "";
            case JsonValueKind.True: return "True";
            case JsonValueKind.False: return "False";
            case JsonValueKind.Number:
                return Number(e) switch
                {
                    int i => i.ToString(Inv),
                    long l => l.ToString(Inv),
                    decimal m => m.ToString(Inv),
                    object o => ((double)o).ToString("G15", Inv),
                };
            case JsonValueKind.Array:
                if (inArray) { return "System.Object[]"; }
                return string.Join(' ', e.EnumerateArray().Select(x => ToPsString(x, inArray: true)));
            case JsonValueKind.Object:
                if (inArray) { return ""; }
                var sb = new StringBuilder();
                foreach (KeyValuePair<string, JsonElement> p in Properties(e))
                {
                    sb.Append(sb.Length == 0 ? "@{" : "; ").Append(p.Key).Append('=').Append(ToPsString(p.Value, inArray: false));
                }
                return sb.Length == 0 ? "" : sb.Append('}').ToString();
            default: return "";
        }
    }

    /// <summary>
    /// PowerShell's [double] of a value read from JSON: null is 0, true is 1, '' is 0, other text
    /// must be a number. Throws for anything else, as the cast does.
    /// </summary>
    public static double ToPsDouble(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Number: return e.GetDouble();
            case JsonValueKind.Null or JsonValueKind.Undefined: return 0;
            case JsonValueKind.True: return 1;
            case JsonValueKind.False: return 0;
            case JsonValueKind.String:
                string s = e.GetString() ?? "";
                if (s.Length == 0) { return 0; }
                if (FrameworkNumber.TryParseDouble(s, NumberStyles.Float | NumberStyles.AllowThousands, out double d)) { return d; }
                throw new InvalidCastException($"Cannot convert value \"{s}\" to type \"System.Double\".");
            default:
                throw new InvalidCastException("Cannot convert a JSON array or object to type \"System.Double\".");
        }
    }
}
