using Backlog.Modules.Repositories.Contracts;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Repositories.UI.PullRequests;

/// <summary>
/// Puts the open pull requests in the shell as a takeover-group
/// <see cref="ShellSurface"/> (local ADR 0098 §2), offered behind
/// <see cref="RepositoriesFeatures.PullRequests"/> (local ADR 0102 §9). It accepts
/// <see cref="PullRequestKey"/>, the pull request to open on. Safe to call twice.
/// </summary>
public static class PullRequestsSurfaceRegistration
{
    /// <summary>The pull requests list's id: what a route, a tool and a link name.</summary>
    public const string SurfaceId = "pull-requests";

    /// <summary>The query key naming the pull request the list opens on, as
    /// <c>owner/name#number</c>.</summary>
    public const string PullRequestKey = "pullRequest";

    /// <summary>The list's place among the takeovers: right after the session list it
    /// sits beside in the header.</summary>
    public const int Order = 40;

    public static IServiceCollection AddPullRequestsSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            SurfaceId,
            "Pull requests",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(PullRequestsSurface),
            RepositoriesFeatures.PullRequests,
            [PullRequestKey]));

        return services;
    }
}
