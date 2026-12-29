// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Net;
using System.Text;

namespace Sgc.Core.Tests;

/// <summary>
/// Finding the newest published Puddle Jumper: the shape a version must have and how versions are ordered, reading GitHub's Atom feed of
/// the repository's releases, and the one request, with its limits. No test reaches the internet: every request goes to a stand-in.
/// </summary>
public sealed class ReleaseFeedTests
{
    private static ReleaseVersion V(string text) =>
        ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    private static readonly ReleaseSource Source = new("sgc-labs", "PuddleJumper", "puddle-jumper-v", "PuddleJumperSetup-",
        "PuddleJumper", "Puddle Jumper");
    private static readonly ReleaseFeed TheFeed = new(Source);

    /// <summary>The newest version a feed offers.</summary>
    private static ReleaseVersion? Newest(string? feed) => TheFeed.Read(feed) is { Versions: [var newest, ..] } ? newest : null;

    // --- versions ---

    [Theory]
    [InlineData("0.9.0", 0, 9, 0, false)]
    [InlineData("0.8.0-beta", 0, 8, 0, true)]
    [InlineData("1.0.0-rc.1", 1, 0, 0, true)]
    [InlineData("10.20.30", 10, 20, 30, false)]
    [InlineData("9999.9999.9999-a-b.c", 9999, 9999, 9999, true)]
    public void AVersionOfTheExpectedShapeIsRead(string text, int major, int minor, int patch, bool pre)
    {
        Assert.True(ReleaseVersion.TryParse(text, out ReleaseVersion? v));
        Assert.NotNull(v);
        Assert.Equal((major, minor, patch, pre), (v.Major, v.Minor, v.Patch, v.IsPreRelease));
        Assert.Equal(text, v.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0.9")]
    [InlineData("0.9.0.1")]
    [InlineData("v0.9.0")]
    [InlineData(" 0.9.0")]
    [InlineData("0.9.0 ")]
    [InlineData("0.9.0\n")]
    [InlineData("00.9.0")]
    [InlineData("0.09.0")]
    [InlineData("10000.0.0")]
    [InlineData("99999999999999999999.0.0")]
    [InlineData("0.9.0-")]
    [InlineData("0.9.0-beta..1")]
    [InlineData("0.9.0-beta.01")]
    [InlineData("0.9.0+build")]
    [InlineData("0.9.0-be ta")]
    [InlineData("0.9.0-beta/../x")]
    [InlineData("0.9.0-<script>")]
    [InlineData("٠.٩.٠")]   // digits, but not ASCII ones
    public void AnythingElseIsNotAVersion(string? text)
    {
        Assert.False(ReleaseVersion.TryParse(text, out ReleaseVersion? v));
        Assert.Null(v);
    }

    [Fact]
    public void ALabelIsAtMost32Characters()
    {
        Assert.Equal(32, ReleaseVersion.MaxLabel);
        Assert.True(ReleaseVersion.TryParse("0.9.0-" + new string('a', ReleaseVersion.MaxLabel), out _));
        Assert.False(ReleaseVersion.TryParse("0.9.0-" + new string('a', ReleaseVersion.MaxLabel + 1), out _));
        Assert.False(ReleaseVersion.TryParse("9999.9999.9999-" + new string('a', ReleaseVersion.MaxLabel + 1), out _));
    }

    [Fact]
    public void VersionsAreOrderedAsSemanticVersioningOrdersThem()
    {
        // Semantic Versioning 2.0.0, section 11: its own example, in order
        string[] order = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1",
            "1.0.0", "2.0.0", "2.1.0", "2.1.1"];
        for (int i = 0; i < order.Length; i++)
        {
            for (int j = 0; j < order.Length; j++)
            {
                Assert.Equal(Math.Sign(i.CompareTo(j)), Math.Sign(V(order[i]).CompareTo(V(order[j]))));
            }
        }
        Assert.True(V("0.9.10") > V("0.9.9"));
        Assert.True(V("1.0.0") > V("0.9.10"));
        Assert.True(V("0.9.1") > V("0.9.1-beta"));
        Assert.True(V("0.9.1-beta") > V("0.9.0"));
        ReleaseVersion one = V("0.9.0"), same = V("0.9.0");
        Assert.True(one == same);
        Assert.True(one <= same);
        Assert.True(one >= same);
        Assert.Equal(one.GetHashCode(), same.GetHashCode());
    }

    // --- the feed ---

    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<feed xmlns=\"http://www.w3.org/2005/Atom\" "
        + "xmlns:media=\"http://search.yahoo.com/mrss/\" xml:lang=\"en-US\">\n"
        + "  <id>tag:github.com,2008:https://github.com/sgc-labs/PuddleJumper/releases</id>\n"
        + "  <link type=\"text/html\" rel=\"alternate\" href=\"https://github.com/sgc-labs/PuddleJumper/releases\"/>\n"
        + "  <link type=\"application/atom+xml\" rel=\"self\" href=\"https://github.com/sgc-labs/PuddleJumper/releases.atom\"/>\n"
        + "  <title>Release notes from PuddleJumper</title>\n  <updated>2026-12-14T11:29:00Z</updated>\n";

    private const string Tail = "</feed>\n";

    /// <summary>One entry as GitHub writes them: its id names the repository's number and the tag, its link the release's page.</summary>
    private static string Entry(string tag, string? repo = "sgc-labs/PuddleJumper", bool withId = true,
        bool withLink = true, string? idTag = null) =>
        "  <entry>\n"
        + (withId ? $"    <id>tag:github.com,2008:Repository/912345678/{idTag ?? tag}</id>\n" : string.Empty)
        + "    <updated>2026-12-14T11:29:00Z</updated>\n"
        + (withLink
            ? $"    <link rel=\"alternate\" type=\"text/html\" href=\"https://github.com/{repo}/releases/tag/{tag}\"/>\n"
            : string.Empty)
        + $"    <title>{tag}</title>\n"
        + "    <content type=\"html\">&lt;p&gt;Notes&lt;/p&gt;</content>\n"
        + "    <author>\n      <name>someone</name>\n    </author>\n"
        + "    <media:thumbnail height=\"30\" width=\"30\" url=\"https://avatars.githubusercontent.com/u/1?s=60&amp;v=4\"/>\n"
        + "  </entry>\n";

    private static string Feed(params string[] entries) => Head + string.Concat(entries) + Tail;

    // --- where a version is ---

    [Fact]
    public void AVersionsAddressesComeFromFixedPartsAndTheVersionAlone()
    {
        Assert.Equal(new Uri("https://github.com/sgc-labs/PuddleJumper/releases.atom"), Source.Feed);
        Assert.Equal("PuddleJumperSetup-0.9.4.exe", Source.SetupName(V("0.9.4")));
        Assert.Equal(new Uri("https://github.com/sgc-labs/PuddleJumper/releases/download/puddle-jumper-v0.9.4/PuddleJumperSetup-0.9.4.exe"),
            Source.SetupAddress(V("0.9.4")));
        Assert.Equal(new Uri("https://github.com/sgc-labs/PuddleJumper/releases/download/puddle-jumper-v0.9.4/SHA256SUMS.txt"),
            Source.SumsAddress(V("0.9.4")));
        Assert.Equal(new Uri("https://api.github.com/repos/sgc-labs/PuddleJumper/releases/tags/puddle-jumper-v0.9.4"),
            Source.ReleaseAddress(V("0.9.4")));
        Assert.True(Source.IsSetupName("PuddleJumperSetup-1.0.0-rc.1.exe"));
        foreach (string other in new[] { "PuddleJumperSetup-.exe", "PuddleJumperSetup-0.9.exe", "puddlejumpersetup-0.9.4.exe",
            "PuddleJumperSetup-0.9.4.exe.txt", "x.exe", "busy" })
        {
            Assert.False(Source.IsSetupName(other), other);
        }
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a:b")]
    [InlineData("Puddle ")]
    [InlineData(" Puddle")]
    [InlineData("Puddle.")]
    [InlineData("")]
    public void AFolderIsOnePlainName(string folder) =>
        Assert.Throws<ArgumentException>(() => new ReleaseSource("sgc-labs", "PuddleJumper", "puddle-jumper-v",
            "PuddleJumperSetup-", "PuddleJumper", folder));

    [Theory]
    [InlineData("https://release-assets.githubusercontent.com/x?y=z", true)]
    [InlineData("https://objects.githubusercontent.com/x", true)]
    [InlineData("https://github.com/x", true)]
    [InlineData("/x", true)]
    [InlineData("https://githubusercontent.com/x", false)]
    [InlineData("https://evilgithubusercontent.com/x", false)]
    [InlineData("https://release-assets.githubusercontent.com.example.com/x", false)]
    [InlineData("http://release-assets.githubusercontent.com/x", false)]
    [InlineData("https://release-assets.githubusercontent.com:444/x", false)]
    [InlineData("https://api.github.com/x", false)]
    public void AFilesRedirectMayAlsoLeadToGithubsHostsForFiles(string to, bool allowed)
    {
        Uri from = new("https://github.com/a"), location = new(to, UriKind.RelativeOrAbsolute);
        Assert.Equal(allowed, ReleaseWeb.Allowed(from, location, files: true) is not null);
        if (to.Contains("usercontent", StringComparison.Ordinal)) { Assert.Null(ReleaseWeb.Allowed(from, location, files: false)); }
    }

    // --- withdrawn ---

    private static string Titled(string version, params string[] titles) =>
        Entry("puddle-jumper-v" + version)
            .Replace($"<title>puddle-jumper-v{version}</title>",
                string.Concat(titles.Select(t => $"<title>{t}</title>")), StringComparison.Ordinal);

    [Theory]
    [InlineData("Puddle Jumper 0.9.4 (withdrawn)")]
    [InlineData("(Withdrawn) Puddle Jumper 0.9.4")]
    [InlineData("Puddle Jumper 0.9.4 (WITHDRAWN)")]
    public void AWithdrawnVersionIsPassedOverForTheOneBeforeIt(string title)
    {
        Assert.Equal("0.9.3", Newest(Feed(Titled("0.9.4", title), Titled("0.9.3", "Puddle Jumper 0.9.3")))?.Text);
        Assert.Null(Newest(Feed(Titled("0.9.4", title))));
    }

    [Fact]
    public void AllVersionsAreListedNewestFirstAndAWithdrawnOneApart()
    {
        string feed = Feed(Titled("0.9.1", "Puddle Jumper 0.9.1"), Titled("0.9.3", "Puddle Jumper 0.9.3"),
            Titled("0.9.2", "Puddle Jumper 0.9.2 (withdrawn)"),
            // two entries that disagree: withdrawn
            Titled("0.9.3", "Puddle Jumper 0.9.3"), Titled("0.9.0", "Puddle Jumper 0.9.0 (withdrawn)"),
            Titled("0.9.0", "Puddle Jumper 0.9.0"));
        ReleaseList? list = TheFeed.Read(feed);
        Assert.NotNull(list);
        Assert.Equal(["0.9.3", "0.9.1"], list.Versions.Select(v => v.Text));
        Assert.Equal(["0.9.0", "0.9.2"], list.Withdrawn.Select(v => v.Text).Order(StringComparer.Ordinal));
        Assert.NotNull(TheFeed.Read(Feed(Titled("0.9.0", "(withdrawn)"))));   // a list that was read, with nothing on offer
        Assert.Null(TheFeed.Read(Feed()));
    }

    [Fact]
    public void AnEntryWithTwoTitlesIsLeftOut() =>
        Assert.Equal("0.9.3", Newest(Feed(Titled("0.9.4", "Puddle Jumper 0.9.4", "x"), Titled("0.9.3", "Not (withdrawn")))?.Text);

    [Fact]
    public void TheNewestIsFoundInAnyOrder()
    {
        string feed = Feed(Entry("puddle-jumper-v0.9.0"), Entry("puddle-jumper-v0.9.2"), Entry("puddle-jumper-v0.8.0-beta"),
            Entry("puddle-jumper-v0.9.1"));
        Assert.Equal("0.9.2", Newest(feed)?.Text);
    }

    [Fact]
    public void APreReleaseIsFound()
    {
        // every 0.9.x is a GitHub pre-release: the feed lists them, and so must this
        Assert.Equal("0.9.1-rc.1", Newest(Feed(Entry("puddle-jumper-v0.9.0"), Entry("puddle-jumper-v0.9.1-rc.1")))?.Text);
    }

    [Fact]
    public void AnEntryNeedsOnlyItsLinkOrItsId()
    {
        Assert.Equal("0.9.3", Newest(Feed(Entry("puddle-jumper-v0.9.3", withId: false)))?.Text);
        Assert.Equal("0.9.3", Newest(Feed(Entry("puddle-jumper-v0.9.3", withLink: false)))?.Text);
        Assert.Null(Newest(Feed(Entry("puddle-jumper-v0.9.3", withLink: false, withId: false))));
    }

    [Theory]
    [InlineData("chappaai-v9.0.0")]                  // another app's tag
    [InlineData("v9.0.0")]
    [InlineData("puddle-jumper-v9.0")]
    [InlineData("puddle-jumper-v9.0.0.0")]
    [InlineData("puddle-jumper-v99999.0.0")]
    [InlineData("puddle-jumper-v9.0.0-x/y")]
    [InlineData("puddle-jumper-v9.0.0?x=1")]
    [InlineData("puddle-jumper-v9.0.0#x")]
    [InlineData("PUDDLE-JUMPER-v9.0.0")]
    [InlineData("puddle-jumper-v9.0.0&#10;")]       // a line break at the end
    public void AnEntryWhoseTagIsNotOneOfThisAppsVersionsIsLeftOut(string tag)
    {
        Assert.Equal("0.9.0", Newest(Feed(Entry("puddle-jumper-v0.9.0"), Entry(tag)))?.Text);
    }

    [Theory]
    [InlineData("sgc-labs/MALP")]
    [InlineData("someone-else/PuddleJumper")]
    [InlineData("sgc-labs/PuddleJumper/x")]
    public void AnotherRepositorysEntryIsLeftOut(string repo)
    {
        Assert.Equal("0.9.0", Newest(Feed(Entry("puddle-jumper-v0.9.0"), Entry("puddle-jumper-v9.0.0", repo)))?.Text);
    }

    [Fact]
    public void LinkAndIdOnDifferentVersionsIsLeftOut()
    {
        Assert.Equal("0.9.0",
            Newest(Feed(Entry("puddle-jumper-v0.9.0"), Entry("puddle-jumper-v9.0.0", idTag: "puddle-jumper-v0.9.5")))?.Text);
    }

    [Fact]
    public void AnEntryWithTwoIdsOrTwoPagesIsLeftOut()
    {
        string twoIds =
            "  <entry>\n    <id>tag:github.com,2008:Repository/1/puddle-jumper-v9.0.0</id>\n    "
            + "<id>tag:github.com,2008:Repository/1/puddle-jumper-v9.0.0</id>\n  </entry>\n";
        string twoLinks = "  <entry>\n    <link href=\"https://github.com/sgc-labs/PuddleJumper/releases/tag/puddle-jumper-v9.0.0\"/>\n"
            + "    <link rel=\"alternate\" "
            + "href=\"https://github.com/sgc-labs/PuddleJumper/releases/tag/puddle-jumper-v9.0.1\"/>\n  </entry>\n";
        Assert.Equal("0.9.0", Newest(Feed(Entry("puddle-jumper-v0.9.0"), twoIds, twoLinks))?.Text);
    }

    [Fact]
    public void AnEntryInsideAnotherElementIsNotOne()
    {
        string hidden = "  <title><entry><id>tag:github.com,2008:Repository/1/puddle-jumper-v9.0.0</id></entry></title>\n";
        Assert.Equal("0.9.0", Newest(Head + hidden + Entry("puddle-jumper-v0.9.0") + Tail)?.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not xml at all")]
    [InlineData("<html><body>Something went wrong</body></html>")]
    [InlineData("<feed><entry><id>tag:github.com,2008:Repository/1/puddle-jumper-v9.0.0</id></entry></feed>")]   // no Atom namespace
    [InlineData("<?xml version=\"1.0\"?><feed xmlns=\"http://www.w3.org/2005/Atom\"><entry>")]                     // cut short
    public void AnythingButAnAtomFeedFindsNothing(string? page)
    {
        Assert.Null(Newest(page));
    }

    [Fact]
    public void AFeedWithNoEntriesFindsNothing()
    {
        Assert.Null(Newest(Feed()));
    }

    [Fact]
    public void ADocumentTypeIsRefusedSoNoEntityIsEverExpanded()
    {
        string bomb = "<?xml version=\"1.0\"?>\n<!DOCTYPE feed [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">"
            + "<!ENTITY v \"puddle-jumper-v9.0.0\">]>\n<feed xmlns=\"http://www.w3.org/2005/Atom\"><entry><id>"
            + "tag:github.com,2008:Repository/1/&v;</id></entry><title>&b;</title></feed>";
        Assert.Null(Newest(bomb));
        string outside = "<?xml version=\"1.0\"?>\n<!DOCTYPE feed SYSTEM \"https://example.invalid/x.dtd\">\n"
            + Feed(Entry("puddle-jumper-v9.0.0"));
        Assert.Null(Newest(outside));
        Assert.Equal("9.0.0", Newest(Feed(Entry("puddle-jumper-v9.0.0")))?.Text);   // the same list without it is read
    }

    [Fact]
    public void OnlyTheFirst200EntriesAreRead()
    {
        string[] entries = [.. Enumerable.Range(0, 200).Select(i => Entry("puddle-jumper-v0.0." + i)), Entry("puddle-jumper-v9.0.0")];
        Assert.Equal("0.0.199", Newest(Feed(entries))?.Text);
    }

    [Fact]
    public void AFeedLargerThan1MbIsNotRead()
    {
        string padding = "  <subtitle>" + new string('x', ReleaseFeed.MaxBytes) + "</subtitle>\n";
        Assert.Null(Newest(Head + padding + Entry("puddle-jumper-v0.9.0") + Tail));
    }

    // --- the request ---

    private sealed class Stand : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _answer;

        public Stand(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) => _answer = answer;

        public Stand(Func<HttpRequestMessage, HttpResponseMessage> answer) => _answer = (r, _) => Task.FromResult(answer(r));

        public List<HttpRequestMessage> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return _answer(request, cancellationToken);
        }
    }

    /// <summary>A body whose length is not said beforehand, sent in pieces, as a chunked answer is.</summary>
    private sealed class Unsized(int bytes) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            byte[] piece = new byte[4096];
            Array.Fill(piece, (byte)'x');
            for (int sent = 0; sent < bytes; sent += piece.Length)
            {
                await stream.WriteAsync(piece.AsMemory(0, Math.Min(piece.Length, bytes - sent)));
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>
    /// A body read as a stream, as the real handler's is: made as it is read, and counted, so a test sees how much of it was taken. Read
    /// whole by a client that buffers (<see cref="SerializeToStreamAsync"/>), it is all taken.
    /// </summary>
    private sealed class Streamed(long bytes) : HttpContent
    {
        public long Taken { get; private set; }

        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new Made(this, bytes));

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            using Stream made = new Made(this, bytes);
            await made.CopyToAsync(stream);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        private sealed class Made(Streamed owner, long bytes) : Stream
        {
            private long _left = bytes;

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = (int)Math.Min(count, _left);
                Array.Fill(buffer, (byte)'x', offset, n);
                _left -= n;
                owner.Taken += n;
                return n;
            }
        }
    }

    private static HttpResponseMessage Ok(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/atom+xml") };

    private static HttpResponseMessage Redirect(string to, HttpStatusCode code = HttpStatusCode.Found)
    {
        HttpResponseMessage r = new(code);
        r.Headers.Location = new Uri(to, UriKind.RelativeOrAbsolute);
        return r;
    }

    private static async Task<ReleaseVersion?> Ask(Stand stand, TimeSpan? limit = null, CancellationToken cancel = default)
    {
        using HttpMessageInvoker http = new(stand, disposeHandler: false);
        return (await TheFeed.ReadAsync(http, limit ?? TimeSpan.FromSeconds(10), cancel))?.Versions[0];
    }

    [Fact]
    public async Task OneGetToTheFixedAddressWithOnlyAUserAgent()
    {
        Stand stand = new(_ => Ok(Feed(Entry("puddle-jumper-v0.9.2"))));
        Assert.Equal("0.9.2", (await Ask(stand))?.Text);
        HttpRequestMessage asked = Assert.Single(stand.Asked);
        Assert.Equal(HttpMethod.Get, asked.Method);
        Assert.Equal(new Uri("https://github.com/sgc-labs/PuddleJumper/releases.atom"), asked.RequestUri);
        Assert.Equal(Source.Feed.OriginalString, asked.RequestUri!.OriginalString);
        Assert.Equal(["User-Agent"], asked.Headers.Select(h => h.Key));   // no cookie, no sign-in, nothing that tells one PC from another
        Assert.Equal(["PuddleJumper"], asked.Headers.GetValues("User-Agent"));
        Assert.Null(asked.Content);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.SeeOther)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task ARedirectOnGithubIsFollowed(HttpStatusCode code)
    {
        Stand stand = new(r => r.RequestUri!.AbsolutePath == "/sgc-labs/PuddleJumper/releases.atom"
            ? Redirect("/sgc-labs/PuddleJumper-Renamed/releases.atom", code)
            : Ok(Feed(Entry("puddle-jumper-v0.9.2"))));
        Assert.Equal("0.9.2", (await Ask(stand))?.Text);
        Assert.Equal(2, stand.Asked.Count);
        Assert.Equal(new Uri("https://github.com/sgc-labs/PuddleJumper-Renamed/releases.atom"), stand.Asked[1].RequestUri);
        Assert.Equal(["User-Agent"], stand.Asked[1].Headers.Select(h => h.Key));
    }

    [Theory]
    [InlineData("https://example.com/releases.atom")]
    [InlineData("https://github.com.example.com/releases.atom")]
    [InlineData("https://api.github.com/repos/sgc-labs/PuddleJumper/releases")]
    [InlineData("http://github.com/sgc-labs/PuddleJumper/releases.atom")]
    [InlineData("https://github.com:8443/sgc-labs/PuddleJumper/releases.atom")]
    // a sign-in in the address (written in two so it is not read as an e-mail address)
    [InlineData("https://user:pass" + "@github.com/sgc-labs/PuddleJumper/releases.atom")]
    [InlineData("//example.com/releases.atom")]
    [InlineData("file:///C:/Windows/win.ini")]
    public async Task ARedirectAnywhereButGithubByHttpsIsNotFollowed(string to)
    {
        int count = 0;
        Stand stand = new(_ => ++count == 1 ? Redirect(to) : Ok(Feed(Entry("puddle-jumper-v9.9.9"))));
        Assert.Null(await Ask(stand));
        Assert.Single(stand.Asked);
    }

    [Fact]
    public async Task ARedirectWithNoAddressFindsNothing()
    {
        Stand stand = new(_ => new HttpResponseMessage(HttpStatusCode.Found));
        Assert.Null(await Ask(stand));
        Assert.Single(stand.Asked);
    }

    [Fact]
    public async Task AtMostThreeRedirectsAreFollowed()
    {
        int hop = 0;
        Stand three = new(_ => ++hop <= 3 ? Redirect("https://github.com/hop" + hop) : Ok(Feed(Entry("puddle-jumper-v0.9.2"))));
        Assert.Equal("0.9.2", (await Ask(three))?.Text);
        Assert.Equal(4, three.Asked.Count);

        Stand forever = new(_ => Redirect("https://github.com/again"));
        Assert.Null(await Ask(forever));
        Assert.Equal(ReleaseWeb.MaxRedirects + 1, forever.Asked.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.NotModified)]
    public async Task AnyAnswerButOkFindsNothing(HttpStatusCode code)
    {
        Stand stand = new(_ => new HttpResponseMessage(code) { Content = new StringContent(Feed(Entry("puddle-jumper-v9.9.9"))) });
        Assert.Null(await Ask(stand));
    }

    [Fact]
    public async Task ABodyOverTheLimitIsNotReadSizedOrNot()
    {
        Stand said = new(_ => Ok(new string('x', ReleaseFeed.MaxBytes + 1)));
        Assert.Null(await Ask(said));
        Stand unsaid = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new Unsized(ReleaseFeed.MaxBytes + 1) });
        Assert.Null(await Ask(unsaid));
    }

