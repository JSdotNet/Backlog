using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Plans.Features.AddDependency;
using Backlog.Modules.Work.Plans.Features.AddItem;
using Backlog.Modules.Work.Plans.Features.AddMilestone;
using Backlog.Modules.Work.Plans.Features.RemoveMilestone;
using Backlog.Modules.Work.Plans.Features.UpdateMilestone;
using Backlog.Modules.Work.Plans.Features.GetPlan;
using Backlog.Modules.Work.Plans.Features.ImportPlanItems;
using Backlog.Modules.Work.Plans.Features.KeepUpWithWork;
using Backlog.Modules.Work.Plans.Features.MoveRepositoryAliases;
using Backlog.Modules.Work.Plans.Features.PrioritiseItem;
using Backlog.Modules.Work.Plans.Features.RemoveDependency;
using Backlog.Modules.Work.Plans.Features.RemoveItem;
using Backlog.Modules.Work.Plans.Features.PinItemEnd;
using Backlog.Modules.Work.Plans.Features.CompleteItem;
using Backlog.Modules.Work.Plans.Features.PutPlanOnMyDay;
using Backlog.Modules.Work.Plans.Features.RescheduleItem;
using Backlog.Modules.Work.Plans.Features.UpdateItem;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Plans.Extensions;

/// <summary>
/// The module's composition root. A host calls this once and gets every use case
/// Work's plan side offers; it never registers a handler itself, and
/// never sees the plan.
/// <para>
/// <see cref="IRoadmapPlanRepository"/> is deliberately not registered here — it is
/// an internal port, and which adapter implements it is the host's decision (today
/// the file-system one, pointed at wherever the person keeps their storage).
/// </para>
/// </summary>
public static class RoadmapModuleRegistration
{
    public static IServiceCollection AddRoadmapModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<IQueryHandler<GetPlanQuery, RoadmapPlanDto>, GetPlanQueryHandler>();
            handlers.AddScoped<ICommandHandler<AddItemCommand, Result<RoadmapItemDto>>, AddItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<RescheduleItemCommand, Result<RoadmapItemDto>>, RescheduleItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<PinItemEndCommand, Result<RoadmapItemDto>>, PinItemEndCommandHandler>();
            handlers.AddScoped<ICommandHandler<UnpinItemEndCommand, Result<RoadmapItemDto>>, UnpinItemEndCommandHandler>();
            handlers.AddScoped<ICommandHandler<CompleteItemCommand, Result<RoadmapItemDto>>, CompleteItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<PutPlanOnMyDayCommand, Result<IReadOnlyList<RoadmapItemDto>>>, PutPlanOnMyDayCommandHandler>();
            handlers.AddScoped<ICommandHandler<ReopenItemCommand, Result<RoadmapItemDto>>, ReopenItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<UpdateItemCommand, Result<RoadmapItemDto>>, UpdateItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<PrioritiseItemCommand, Result<RoadmapItemDto>>, PrioritiseItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<RemoveItemCommand, Result>, RemoveItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<AddMilestoneCommand, Result<RoadmapMilestoneDto>>, AddMilestoneCommandHandler>();
            handlers.AddScoped<ICommandHandler<UpdateMilestoneCommand, Result<RoadmapMilestoneDto>>, UpdateMilestoneCommandHandler>();
            handlers.AddScoped<ICommandHandler<RemoveMilestoneCommand, Result>, RemoveMilestoneCommandHandler>();
            handlers.AddScoped<ICommandHandler<AddDependencyCommand, Result>, AddDependencyCommandHandler>();
            handlers.AddScoped<ICommandHandler<RemoveDependencyCommand, Result>, RemoveDependencyCommandHandler>();

            // Needs IPlanningVelocity, registered below over the host's pace settings and
            // finished work.
            handlers.AddScoped<ICommandHandler<ImportPlanItemsCommand, Result<PlanImportResultDto>>, ImportPlanItemsCommandHandler>();

            // The keep-up projection's writer: the importer's own placement rule, so it needs
            // IPlanningVelocity and IRoadmapItemRollup as Import does.
            handlers.AddScoped<ICommandHandler<KeepUpWithWorkCommand, IReadOnlyList<RoadmapItemScheduledDto>>, KeepUpWithWorkCommandHandler>();

            // The repository alias follower's move (local ADR 0102 §4) is a handler like every
            // other write, registered under its interface and asked for in a scope per move.
            handlers.AddScoped<ICommandHandler<MoveRepositoryAliasesCommand, bool>, MoveRepositoryAliasesCommandHandler>();
        });

        // Placement reads "today"; a host that already registered a clock keeps its own.
        services.TryAddSingleton(TimeProvider.System);

        // The reader's paces, typed and measured. Needs IPlanningVelocitySettings and
        // IRoadmapCompletedWork, which the host answers through the cross-context
        // adapters. One instance answers both the view's port and the importer's.
        services.AddScoped<PlanningPace>();
        services.AddScoped<IPlanningPace>(sp => sp.GetRequiredService<PlanningPace>());
        services.AddScoped<IPlanningVelocity>(sp => sp.GetRequiredService<PlanningPace>());

        // One for the whole host, whatever scope a write or a listener comes from.
        services.TryAddSingleton<RoadmapPlanChanges>();
        // Every command above that loads and saves the plan holds this from load to save,
        // so the keep-up writer and an import started by the same task write cannot save
        // over each other. One for the whole host, for the same reason.
        services.TryAddSingleton<RoadmapPlanGate>();
        services.AddScoped<IRoadmapPlanning, RoadmapPlanning>();

        // The plan and the pace as the documents that travel between devices (local
        // ADR 0088 §4). A singleton, because it holds the plan's change notice and the
        // pace settings' — both singletons — for a sync loop to hear. The stores are
        // the host's: whichever it registers are the documents this head keeps, and a
        // head that registers none keeps neither, so a copy of either reads as
        // unreadable rather than failing the provider.
        services.TryAddSingleton<IRoadmapReplication>(sp => new RoadmapReplication(
            sp.GetServices<IRoadmapReplicaStore>(),
            sp.GetRequiredService<RoadmapPlanChanges>(),
            sp.GetService<IPlanningVelocitySettings>(),
            sp.GetRequiredService<RoadmapPlanGate>()));

        // The plan as a store the repository alias follower re-keys (local ADR 0102 §4).
        // Resolved only by a host that runs the follower, and that host registers the
        // plan's repository.
        services.AddSingleton<IRepositoryAliasKeyedStore>(sp => new RoadmapAliasKeyedStore(
            sp.GetRequiredService<IRoadmapPlanRepository>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<RoadmapPlanChanges>()));

        return services;
    }
}
