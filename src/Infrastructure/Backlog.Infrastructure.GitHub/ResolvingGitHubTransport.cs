using System.Net;
using System.Text.Json;

namespace Backlog.Infrastructure.GitHub;

/// <summary>How the app is currently able to reach GitHub — the one line
/// Settings shows so nobody has to guess whether a push will work.</summary>
public sealed record GitHubConnection(bool IsConnected, string Summary, string? Account = null);

/// <summary>Answers "can this machine reach GitHub, and as whom?" — separate
/// from <see cref="IGitHubTransport"/> because Settings asks that question
/// without wanting to send anything.</summary>
public interface IGitHubConnectionProbe
{
    Task<GitHubConnection> DescribeAsync(CancellationToken cancellationToken = default);

    /// <summary>Forgets what was worked out so far, so signing in with
    /// <c>gh auth login</c> while the app is open is noticed.</summary>
    void Invalidate();
}

/// <summary>What "Test this account" found for one GitHub account: one sentence,
/// and whether it is good news.</summary>
public sealed record GitHubAccountCheck(bool Passed, string Summary);

/// <summary>
/// Answers "does this account's credential really authenticate as this account?", the
/// one thing a card cannot tell by looking at itself. Separate from
/// <see cref="IGitHubConnectionProbe"/>, whose question is machine-wide and which many
/// test doubles implement; this one is asked only from the account card.
/// </summary>
public interface IGitHubAccountProbe
{
    Task<GitHubAccountCheck> CheckAccountAsync(GitHubAccount account, CancellationToken cancellationToken = default);
}

/// <summary>
/// Picks how to talk to GitHub, per call. An unbound path goes out as the <c>gh</c>
/// CLI's identity when it is signed in, over HTTP on the token it hands over with
/// <c>gh api</c> as the fallback, else with a configured token. A path bound to an
/// account goes over HTTP with that account's credential, because <c>gh api</c> has no
/// per-call account selector.
/// </summary>
/// <remarks>Decision: local ADR 0031 §1 and §3</remarks>
public sealed class ResolvingGitHubTransport : IGitHubTransport, IGitHubConnectionProbe, IGitHubAccountProbe
{
    /// <summary>The host the CLI's token is borrowed for — the only one the HTTP
    /// route sends it to.</summary>
    private const string GitHubDotCom = "github.com";

    private readonly GitHubSettingsStore _settings;
    private readonly GhCliTransport _cli;
    private readonly TokenTransport _token;
    private readonly IGitHubCredentialResolver _credentials;
    private readonly IGhCliAccountSource _accounts;

    public ResolvingGitHubTransport(
        GitHubSettingsStore settings,
        GhCliTransport? cli = null,
        TokenTransport? token = null,
        IGitHubCredentialResolver? credentials = null,
        IGhCliAccountSource? accounts = null,
        IHttpClientFactory? httpClients = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _settings = settings;
        _cli = cli ?? new GhCliTransport();

        // Over the same executable as the CLI it probes, so the token borrowed for
        // the CLI's login comes from the same gh that said who is signed in.
        _accounts = accounts ?? new GhCliAccountSource(_cli.Executable);

        // One resolver, not two. Routing here and the credential the token
        // transport actually sends have to be the same answer, or a bound path
        // could be routed on one opinion and authenticated on another.
        _credentials = credentials ?? token?.Credentials ?? new GitHubCredentialResolver(settings, _accounts);
        _token = token ?? new TokenTransport(_credentials, () => settings.Current.ApiEndpoint, httpClients: httpClients);
    }

    /// <summary>Reads one environment variable. A seam so a test can say "GH_HOST is
    /// set" without changing the environment every other test in the process reads.</summary>
    internal Func<string, string?> EnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;

    public string Description => "GitHub CLI, or a personal access token";

    /// <summary>
    /// Whether this machine can reach GitHub at all: the pathless question, asked
    /// directly rather than by resolving a path, which is a different one from "which
    /// credential authenticates this path".
    /// </summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default) =>
        await _cli.IsAvailableAsync(cancellationToken).ConfigureAwait(false) || _credentials.HasAnyCredential;

    /// <summary>Re-checks the CLI and forgets any token extracted from it, so a
    /// <c>gh auth login</c>, a <c>gh auth logout</c> or a rotated credential is
    /// noticed while the app is open.</summary>
    public void Invalidate()
    {
        _cli.Invalidate();
        _accounts.Invalidate();
    }

    /// <summary>Describes the current connection for Settings.</summary>
    public async Task<GitHubConnection> DescribeAsync(CancellationToken cancellationToken = default)
    {
        if (await _cli.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            return new GitHubConnection(
                true,
                _cli.Account is null
                    ? "Connected through the GitHub CLI."
                    : $"Connected through the GitHub CLI as {_cli.Account}.",
                _cli.Account);
        }

        if (await _token.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            return new GitHubConnection(true, "Connected with a repository personal access token.");
        }

        return new GitHubConnection(
            false,
            "Not connected. Sign in with `gh auth login`, or paste a personal access token in repository settings.");
    }