    [Fact]
    public async Task ARealHttpClientStopsALongBodyAtTheLimitYetReadsAFeed()
    {
        // the app sends through an HttpClient, whose plain SendAsync reads the whole body before it returns:
        // the limit must hold through one too
        Streamed long32 = new(32L << 20);
        Stand stand = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = long32 });
        using (HttpClient client = new(stand, disposeHandler: false))
        {
            Assert.Null(await TheFeed.ReadAsync(client, TimeSpan.FromSeconds(10), CancellationToken.None));
        }
        Assert.InRange(long32.Taken, ReleaseFeed.MaxBytes, ReleaseFeed.MaxBytes + (64 << 10));

        Stand feed = new(_ => Ok(Feed(Entry("puddle-jumper-v0.9.2"))));
        using HttpClient real = new(feed, disposeHandler: false);
        Assert.Equal("0.9.2", (await TheFeed.ReadAsync(real, TimeSpan.FromSeconds(10), CancellationToken.None))?.Versions[0].Text);
    }

    [Fact]
    public async Task NoConnectionFindsNothingAndThrowsNothing()
    {
        Stand stand = new((_, _) => Task.FromException<HttpResponseMessage>(new HttpRequestException("No such host is known.")));
        Assert.Null(await Ask(stand));
    }

    [Fact]
    public async Task AnAnswerThatTakesTooLongFindsNothing()
    {
        Stand stand = new(async (_, c) =>
        {
            await Task.Delay(Timeout.Infinite, c);
            return Ok(string.Empty);
        });
        Assert.Null(await Ask(stand, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task ACancelTheCallerAskedForIsThrown()
    {
        using CancellationTokenSource stop = new();
        Stand stand = new(async (_, c) =>
        {
            await stop.CancelAsync();
            await Task.Delay(Timeout.Infinite, c);
            return Ok(string.Empty);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ask(stand, cancel: stop.Token));
    }

    [Fact]
    public void NothingIsFollowedUnpackedKeptOrSignedInToByItself()
    {
        using SocketsHttpHandler handler = ReleaseWeb.Handler();
        Assert.False(handler.AllowAutoRedirect);
        Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);
        Assert.False(handler.UseCookies);
        Assert.False(handler.PreAuthenticate);
        Assert.Null(handler.Credentials);
        Assert.Equal(TimeSpan.FromSeconds(20), handler.ConnectTimeout);
    }

    [Fact]
    public void TheLimitsAreAsDocumented()
    {
        Assert.Equal(1024 * 1024, ReleaseFeed.MaxBytes);
        Assert.Equal(3, ReleaseWeb.MaxRedirects);
        Assert.Equal(TimeSpan.FromSeconds(20), ReleaseFeed.Limit);
        Assert.Equal("PuddleJumper", Source.UserAgent);
        Assert.Equal("https://github.com/sgc-labs/PuddleJumper/releases.atom", Source.Feed.OriginalString);
    }
}
