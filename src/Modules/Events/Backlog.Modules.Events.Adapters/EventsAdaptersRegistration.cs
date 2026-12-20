using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Backlog.Modules.Events.Adapters.FileSystem;

namespace Backlog.Modules.Events.Adapters;

/// <summary>
/// The cross-context joins Events takes part in, answered by adapters that may see both sides
/// (local ADR 0101 §3 and §7): its prep tasks are filed and its task chips read through
/// <see cref="IEventTaskTarget"/> over Work's <see cref="ITaskItems"/>, and its note links
/// read through <see cref="IEventBrainNotes"/>; a harvested event's Talk notes move through
/// <see cref="IEventTalkNotes"/>. The Calendar's Events layer, which reads
/// Events' read contract, is the Calendar's to register (local ADR 0099 §2).
/// The task target is <c>Scoped</c>, like the Work service it captures.
/// </summary>
public static class EventsAdaptersRegistration
{
    /// <summary>
    /// Registers Events' cross-context adapters. Call after <c>AddTasksModule</c>, which supplies
    /// the scoped port and the change signal the task target captures.
    /// </summary>
    public static IServiceCollection AddEventsAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IEventTaskTarget, EventsTaskTarget>();

        // Every note missing, and said why, until a host composes the Brain —
        // Backlog.Modules.Brain.Adapters' registration then replaces this with the reader
        // over the Brain's folder and database.
        services.TryAddSingleton<IEventBrainNotes, NoEventBrainNotes>();

        // Every Talk note stays in the Inbox on harvest until a host composes the Brain —
        // Backlog.Modules.Brain.Adapters' registration then replaces this with the writer that
        // files it into the Brain's inbox and archives it (local ADR 0085 §3).
        services.TryAddSingleton<IEventTalkNotes, NoEventTalkNotes>();

        return services;
    }
}
