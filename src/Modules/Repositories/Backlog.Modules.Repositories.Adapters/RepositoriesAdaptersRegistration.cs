using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Repositories.Adapters.GitHub;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Repositories.Adapters;

/// <summary>
/// Puts GitHub behind Repositories' pull-request contract (local ADR 0042, local ADR 0074 §2):
/// the pull-request source and the registry, in place of the fallbacks
/// <c>AddRepositoriesModule()</c> registers.
/// </summary>
/// <remarks>
/// Separate from the module's own registration for the reason Insights' adapters
/// are: the module brings the cache and the commands, and which provider is behind
/// them is the host's choice. A host calls this after <c>AddGitHub()</c> and
/// <c>AddRepositoriesModule()</c>; the adapters hold the
/// <see cref="GitHubIntegration"/> and <see cref="GitHubSettingsStore"/> that call
/// registered, and construct neither.
/// </remarks>
public static class RepositoriesAdaptersRegistration
{
    public static IServiceCollection AddRepositoriesAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Replace(ServiceDescriptor.Singleton<IPullRequestSource>(sp =>
            new GitHubPullRequestSource(sp.GetRequiredService<GitHubIntegration>())));
        services.Replace(ServiceDescriptor.Singleton<IRegisteredRepositories>(sp =>
            new GitHubRegisteredRepositories(sp.GetRequiredService<GitHubSettingsStore>())));
        // Who the repository trusts said something on a pull request, and when: what a ship
        // flow reads as a review comment (local ADR 0081 §6).
        services.Replace(ServiceDescriptor.Singleton<IPullRequestReviewActivity>(sp =>
            new GitHubPullRequestReviewActivity(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubReviewActivityClient>(),
                sp.GetService<TimeProvider>())));
        // A target branch's checks and the revert of a merged pull request: what the
        // Factory's merge queue reads and does after a merge (local ADR 0081 §7).
        services.Replace(ServiceDescriptor.Singleton<IBranchChecks>(sp =>
            new GitHubBranchChecks(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubMergeQueueClient>())));
        services.Replace(ServiceDescriptor.Singleton<IPullRequestReverts>(sp =>
            new GitHubPullRequestReverts(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubMergeQueueClient>())));
        // One file proposed as a pull request from its own branch: how the Factory changes a
        // repository's .devbook/factory.json (local ADR 0081 as amended).
        services.Replace(ServiceDescriptor.Singleton<IPullRequestProposals>(sp =>
            new GitHubPullRequestProposals(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubPullRequestProposalClient>())));
        // The registry's named environments, on this device beside github.json and
        // following its renames (local ADR 0073 §3).
        services.Replace(ServiceDescriptor.Singleton<IEnvironmentStore>(sp =>
            new EnvironmentsFileStore(sp.GetRequiredService<GitHubSettingsStore>())));

        return services;
    }
}
