// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Sgc.Core.Tests;

/// <summary>
/// What a release's setup file is taken to be: only what GitHub's API and the release's own list of checksums both say, asked at fixed
/// addresses. Anything missing, odd, too long or too slow vouches for nothing. No test reaches the internet.
/// </summary>
public sealed class GitHubProofsTests
{
    private const string Api = "https://api.github.com/repos/sgc-labs/PuddleJumper/releases/tags/puddle-jumper-v0.9.4";
    private const string List = "https://github.com/sgc-labs/PuddleJumper/releases/download/puddle-jumper-v0.9.4/SHA256SUMS.txt";
    private const string Setup = "PuddleJumperSetup-0.9.4.exe";
    private const string Files = "https://release-assets.githubusercontent.com/x?pass=y";
    private static readonly string Hash = string.Concat(Enumerable.Repeat("0a1B2c3D", 8));
    private static readonly string Other = new('7', 64);
    private static readonly string Sums = $"{Hash.ToUpperInvariant()}  {Setup}\n{Other}  setup-window/{Setup}\n{Other}  Sgc.Setup.dll\n";
    private static readonly ReleaseSource Source = new("sgc-labs", "PuddleJumper", "puddle-jumper-v", "PuddleJumperSetup-",
        "PuddleJumper", "Puddle Jumper");

    private static ReleaseVersion V(string text) =>
        ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    /// <summary>A release as the API describes one, with the parts that are read and some that are not.</summary>
    private static JsonObject Release() => new()
    {
        ["url"] = "https://api.github.com/repos/x/y/releases/1",
        ["tag_name"] = "puddle-jumper-v0.9.4",
        ["draft"] = false,
        ["prerelease"] = true,
        ["immutable"] = true,
        ["body"] = "Notes with \"quotes\"",
        ["assets"] = new JsonArray(Asset("SHA256SUMS.txt", Other), Asset(Setup, Hash.ToLowerInvariant())),
    };

    private static JsonObject Asset(string name, string hash) => new()
    {
        ["name"] = name,
        ["uploader"] = new JsonObject { ["login"] = "x" },
        ["state"] = "uploaded",
        ["size"] = 61_513_012,
        ["digest"] = "sha256:" + hash,
        ["browser_download_url"] = "https://evil.example.com/setup.exe",
    };

