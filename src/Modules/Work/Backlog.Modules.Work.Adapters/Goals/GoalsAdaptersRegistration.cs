using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Backlog.Modules.Work.Adapters.Goals.FileSystem;

namespace Backlog.Modules.Work.Adapters.Goals;

/// <summary>
/// What Work's goals ask of the world outside Work, answered by an adapter that may see
/// both sides: the state, merge day, checks and approvals of the pull requests goals count
/// and tasks link, read through Repositories' contract (<see cref="IGoalPullRequestReader"/>,
/// local ADR 0042 §5). The tasks and the pace are Work's own and read in process (local
/// ADR 0075 §3), so nothing here answers them.
/// <para>
/// Call after <c>AddGoalsModule</c>. The pull request reader replaces the module's own
/// answer, which reads every pull request as Unknown; it is a singleton that keeps
/// nothing itself — what it has read is kept by the contract's one cache, shared with
/// every other reader of a pull request — and it resolves <see cref="IPullRequests"/> per
/// call, so a host without the module gets Unknown answers rather than a failed provider.
/// </para>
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
