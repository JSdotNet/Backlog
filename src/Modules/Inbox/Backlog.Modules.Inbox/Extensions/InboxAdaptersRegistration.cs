using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.FileSystem;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Inbox.Extensions;

/// <summary>
/// Wires the adapters that answer the Inbox's ports (local ADR 0085 §8): under <c>FileSystem/</c> the joins to Work's
/// and Events' published surfaces, the To Brain stand-in, and where an item's files and transcriptions are kept.
/// </summary>
/// <remarks>
/// A host composes <c>WorkspaceSettingsStore</c>, which the file stores read the inbox folder from, and replaces a
/// registration after this call to stand one in. No <see cref="IInboxRecordingTranscriber"/> is bound (local ADR 0095 §6).
/// </remarks>
public static class InboxAdaptersRegistration
{
    public static IServiceCollection AddInboxAdapters(this IServiceCollection services, ServiceLifetime windowStateLifetime)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IInboxBacklogTarget, InboxBacklogTarget>();
        services.AddScoped<IBacklogTagSource, InboxBacklogTagSource>();
        services.AddScoped<IInboxTaskReferences, InboxTaskReferences>();

        // To Brain: refused in words, and nothing written, until a host composes
        // the Brain — Backlog.Modules.Brain's adapter registration then replaces
        // this with the target over the Brain's note writer (local ADR 0092 §7).
        services.TryAddScoped<IInboxBrainTarget, NoBrainTarget>();

        // To Event, over Events' published use case and its flag. Both optional:
        // a host that composed neither leaves the route withdrawn.
        services.TryAddScoped<IInboxEventTarget>(sp => new InboxEventTarget(
            sp.GetService<ICommandHandler<SpotKnowledgeEvent.Command, Result<SpotKnowledgeEvent.Response>>>(),
            sp.GetService<IAppFeatureSettings>()));

        // Where an item's files are kept: under the workspace's inbox folder,
        // read per call so a moved workspace takes them along. A singleton,
        // because the sync loop's intake resolves it from the root provider; the
        // settings store it reads is one too. Not a join between contexts, but
        // registered with them because both hosts that call this own a workspace.
        services.TryAddSingleton<IInboxAttachmentFiles>(sp =>
            new WorkspaceInboxAttachmentFiles(() => sp.GetRequiredService<WorkspaceSettingsStore>().InboxDirectory));

        // The recordings transcribed here, beside those files and for the same reasons
        // (local ADR 0095 §7). With no transcriber bound it holds only what an earlier
        // transcriber wrote (local ADR 0095 §6).
        services.TryAddSingleton<IInboxTranscriptionRecords>(sp =>
            new FileInboxTranscriptionRecords(() => sp.GetRequiredService<WorkspaceSettingsStore>().InboxDirectory));

        return services;
    }
}
