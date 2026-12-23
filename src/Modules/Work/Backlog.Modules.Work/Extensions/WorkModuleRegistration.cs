using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Services;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Extensions;

/// <summary>
/// Where the task and the plan meet inside Work (local ADR 0085 §1): the plan's tags
/// offered to the task tag picker (<see cref="IRoadmapTagSource"/>), Import's <c>plan</c>
/// entries laid out on the plan (<see cref="IRoadmapPlanIntake"/>), the plan filter
/// chip's queue (<see cref="IPlanTagSessionRequests"/>), the shelf of imported plans
/// (<see cref="IImportedPlanSource"/>), the finished work a measured pace counts
/// (<see cref="IRoadmapCompletedWork"/>), and the task writes the plan hears
/// (<see cref="IRoadmapWorkChanges"/>). Call after <c>AddTasksModule</c> and <c>AddRoadmapModule</c>.
/// </summary>
/// <remarks>Scoped: each captures a scoped handler of the plan or the <c>ListTasks</c> handler.</remarks>
public static class WorkModuleRegistration
{
    public static IServiceCollection AddWorkJoins(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Constructor injection where it fits: the container hands the scoped plan
        // handlers to the constructor, so no factory reaches into the provider for them.
        services.AddScoped<IRoadmapTagSource, RoadmapPlanTagSource>();

        // The same join the other way: Import hands a document's `plan` entries to
        // the plan's own command through its scoped handler (ADR 0096).
        services.AddScoped<IRoadmapPlanIntake, RoadmapPlanIntake>();

        // The plan filter chip's queue icon (local ADR 0094 §2): where a plan is filed,
        // read through the scoped GetPlan handler, and its requests through the plan's
        // own queue port — optional, because a host without a queue registers none,
        // and then the icon is not offered.
        services.AddScoped<IPlanTagSessionRequests>(sp =>
            new RoadmapPlanTagSessionRequests(
                sp.GetRequiredService<IQueryHandler<GetPlan.Query, RoadmapPlanDto>>(),
                sp.GetRequiredService<IPlanChangeNotice>(),
                sp.GetService<IPlanSessionRequests>()));

        // The shelf of plans not yet on the roadmap reads the backlog, so it is scoped
        // for the same reason: the ListTasks handler is.
        services.AddScoped<IImportedPlanSource, ImportedPlanSource>();

        // The finished work a measured pace is counted from, read from the backlog —
        // scoped because the ListTasks handler is, and resolving it per call because the backlog's
        // plan import reaches the roadmap importer, which reaches the pace, which
        // reaches this: taken in the constructor, that loop deadlocks the scope. The
        // repository directory, which turns a task's repository ids into the aliases a
        // pace is kept under, is resolved per call for the same reason.
        services.AddScoped<IRoadmapCompletedWork>(sp =>
            new RoadmapCompletedWork(
                () => sp.GetRequiredService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>(),
                () => sp.GetRequiredService<IRepositoryDirectory>()));

        // A singleton: a write in one window has to reach a band open in another.
        services.AddSingleton<RoadmapWorkChanges>();
        services.AddSingleton<IRoadmapWorkChanges>(sp => sp.GetRequiredService<RoadmapWorkChanges>());
        services.AddEventHandlers(handlers => handlers.AddTaskChangeReaction<AnnounceRoadmapWorkChange>());

        return services;
    }
}
