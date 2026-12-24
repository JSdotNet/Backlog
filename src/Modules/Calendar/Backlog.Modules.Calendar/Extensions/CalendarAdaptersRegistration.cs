using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Backlog.Modules.Calendar.FileSystem;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Extensions;

/// <summary>
/// The joins that answer the Calendar's read ports from the contexts it draws (local
/// ADR 0099 §2): <see cref="ICalendarPlanReads"/>, <see cref="ICalendarCapacity"/>,
/// <see cref="ICalendarEventReads"/> and <see cref="ICalendarTaskReads"/>, each answer raising its layer's changes too. The writes are the
/// module's handlers, which <c>AddCalendarModule</c> registers.
/// </summary>
/// <remarks>One place both hosts and the scope-validation guard call, so lifetimes cannot drift.</remarks>
public static class CalendarAdaptersRegistration
{
    /// <summary>
    /// Registers the Calendar's adapters. Call after <c>AddRoadmapModule</c>,
    /// <c>AddWorkJoins</c> and <c>AddWorkAdapters</c>, whose ports these resolve when first
    /// asked; the read contract the Events adapter asks is <c>AddEventsModule</c>'s, resolved
    /// the same way, and without it the Calendar is offered no events; the task port the
    /// tasks adapter asks is <c>AddTasksModule</c>'s, and without it the Calendar is offered no
    /// tasks. Safe to call twice.
    /// </summary>
    public static IServiceCollection AddCalendarAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The Plans layer's read port, read through Work's handlers and ports —
        // Scoped, because every one of them is. The plan, work and pace notices are what
        // the roadmap band redraws on, so the Calendar hears them too.
        services.TryAddScoped<ICalendarPlanReads>(sp =>
            new RoadmapCalendarPlans(
                sp.GetRequiredService<IQueryHandler<GetPlan.Query, RoadmapPlanDto>>(),
                sp.GetRequiredService<IPlanChangeNotice>(),
                sp.GetRequiredService<IRoadmapItemRollup>(),
                sp.GetRequiredService<IPlanningVelocity>(),
                sp.GetRequiredService<IImportedPlanSource>(),
                sp.GetService<IRoadmapWorkChanges>(),
                sp.GetService<IPlanningPace>()));
        // The hours a Calendar day is set against: the roadmap's working week and days
        // off, read-only. A singleton over the singleton settings port. Planned hours go
        // nowhere the other way.
        services.TryAddSingleton<ICalendarCapacity>(sp =>
            new RoadmapCalendarCapacity(sp.GetRequiredService<IPlanningVelocitySettings>()));

        // The Events layer's read port, read through Events' published use case and never
        // written. A singleton over singletons — the transient handler and the feature switches — for
        // the reason the working week is one: it captures no scoped service. Whether the
        // events are shown is the Calendar's view choice, kept by the host. A host that
        // composed no Events module has no handler to ask: its Calendar is answered Off, as
        // with the area switched off, rather than failing on arrival.
        services.TryAddSingleton<ICalendarEventReads>(sp =>
            sp.GetService<IQueryHandler<ListDecidedEvents.Query, ListDecidedEvents.Response>>() is { } reader
                ? new EventsCalendarEvents(reader, sp.GetService<IAppFeatureSettings>())
                : new NoCalendarEvents());

        // The Tasks layer's read port, read through Work's published handler — Scoped,
        // because the task handlers are: one per window. It hears the task notice and the store
        // moving, as the Tasks pane does. A host composed without Tasks has no handler to ask:
        // its Calendar is answered Off and still draws its plans and events.
        services.TryAddScoped<ICalendarTaskReads>(sp =>
            sp.GetService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>() is { } list
                ? new TasksCalendarTasks(
                    list,
                    sp.GetService<ITaskChangeNotice>(),
                    sp.GetService<ITaskStore>())
                : new NoCalendarTasks());
        return services;
    }
}
