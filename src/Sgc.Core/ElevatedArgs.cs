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

namespace Sgc.Core;

/// <summary>
/// Reads an elevated request's arguments strictly: the exact keys, each of the kind asked for. Anything else is an
/// <see cref="ArgumentException"/>, found before anything is changed.
/// </summary>
public static class ElevatedArgs
{
    /// <summary>Requires the keys to be exactly <paramref name="required"/> plus any of <paramref name="optional"/>.</summary>
    public static void Keys(IReadOnlyDictionary<string, JsonElement> args, string[] required, params string[] optional)
    {
        ArgumentNullException.ThrowIfNull(args);
        foreach (string k in required) { if (!args.ContainsKey(k)) { throw new ArgumentException($"Missing: {k}."); } }
        foreach (string k in args.Keys)
        {
            if (!required.Contains(k, StringComparer.Ordinal) && !optional.Contains(k, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Not an argument: {k}.");
            }
        }
    }

    /// <summary>A whole number.</summary>
    public static int Number(IReadOnlyDictionary<string, JsonElement> args, string key) =>
        args.TryGetValue(key, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out int v)
            ? v
            : throw new ArgumentException($"{key} is not a whole number.");

    /// <summary>True or false.</summary>
    public static bool Bool(IReadOnlyDictionary<string, JsonElement> args, string key) =>
        args.TryGetValue(key, out JsonElement e) && e.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? e.GetBoolean()
            : throw new ArgumentException($"{key} is not true or false.");

    public static string Text(IReadOnlyDictionary<string, JsonElement> args, string key) =>
        args.TryGetValue(key, out JsonElement e) && e.ValueKind == JsonValueKind.String && e.GetString() is { } s
            ? s
            : throw new ArgumentException($"{key} is not text.");
}
