using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.GitHub;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Repositories.Extensions;

/// <summary>
/// Puts GitHub behind Repositories' pull-request contract (local ADR 0102, local ADR 0085 §8):
/// the pull-request source and the registry, in place of the fallbacks
/// <c>AddRepositoriesModule()</c> registers.
/// </summary>
/// <remarks>
/// A host calls this after <c>AddGitHub()</c> and <c>AddRepositoriesModule()</c>: the adapters
/// take the <see cref="GitHubIntegration"/> and <see cref="GitHubSettingsStore"/> those registered.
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
        // What the shell's screens read and send through Repositories rather than the GitHub
        // adapter (local ADR 0085 §5): the registry as the pull requests pane reads it, and the
        // issue the feedback report files.
        services.TryAddSingleton<IPullRequestRepositories>(sp =>
            new GitHubPullRequestRepositories(sp.GetRequiredService<GitHubIntegration>()));
        // The registry as a window that picks its own repository reads it (local ADR 0098 §9).
        services.TryAddSingleton<IShownRepositories>(sp => new GitHubShownRepositories(
            sp.GetRequiredService<GitHubSettingsStore>(),
            sp.GetService<IShowArchivedRepositories>()));
        services.TryAddSingleton<IIssueFiling>(sp => new GitHubIssueFiling(sp.GetRequiredService<GitHubIntegration>()));
        // Who the repository trusts said something on a pull request, and when: what a ship
        // flow reads as a review comment (local ADR 0094 §2).
        services.Replace(ServiceDescriptor.Singleton<IPullRequestReviewActivity>(sp =>
            new GitHubPullRequestReviewActivity(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubReviewActivityClient>(),
                sp.GetService<TimeProvider>())));
        // A target branch's checks and the revert of a merged pull request: what the
        // Factory's merge queue reads and does after a merge (local ADR 0094 §27).
        services.Replace(ServiceDescriptor.Singleton<IBranchChecks>(sp =>
            new GitHubBranchChecks(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubMergeQueueClient>())));
        services.Replace(ServiceDescriptor.Singleton<IPullRequestReverts>(sp =>
            new GitHubPullRequestReverts(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubMergeQueueClient>())));
        // One file proposed as a pull request from its own branch: how the Factory changes a
        // repository's .devbook/factory.json (local ADR 0094 §22).
        services.Replace(ServiceDescriptor.Singleton<IPullRequestProposals>(sp =>
            new GitHubPullRequestProposals(
                repository => sp.GetRequiredService<GitHubSettingsStore>().Current.Find(repository),
                sp.GetRequiredService<IGitHubPullRequestProposalClient>())));
        // The registry's rows list_repositories answers, four fields of each (local ADR 0093 §11).
        services.Replace(ServiceDescriptor.Singleton<IRepositoryReads>(sp =>
            new GitHubRepositoryReads(sp.GetRequiredService<GitHubSettingsStore>())));
        // The registry's named environments, on this device beside github.json and
        // following its renames (local ADR 0085 §1).
        services.Replace(ServiceDescriptor.Singleton<IEnvironmentStore>(sp =>
            new EnvironmentsFileStore(sp.GetRequiredService<GitHubSettingsStore>())));

        return services;
    }
}
