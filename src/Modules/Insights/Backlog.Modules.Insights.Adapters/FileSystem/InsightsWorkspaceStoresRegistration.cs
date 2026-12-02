using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Insights.Abstractions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.Adapters.FileSystem;

/// <summary>
/// Insights' per-machine usage read log: when each usage source was last read. A singleton
/// over the file <see cref="WorkspaceSettingsStore"/> names beside the per-user settings,
/// never under the backlog root, read per call so a file that moves is followed. A host
/// registers that store before calling this. Moved out of FileSystem's workspace caches
/// with the store (local ADR 0074 §2); the file name is unchanged.
/// </summary>
/// <remarks>Apart from <c>AddInsightsAdapters()</c>, as it was apart before the move: a
/// host or test that composes the provider adapters with a recorder of its own keeps it.</remarks>
public static class InsightsWorkspaceStoresRegistration
{
    public static IServiceCollection AddInsightsWorkspaceStores(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // When each usage source was last read: runtime state of this device, one
        // store behind both the readers' recorder and the Settings page's read model.
        services.AddSingleton(sp => new UsageReadLogStore(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().UsageReadsPath));
        services.AddSingleton<IUsageReadStatus>(sp => sp.GetRequiredService<UsageReadLogStore>());
        services.AddSingleton<IUsageReadRecorder>(sp => sp.GetRequiredService<UsageReadLogStore>());

        return services;
    }
}