    private sealed class Stand(Func<string, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return answer(request.RequestUri!.OriginalString, cancellationToken);
        }
    }

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static HttpResponseMessage Redirect(string to)
    {
        HttpResponseMessage r = new(HttpStatusCode.Found);
        r.Headers.Location = new Uri(to);
        return r;
    }

    private static Stand Answers(string api, string sums) => new((at, _) => Task.FromResult(at switch
    {
        Api => Ok(api),
        List => Redirect(Files),      // as GitHub does for a release's files
        Files => Ok(sums),
        _ => throw new InvalidOperationException("Not an address to ask: " + at),
    }));

    private static async Task<ProvenSetup?> Ask(Stand stand, TimeSpan? limit = null, CancellationToken cancel = default)
    {
        ReleaseProof said = await Said(stand, limit, cancel);
        Assert.NotEqual(false, said.Published);   // nothing but GitHub's own word, from both places, says that a release is not there
        return said.Setup;
    }

    private static async Task<ReleaseProof> Said(Stand stand, TimeSpan? limit = null, CancellationToken cancel = default)
    {
        using HttpMessageInvoker http = new(stand, disposeHandler: false);
        return await new GitHubProofs(Source).ForAsync(V("0.9.4"), http, limit ?? TimeSpan.FromSeconds(20), cancel);
    }

    private static Task<ProvenSetup?> Ask(string api, string sums) => Ask(Answers(api, sums));

    [Fact]
    public async Task WhatBothPlacesSayIsTheSetupAndNothingElseIsSent()
    {
        Stand stand = Answers(Release().ToJsonString(), Sums);
        ProvenSetup? setup = await Ask(stand);
        Assert.NotNull(setup);
        Assert.Equal(("0.9.4", 61_513_012), (setup.Version.Text, setup.Size));
        Assert.Equal(Convert.FromHexString(Hash), setup.Sha256.ToArray());
        Assert.Equal([Api, List, Files], stand.Asked.Select(a => a.RequestUri!.OriginalString));   // never an address the answer gave
        Assert.All(stand.Asked, a =>
        {
            Assert.Equal(["User-Agent"], a.Headers.Select(h => h.Key));
            Assert.Equal(["PuddleJumper"], a.Headers.GetValues("User-Agent"));
            Assert.Equal((HttpMethod.Get, null), (a.Method, a.Content));
        });
    }

    [Fact]
    public async Task ARealHttpClientReadsThemToo()
    {
        using HttpClient http = new(Answers(Release().ToJsonString(), Sums)) { Timeout = Timeout.InfiniteTimeSpan };
        Assert.NotNull((await new GitHubProofs(Source).ForAsync(V("0.9.4"), http, TimeSpan.FromSeconds(20), default)).Setup);
    }

    // --- the API's answer ---

    public static TheoryData<string, string?> OddReleases => new()
    {
        { "tag_name", "\"puddle-jumper-v0.9.3\"" },
        { "tag_name", "\"Puddle-Jumper-v0.9.4\"" },
        { "tag_name", "null" },
        { "tag_name", null },
        { "draft", "true" },
        { "draft", "\"false\"" },
        { "draft", "null" },
        { "draft", null },
        { "assets", "[]" },
        { "assets", "{}" },
        { "assets", "null" },
        { "assets", "[1]" },
        { "assets", null },
    };

    [Theory]
    [MemberData(nameof(OddReleases))]
    public async Task AReleaseThatIsNotTheOneAskedForVouchesForNothing(string part, string? value)
    {
        JsonObject release = Release();
        Put(release, part, value);
        Assert.Null(await Ask(release.ToJsonString(), Sums));
    }

    public static TheoryData<string, string?> OddFiles => new()
    {
        { "name", "\"PuddleJumperSetup-0.9.3.exe\"" },
        { "name", "\"puddlejumpersetup-0.9.4.exe\"" },
        { "name", "null" },
        { "state", "\"open\"" },
        { "state", "null" },
        { "state", null },
        { "size", "0" },
        { "size", "-1" },
        { "size", "209715201" },
        { "size", "99999999999999999999" },
        { "size", "1.5" },
        { "size", "\"61513012\"" },
        { "size", null },
        { "digest", "null" },     // as for a file from before GitHub kept them
        { "digest", null },
        { "digest", "\"\"" },
        { "digest", "\"sha256:\"" },
        { "digest", "\"sha256:0a1b\"" },
        { "digest", "\"sha512:" + "0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d\"" },
        { "digest", "\"0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d\"" },
        { "digest", "\"sha256:0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3g\"" },
        { "digest", "\"sha256:0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a1b2c3d0a\"" },
    };

    [Theory]
    [MemberData(nameof(OddFiles))]
    public async Task AFileThatIsNotAsExpectedVouchesForNothing(string part, string? value)
    {
        JsonObject release = Release();
        Put(release["assets"]![1]!.AsObject(), part, value);
        Assert.Null(await Ask(release.ToJsonString(), Sums));
    }

    private static void Put(JsonObject into, string part, string? value)
    {
        _ = into.Remove(part);
        if (value is not null) { into[part] = JsonNode.Parse(value); }
    }

    [Fact]
    public async Task TwoFilesOfTheSetupsNameVouchForNothing()
    {
        JsonObject release = Release();
        release["assets"]!.AsArray().Add(Asset(Setup, Hash));
        Assert.Null(await Ask(release.ToJsonString(), Sums));
    }

    [Theory]
    [InlineData("\"draft\":false", "\"draft\":true,\"draft\":false")]
    [InlineData("\"size\":61513012", "\"size\":1,\"size\":61513012")]
    [InlineData("\"tag_name\"", "\"x\":[[[[[[[[[[[[[[[[[[[[]]]]]]]]]]]]]]]]]]]],\"tag_name\"")]
    [InlineData("\"tag_name\":\"puddle", "\"tag_name\":\"\\ud800puddle")]
    [InlineData("{\"url\"", "[{\"url\"")]
    public async Task AnAnswerThatCouldBeReadTwoWaysVouchesForNothing(string from, string to)
    {
        string answer = Release().ToJsonString();
        Assert.Contains(from, answer, StringComparison.Ordinal);
        Assert.Null(await Ask(answer.Replace(from, to, StringComparison.Ordinal), Sums));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("<html>Sign in to the network</html>")]
    public async Task AnythingButAReleaseVouchesForNothing(string answer)
    {
        Stand stand = Answers(answer, Sums);
        Assert.Null(await Ask(stand));
        Assert.Single(stand.Asked);   // the second place is not even asked
    }

    // --- the list of checksums ---

    [Theory]
    [InlineData("H  S\n", true)]
    [InlineData("H  S", true)]
    [InlineData("H  S\r\nO  other.exe\r\n", true)]
    [InlineData("H *S\n", true)]
    [InlineData("O  other.exe\nH  S\n", true)]
    [InlineData("O  S\n", false)]                 // it disagrees
    [InlineData("O  S\nH  S\n", false)]           // it says two things
    [InlineData("H  S\nH  S\n", false)]
    [InlineData("H\tS\n", false)]
    [InlineData("H S\n", false)]
    [InlineData("H   S\n", false)]
    [InlineData("H- S\n", false)]
    [InlineData(" H  S\n", false)]
    [InlineData("H  S \n", false)]
    [InlineData("H  folder/S\n", false)]
    [InlineData("S  H\n", false)]
    [InlineData("", false)]
    public async Task TheListMustNameTheSetupOnceWithTheSameHash(string list, bool good)
    {
        string sums = list.Replace("S", Setup, StringComparison.Ordinal)
            .Replace("H", Hash, StringComparison.Ordinal)
            .Replace("O", Other, StringComparison.Ordinal);
        Assert.Equal(good, await Ask(Release().ToJsonString(), sums) is not null);
    }

    // --- the requests ---

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]          // GitHub's answers past the hourly limit
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task AnyAnswerButOkFromEitherPlaceVouchesForNothing(HttpStatusCode code)
    {
        foreach (string bad in new[] { Api, List, Files })
        {
            Stand good = Answers(Release().ToJsonString(), Sums);
            using HttpMessageInvoker through = new(good);
            Assert.Null(await Ask(new Stand((at,
                cancel) => at == bad
                    ? Task.FromResult(new HttpResponseMessage(code))
                    : through.SendAsync(new HttpRequestMessage(HttpMethod.Get, at), cancel))));
        }
    }

    [Theory]
    [InlineData("https://api.github.com/repositories/1/releases/tags/puddle-jumper-v0.9.4")]
    [InlineData("https://github.com/x")]
    [InlineData("https://release-assets.githubusercontent.com/x")]
    [InlineData("https://example.com/x")]
    public async Task ARedirectFromTheApiIsNotFollowed(string to)
    {
        Stand stand = new((at, _) => Task.FromResult(at == Api ? Redirect(to) : Ok(Sums)));
        Assert.Null(await Ask(stand));
        // the hashes are asked for next, and nothing where the redirect points
        Assert.Equal([Api, List], stand.Asked.Select(r => r.RequestUri!.OriginalString));
    }

    [Theory]
    [InlineData("https://example.com/x")]
    [InlineData("http://github.com/x")]
    [InlineData("https://api.github.com/x")]
    public async Task ARedirectOfTheListAnywhereElseIsNotFollowed(string to)
    {
        Stand stand = new((at, _) => Task.FromResult(at == Api ? Ok(Release().ToJsonString()) : Redirect(to)));
        Assert.Null(await Ask(stand));
        Assert.Equal(2, stand.Asked.Count);
    }

    [Fact]
    public async Task AnAnswerOverItsLimitVouchesForNothing()
    {
        JsonObject release = Release();
        release["body"] = new string('x', GitHubProofs.MaxAnswer);
        Assert.Null(await Ask(release.ToJsonString(), Sums));
        Assert.Null(await Ask(Release().ToJsonString(), Sums + new string('\n', GitHubProofs.MaxSums)));
        release["body"] = new string('x', 400_000);   // far longer notes than GitHub takes
        Assert.NotNull(await Ask(release.ToJsonString(), Sums));
    }

    [Theory]
    [InlineData(Api)]
    [InlineData(Files)]
    public async Task APlaceThatNeverAnswersVouchesForNothingAndACancelIsThrown(string silent)
    {
        Stand good = Answers(Release().ToJsonString(), Sums);
        using HttpMessageInvoker through = new(good);
        TaskCompletionSource asked = new();
        Stand stand = new(async (at, cancel) =>
        {
            if (at != silent) { return await through.SendAsync(new HttpRequestMessage(HttpMethod.Get, at), cancel); }
            asked.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancel);
            return Ok(string.Empty);
        });
        Assert.Null(await Ask(stand, TimeSpan.FromMilliseconds(300)));

        using CancellationTokenSource stop = new();
        asked = new();
        Task<ProvenSetup?> asking = Ask(stand, cancel: stop.Token);
        await asked.Task;
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asking);
    }

    /// <summary>No such page, or another refusal, as GitHub says it, or as something in its place does.</summary>
    private static HttpResponseMessage Missing(bool github, HttpStatusCode status = HttpStatusCode.NotFound)
    {
        HttpResponseMessage r = new(status);
        // as api.github.com and github.com answer, 23 December 2026
        if (github) { r.Headers.Add("X-GitHub-Request-Id", "9D42:1A2B:3C4D5E:6F7A8B:69490000"); }
        return r;
    }

    [Theory]
    [InlineData("missing", "missing", false)]   // a tag with no release, or whose release is still a draft
    [InlineData("missing", "there", true)]
    [InlineData("there", "missing", true)]
    [InlineData("missing", "a proxy's", null)]
    [InlineData("a proxy's", "missing", null)]
    [InlineData("a proxy's", "a proxy's", true)]   // no answer from either: the list's word stands
    [InlineData("a proxy's", "there", true)]
    [InlineData("missing", "files missing", null)]
    [InlineData("403", "missing", null)]           // the limit on requests, which a shared address can reach
    [InlineData("429", "missing", null)]
    [InlineData("500", "missing", null)]
    [InlineData("403", "there", true)]
    [InlineData("429", "there", true)]
    [InlineData("missing", "500", null)]
    [InlineData("403", "403", true)]
    [InlineData("429", "429", true)]
    [InlineData("500", "500", true)]
    public async Task OnlyGitHubsOwnWordFromBothPlacesSaysThatAReleaseIsNotOut(string api, string sums, bool? published)
    {
        Stand stand = new((at, _) => Task.FromResult((at == Api ? api : sums) switch
        {
            "missing" => Missing(github: true),
            "a proxy's" => Missing(github: false),
            "403" or "429" or "500" =>
                Missing(github: true, (HttpStatusCode)int.Parse(at == Api ? api : sums, CultureInfo.InvariantCulture)),
            "files missing" => at == List ? Redirect(Files) : Missing(github: true),
            _ => at switch { Api => Ok(Release().ToJsonString()), List => Redirect(Files), _ => Ok(Sums) },
        }));
        ReleaseProof said = await Said(stand);
        Assert.Equal((published, null), (said.Published, said.Setup));
    }

    [Fact]
    public async Task NoConnectionVouchesForNothing() =>
        Assert.Null(await Ask(new Stand((_, _) => throw new HttpRequestException("No such host is known."))));
}