    /// <summary>
    /// Resolves the credential the way a call bound to this account would - by a
    /// path that names the login, so the resolver's own rules apply, including its
    /// refusal to fall through to another identity - then asks <c>GET user</c> with
    /// it and holds GitHub's answer against the card.
    /// </summary>
    public async Task<GitHubAccountCheck> CheckAccountAsync(GitHubAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        GitHubCredential? credential;
        try
        {
            credential = await _credentials.ResolveAsync($"users/{account.Login}", cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubNotConfiguredException ex)
        {
            return new GitHubAccountCheck(false, ex.Message);
        }

        if (credential is not { IsBound: true })
        {
            return new GitHubAccountCheck(false, $"No credential on this machine is bound to '{account.Login}'.");
        }

        JsonElement user;
        try
        {
            user = await _token.SendAsAsync(credential, HttpMethod.Get, "user", cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubException ex)
        {
            return new GitHubAccountCheck(false, ex.Message);
        }
        catch (GitHubNotConfiguredException ex)
        {
            return new GitHubAccountCheck(false, ex.Message);
        }

        var login = user.ValueKind == JsonValueKind.Object
            && user.TryGetProperty("login", out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        var endpoint = string.IsNullOrWhiteSpace(credential.ApiEndpoint)
            ? _token.EndpointUri("user").GetLeftPart(UriPartial.Authority)
            : GitHubSettings.NormalizeApiEndpoint(credential.ApiEndpoint);

        if (login is null)
        {
            return new GitHubAccountCheck(false, $"GitHub at {endpoint} answered without saying whose credential this is.");
        }

        if (!GitHubAccount.IsSameLogin(login, account.Login))
        {
            return new GitHubAccountCheck(
                false,
                $"The credential for {account.Login} authenticates as {login}, not {account.Login}. Calls for {account.Login} would leave as the wrong person.");
        }

        return new GitHubAccountCheck(
            true,
            account.Credential is GitHubCredentialKind.GhCli
                ? $"GitHub recognises the GitHub CLI's token as {login} at {endpoint}."
                : $"GitHub recognises the token as {login} at {endpoint}.");
    }

    /// <summary>
    /// Carries one call the way its path decides: the credential is resolved before the
    /// CLI is asked, a bound path goes over HTTP, an unbound one takes the CLI's identity
    /// first and a repository's own token underneath it. The CLI's token is borrowed and
    /// held for <see cref="GhCliAccountSource.TokenLifetime"/>; a refused one surfaces as
    /// its 401 and is forgotten with the CLI's availability. The bound route's transport
    /// resolves again when it sends, so no credential passes between the two types.
    /// </summary>
    /// <remarks>Decision: local ADR 0031 §3</remarks>
    public async Task<JsonElement> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        string? apiVersion = null,
        CancellationToken cancellationToken = default)
    {
        var credential = await _credentials.ResolveAsync(path, cancellationToken).ConfigureAwait(false);

        if (credential is { IsBound: true })
        {
            return await _token.SendAsync(method, path, body, apiVersion, cancellationToken).ConfigureAwait(false);
        }

        if (await _cli.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await CliCredentialAsync(cancellationToken).ConfigureAwait(false) is { } borrowed)
            {
                try
                {
                    // SendAsAsync, never SendAsync: the token transport's own lookup
                    // would put the repository's token above the CLI's identity.
                    return await _token.SendAsAsync(borrowed, method, path, body, apiVersion, cancellationToken).ConfigureAwait(false);
                }
                catch (GitHubException ex) when (ex.Status == HttpStatusCode.Unauthorized)
                {
                    // Revoked or rotated since it was borrowed. Not sent again:
                    // guideline 0015 resends nothing after an authentication failure.
                    // Forgetting the token and the CLI's remembered availability
                    // makes the next call re-probe gh and borrow afresh — or fall
                    // back, when gh's own credential is the one that went bad.
                    _accounts.Invalidate();
                    _cli.Invalidate();
                    throw;
                }
            }

            return await _cli.SendAsync(method, path, body, apiVersion, cancellationToken).ConfigureAwait(false);
        }

        if (credential is not null || _credentials.HasAnyCredential)
        {
            return await _token.SendAsync(method, path, body, apiVersion, cancellationToken).ConfigureAwait(false);
        }

        throw new GitHubNotConfiguredException(
            "No way to reach GitHub. Sign in with `gh auth login`, or add a personal access token in repository settings.");
    }

    /// <summary>
    /// The token gh holds for the login it is signed in as, ready to send, or null when
    /// the call should stay with <c>gh api</c>. Only on github.com: an Enterprise endpoint,
    /// or a <c>GH_HOST</c> or <c>GH_ENTERPRISE_TOKEN</c> that moves gh elsewhere, keeps the
    /// call on <c>gh api</c> rather than putting a github.com token on another host.
    /// </summary>
    /// <remarks>Decision: local ADR 0031 §3</remarks>
    private async Task<GitHubCredential?> CliCredentialAsync(CancellationToken cancellationToken)
    {
        if (_cli.Account is not { } login || !OnGitHubDotCom()) return null;

        // github.com by name, not gh's default host: a gh signed in only to an
        // Enterprise host answers `gh api user` from there, and its token must never
        // be sent to api.github.com. Such a login has no github.com token, so nothing
        // is borrowed and the call stays with gh api.
        var token = await _accounts.GetTokenAsync(login, GitHubDotCom, cancellationToken).ConfigureAwait(false);

        return token is null
            ? null
            : new GitHubCredential(token, GitHubSettings.DefaultApiEndpoint, Account: null);
    }

    private bool OnGitHubDotCom()
    {
        if (!string.IsNullOrWhiteSpace(EnvironmentVariable("GH_HOST"))) return false;
        if (!string.IsNullOrWhiteSpace(EnvironmentVariable("GH_ENTERPRISE_TOKEN"))) return false;

        return GitHubSettings.IsDefaultApiEndpoint(_settings.Current.ApiEndpoint);
    }
}
