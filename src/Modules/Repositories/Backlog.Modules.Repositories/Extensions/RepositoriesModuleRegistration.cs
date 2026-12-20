using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Repositories.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Repositories.Extensions;

/// <summary>
/// The module's composition root: one <see cref="IPullRequests"/> for the process, so every reader
/// shares its one cache (local ADR 0102 §10). <see cref="IPullRequestSource"/>,
/// <see cref="IRegisteredRepositories"/> and <see cref="ISettledPullRequestStore"/> fall back to
/// answers that read nothing, so a host without GitHub reads as not configured; a host with
/// GitHub replaces them after this call.
/// </summary>
public static class RepositoriesModuleRegistration
{
    public static IServiceCollection AddRepositoriesModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IPullRequestSource, NoPullRequestSource>();
        services.TryAddSingleton<IRegisteredRepositories, NoRegisteredRepositories>();
        services.TryAddSingleton<ISettledPullRequestStore, InMemorySettledPullRequests>();
        services.TryAddSingleton<IPullRequestReviewActivity, NoPullRequestReviewActivity>();
        services.TryAddSingleton<IBranchChecks, NoBranchChecks>();
        services.TryAddSingleton<IPullRequestReverts, NoPullRequestReverts>();
        services.TryAddSingleton<IPullRequestProposals, NoPullRequestProposals>();
        services.TryAddSingleton<IPullRequests>(sp => new PullRequests(
            sp.GetRequiredService<IPullRequestSource>(),
            sp.GetRequiredService<IRegisteredRepositories>(),
            sp.GetRequiredService<ISettledPullRequestStore>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<ILogger<PullRequests>>()));

        // The registry's named environments (local ADR 0085 §1): the rules here, over a
        // store a host with a per-device file replaces, and a command runner a host that
        // can start a process replaces.
        services.TryAddSingleton<IEnvironmentStore, InMemoryEnvironmentStore>();
        services.TryAddSingleton<IEnvironmentCommandRunner, NoEnvironmentCommandRunner>();
        services.TryAddSingleton<IEnvironments>(sp => new Environments(sp.GetRequiredService<IEnvironmentStore>()));

        return services;
    }
}
