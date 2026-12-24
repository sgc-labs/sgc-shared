// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Sgc.Core.Tests;

/// <summary>The messages between an app and the elevated helper (docs/elevated-helper.md).</summary>
public sealed class ElevatedMessageTests
{
    private static readonly HashSet<string> Allowed = ["snowflake-settings", "snowflake-setup"];
    private static readonly string Id = "3f2504e0-4f89-41d3-9a0c-0305e82c3301";

    private static JsonElement Num(int n) => JsonSerializer.SerializeToElement(n);

    [Fact]
    public void ARequestRoundTrips()
    {
        ElevatedRequest sent = new("snowflake-settings",
            new Dictionary<string, JsonElement> { ["capacity"] = Num(5), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(true) },
            Id);
        string line = ElevatedMessage.ToLine(sent);
        Assert.DoesNotContain('\n', line);
        Assert.True(ElevatedMessage.TryReadRequest(line, Allowed, out ElevatedRequest? got, out _));
        Assert.Equal("snowflake-settings", got!.Op);
        Assert.Equal(Id, got.Id);
        Assert.Equal(5, got.Args["capacity"].GetInt32());
        Assert.True(got.Args["pauseOnBattery"].GetBoolean());
    }

    [Theory]
    [InlineData("""{"op":"format-disk","args":{},"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301"}""")]       // not on the allowlist
    [InlineData("""{"op":"Snowflake-Settings","args":{},"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301"}""")]    // not a name
    [InlineData("""{"op":"snowflake-settings","args":{},"id":"not-a-guid"}""")]
    [InlineData("""{"op":"snowflake-settings","args":[],"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301"}""")]   // args not an object
    [InlineData("""{"op":"snowflake-settings","args":{"a b":1},"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301"}""")]
    // a field not expected
    [InlineData("""{"op":"snowflake-settings","args":{},"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301","run":"cmd"}""")]
    [InlineData("""{"op":5,"args":{},"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301"}""")]
    [InlineData("""{"args":{},"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301"}""")]
    [InlineData("[1,2]")]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData(null)]
    public void ARequestThatIsNotExactlyRightIsRefused(string? line)
    {
        Assert.False(ElevatedMessage.TryReadRequest(line, Allowed, out ElevatedRequest? got, out string why));
        Assert.Null(got);
        Assert.NotEmpty(why);
    }

    [Fact]
    public void ALineWithARawNewlineOrControlCharacterIsRefused()
    {
        string good = ElevatedMessage.ToLine(new ElevatedRequest("snowflake-setup", new Dictionary<string, JsonElement>(), Id));
        Assert.False(ElevatedMessage.TryReadRequest(good + "\n{}", Allowed, out _, out _));
        Assert.False(ElevatedMessage.TryReadRequest(good.Replace("snowflake-setup", "snowflake-setup\t", StringComparison.Ordinal),
            Allowed, out _, out _));
    }

    [Fact]
    public void ALineOver64KbIsRefusedToReadAndToWrite()
    {
        string padded = """{"op":"snowflake-setup","args":{},"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3301","x":""" + "\""
            + new string('a', ElevatedMessage.MostBytes) + "\"}";
        Assert.False(ElevatedMessage.TryReadRequest(padded, Allowed, out _, out _));
        ElevatedRequest big = new("snowflake-setup",
            new Dictionary<string, JsonElement> { ["note"] = JsonSerializer.SerializeToElement(new string('a',
                ElevatedMessage.MostBytes)) },
            Id);
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(big));
    }

    [Fact]
    public void ANewlineInsideAStringIsEscapedSoTheLineStaysOneLine()
    {
        ElevatedProgress p = new(1, 2, "First\nSecond");
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(p));   // the writer refuses what the reader would
        // and the reader refuses a sentence with a control character in it
        Assert.False(ElevatedMessage.TryReadProgress("{\"step\":1,\"of\":2,\"say\":\"First\\nSecond\"}", out _));
    }

    [Fact]
    public void TooManyArgumentsAreRefused()
    {
        Dictionary<string, JsonElement> many = Enumerable.Range(0, 40).ToDictionary(i => "a" + i, i => Num(i));
        string line = ElevatedMessage.ToLine(new ElevatedRequest("snowflake-setup", many, Id));
        Assert.False(ElevatedMessage.TryReadRequest(line, Allowed, out _, out _));
    }

    [Fact]
    public void ProgressRoundTripsAndKeepsToItsRules()
    {
        Assert.True(ElevatedMessage.TryReadProgress(ElevatedMessage.ToLine(new ElevatedProgress(3, 8, "Setting the speed limit")),
            out ElevatedProgress? p));
        Assert.Equal((3, 8, "Setting the speed limit"), (p!.Step, p.Of, p.Say));
        foreach (string bad in new[]
        {
            """{"step":0,"of":8,"say":"x"}""", """{"step":9,"of":8,"say":"x"}""", """{"step":1,"of":101,"say":"x"}""",
            """{"step":1,"of":2,"say":""}""",
            """{"step":1,"of":2,"say":"C:\\Windows\\System32"}""", """{"step":"1","of":2,"say":"x"}""",
            """{"step":1,"of":2,"say":"x","extra":1}""", """{"step":1.5,"of":2,"say":"x"}""",
        })
        {
            Assert.False(ElevatedMessage.TryReadProgress(bad, out _), bad);
        }
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(new ElevatedProgress(1, 2, new string('x', 201))));
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(new ElevatedProgress(3, 2, "x")));
        // step 0 is the launcher's own "approved", never a line from the helper: it can be neither written nor read
        Assert.True(ElevatedProgress.Approved.IsApproval);
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(ElevatedProgress.Approved));
        Assert.False(ElevatedMessage.TryReadProgress("""{"step":0,"of":1,"say":"Approved."}""", out _));
        Assert.Throws<ArgumentException>(() => ElevatedMessage.ToLine(new ElevatedResult(false, null, true)));
    }

    [Fact]
    public void ResultsRoundTrip()
    {
        Assert.True(ElevatedMessage.TryReadResult(ElevatedMessage.ToLine(new ElevatedResult(true, null, false)), out ElevatedResult? ok));
        Assert.True(ok!.Done);
        Assert.True(ElevatedMessage.TryReadResult(ElevatedMessage.ToLine(new ElevatedResult(false, "The speed limit could not be set.",
            true)), out ElevatedResult? failed));
        Assert.False(failed!.Done);
        Assert.Equal("The speed limit could not be set.", failed.Reason);
        Assert.True(failed.Undone);
    }

    [Theory]
    [InlineData("""{"done":false,"undone":true}""")]                                   // no reason
    [InlineData("""{"done":false,"reason":"x"}""")]                                    // no undone
    [InlineData("""{"done":false,"reason":"","undone":true}""")]
    [InlineData("""{"done":false,"reason":"see C:\\Temp\\log","undone":true}""")]
    [InlineData("""{"done":true,"reason":"x"}""")]                                     // a field a success does not have
    [InlineData("""{"done":"yes"}""")]
    [InlineData("""{"ok":true}""")]
    public void AResultThatIsNotExactlyRightIsRefused(string line)
    {
        Assert.False(ElevatedMessage.TryReadResult(line, out ElevatedResult? r));
        Assert.Null(r);
    }
}