using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.Modules.Calendar.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Calendar.Extensions;

/// <summary>
/// The Calendar module's composition root (guideline ADR 0003, local ADR 0099 §3).
/// </summary>
public static class CalendarModuleRegistration
{
    /// <summary>
    /// Registers the module. It owns no data, so it registers no store. Its use cases are
    /// registered once, each wrapped in its kind's pipeline (local ADR 0085 §6, §12): the three
    /// layer reads, each over its read port, and the three writes, each over the owning
    /// context's published command. Its services are the layers' read policies, each Scoped —
    /// one per window: the Plans layer over <see cref="ICalendarPlanReads"/>, the Events layer
    /// over <see cref="ICalendarEventReads"/>, and the Tasks layer over
    /// <see cref="ICalendarTaskReads"/> (local ADR 0099 §2). Each port is optional: a host that
    /// composed none gets a layer that offers nothing. Safe to call twice.
    /// </summary>
    public static IServiceCollection AddCalendarModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Scoped, as the Work handlers the writes send are; the hours write's turn-taking
        // gate is per window because its handler is. Registered once: a second call would
        // wrap a second set, which the container would resolve instead.
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(IQueryHandler<GetCalendarPlans.Query, CalendarPlansDto>)))
            services.AddHandlers(handlers =>
            {
                handlers.AddScoped<IQueryHandler<GetCalendarPlans.Query, CalendarPlansDto>, GetCalendarPlans.Handler>();
                handlers.AddScoped<IQueryHandler<GetCalendarTasks.Query, CalendarTasksDto>, GetCalendarTasks.Handler>();
                handlers.AddScoped<IQueryHandler<GetCalendarEvents.Query, CalendarEventsDto>, GetCalendarEvents.Handler>();
                handlers.AddScoped<ICommandHandler<StartShelfPlan.Command, Result>, StartShelfPlanHandler>();
                handlers.AddScoped<ICommandHandler<MoveTaskDue.Command, Result>, MoveTaskDueHandler>();
                handlers.AddScoped<ICommandHandler<SetDayHours.Command, Result>, SetDayHoursHandler>();
            });

        // Each layer's changes come from its read port's own answer, which raises them, unless the host
        // registered them apart.
        services.TryAddScoped<ICalendarPlanChanges>(sp => ChangesOf<ICalendarPlanChanges>(sp.GetRequiredService<ICalendarPlanReads>()));
        services.TryAddScoped<ICalendarTaskChanges>(sp => ChangesOf<ICalendarTaskChanges>(sp.GetRequiredService<ICalendarTaskReads>()));

        services.TryAddScoped<ICalendarPlansLayer>(sp =>
            sp.GetService<ICalendarPlanReads>() is not null
                ? new CalendarPlansLayer(
                    sp.GetRequiredService<ICalendarPlanChanges>(),
                    sp.GetRequiredService<IQueryHandler<GetCalendarPlans.Query, CalendarPlansDto>>(),
                    sp.GetRequiredService<ICommandHandler<StartShelfPlan.Command, Result>>())
                : new CalendarPlansLayer(null, null, null));

        services.TryAddScoped<ICalendarEventsLayer>(sp =>
            sp.GetService<ICalendarEventReads>() is { } events
                ? new CalendarEventsLayer(
                    events,
                    sp.GetRequiredService<IQueryHandler<GetCalendarEvents.Query, CalendarEventsDto>>(),
                    sp.GetService<IAppFeatureSettings>())
                : new CalendarEventsLayer(null, null, sp.GetService<IAppFeatureSettings>()));

        services.TryAddScoped<ICalendarTasksLayer>(sp =>
            sp.GetService<ICalendarTaskReads>() is not null
                ? new CalendarTasksLayer(
                    sp.GetRequiredService<ICalendarTaskChanges>(),
                    sp.GetRequiredService<IQueryHandler<GetCalendarTasks.Query, CalendarTasksDto>>(),
                    sp.GetRequiredService<ICommandHandler<MoveTaskDue.Command, Result>>(),
                    sp.GetRequiredService<ICommandHandler<SetDayHours.Command, Result>>())
                : new CalendarTasksLayer(null, null, null, null));

        return services;
    }

    private static TChanges ChangesOf<TChanges>(object reads) where TChanges : class =>
        reads as TChanges ?? throw new InvalidOperationException(
            $"{reads.GetType().Name} raises no {typeof(TChanges).Name}: register one beside the read port.");
}
