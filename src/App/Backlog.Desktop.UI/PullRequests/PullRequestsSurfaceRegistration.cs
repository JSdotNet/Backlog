using Backlog.Modules.Repositories.Abstractions;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.PullRequests;

/// <summary>
/// Puts the open pull requests in the shell as a takeover-group
/// <see cref="ShellSurface"/> (local ADR 0043 §1), offered behind
/// <see cref="RepositoriesFeatures.PullRequests"/> (local ADR 0042 §7). It accepts
/// <see cref="PullRequestsSurface.PullRequestKey"/>, the pull request to open on. Safe to call twice.
/// </summary>
/// <remarks>
/// Registered here, not from a module <c>.UI</c> project, because the list still asks the host's
/// GitHub integration for the registry's aliases, colours and label filters.
/// </remarks>
public static class PullRequestsSurfaceRegistration
{
    /// <summary>The list's place among the takeovers: right after the session list it
    /// sits beside in the header.</summary>
    public const int Order = 40;

    public static IServiceCollection AddPullRequestsSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: PullRequestsSurface.SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            PullRequestsSurface.SurfaceId,
            "Pull requests",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(PullRequestsSurface),
            RepositoriesFeatures.PullRequests,
            [PullRequestsSurface.PullRequestKey]));

        return services;
    }
}
