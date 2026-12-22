using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Sessions.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.FileSystem;

/// <summary>
/// Sessions' per-machine stores: the transcript caches, this machine's session records, and the presence settings kept in the workspace settings file. Each a singleton over the folder <see cref="WorkspaceSettingsStore"/> names
/// beside the per-user settings, never under the backlog root, read per call so a folder
/// that moves is followed. A host registers that store before calling this. Moved out of
/// FileSystem's workspace caches with the stores (local ADR 0085 §8); the folder names are
/// unchanged.
/// </summary>
public static class SessionsWorkspaceStoresRegistration
{
    public static IServiceCollection AddSessionsWorkspaceStores(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // What a transcript's parsed runs are kept in, so an activity read parses
        // only the transcripts that have changed, and the other pass over the same
        // transcripts: the folder, branch and turn count the session list reads.
        // Same folder, forgotten together.
        services.AddSingleton<IAgentActivityCache>(sp => new AgentActivityCache(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().SessionActivityCacheDirectory));
        services.AddSingleton<ITranscriptFactsCache>(sp => new TranscriptFactsCache(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().SessionActivityCacheDirectory));
        // This machine's own session records, kept after the transcripts are gone.
        // Not a cache - often the only copy of a session - so a folder of its own
        // that clearing the cache never touches.
        services.AddSingleton<IAgentSessionRecordStore>(sp => new AgentSessionRecordStore(
            () => sp.GetRequiredService<WorkspaceSettingsStore>().SessionRecordsDirectory));
        // The question relay's timings (local ADR 0094 §8), read from the workspace
        // settings file's notification row.
        services.AddSingleton(sp => new WorkspacePresenceSettings(sp.GetRequiredService<WorkspaceSettingsStore>()));

        return services;
    }
}
