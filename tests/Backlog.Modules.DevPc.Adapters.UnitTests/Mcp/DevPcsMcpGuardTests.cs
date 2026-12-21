using Backlog.Modules.DevPc.Adapters.Mcp;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Mcp;

/// <summary>
/// The loopback protection in front of Dev PCs' MCP listener, Backlog's (local ADR 0012 §1) kept by
/// Dev PCs' own (local ADR 0103 §6): an <c>Origin</c> that is absent or loopback, then this PC's
/// bearer token, each header sent once.
/// </summary>
public sealed class DevPcsMcpGuardTests
{
    private const string Token = "a-token-only-this-pc-keeps";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://localhost")]
    [InlineData("http://localhost:5758")]
    [InlineData("https://LOCALHOST:3000/")]
    [InlineData("http://127.0.0.1:5758")]
    [InlineData("http://127.8.9.10")]
    [InlineData("http://[::1]:5758")]
    public void A_loopback_or_absent_origin_is_answered(string? origin)
    {
        Assert.True(DevPcsMcpGuard.IsLoopbackOrigin(origin));
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("http://localhost.evil.example")]
    [InlineData("http://loopback")]
    [InlineData("http://localhost@evil.example")]
    [InlineData("http://localhost/path")]
    [InlineData("http://localhost:")]
    [InlineData("http://localhost:58a")]
    [InlineData("file://localhost")]
    [InlineData("null")]
    [InlineData("http://[::1")]
    [InlineData("http://192.168.1.10:5758")]
    public void Any_other_origin_is_refused(string origin)
    {
        Assert.False(DevPcsMcpGuard.IsLoopbackOrigin(origin));
        Assert.Equal(DevPcsMcpVerdict.ForeignOrigin, DevPcsMcpGuard.Check([origin], [$"Bearer {Token}"], Token));
    }

    [Fact]
    public void The_right_token_from_loopback_is_let_through()
    {
        Assert.Equal(DevPcsMcpVerdict.Allowed, DevPcsMcpGuard.Check([], [$"Bearer {Token}"], Token));
        Assert.Equal(DevPcsMcpVerdict.Allowed, DevPcsMcpGuard.Check(["http://localhost:5758"], [$"bearer {Token}"], Token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Bearer")]
    [InlineData("Bearer wrong-token")]
    [InlineData("Basic YTpi")]
    [InlineData("a-token-only-this-pc-keeps")]
    public void A_missing_or_wrong_token_is_refused(string? authorization)
    {
        IReadOnlyList<string?> authorizations = authorization is null ? [] : [authorization];

        Assert.Equal(DevPcsMcpVerdict.NoToken, DevPcsMcpGuard.Check([], authorizations, Token));
    }

    [Fact]
    public void A_header_sent_twice_is_refused()
    {
        Assert.Equal(DevPcsMcpVerdict.ForeignOrigin, DevPcsMcpGuard.Check(["http://localhost", "http://localhost"], [$"Bearer {Token}"], Token));
        Assert.Equal(DevPcsMcpVerdict.NoToken, DevPcsMcpGuard.Check([], [$"Bearer {Token}", $"Bearer {Token}"], Token));
    }

    /// <summary>The harness takes no token, as Backlog's harness does; the Origin check still holds.</summary>
    [Fact]
    public void Without_a_token_only_the_origin_is_checked()
    {
        Assert.Equal(DevPcsMcpVerdict.Allowed, DevPcsMcpGuard.Check([], [], token: null));
        Assert.Equal(DevPcsMcpVerdict.ForeignOrigin, DevPcsMcpGuard.Check(["https://evil.example"], [], token: null));
    }
}
