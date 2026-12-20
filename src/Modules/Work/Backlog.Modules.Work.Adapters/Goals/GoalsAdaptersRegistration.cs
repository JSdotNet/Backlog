using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Backlog.Modules.Work.Adapters.Goals.FileSystem;

namespace Backlog.Modules.Work.Adapters.Goals;

/// <summary>
/// Registers the goals' pull request reader (<see cref="IGoalPullRequestReader"/>, local ADR
/// 0102 §11); tasks and pace are read in process (local ADR 0097 §1). Call after
/// <c>AddGoalsModule</c>. It resolves <see cref="IPullRequests"/> per call, so a host
/// without the module gets Unknown answers rather than a failed provider.
/// </summary>
public static class GoalsAdaptersRegistration
{
    public static IServiceCollection AddGoalsAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Replace(ServiceDescriptor.Singleton<IGoalPullRequestReader>(sp =>
            new RepositoriesGoalPullRequests(
                () => sp.GetService<IPullRequests>(),
                () => sp.GetService<IRegisteredRepositories>())));

        return services;
    }
}
