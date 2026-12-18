using System.Text.Json;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// Who GitHub thinks we are.
/// </summary>
/// <remarks>
/// Asked of GitHub, never a typed setting, which would go stale or, mistyped, point
/// Insights at somebody else's work. Apart from <see cref="IGitHubClient"/> so the
/// activity filter and the billing endpoint choice can fake it on its own.
/// </remarks>
public interface IGitHubIdentityClient
{
    /// <summary>The authenticated account's login, or null when GitHub cannot be
    /// reached or is not authenticated.</summary>
    Task<string?> GetLoginAsync(CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IGitHubIdentityClient"/>
public sealed class GitHubIdentityClient(IGitHubTransport transport) : IGitHubIdentityClient
{
    /// <summary>
    /// Cached for the lifetime of the client. The signed-in account does not change
    /// while the app is open, and the alternative is a round trip in front of every
    /// activity fetch.
    /// </summary>
    private string? _login;

    private bool _asked;

    public async Task<string?> GetLoginAsync(CancellationToken cancellationToken = default)
    {
        if (_asked) return _login;

        try
        {
            var response = await transport
                .SendAsync(HttpMethod.Get, "user", body: null, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            _login = response.ValueKind == JsonValueKind.Object
                && response.TryGetProperty("login", out var login)
                && login.ValueKind == JsonValueKind.String
                    ? login.GetString()
                    : null;
        }
        catch (GitHubException)
        {
            _login = null;
        }
        catch (GitHubNotConfiguredException)
        {
            _login = null;
        }

        _asked = true;

        return _login;
    }
}
