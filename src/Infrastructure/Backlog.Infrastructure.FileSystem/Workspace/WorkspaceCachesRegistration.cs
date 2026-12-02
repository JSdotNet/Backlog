using Backlog.Infrastructure.GitHub;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The per-machine caches the Insights view's GitHub clients keep, registered in one
/// place both desktop heads reach through their shared composition. The contexts'
/// own workspace stores register through their adapters' <c>Add&lt;Context&gt;WorkspaceStores</c>
/// (local ADR 0074 §2).
/// </summary>
/// <remarks>
/// Here rather than beside the ports they answer: the GitHub adapter may never see
/// this project (see <c>ModuleBoundaryTests</c>), and every folder below is one <see cref="WorkspaceSettingsStore"/> names. A host
/// registers that store before calling this.
/// </remarks>
public static class WorkspaceCachesRegistration
{
    /// <summary>
    /// Registers the three GitHub caches, each a singleton over its folder, read per call so
    /// a folder that moves is followed. Every folder is beside the per-user settings
    /// and never under the backlog root: ADR 0005 syncs the workspace, and a
    /// per-machine cache travelling to another device is exactly the hazard.
    /// </summary>
    public static IServiceCollection AddWorkspaceCaches(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The detail cache is what keeps an Insights read from re-fetching every
        // pull request it already read, and the listing cache what keeps it from
        // re-walking the pages that found them. Same folder, so forgetting a
        // repository is one gesture that drops both.
        services.AddSingleton<IPullRequestDetailCache>(sp => new PullRequestDetailCache(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().ActivityCacheDirectory));
        services.AddSingleton<IActivityListingCache>(sp => new ActivityListingCache(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().ActivityCacheDirectory));
        // Settled Copilot months, kept beside settled Claude days under the spend
        // cache, so a seven-month trend costs the running month and nothing else.
        services.AddSingleton<IAiCreditUsageCache>(sp => new AiCreditUsageCache(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().SpendCacheDirectory));
        return services;
    }
}
