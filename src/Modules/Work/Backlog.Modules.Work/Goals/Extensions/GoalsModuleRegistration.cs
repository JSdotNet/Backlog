using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Goals.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Goals.Extensions;

/// <summary>
/// The composition root of Work's goals and impediments. A host calls this once and gets every
/// use case they offer as its handler, each under the <see cref="ICommandHandler{TCommand, TResult}"/>
/// or <see cref="IQueryHandler{TQuery, TResult}"/> it implements (local ADR 0085 §6, §7), the
/// notices the screens re-read on (<see cref="IGoalChangeNotice"/>, <see cref="IImpedimentChangeNotice"/>)
/// and the phone's ports. <see cref="IGoalPullRequestReader"/> falls back to <see cref="UnreadPullRequests"/>.
/// </summary>
/// <remarks>
/// <see cref="IGoalRepository"/>, <see cref="IImpedimentRepository"/> and the read ports
/// <see cref="IGoalReads"/> and <see cref="IImpedimentReads"/> are the host's to register.
/// Tasks and pace are read in process (<see cref="GoalTasks"/>, <see cref="StandUpPace"/>; local ADR 0097 §1).
/// </remarks>
public static class GoalsModuleRegistration
{
    public static IServiceCollection AddGoalsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The metadata of the [ValidatableType] commands Work.Contracts publishes (local ADR 0085 §12),
        // for a host that composes this area without the others.
        services.AddWorkContractsValidation();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<GoalsGate>();
        services.TryAddSingleton<IGoalPullRequestReader, UnreadPullRequests>();

        // Goals (local ADR 0097). The repository, the read port and the replica store are the host's.
        services.TryAddSingleton<GoalChangeNotice>();
        services.TryAddSingleton<IGoalChangeNotice>(sp => sp.GetRequiredService<GoalChangeNotice>());
        services.AddScoped<GoalChanges>();
        // What a GoalChanged sets off, inside the command's unit of work (local ADR 0086 §6): the
        // screens' notice and the sync loop's push, each after the commit.
        services.AddEventHandlers(handlers =>
        {
            handlers.AddScoped<IDomainEventHandler<GoalChanged>, AnnounceGoalChange>();
            handlers.AddScoped<IDomainEventHandler<GoalChanged>, ForwardGoalChangeToSync>();
        });

        // The stand-up (local ADR 0097). The iteration setting is the host's, and the
        // module's own keeps Week in memory; the tasks and the pace are read in process.
        services.TryAddSingleton<IIterationSettings, InMemoryIterationSettings>();
        services.TryAddScoped(sp => new GoalTasks(
            () => sp.GetService<ITaskReads>(),
            () => sp.GetService<IRepositoryDirectory>()));
        services.TryAddScoped(sp => new StandUpPace(() => sp.GetService<IPlanningVelocity>()));
        services.TryAddScoped<GoalSummaries>();
        services.TryAddScoped<StandUpReader>();

        // Impediments (local ADR 0097 §5). The repository is the host's, and is asked for only
        // when a call needs it, so a host that keeps no impediments still builds. An impediment
        // raises no domain event yet: ImpedimentChanges raises ImpedimentSaved once the gate is let go.
        services.TryAddSingleton<ImpedimentSaved>();
        services.TryAddSingleton<IImpedimentChangeNotice>(sp => sp.GetRequiredService<ImpedimentSaved>());
        services.AddScoped(sp => new ImpedimentChanges(
            sp.GetRequiredService<IImpedimentRepository>(),
            sp.GetRequiredService<GoalsGate>(),
            sp.GetRequiredService<ImpedimentSaved>()));

