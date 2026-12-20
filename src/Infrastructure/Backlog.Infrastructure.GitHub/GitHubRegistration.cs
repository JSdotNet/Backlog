using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// The GitHub adapter — the credential route, the transport, and every client
/// over it — registered in one place both desktop heads reach through their
/// shared composition, so the two cannot drift.
/// </summary>
public static class GitHubRegistration
{
    /// <summary>
    /// Registers the GitHub clients, each a singleton. The host registers
    /// <see cref="GitHubSettingsStore"/> and the file caches (<see cref="IPullRequestDetailCache"/>,
    /// <see cref="IActivityListingCache"/>, <see cref="IAiCreditUsageCache"/>) first. The account
    /// source is shared, since "Check the connection" invalidates its token cache and accounts.
    /// </summary>
    /// <remarks>Decision: local ADR 0031 §1</remarks>
    public static IServiceCollection AddGitHub(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IGhCliAccountSource>(_ => new GhCliAccountSource());
        services.AddSingleton<IGitHubCredentialResolver>(sp => new GitHubCredentialResolver(
            sp.GetRequiredService<GitHubSettingsStore>(),
            sp.GetRequiredService<IGhCliAccountSource>()));
        services.AddGitHubHttpClient();
        services.AddSingleton(sp => new ResolvingGitHubTransport(
            sp.GetRequiredService<GitHubSettingsStore>(),
            credentials: sp.GetRequiredService<IGitHubCredentialResolver>(),
            accounts: sp.GetRequiredService<IGhCliAccountSource>(),
            httpClients: sp.GetRequiredService<IHttpClientFactory>()));
        services.AddSingleton<IGitHubConnectionProbe>(sp => sp.GetRequiredService<ResolvingGitHubTransport>());
        services.AddSingleton<IGitHubAccountProbe>(sp => sp.GetRequiredService<ResolvingGitHubTransport>());

        // Devbook read from a repository branch, for a repository nobody has
        // cloned: one listing per commit, one blob per file somebody opens. The
        // disk half is the snapshot cache the host registers beside its Devbook.
        services.AddSingleton<IGitHubBranchCatalog>(sp => new GitHubBranchCatalog(
            sp.GetRequiredService<ResolvingGitHubTransport>()));
        services.AddSingleton<IGitHubTreeClient>(sp => new GitHubTreeClient(
            sp.GetRequiredService<ResolvingGitHubTransport>()));
        // What guards a default branch, its tip and files on it: what raising a repository's
        // autonomy level depends on (local ADR 0081 §3).
        services.AddSingleton<IGitHubDefaultBranchSafeguardsClient>(sp => new GitHubDefaultBranchSafeguardsClient(
            sp.GetRequiredService<ResolvingGitHubTransport>()));
        // Who said something on a pull request and when, and what they may do in the
        // repository: Repositories' trusted review activity, which a ship flow reads (local
        // ADR 0081 §6). Never the words.
        services.AddSingleton<IGitHubReviewActivityClient>(sp => new GitHubReviewActivityClient(
            sp.GetRequiredService<ResolvingGitHubTransport>()));
        // A target branch's checks after a merge, and the revert of a merge that turned it
        // red: what the Factory's merge queue asks beyond a pull request's state (local ADR
        // 0081 §7).
        services.AddSingleton<IGitHubMergeQueueClient>(sp => new GitHubMergeQueueClient(
            sp.GetRequiredService<ResolvingGitHubTransport>()));
        // One file proposed as a pull request from its own branch, never written on the
        // default branch: how Backlog changes a repository's .devbook/factory.json (local ADR
        // 0081 as amended).
        services.AddSingleton<IGitHubPullRequestProposalClient>(sp => new GitHubPullRequestProposalClient(
            sp.GetRequiredService<ResolvingGitHubTransport>()));
        // What a branch changed: against its base, and commit by commit. Read
        // when somebody reviews the branch, and never cached on disk.
        services.AddSingleton<IGitHubBranchComparison>(sp => new GitHubBranchComparison(
            sp.GetRequiredService<ResolvingGitHubTransport>()));

        services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        services.AddSingleton<IGitFileHistoryService, GitFileHistoryService>();
        services.AddSingleton<IGitHubClient>(sp => new GitHubClient(sp.GetRequiredService<ResolvingGitHubTransport>(), sp.GetService<TimeProvider>()));
        services.AddSingleton<ICopilotUsageClient>(sp => new CopilotUsageClient(sp.GetRequiredService<ResolvingGitHubTransport>()));

        // The three clients the Insights view reads. Identity is shared by the other
        // two: the activity client filters to the signed-in author, and the billing
        // client chooses between the user and organization endpoints by the same
        // login, so neither needs a setting for it.
        services.AddSingleton<IGitHubIdentityClient>(sp => new GitHubIdentityClient(sp.GetRequiredService<ResolvingGitHubTransport>()));
        services.AddSingleton<IGitHubActivityClient>(sp => new GitHubActivityClient(
            sp.GetRequiredService<ResolvingGitHubTransport>(),
            sp.GetRequiredService<IPullRequestDetailCache>(),
            sp.GetRequiredService<IActivityListingCache>()));
        // Counts only, over the search API, for the stretches of history the
        // detailed client is too expensive to walk.
        services.AddSingleton<IGitHubActivityBaselineClient>(sp => new GitHubActivityBaselineClient(
            sp.GetRequiredService<ResolvingGitHubTransport>()));
        services.AddSingleton<IGitHubBillingClient>(sp => new GitHubBillingClient(
            sp.GetRequiredService<ResolvingGitHubTransport>(),
            sp.GetRequiredService<IGitHubIdentityClient>(),
            sp.GetRequiredService<GitHubSettingsStore>(),
            sp.GetRequiredService<IAiCreditUsageCache>()));

        services.AddSingleton<GitHubIntegration>();

        // The registry and the account identities ride the task feed (local ADR
        // 0088 §6 and §7) through Sync's port, which Repositories' adapters answer over this store:
        // a host that calls this also calls AddRepositoriesSync().

        return services;
    }
}
