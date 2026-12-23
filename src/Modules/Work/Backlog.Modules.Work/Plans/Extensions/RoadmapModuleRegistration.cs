using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Plans.Extensions;

/// <summary>
/// The composition root of Work's plan. A host calls this once and gets every use case the plan
/// offers as its handler, each under the <see cref="ICommandHandler{TCommand, TResult}"/> or
/// <see cref="IQueryHandler{TQuery, TResult}"/> it implements (local ADR 0085 §6, §7), and the notice
/// the screens re-read on (<see cref="IPlanChangeNotice"/>); it never registers a handler itself, and
/// never sees the plan.
/// </summary>
/// <remarks>
/// <see cref="IRoadmapPlanRepository"/> and the read port <see cref="IPlanReads"/> are deliberately not
/// registered here — which adapter implements them is the host's decision (today the SQLite ones,
/// pointed at wherever the person keeps their storage).
/// </remarks>
public static class RoadmapModuleRegistration
{
    public static IServiceCollection AddRoadmapModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The metadata of the [ValidatableType] commands Work.Contracts publishes (local ADR 0085 §12),
        // for a host that composes this area without the others.
        services.AddWorkContractsValidation();

        // Placement reads "today"; a host that already registered a clock keeps its own.
        services.TryAddSingleton(TimeProvider.System);

        // Every command that loads and saves the plan holds this from load to save, so the
        // keep-up writer and an import started by the same task write cannot save over each
        // other. One for the whole host, because the writers resolve in different scopes.
        services.TryAddSingleton<RoadmapPlanGate>();
        services.AddScoped<PlanWrites>();

        // The notice the screens re-read on, and what a PlanChanged sets off inside the command's
        // unit of work (local ADR 0086 §6): that notice and the sync loop's push, each after the
        // commit. One notice for the whole host, whatever scope a write or a listener comes from.
        services.TryAddSingleton<PlanChangeNotice>();
        services.TryAddSingleton<IPlanChangeNotice>(sp => sp.GetRequiredService<PlanChangeNotice>());
        services.AddEventHandlers(handlers =>
        {
            handlers.AddScoped<IDomainEventHandler<PlanChanged>, AnnouncePlanChange>();
            handlers.AddScoped<IDomainEventHandler<PlanChanged>, ForwardPlanChangeToSync>();
        });

        services.AddHandlers(handlers =>
        {
            // Every handler under each interface it implements (local ADR 0085 §6), as Tasks do.
            handlers.AddScoped<IQueryHandler<GetPlan.Query, RoadmapPlanDto>, GetPlanHandler>();
            handlers.AddScoped<ICommandHandler<AddItem.Command, Result<AddItem.Response>>, AddItemHandler>();
            handlers.AddScoped<ICommandHandler<UpdateItem.Command, Result<UpdateItem.Response>>, UpdateItemHandler>();
            handlers.AddScoped<ICommandHandler<RescheduleItem.Command, Result<RescheduleItem.Response>>, RescheduleItemHandler>();
            handlers.AddScoped<ICommandHandler<PinItemEnd.Command, Result<PinItemEnd.Response>>, PinItemEndHandler>();
            handlers.AddScoped<ICommandHandler<UnpinItemEnd.Command, Result<UnpinItemEnd.Response>>, UnpinItemEndHandler>();
            handlers.AddScoped<ICommandHandler<CompleteItem.Command, Result<CompleteItem.Response>>, CompleteItemHandler>();
            handlers.AddScoped<ICommandHandler<ReopenItem.Command, Result<ReopenItem.Response>>, ReopenItemHandler>();
            handlers.AddScoped<ICommandHandler<PrioritiseItem.Command, Result<PrioritiseItem.Response>>, PrioritiseItemHandler>();
            handlers.AddScoped<ICommandHandler<PutPlanOnMyDay.Command, Result<PutPlanOnMyDay.Response>>, PutPlanOnMyDayHandler>();
            handlers.AddScoped<ICommandHandler<RemoveItem.Command, Result>, RemoveItemHandler>();
            handlers.AddScoped<ICommandHandler<AddMilestone.Command, Result<AddMilestone.Response>>, AddMilestoneHandler>();
            handlers.AddScoped<ICommandHandler<UpdateMilestone.Command, Result<UpdateMilestone.Response>>, UpdateMilestoneHandler>();
            handlers.AddScoped<ICommandHandler<RemoveMilestone.Command, Result>, RemoveMilestoneHandler>();
            handlers.AddScoped<ICommandHandler<AddDependency.Command, Result>, AddDependencyHandler>();
            handlers.AddScoped<ICommandHandler<RemoveDependency.Command, Result>, RemoveDependencyHandler>();

            // Needs IPlanningVelocity, registered below over the host's pace settings and
            // finished work, and IRoadmapItemRollup, the host's.
            handlers.AddScoped<ICommandHandler<ImportPlanItems.Command, Result<ImportPlanItems.Response>>, ImportPlanItemsHandler>();

            // The keep-up projection's writer: the importer's own placement rule, so it needs
            // IPlanningVelocity and IRoadmapItemRollup as Import does.
            handlers.AddScoped<ICommandHandler<KeepUpWithWork.Command, KeepUpWithWork.Response>, KeepUpWithWorkHandler>();

            // The repository alias follower's move (local ADR 0102 §4), asked for by
            // RoadmapAliasKeyedStore in a scope per move.
            handlers.AddScoped<ICommandHandler<MoveRepositoryAliases.Command, MoveRepositoryAliases.Response>, MoveRepositoryAliases.Handler>();

            // The agent operations the MCP tools send (local ADR 0085 §8).
            handlers.AddScoped<IQueryHandler<GetPlannedWork.Query, RoadmapPayload>, GetPlannedWork.Handler>();
            handlers.AddScoped<IQueryHandler<GetRoadmap.Query, RoadmapPayload>, GetRoadmap.Handler>();
        });

        // The reader's paces, typed and measured. Needs IPlanningVelocitySettings and
        // IRoadmapCompletedWork, which the host answers through the cross-context
        // adapters. One instance answers both the view's port and the importer's.
        services.AddScoped<PlanningPace>();
        services.AddScoped<IPlanningPace>(sp => sp.GetRequiredService<PlanningPace>());
        services.AddScoped<IPlanningVelocity>(sp => sp.GetRequiredService<PlanningPace>());

        // The plan and the pace as the documents that travel between devices (local
        // ADR 0088 §4). A singleton, because ForwardPlanChangeToSync and the pace settings'
        // notice — a singleton — reach it for a sync loop to hear. The stores are the host's:
        // whichever it registers are the documents this head keeps, and a head that registers
        // none keeps neither, so a copy of either reads as unreadable rather than failing the
        // provider.
        services.TryAddSingleton(sp => new RoadmapReplication(
            sp.GetServices<IRoadmapReplicaStore>(),
            sp.GetRequiredService<PlanChangeNotice>(),
            sp.GetService<IPlanningVelocitySettings>(),
            sp.GetRequiredService<RoadmapPlanGate>()));
        services.TryAddSingleton<IRoadmapReplication>(sp => sp.GetRequiredService<RoadmapReplication>());

        // The plan as a store the repository alias follower re-keys (local ADR 0102 §4).
        // Resolved only by a host that runs the follower, and that host registers the
        // plan's repository.
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => new RoadmapAliasKeyedStore(
            sp.GetRequiredService<IRoadmapPlanRepository>(),
            sp.GetRequiredService<IServiceScopeFactory>()));

        return services;
    }
}