        services.AddHandlers(handlers =>
        {
            // Every handler under each interface it implements (local ADR 0085 §6), as Tasks do.
            handlers.AddScoped<IQueryHandler<ListGoals.Query, IReadOnlyList<ListGoals.Summary>>, ListGoalsHandler>();
            handlers.AddScoped<IQueryHandler<GetGoal.Query, Result<GoalDto>>, GetGoalHandler>();
            handlers.AddScoped<IQueryHandler<FindGoalOf.Query, Result<GoalDto?>>, FindGoalOfHandler>();
            handlers.AddScoped<ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>>, CreateGoalHandler>();
            handlers.AddScoped<ICommandHandler<EditGoal.Command, Result<EditGoal.Response>>, EditGoalHandler>();
            handlers.AddScoped<ICommandHandler<DeleteGoal.Command, Result>, DeleteGoalHandler>();
            handlers.AddScoped<ICommandHandler<MoveGoal.Command, Result>, MoveGoalHandler>();
            handlers.AddScoped<ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>>, AttachToGoalHandler>();
            handlers.AddScoped<ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>>, DetachFromGoalHandler>();

            handlers.AddScoped<IQueryHandler<ReadStandUp.Query, StandUpDto>, ReadStandUpHandler>();

            handlers.AddScoped<IQueryHandler<ListImpediments.Query, IReadOnlyList<ImpedimentDto>>, ListImpedimentsHandler>();
            handlers.AddScoped<IQueryHandler<GetImpediment.Query, Result<ImpedimentDto>>, GetImpedimentHandler>();
            handlers.AddScoped<ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>>, RaiseImpedimentHandler>();
            handlers.AddScoped<ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>>, MoveImpedimentHandler>();
            handlers.AddScoped<ICommandHandler<SetCheckAgain.Command, Result<SetCheckAgain.Response>>, SetCheckAgainHandler>();
            handlers.AddScoped<ICommandHandler<EditImpedimentNote.Command, Result<EditImpedimentNote.Response>>, EditImpedimentNoteHandler>();
            handlers.AddScoped<ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>>, HoldBackItemHandler>();
            handlers.AddScoped<ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>>, ReleaseItemHandler>();
            handlers.AddScoped<ICommandHandler<ApplyImpedimentEdit.Command, ApplyImpedimentEdit.Response>, ApplyImpedimentEdit.Handler>();

            // The agent operations the MCP tools send (local ADR 0085 §8).
            handlers.AddScoped<IQueryHandler<ListGoalsForAgent.Query, ListGoalsForAgent.Response>, ListGoalsForAgent.Handler>();
            handlers.AddScoped<IQueryHandler<ReadIterations.Query, IterationsPayload>, ReadIterations.Handler>();
            handlers.AddScoped<ICommandHandler<CreateGoalForAgent.Command, GoalPayload>, CreateGoalForAgent.Handler>();
            handlers.AddScoped<ICommandHandler<UpdateGoal.Command, GoalPayload>, UpdateGoal.Handler>();
            handlers.AddScoped<ICommandHandler<AttachToGoalForAgent.Command, GoalPayload>, AttachToGoalForAgent.Handler>();
            handlers.AddScoped<ICommandHandler<DetachFromGoalForAgent.Command, GoalPayload>, DetachFromGoalForAgent.Handler>();
            handlers.AddScoped<ICommandHandler<DeleteGoalForAgent.Command, DeleteGoalForAgent.Response>, DeleteGoalForAgent.Handler>();
            handlers.AddScoped<ICommandHandler<RaiseImpedimentForAgent.Command, ImpedimentPayload>, RaiseImpedimentForAgent.Handler>();
            handlers.AddScoped<ICommandHandler<SetImpedimentState.Command, ImpedimentPayload>, SetImpedimentState.Handler>();
            handlers.AddScoped<ICommandHandler<LinkToImpediment.Command, ImpedimentPayload>, LinkToImpediment.Handler>();
            handlers.AddScoped<ICommandHandler<UnlinkFromImpediment.Command, ImpedimentPayload>, UnlinkFromImpediment.Handler>();
        });

        // Each goal as a `goal` document on the task feed (local ADR 0088).
        services.TryAddSingleton(sp => new GoalReplication(
            sp.GetService<IGoalReplicaStore>(),
            sp.GetRequiredService<GoalChangeNotice>(),
            sp.GetRequiredService<GoalsGate>()));
        services.TryAddSingleton<IGoalReplication>(sp => sp.GetRequiredService<GoalReplication>());

        // Each impediment as an `impediment` document on the task feed, as each goal is.
        services.TryAddSingleton<IImpedimentReplication>(sp => new ImpedimentReplication(
            sp.GetService<IImpedimentReplicaStore>(),
            sp.GetRequiredService<ImpedimentSaved>(),
            sp.GetRequiredService<GoalsGate>()));

        // What the phone reads the stand-up with and writes impediments through (local
        // ADR 0097 §7): the stand-up context document, and the impediment edits it queues.
        services.TryAddSingleton<IStandUpContextSource>(sp => new StandUpContextSource(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IGoalReads>(),
            sp.GetRequiredService<IIterationSettings>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<IWorkingHoursSettings>()));
        services.TryAddSingleton<IImpedimentEditIntake>(sp => new ImpedimentEditIntake(
            sp.GetRequiredService<IServiceScopeFactory>()));

        return services;
    }
}
