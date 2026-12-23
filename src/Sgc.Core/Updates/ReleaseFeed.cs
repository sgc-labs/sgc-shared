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
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Sgc.Core;

/// <summary>An app's versions as the feed of its releases lists them.</summary>
/// <param name="Versions">Those that may be offered, newest first. The feed names a tag before its release is published, so one of them may not be out yet.</param>
/// <param name="Withdrawn">Those whose release says that it was withdrawn.</param>
internal sealed record ReleaseList(IReadOnlyList<ReleaseVersion> Versions, IReadOnlyList<ReleaseVersion> Withdrawn);

/// <summary>
/// Reads a repository's GitHub Atom feed to find an app's versions. The feed lists pre-releases (every 0.9.x is one), which GitHub's "latest release"
/// leaves out, and is not under the API's request limit. The request goes only to github.com and takes at most 1 MB and 20 seconds.
/// Only versions of the expected shape are read. A release whose title carries <see cref="Withdrawn"/> is not among those to offer: a published release stays
/// published, so that mark is how a bad one stops being offered. It can only hide a version, never bring one up. The feed holds the
/// ten newest releases of the repository (seen December 2026).
/// </summary>
internal sealed class ReleaseFeed(ReleaseSource source)
{
    /// <summary>What the title of a release carries when it is no longer to be offered.</summary>
    internal const string Withdrawn = "(withdrawn)";

    /// <summary>The most the feed may be.</summary>
    internal const int MaxBytes = 1 << 20;

    /// <summary>The most entries read.</summary>
    internal const int MaxEntries = 200;

    /// <summary>The longest the whole request, redirects and body, may take.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private const string Atom = "http://www.w3.org/2005/Atom";

    private readonly ReleaseSource _source = source ?? throw new ArgumentNullException(nameof(source));

    private readonly Regex _linkShape = Shape($"^https://github[.]com/(?i:{Regex.Escape(source.Owner)}/{Regex.Escape(source.Repository)})/releases/tag/{Regex.Escape(source.TagPrefix)}(?<v>[^/?#]+)\\z");

    private readonly Regex _idShape = Shape($"^tag:github[.]com,2008:Repository/[0-9]{{1,15}}/{Regex.Escape(source.TagPrefix)}(?<v>[^/?#]+)\\z");

    private static Regex Shape(string pattern) => new(pattern, RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));

    /// <summary>The versions the feed lists, or null if it cannot be read or lists none (offline, an error, an odd answer).</summary>
    /// <remarks>Runs on its own thread: the first request looks up this PC's proxy settings, which can take seconds and would freeze the calling window.</remarks>
    /// <param name="cancel">Ends the request. A requested cancel is thrown, not returned as null.</param>
    internal Task<ReleaseList?> ReadAsync(CancellationToken cancel = default) => Task.Run(() => ReadAsync(ReleaseWeb.Http, Limit, cancel), cancel);

    /// <summary>The rule of <see cref="ReadAsync(CancellationToken)"/>, with what sends the requests and the time limit given (for the tests).</summary>
    internal async Task<ReleaseList?> ReadAsync(HttpMessageInvoker http, TimeSpan limit, CancellationToken cancel)
    {
        (byte[]? page, _) = await ReleaseWeb.GetSmallAsync(http, _source.Feed, _source.UserAgent, files: false, MaxBytes, limit, cancel).ConfigureAwait(false);
        return page is null ? null : await Task.Run(() => Read(Encoding.UTF8.GetString(page)), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// The versions an Atom feed of releases lists, or null when there is none. An entry counts only if its link or id names this repository,
    /// one of this app's tags and a version; if both are present they must agree. DTDs, entities and outside files are refused.
    /// Reads at most <see cref="MaxEntries"/> entries.
    /// </summary>
    internal ReleaseList? Read(string? feed)
    {
        if (string.IsNullOrEmpty(feed) || feed.Length > MaxBytes) { return null; }
        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxBytes,
            MaxCharactersFromEntities = 1024,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };
        try
        {
            using StringReader text = new(feed);
            using XmlReader xml = XmlReader.Create(text, settings);
            if (xml.MoveToContent() != XmlNodeType.Element || xml.LocalName != "feed" || xml.NamespaceURI != Atom) { return null; }
            SortedSet<ReleaseVersion> versions = [], withdrawn = [];
            int entries = 0;
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.Depth != 1 || xml.LocalName != "entry" || xml.NamespaceURI != Atom) { continue; }
                if (++entries > MaxEntries) { break; }
                if (ReadEntry(xml, out bool gone) is { } found) { _ = (gone ? withdrawn : versions).Add(found); }
            }
            versions.ExceptWith(withdrawn);
            return versions.Count + withdrawn.Count == 0 ? null : new([.. versions.Reverse()], [.. withdrawn]);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The version one entry names, or null; leaves the reader at the entry's end.</summary>
    /// <param name="gone">Whether its title says that it was withdrawn.</param>
    private ReleaseVersion? ReadEntry(XmlReader xml, out bool gone)
    {
        gone = false;
        string? id = null, link = null, title = null;
        bool odd = false;
        if (xml.IsEmptyElement) { return null; }
        int depth = xml.Depth;
        xml.Read();
        while (!xml.EOF && xml.Depth > depth)
        {
            if (xml.NodeType != XmlNodeType.Element) { xml.Read(); continue; }
            if (xml.NamespaceURI == Atom && xml.LocalName is "id" or "title")
            {
                bool isId = xml.LocalName == "id";
                odd |= (isId ? id : title) is not null;   // two of either: not the shape expected
                string text = xml.ReadElementContentAsString().Trim();   // leaves the reader on what follows
                if (isId) { id = text; } else { title = text; }
                continue;
            }
            if (xml.NamespaceURI == Atom && xml.LocalName == "link" && (xml.GetAttribute("rel") ?? "alternate") == "alternate")
            {
                odd |= link is not null;   // two pages for one entry
                link ??= xml.GetAttribute("href") ?? string.Empty;
            }
            xml.Skip();
        }
        if (odd) { return null; }
        gone = title?.Contains(Withdrawn, StringComparison.OrdinalIgnoreCase) == true;
        ReleaseVersion? fromLink = Version(_linkShape, link), fromId = Version(_idShape, id);
        if (link is not null && fromLink is null) { return null; }   // a page that is not one of this repository's releases
        if (id is not null && fromId is null && fromLink is null) { return null; }
        if (fromLink is not null && fromId is not null && fromLink != fromId) { return null; }
        return fromLink ?? fromId;
    }

    private static ReleaseVersion? Version(Regex shape, string? text)
    {
        if (text is null || text.Length > 200) { return null; }
        Match m;
        try { m = shape.Match(text); }
        catch (RegexMatchTimeoutException) { return null; }
        return m.Success && ReleaseVersion.TryParse(m.Groups["v"].Value, out ReleaseVersion? v) ? v : null;
    }
}
