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

/// <summary>What is known about a version that the list of releases names.</summary>
/// <param name="Published">False when no release of it is out: the list names a tag as soon as it is made, before its release is published. Null when that is not certain.</param>
/// <param name="Setup">Its setup file, when that is vouched for.</param>
internal sealed record ReleaseProof(bool? Published, ProvenSetup? Setup)
{
    /// <summary>There is no such release, or not yet.</summary>
    internal static readonly ReleaseProof NotPublished = new(false, null);

    /// <summary>One place says that there is no such release, and the other gave no answer.</summary>
    internal static readonly ReleaseProof Unsure = new(null, null);

    /// <summary>Nothing vouches for its setup. Also when neither place answered: then the list's word stands.</summary>
    internal static readonly ReleaseProof Unproven = new(true, null);
}

/// <summary>
/// The one place that says which file is a version's setup. Nothing is downloaded or started without its word; for a version it cannot vouch for, the app only
/// offers the download page. Internal on purpose: an app cannot bring its own.
/// </summary>
internal interface IReleaseProofs
{
    /// <summary>What is known about a version.</summary>
    Task<ReleaseProof> ForAsync(ReleaseVersion version, CancellationToken cancel);
}
