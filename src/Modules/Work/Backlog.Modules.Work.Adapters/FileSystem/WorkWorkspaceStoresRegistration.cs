using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// Work's per-machine store under the activity cache: which entries a merged pull request's finish is settled for. Each a singleton over the folder <see cref="WorkspaceSettingsStore"/> names
/// beside the per-user settings, never under the backlog root, read per call so a folder
/// that moves is followed. A host registers that store before calling this. Moved out of
/// FileSystem's workspace caches with the stores (local ADR 0085 §8); the folder names are
/// unchanged.
/// </summary>
public static class WorkWorkspaceStoresRegistration
{
    public static IServiceCollection AddWorkWorkspaceStores(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Which entries a merged pull request's finish is settled for, so a restart
        // neither moves an entry to Done twice nor forgets a move still owed (local ADR
        // 0102 §10). The folder the task list's outcome memory kept, unchanged, so what
        // it settled stays settled; under the activity cache, in a folder of its own
        // inside it, so it never meets a repository's folder there.
        services.AddSingleton<IPullRequestFinishMemory>(sp => new PullRequestFinishMemory(
            () => Path.Combine(sp.GetRequiredService<WorkspaceSettingsStore>().ActivityCacheDirectory, PullRequestFinishMemory.FolderName)));

        return services;
    }
}
