using Backlog.Infrastructure.GitHub;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.HostComposition.UnitTests;

/// <summary>Cuts a host a test starts off from GitHub: no HTTP request leaves, and no
/// <c>gh</c> starts.</summary>
internal static class GitHubIsolation
{
    /// <summary>An absolute path with nothing at it, so it is never looked up on the
    /// <c>PATH</c> and starting it always fails.</summary>
    private static readonly string NoGh = Path.Combine(AppContext.BaseDirectory, "no-gh-in-tests", "gh");

    /// <summary>
    /// Replaces the transport every GitHub client sends over, and the account source beside
    /// it; does nothing in a host that composes no GitHub. Call it after the host's own
    /// registrations.
    /// <para>
    /// The container's <see cref="IHttpClientFactory"/> stays, because the sync, feed and
    /// Claude clients that other tests drive ask it too. Both replacements are needed: the
    /// transport would otherwise build its own CLI over the real <c>gh</c>.
    /// </para>
    /// </summary>
    public static IServiceCollection IsolateGitHub(this IServiceCollection services)
    {
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(ResolvingGitHubTransport))) return services;

        var accounts = new StubGhCliAccountSource();

        services.RemoveAll<IGhCliAccountSource>();
        services.AddSingleton<IGhCliAccountSource>(accounts);

        services.AddSingleton(sp => new IsolatedGitHub(accounts, new ResolvingGitHubTransport(
            sp.GetRequiredService<GitHubSettingsStore>(),
            cli: new GhCliTransport(NoGh),
            credentials: sp.GetRequiredService<IGitHubCredentialResolver>(),
            accounts: accounts,
            httpClients: new RefusingHttpClientFactory())));

        services.RemoveAll<ResolvingGitHubTransport>();
        services.AddSingleton(sp => sp.GetRequiredService<IsolatedGitHub>().Transport);

        return services;
    }

    /// <summary>Hands out clients that fail every request before a socket is opened.</summary>
    private sealed class RefusingHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new RefusingHandler());
    }

    private sealed class RefusingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException(IsolatedGitHub.Refusal);
    }
}

/// <summary>The instances one isolated host's GitHub calls end in. Registered in the host,
/// so a test can hold what the host resolved against them.</summary>
internal sealed record IsolatedGitHub(StubGhCliAccountSource Accounts, ResolvingGitHubTransport Transport)
{
    /// <summary>What a refused send says, so a test can tell the refusal from GitHub
    /// being unreachable.</summary>
    public const string Refusal = "A host started by a test sends nothing to GitHub.";

    /// <summary>
    /// Fails unless the host resolves the isolation's own transport and account source.
    /// <para>
    /// By identity, because an unisolated host on a machine without <c>gh</c> behaves the
    /// same. It sends nothing, so it is safe to ask of a host that is not isolated.
    /// </para>
    /// </summary>
    public static IsolatedGitHub AssertIn(IServiceProvider services)
    {
        var isolated = services.GetService<IsolatedGitHub>();

        Assert.True(isolated is not null, "This host composes GitHub without the isolation, so it can reach the real one.");
        Assert.Same(isolated.Transport, services.GetRequiredService<ResolvingGitHubTransport>());
        Assert.Same(isolated.Accounts, services.GetRequiredService<IGhCliAccountSource>());

        return isolated;
    }
}
