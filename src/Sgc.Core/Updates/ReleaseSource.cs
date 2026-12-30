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
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// Where one app's releases are, all from constants the app is built with. Every address and file name an update uses is made here from
/// those and a <see cref="ReleaseVersion"/>; none is ever taken from an answer.
/// </summary>
public sealed class ReleaseSource
{
    internal const string Host = "github.com";

    internal const string ApiHost = "api.github.com";

    /// <summary>The file in each release that lists its files' SHA-256.</summary>
    internal const string SumsName = "SHA256SUMS.txt";

    /// <summary>
    /// What the hosts that hold GitHub's files end with (seen December 2026: release-assets.githubusercontent.com; GitHub has changed the
    /// first part before).
    /// </summary>
    internal const string FilesHostEnd = ".githubusercontent.com";

    private readonly Regex _name = new("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <param name="owner">On GitHub.</param>
    /// <param name="tagPrefix">What each release tag has before the version ("puddle-jumper-v").</param>
    /// <param name="setupPrefix">What the setup file has before the version ("PuddleJumperSetup-").</param>
    /// <param name="userAgent">The program's name and nothing more.</param>
    /// <param name="folder">For downloads, under "SGC Labs" in the person's own AppData\Local.</param>
    /// <exception cref="ArgumentException">One of them is not a plain name.</exception>
    public ReleaseSource(string owner, string repository, string tagPrefix, string setupPrefix, string userAgent, string folder)
    {
        Owner = Plain(owner, nameof(owner));
        Repository = Plain(repository, nameof(repository));
        TagPrefix = Plain(tagPrefix, nameof(tagPrefix));
        SetupPrefix = Plain(setupPrefix, nameof(setupPrefix));
        UserAgent = Plain(userAgent, nameof(userAgent));
        ArgumentNullException.ThrowIfNull(folder);
        _ = Plain(folder.Replace(' ', '-'), nameof(folder));   // a space inside is the one thing more a folder may have
        Folder = folder == folder.TrimEnd(' ', '.') ? folder : throw new ArgumentException($"Not a plain name: {folder}", nameof(folder));
    }

    public string Owner { get; }

    public string Repository { get; }

    public string TagPrefix { get; }

    public string SetupPrefix { get; }

    public string UserAgent { get; }

    public string Folder { get; }

    /// <summary>GitHub's Atom feed of the releases.</summary>
    public Uri Feed => new($"https://{Host}/{Owner}/{Repository}/releases.atom");

    public string SetupName(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return SetupPrefix + version.Text + ".exe";
    }

    public Uri SetupAddress(ReleaseVersion version) => FileAddress(version, SetupName(version));

    internal string Tag(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return TagPrefix + version.Text;
    }

    /// <summary>Where GitHub's API describes a version's release.</summary>
    internal Uri ReleaseAddress(ReleaseVersion version) =>
        new($"https://{ApiHost}/repos/{Owner}/{Repository}/releases/tags/{Tag(version)}");

    internal Uri SumsAddress(ReleaseVersion version) => FileAddress(version, SumsName);

    internal bool IsSetupName(string name) =>
        name.StartsWith(SetupPrefix, StringComparison.Ordinal)
        && name.EndsWith(".exe", StringComparison.Ordinal)
        && name.Length > SetupPrefix.Length + 4
        && ReleaseVersion.TryParse(name[SetupPrefix.Length..^4], out _);

    private Uri FileAddress(ReleaseVersion version, string name) =>
        new($"https://{Host}/{Owner}/{Repository}/releases/download/{Tag(version)}/{name}");

    private string Plain(string value, string what)
    {
        ArgumentNullException.ThrowIfNull(value, what);
        return _name.IsMatch(value) ? value : throw new ArgumentException($"Not a plain name: {value}", what);
    }
}
