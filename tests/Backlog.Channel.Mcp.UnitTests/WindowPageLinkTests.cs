using Backlog.Desktop.UI.Shell;

using Microsoft.Extensions.Logging;

namespace Backlog.Channel.Mcp.UnitTests;

/// <summary>The address the desktop app's own window loads its page at (local ADR 0098 §10).</summary>
public sealed class WindowPageLinkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 30, 0, TimeSpan.Zero);

    private readonly WindowLinkTokens _tokens = new(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now));
    private readonly RecordingLogger<WindowPageLinkTests> _log = new();

    [Fact]
    public void A_windows_link_names_the_window_the_query_and_a_token_that_redeems_once()
    {
        var link = Mint(new Dictionary<string, string> { ["scope"] = "backlog" });

        Assert.StartsWith("http://localhost:49213/window/devbook?scope=backlog&window=key-1&t=", link.AbsoluteUri, StringComparison.Ordinal);
        Assert.NotNull(_tokens.Redeem(TokenOf(link)));
        Assert.Null(_tokens.Redeem(TokenOf(link)));
    }

    [Theory]
    [InlineData("window")]
    [InlineData("Window")]
    [InlineData("t")]
    [InlineData("T")]
    public void A_surfaces_own_value_of_a_key_the_address_keeps_never_survives(string reserved)
    {
        var link = Mint(new Dictionary<string, string> { [reserved] = "forged" });

        Assert.DoesNotContain("forged", link.Query, StringComparison.Ordinal);
        Assert.Equal("key-1", SurfaceWindowRoute.QueryOf(link.AbsoluteUri)["window"]);
        Assert.NotNull(_tokens.Redeem(TokenOf(link)));
    }

    [Fact]
    public void A_browsers_link_names_no_window()
    {
        var link = WindowPageLink.Mint(_tokens, 49213, "devbook", new Dictionary<string, string> { ["window"] = "key-1" }, out var expires);

        Assert.DoesNotContain("window=", link.Query, StringComparison.Ordinal);
        Assert.Equal(Now.AddMinutes(10), expires);
        Assert.NotNull(_tokens.Redeem(TokenOf(link)));
    }

    [Fact]
    public void A_windows_link_is_logged_with_its_surface_and_expiry_and_never_its_token()
    {
        var link = Mint(new Dictionary<string, string>());

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("devbook", entry.Fields["SurfaceId"]);
        Assert.Equal(Now.AddMinutes(10), entry.Fields["Expires"]);
        Assert.DoesNotContain("open_window", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(TokenOf(link), entry.Message, StringComparison.Ordinal);
        Assert.All(entry.Fields.Values, value => Assert.DoesNotContain(TokenOf(link), value?.ToString() ?? string.Empty, StringComparison.Ordinal));
    }

    private Uri Mint(IReadOnlyDictionary<string, string> query) =>
        WindowPageLink.MintForWindow(_tokens, 49213, "devbook", query, "key-1", _log);

    private static string TokenOf(Uri link) => SurfaceWindowRoute.QueryOf(link.AbsoluteUri)[WindowLinkTokens.QueryKey];
}
