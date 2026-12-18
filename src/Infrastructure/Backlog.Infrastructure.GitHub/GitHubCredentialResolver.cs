namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// The credential one call leaves with. <see cref="Account"/> is the login it was
/// chosen <em>by name</em> for, or null for an unbound repository's own token. A named
/// credential wins over the CLI and is never substituted; an unnamed one sits under it.
/// </summary>
/// <remarks>Decision: local ADR 0031 §1</remarks>
public sealed record GitHubCredential(string Token, string? ApiEndpoint, string? Account)
{
    /// <summary>Whether this credential was chosen by name.</summary>
    public bool IsBound => Account is not null;
}

/// <summary>
/// Answers "which credential authenticates this path", per call. Asynchronous
/// because taking a token from the <c>gh</c> CLI is a subprocess. Whether the machine
/// holds any credential is a separate member that never picks one for a call.
/// </summary>
/// <remarks>Decision: local ADR 0031 §1</remarks>
public interface IGitHubCredentialResolver
{
    /// <summary>
    /// The credential this path's call must go out with, or null when it goes out
    /// as this machine's default identity.
    /// <para>
    /// Throws <see cref="GitHubNotConfiguredException"/> naming the account when the
    /// path is bound to one this machine cannot satisfy. It never falls through to
    /// another identity — falling through is the bug.
    /// </para>
    /// </summary>
    Task<GitHubCredential?> ResolveAsync(string? path, CancellationToken cancellationToken = default);

    /// <summary>Whether this machine holds a token at all. The only question the
    /// availability probe asks, and it is never permitted to select a credential for
    /// a request.</summary>
    bool HasAnyCredential { get; }
}

/// <summary>
/// Resolves against the configuration and the <c>gh</c> CLI. Reads
/// <c>settings.Current</c> <em>per call</em>, never a snapshot: every mutator and
/// <c>Reload()</c> replaces <c>Current</c>, so a token set after startup must be seen.
/// </summary>
public sealed class GitHubCredentialResolver : IGitHubCredentialResolver
{
    private readonly Func<GitHubSettings> _settings;
    private readonly IGhCliAccountSource _accounts;

    public GitHubCredentialResolver(GitHubSettingsStore settings, IGhCliAccountSource? accounts = null)
        : this(() => settings.Current, accounts)
    {
        ArgumentNullException.ThrowIfNull(settings);
    }

    /// <summary>
    /// The composed form: the settings read per call, and the CLI to extract a
    /// credential from.
    /// <para>
    /// A <see cref="Func{TResult}"/> rather than the value, and the shape is the
    /// point: reading the settings per call is exactly what the type it replaces did
    /// not do, and a resolver holding a snapshot would reintroduce the defect it was
    /// written to fix.
    /// </para>
    /// </summary>
    public GitHubCredentialResolver(Func<GitHubSettings> settings, IGhCliAccountSource? accounts = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _settings = settings;
        _accounts = accounts ?? new GhCliAccountSource();
    }

    public bool HasAnyCredential => _settings().HasAnyCredential;

    public async Task<GitHubCredential?> ResolveAsync(string? path, CancellationToken cancellationToken = default)
    {
        var choice = _settings().AccountForPath(path);

        if (!choice.IsBound)
        {
            // Unbound. Either the repository carries a token of its own, or this is
            // the default identity and no credential of ours is involved at all.
            return choice.Token is { } repositoryToken
                ? new GitHubCredential(repositoryToken, choice.ApiEndpoint, null)
                : null;
        }

        var login = choice.Login!;

        if (choice.Account is not { } account)
        {
            // The workspace expects a login this machine holds no account for. The
            // ordinary day-one state of a second install, and it is reported rather
            // than answered with whoever happens to be signed in.
            throw Unsatisfiable(choice, $"this machine has no credential for '{login}'");
        }

        if (account.Credential is GitHubCredentialKind.PersonalAccessToken)
        {
            return account.HasToken
                ? new GitHubCredential(account.Token!.Trim(), choice.ApiEndpoint, account.Login)
                : throw Unsatisfiable(choice, $"no personal access token has been pasted for '{login}'");
        }

        var token = await _accounts.GetTokenAsync(account.Login, account.Host, cancellationToken).ConfigureAwait(false);

        return string.IsNullOrWhiteSpace(token)
            ? throw Unsatisfiable(choice, $"the GitHub CLI has no token for '{login}'")
            : new GitHubCredential(token.Trim(), choice.ApiEndpoint, account.Login);
    }

    /// <summary>A binding this machine cannot meet. A settings problem rather than a
    /// failure, so it carries the two things somebody needs: what was being reached
    /// for, and which account it was to be reached as.</summary>
    private static GitHubNotConfiguredException Unsatisfiable(GitHubAccountChoice choice, string reason) =>
        new($"{choice.Subject ?? choice.Login} is worked as '{choice.Login}', and {reason}.");
}
