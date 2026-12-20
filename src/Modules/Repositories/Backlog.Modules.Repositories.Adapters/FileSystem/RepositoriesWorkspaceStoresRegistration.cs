using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Repositories.Abstractions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Repositories.Adapters.FileSystem;

/// <summary>
/// Repositories' per-machine store under the activity cache: the merged pull requests remembered across a restart. Each a singleton over the folder <see cref="WorkspaceSettingsStore"/> names
/// beside the per-user settings, never under the backlog root, read per call so a folder
/// that moves is followed. A host registers that store before calling this. Moved out of
/// FileSystem's workspace caches with the stores (local ADR 0085 §8); the folder names are
/// unchanged.
/// </summary>
public static class RepositoriesWorkspaceStoresRegistration
{
    public static IServiceCollection AddRepositoriesWorkspaceStores(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Repositories' merged pull requests, a settled fact the one cache reads back
        // after a restart (local ADR 0102 §10) — what draws a merged link merged from the
        // first frame. In a folder of its own under the activity cache. In place of the
        // in-memory one the module registers, so the module may be composed before or
        // after this.
        services.Replace(ServiceDescriptor.Singleton<ISettledPullRequestStore>(sp => new SettledPullRequestStore(
            () => Path.Combine(sp.GetRequiredService<WorkspaceSettingsStore>().ActivityCacheDirectory, SettledPullRequestStore.FolderName))));

        return services;
    }
}
