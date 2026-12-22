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

/// <summary>What is known for certain about one version's setup file: its exact size and SHA-256. Only an <see cref="IReleaseProofs"/> makes one.</summary>
internal sealed class ProvenSetup
{
    /// <summary>The largest setup file taken, whatever was said of it.</summary>
    internal const long MostBytes = 200L << 20;

    private readonly byte[] _sha256;

    /// <exception cref="ArgumentException">The size or the hash cannot be a setup file's.</exception>
    internal ProvenSetup(ReleaseVersion version, long size, ReadOnlySpan<byte> sha256)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (size is <= 0 or > MostBytes) { throw new ArgumentOutOfRangeException(nameof(size), size, "Not a setup file's size."); }
        if (sha256.Length != 32) { throw new ArgumentException("Not a SHA-256.", nameof(sha256)); }
        Version = version;
        Size = size;
        _sha256 = sha256.ToArray();
    }

    internal ReleaseVersion Version { get; }

    internal long Size { get; }

    internal ReadOnlySpan<byte> Sha256 => _sha256;
}

/// <summary>
/// The one place that says a version's setup file is genuine. Nothing is offered, downloaded or started without its word, so what it cannot vouch for does not
/// exist for the app. Internal on purpose: an app cannot bring its own.
/// </summary>
internal interface IReleaseProofs
{
    /// <summary>What is known about a version's setup file, or null when it cannot be vouched for.</summary>
    Task<ProvenSetup?> ForAsync(ReleaseVersion version, CancellationToken cancel);
}

/// <summary>Vouches for nothing, so no update is ever offered. What an app gets until there is a proof to check.</summary>
internal sealed class NoReleaseProofs : IReleaseProofs
{
    internal static readonly NoReleaseProofs Instance = new();

    private NoReleaseProofs()
    {
    }

    public Task<ProvenSetup?> ForAsync(ReleaseVersion version, CancellationToken cancel) => Task.FromResult<ProvenSetup?>(null);
}
