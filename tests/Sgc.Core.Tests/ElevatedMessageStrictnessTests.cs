// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>A message is read the same way by whoever reads it: a key given twice has no second meaning to hide behind.</summary>
public sealed class ElevatedMessageStrictnessTests
{
    private static readonly IReadOnlySet<string> Allowed = new HashSet<string> { "good-op", "other-op" };
    private static readonly string Id = Guid.NewGuid().ToString("D");

    [Theory]
    [InlineData("{\"op\":\"good-op\",\"op\":\"other-op\",\"args\":{},\"id\":\"%ID%\"}")]
    [InlineData("{\"op\":\"good-op\",\"args\":{},\"args\":{\"userSid\":\"S-1-5-21-1-2-3-4\"},\"id\":\"%ID%\"}")]
    [InlineData("{\"op\":\"good-op\",\"args\":{\"capacity\":1,\"capacity\":500},\"id\":\"%ID%\"}")]
    [InlineData("{\"op\":\"good-op\",\"args\":{\"a\":{\"b\":1,\"b\":2}},\"id\":\"%ID%\"}")]
    public void AKeyGivenTwiceMakesTheWholeRequestRefused(string line)
    {
        Assert.False(ElevatedMessage.TryReadRequest(line.Replace("%ID%", Id, StringComparison.Ordinal), Allowed,
            out ElevatedRequest? request, out _));
        Assert.Null(request);
    }

    [Fact]
    public void ARequestWithEachKeyOnceIsStillRead()
    {
        Assert.True(ElevatedMessage.TryReadRequest($"{{\"op\":\"good-op\",\"args\":{{\"capacity\":1}},\"id\":\"{Id}\"}}", Allowed,
            out ElevatedRequest? request, out _));
        Assert.Equal("good-op", request!.Op);
    }

    [Fact]
    public void AProgressOrResultWithAKeyGivenTwiceIsNotBelieved()
    {
        Assert.False(ElevatedMessage.TryReadProgress("{\"step\":1,\"step\":2,\"of\":3,\"say\":\"Working\"}", out _));
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"done\":true}", out _));
        Assert.False(ElevatedMessage.TryReadResult("{\"done\":false,\"reason\":\"One thing.\",\"reason\":\"Another.\",\"undone\":true}",
            out _));
    }
}
