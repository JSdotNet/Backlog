using Backlog.Modules.Events.Abstractions.Services;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Events.Adapters.Sync;

/// <summary>Events' half of the knowledge event exchange and of the attachment requests on the
/// task exchange (local ADR 0085 §11): what a head that composes <c>AddEventsModule()</c> registers
/// beside <c>AddKnowledgeEventSyncClient</c> and <c>AddTaskSyncClient</c>.</summary>
public static class EventsSyncRegistration
{
    /// <summary>
    /// Registers <see cref="EventReplication"/> behind <see cref="IEventReplication"/>, over
    /// whichever of Events' replication and attachment ports and the feature settings the head
    /// composes. Transient, like the exchanges that ask for it: it holds nothing, and passes
    /// Events' change notice through. A port the head registered first is kept.
    /// </summary>
    public static IServiceCollection AddEventsSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IEventReplication>(sp => new EventReplication(
            sp.GetService<IKnowledgeEventReplication>(),
            sp.GetService<IEventAttachmentRequests>(),
            sp.GetService<IAppFeatureSettings>()));

        return services;
    }
}
