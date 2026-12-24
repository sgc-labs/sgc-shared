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
using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Sgc.Core;

/// <summary>
/// What GitHub says of a release's setup file in two places: the size and SHA-256 its API gives, and the release's own
/// <see cref="ReleaseSource.SumsName"/>. Both must be there and agree. That shows a file to be the one published in the release; it does
/// not help against somebody who can publish releases there. A release counts as not published only when both places say that it is not
/// there.
/// </summary>
internal sealed class GitHubProofs(ReleaseSource source) : IReleaseProofs
{
    /// <summary>The most the API's answer may be. It holds the release's notes too.</summary>
    internal const int MaxAnswer = 1 << 20;

    /// <summary>The most the list of checksums may be.</summary>
    internal const int MaxSums = 1 << 16;

    /// <summary>The longest each of the two requests may take, redirects and body included.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private static readonly JsonDocumentOptions Strict = new() { MaxDepth = 16, AllowDuplicateProperties = false };

    /// <inheritdoc />
    /// <remarks>Runs on its own thread, as <see cref="ReleaseFeed.ReadAsync(CancellationToken)"/> does.</remarks>
    public Task<ReleaseProof> ForAsync(ReleaseVersion version, CancellationToken cancel) =>
        Task.Run(() => ForAsync(version, ReleaseWeb.Http, Limit, cancel), cancel);

    /// <summary>The same, with what sends the requests and the time limit given (for the tests).</summary>
    internal async Task<ReleaseProof> ForAsync(ReleaseVersion version, HttpMessageInvoker http, TimeSpan limit, CancellationToken cancel)
    {
        (byte[]? answer,
            bool noRelease) = await ReleaseWeb.GetSmallAsync(http, source.ReleaseAddress(version), source.UserAgent,
                files: false, MaxAnswer, limit, cancel)
            .ConfigureAwait(false);
        ProvenSetup? setup = answer is null ? null : FromAnswer(version, answer);
        if (setup is null && answer is not null) { return ReleaseProof.Unproven; }
        (byte[]? sums,
            bool noSums) = await ReleaseWeb.GetSmallAsync(http, source.SumsAddress(version), source.UserAgent,
                files: true, MaxSums, limit, cancel)
            .ConfigureAwait(false);
        if (setup is null)
        {
            if (noRelease && noSums) { return ReleaseProof.NotPublished; }
            return noSums || (noRelease && sums is null) ? ReleaseProof.Unsure : ReleaseProof.Unproven;
        }
        return sums is not null && FromSums(source.SetupName(version), sums) is { } listed && setup.Sha256.SequenceEqual(listed)
            ? new(true, setup)
            : ReleaseProof.Unproven;
    }

    /// <summary>The setup file as the API's answer for the release describes it; null when anything about it is not as expected.</summary>
    private ProvenSetup? FromAnswer(ReleaseVersion version, byte[] answer)
    {
        try
        {
            using JsonDocument json = JsonDocument.Parse(answer, Strict);
            JsonElement release = json.RootElement;
            if (Text(release, "tag_name") != source.Tag(version) || release.GetProperty("draft").GetBoolean()) { return null; }
            JsonElement? setup = null;
            foreach (JsonElement asset in release.GetProperty("assets").EnumerateArray())
            {
                if (Text(asset, "name") != source.SetupName(version)) { continue; }
                if (setup is not null) { return null; }
                setup = asset;
            }
            const string kind = "sha256:";
            return setup is { } file && Text(file, "state") == "uploaded" && file.GetProperty("size").TryGetInt64(out long size)
                && size is > 0 and <= ProvenSetup.MostBytes
                && Text(file, "digest") is { } digest && digest.StartsWith(kind, StringComparison.Ordinal)
                && Hash(digest.AsSpan(kind.Length)) is { } hash
                ? new ProvenSetup(version, size, hash)
                : null;
        }
        // not JSON, another shape, or a part missing
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    /// <summary>
    /// The SHA-256 a list of checksums gives for a file ("hash", two spaces or " *", "name"); null unless exactly one line names it.
    /// </summary>
    private static byte[]? FromSums(string name, byte[] sums)
    {
        const int hashEnd = 64, nameStart = 66;
        byte[]? found = null;
        foreach (string whole in Encoding.UTF8.GetString(sums).Split('\n'))
        {
            string line = whole.EndsWith('\r') ? whole[..^1] : whole;
            if (line.Length != nameStart + name.Length || !line.EndsWith(name, StringComparison.Ordinal)) { continue; }
            if (found is not null
                || line[hashEnd] != ' '
                || line[hashEnd + 1] is not (' ' or '*')
                || Hash(line.AsSpan(0, hashEnd)) is not { } hash)
            {
                return null;
            }
            found = hash;
        }
        return found;
    }

    private static string? Text(JsonElement of, string name) => of.GetProperty(name).GetString();

    private static byte[]? Hash(ReadOnlySpan<char> hex)
    {
        byte[] hash = new byte[32];
        return hex.Length == 64
            && Convert.FromHexString(hex, hash, out _, out int written) == OperationStatus.Done
            && written == hash.Length
            ? hash
            : null;
    }
}
