using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Inbox.Adapters.Sync;

/// <summary>The Inbox's half of the task exchange (local ADR 0085 §11): what a head that
/// replicates tasks registers beside <c>AddTaskSyncClient</c> and <c>AddWorkSync</c>.</summary>
public static class InboxSyncRegistration
{
    /// <summary>
    /// Registers <see cref="NoteReplication"/> behind <see cref="INoteReplication"/>, over
    /// whichever of the Inbox's intake, note and outbox ports the head composes — none on a head
    /// without an inbox store, whose captures and notes then stay on the replica — and
    /// <see cref="InboxAttachmentSyncSource"/> behind <see cref="IInboxAttachmentSource"/>, over
    /// the <see cref="ISyncAttachmentDownloads"/> <c>AddTaskSyncClient</c> registers. Transient,
    /// like the exchange that asks for them; a source the head registered first is kept.
    /// </summary>
    public static IServiceCollection AddInboxSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<INoteReplication>(sp => new NoteReplication(
            sp.GetService<IInboxIntake>(),
            sp.GetService<IInboxNoteReplication>(),
            sp.GetService<IInboxCaptureOutbox>()));
        services.TryAddTransient<IInboxAttachmentSource, InboxAttachmentSyncSource>();

        return services;
    }
}
