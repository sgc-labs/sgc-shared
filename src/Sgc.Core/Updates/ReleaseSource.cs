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
/// Where one app's releases are, all from constants the app is built with: its repository, what its release tags start with and what its setup file is called.
/// Every address and file name an update uses is made here from those and a <see cref="ReleaseVersion"/>; none is ever taken from an answer.
/// </summary>
public sealed class ReleaseSource
{
    /// <summary>The host releases are asked of.</summary>
    internal const string Host = "github.com";

    /// <summary>The host of GitHub's API.</summary>
    internal const string ApiHost = "api.github.com";

    /// <summary>The file in each release that lists its files' SHA-256.</summary>
    internal const string SumsName = "SHA256SUMS.txt";

    /// <summary>What the hosts that hold GitHub's files end with (today release-assets.githubusercontent.com; GitHub has changed the first part before).</summary>
    internal const string FilesHostEnd = ".githubusercontent.com";

    private readonly Regex _name = new("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>An app's releases.</summary>
    /// <param name="owner">The repository's owner on GitHub.</param>
    /// <param name="repository">The repository's name.</param>
    /// <param name="tagPrefix">What each release tag has before the version ("puddle-jumper-v").</param>
    /// <param name="setupPrefix">What the setup file has before the version ("PuddleJumperSetup-").</param>
    /// <param name="userAgent">What a request names itself: the program's name and nothing more.</param>
    /// <param name="folder">The app's folder for downloads, under "SGC Labs" in the person's own AppData\Local.</param>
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

    /// <summary>The repository's owner on GitHub.</summary>
    public string Owner { get; }

    /// <summary>The repository's name.</summary>
    public string Repository { get; }

    /// <summary>What each release tag has before the version.</summary>
    public string TagPrefix { get; }

    /// <summary>What the setup file has before the version.</summary>
    public string SetupPrefix { get; }

    /// <summary>What a request names itself.</summary>
    public string UserAgent { get; }

    /// <summary>The app's folder for downloads, under "SGC Labs".</summary>
    public string Folder { get; }

    /// <summary>The list of releases (GitHub's Atom feed).</summary>
    public Uri Feed => new($"https://{Host}/{Owner}/{Repository}/releases.atom");

    /// <summary>The setup file's name for a version.</summary>
    public string SetupName(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return SetupPrefix + version.Text + ".exe";
    }

    /// <summary>Where a version's setup file is downloaded from.</summary>
    public Uri SetupAddress(ReleaseVersion version) => FileAddress(version, SetupName(version));

    /// <summary>A version's release tag.</summary>
    internal string Tag(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return TagPrefix + version.Text;
    }

    /// <summary>Where GitHub's API describes a version's release.</summary>
    internal Uri ReleaseAddress(ReleaseVersion version) => new($"https://{ApiHost}/repos/{Owner}/{Repository}/releases/tags/{Tag(version)}");

    /// <summary>Where a version's <see cref="SumsName"/> is downloaded from.</summary>
    internal Uri SumsAddress(ReleaseVersion version) => FileAddress(version, SumsName);

    /// <summary>True when <paramref name="name"/> is a setup file this source would name.</summary>
    internal bool IsSetupName(string name) =>
        name.StartsWith(SetupPrefix, StringComparison.Ordinal) && name.EndsWith(".exe", StringComparison.Ordinal) && name.Length > SetupPrefix.Length + 4
        && ReleaseVersion.TryParse(name[SetupPrefix.Length..^4], out _);

    private Uri FileAddress(ReleaseVersion version, string name) => new($"https://{Host}/{Owner}/{Repository}/releases/download/{Tag(version)}/{name}");

    private string Plain(string value, string what)
    {
        ArgumentNullException.ThrowIfNull(value, what);
        return _name.IsMatch(value) ? value : throw new ArgumentException($"Not a plain name: {value}", what);
    }
}
