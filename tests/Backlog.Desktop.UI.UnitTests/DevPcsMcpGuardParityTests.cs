using Backlog.Desktop.UI.Mcp;
using Backlog.Modules.DevPc.Adapters.Mcp;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Dev PCs' guard keeps Backlog's loopback rule (local ADR 0103 §6), in a copy of its own because
/// neither app may reference the other's UI: the two predicates answer every origin alike.
/// </summary>
public class DevPcsMcpGuardParityTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://localhost")]
    [InlineData("HTTP://LOCALHOST:3000")]
    [InlineData("http://localhost:3000/")]
    [InlineData("http://127.0.0.2:5757")]
    [InlineData("http://[::1]:8080")]
    [InlineData("https://evil.example")]
    [InlineData("http://localhost.evil.example")]
    [InlineData("http://localhost@evil.example")]
    [InlineData("http://localhost/path")]
    [InlineData("http://localhost:")]
    [InlineData("http://localhost:99999")]
    [InlineData("file://localhost")]
    [InlineData("null")]
    [InlineData("http://[::1")]
    [InlineData("http://0.0.0.0")]
    [InlineData("http://192.168.1.10")]
    public void Both_guards_answer_an_origin_alike(string? origin)
    {
        Assert.Equal(McpLoopbackGuard.IsLoopbackOrigin(origin), DevPcsMcpGuard.IsLoopbackOrigin(origin));
    }
}
