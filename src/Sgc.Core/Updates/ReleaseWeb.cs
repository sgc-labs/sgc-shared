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
using System.Net;

namespace Sgc.Core;

/// <summary>
/// The requests an update makes. Each sends only a plain User-Agent: no cookies, no sign-in, nothing that tells one PC from another.
/// Redirects are followed by hand, at most <see cref="MaxRedirects"/>, by https on the usual port and only to GitHub; GitHub's API may not
/// redirect at all. Where a redirect led is never logged: GitHub's addresses for files carry a pass.
/// </summary>
internal static class ReleaseWeb
{
    /// <summary>The most redirects followed.</summary>
    internal const int MaxRedirects = 3;

    /// <summary>How long one address may take to connect.</summary>
    internal static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(20);

    /// <summary>
    /// What sends the requests. It has no time limit of its own: every caller gives one, over the redirects and the body too.
    /// </summary>
    internal static readonly HttpClient Http = new(Handler(), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };

    internal static SocketsHttpHandler Handler() => new()
    {
        AllowAutoRedirect = false,                              // followed by hand below
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,     // nothing asked for but the file itself, so its bytes are the bytes counted
        Credentials = null,
        PreAuthenticate = false,
        ConnectTimeout = ConnectLimit,
        PooledConnectionLifetime = TimeSpan.FromMinutes(1),
    };

    /// <summary>
    /// A header GitHub puts on each answer (seen December 2026); a proxy or a sign-in page that answers in its place does not.
    /// </summary>
    internal const string GitHubsOwn = "X-GitHub-Request-Id";

    /// <summary>
    /// The answer at <paramref name="address"/> after its redirects, with only its headers read; null when it is not 200, or a redirect
    /// leads anywhere it may not. The caller disposes it. <c>Missing</c> is true only when GitHub itself said that there is nothing at that
    /// very address.
    /// </summary>
    /// <param name="files">True where a redirect may also lead to GitHub's hosts for files.</param>
    internal static async Task<(HttpResponseMessage? Response, bool Missing)> GetAsync(HttpMessageInvoker http, Uri address,
        string userAgent, bool files, CancellationToken cancel)
    {
        Uri at = address;
        for (int hop = 0; hop <= MaxRedirects; hop++)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, at);
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
            // Only the headers here: HttpClient would otherwise buffer the whole body before any limit could stop it.
            HttpResponseMessage response = await (http is HttpClient client
                ? client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
                : http.SendAsync(request, cancel)).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) { return (response, false); }
            using (response)
            {
                if (!IsRedirect(response.StatusCode) || Allowed(at, response.Headers.Location, files) is not { } next)
                {
                    return (null, hop == 0 && response.StatusCode == HttpStatusCode.NotFound && response.Headers.Contains(GitHubsOwn));
                }
                at = next;
            }
        }
        return (null, false);   // too many redirects
    }

    /// <summary>
    /// A small answer's bytes, or null when it cannot be had or is over <paramref name="most"/> bytes; <c>Missing</c> as for
    /// <see cref="GetAsync"/>.
    /// </summary>
    /// <param name="limit">The longest the whole request, redirects and body, may take.</param>
    internal static async Task<(byte[]? Bytes, bool Missing)> GetSmallAsync(HttpMessageInvoker http, Uri address, string userAgent,
        bool files, int most, TimeSpan limit, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(http);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(limit);
        try
        {
            (HttpResponseMessage? response, bool missing) = await GetAsync(http, address, userAgent, files, timeout.Token)
                .ConfigureAwait(false);
            using HttpResponseMessage? whole = response;
            if (response is null || response.Content.Headers.ContentLength > most) { return (null, missing); }
            using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using MemoryStream page = new();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = await body.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (page.Length + read > most) { return (null, false); }
                page.Write(buffer, 0, read);
            }
            return (page.ToArray(), false);
        }
        catch (Exception e) when (IsNoAnswer(e))
        {
            cancel.ThrowIfCancellationRequested();   // a cancel the caller asked for is theirs to see
            return (null, false);
        }
    }

    /// <summary>
    /// What a request that got no whole answer throws: offline, a name not found, a refused certificate, a time limit, an odd address.
    /// </summary>
    internal static bool IsNoAnswer(Exception e) =>
        e is HttpRequestException or IOException or OperationCanceledException or InvalidOperationException
            or UriFormatException or NotSupportedException;

    private static bool IsRedirect(HttpStatusCode code) => code is HttpStatusCode.MovedPermanently
        or HttpStatusCode.Found or HttpStatusCode.SeeOther
        or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    /// <summary>
    /// Where a redirect leads, when it is https on the usual port of github.com or, with <paramref name="files"/>, of GitHub's hosts for
    /// files. Null for anywhere else, and from GitHub's API, whose addresses here are never redirected.
    /// </summary>
    internal static Uri? Allowed(Uri from, Uri? location, bool files)
    {
        if (location is null || string.Equals(from.Host, ReleaseSource.ApiHost, StringComparison.OrdinalIgnoreCase)) { return null; }
        Uri to = location.IsAbsoluteUri ? location : new Uri(from, location);
        bool host = string.Equals(to.Host, ReleaseSource.Host, StringComparison.OrdinalIgnoreCase)
            || (files && to.Host.EndsWith(ReleaseSource.FilesHostEnd, StringComparison.OrdinalIgnoreCase));
        return host && to.Scheme == Uri.UriSchemeHttps && to.IsDefaultPort && string.IsNullOrEmpty(to.UserInfo) ? to : null;
    }
}
