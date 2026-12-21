using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Features.AttachWork;
using Backlog.Modules.Work.Goals.Features.ListGoals;
using Backlog.Modules.Work.Goals.Features.ListImpediments;
using Backlog.Modules.Work.Goals.Features.ReadStandUp;
using Backlog.Modules.Work.Goals.Features.SetGoal;
using Backlog.Modules.Work.Goals.Features.TrackImpediment;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Goals.Extensions;

/// <summary>
/// The composition root of Work's goals and impediments. A host calls this once and gets
/// every use case they offer through <see cref="IGoals"/>, <see cref="IImpediments"/> and
/// <see cref="IStandUp"/>; it never registers a handler itself, and never sees a goal.
/// <see cref="IGoalPullRequestReader"/> falls back to <see cref="UnreadPullRequests"/>.
/// </summary>
/// <remarks>
/// <see cref="IGoalRepository"/> and <see cref="IImpedimentRepository"/> are the host's to register.
/// Tasks and pace are read in process (<see cref="GoalTasks"/>, <see cref="StandUpPace"/>; local ADR 0097 §1).
/// </remarks>
public static class GoalsModuleRegistration
{
    public static IServiceCollection AddGoalsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<GoalsGate>();
        services.TryAddSingleton<IGoalPullRequestReader, UnreadPullRequests>();

        // Goals (local ADR 0097). The repository and the replica store are the host's.
        services.TryAddSingleton<GoalChangeNotice>();
        services.AddScoped<GoalChanges>();
        // What a GoalChanged sets off, inside the command's unit of work (local ADR 0086 §6): the
        // screens' notice and the sync loop's push, each after the commit.
        services.AddEventHandlers(handlers =>
        {
            handlers.AddScoped<IDomainEventHandler<GoalChanged>, AnnounceGoalChange>();
            handlers.AddScoped<IDomainEventHandler<GoalChanged>, ForwardGoalChangeToSync>();
        });
        services.AddHandlers(handlers =>
        {
            // Every handler under each interface it implements (local ADR 0085 §6), as Tasks do.
            handlers.AddScoped<IQueryHandler<ListGoalsQuery, IReadOnlyList<GoalSummaryDto>>, ListGoalsQueryHandler>();
            handlers.AddScoped<IQueryHandler<GetGoalQuery, Result<GoalDto>>, ListGoalsQueryHandler>();
            handlers.AddScoped<IQueryHandler<FindGoalOfQuery, Result<GoalDto?>>, ListGoalsQueryHandler>();
            handlers.AddScoped<ICommandHandler<CreateGoalCommand, Result<GoalDto>>, SetGoalCommandHandler>();
            handlers.AddScoped<ICommandHandler<EditGoalCommand, Result<GoalDto>>, SetGoalCommandHandler>();
            handlers.AddScoped<ICommandHandler<DeleteGoalCommand, Result>, SetGoalCommandHandler>();
            handlers.AddScoped<ICommandHandler<MoveGoalCommand, Result>, SetGoalCommandHandler>();
            handlers.AddScoped<ICommandHandler<AttachToGoalCommand, Result<GoalDto>>, AttachWorkCommandHandler>();
            handlers.AddScoped<ICommandHandler<DetachFromGoalCommand, Result<GoalDto>>, AttachWorkCommandHandler>();
        });
        services.AddScoped<IGoals>(sp => new Services.Goals(
            sp.GetRequiredService<IQueryHandler<ListGoalsQuery, IReadOnlyList<GoalSummaryDto>>>(),
            sp.GetRequiredService<IQueryHandler<GetGoalQuery, Result<GoalDto>>>(),
            sp.GetRequiredService<IQueryHandler<FindGoalOfQuery, Result<GoalDto?>>>(),
            sp.GetRequiredService<ICommandHandler<CreateGoalCommand, Result<GoalDto>>>(),
            sp.GetRequiredService<ICommandHandler<EditGoalCommand, Result<GoalDto>>>(),
            sp.GetRequiredService<ICommandHandler<DeleteGoalCommand, Result>>(),
            sp.GetRequiredService<ICommandHandler<MoveGoalCommand, Result>>(),
            sp.GetRequiredService<ICommandHandler<AttachToGoalCommand, Result<GoalDto>>>(),
            sp.GetRequiredService<ICommandHandler<DetachFromGoalCommand, Result<GoalDto>>>(),
            sp.GetRequiredService<GoalChangeNotice>()));

        // The stand-up (local ADR 0097). The iteration setting is the host's, and the
        // module's own keeps Week in memory; the tasks and the pace are read in process.
        services.TryAddSingleton<IIterationSettings, InMemoryIterationSettings>();
        services.TryAddScoped(sp => new GoalTasks(
            () => sp.GetService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>(),
            () => sp.GetService<IRepositoryDirectory>()));
        services.TryAddScoped(sp => new StandUpPace(() => sp.GetService<IPlanningVelocity>()));
        services.AddHandlers(handlers => handlers
            .AddScoped<IQueryHandler<ReadStandUpQuery, StandUpDto>>(sp => new ReadStandUpQueryHandler(
                sp.GetRequiredService<IGoalRepository>(),
                sp.GetRequiredService<IImpedimentRepository>(),
                sp.GetRequiredService<GoalTasks>(),
                sp.GetRequiredService<IGoalPullRequestReader>(),
                sp.GetRequiredService<IIterationSettings>(),
                sp.GetRequiredService<StandUpPace>(),
                sp.GetService<IWorkingHoursSettings>())));
        services.AddScoped<IStandUp>(sp => new StandUp(
            sp.GetRequiredService<IQueryHandler<ReadStandUpQuery, StandUpDto>>(),
            sp.GetRequiredService<IIterationSettings>(),
            sp.GetRequiredService<TimeProvider>()));

        // Each goal as a `goal` document on the task feed (local ADR 0088).
        services.TryAddSingleton(sp => new GoalReplication(
            sp.GetService<IGoalReplicaStore>(),
            sp.GetRequiredService<GoalChangeNotice>(),
            sp.GetRequiredService<GoalsGate>()));
        services.TryAddSingleton<IGoalReplication>(sp => sp.GetRequiredService<GoalReplication>());

        // Impediments (local ADR 0097 §5). Composed through factories
        // so a host that keeps no impediments still builds: the repository is the host's,
        // and is asked for only when a call needs it.
        services.TryAddSingleton<ImpedimentSaved>();
        services.AddScoped(sp => new ImpedimentChanges(
            sp.GetRequiredService<IImpedimentRepository>(),
            sp.GetRequiredService<GoalsGate>(),
            sp.GetRequiredService<ImpedimentSaved>()));
        static ListImpedimentsQueryHandler ImpedimentReader(IServiceProvider sp) =>
            new(sp.GetRequiredService<IImpedimentRepository>());
        static ImpedimentCommandHandler ImpedimentWriter(IServiceProvider sp) =>
            new(sp.GetRequiredService<ImpedimentChanges>(), sp.GetRequiredService<TimeProvider>());
        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<IQueryHandler<ListImpedimentsQuery, IReadOnlyList<ImpedimentDto>>>(ImpedimentReader);
            handlers.AddScoped<IQueryHandler<GetImpedimentQuery, Result<ImpedimentDto>>>(ImpedimentReader);
            handlers.AddScoped<ICommandHandler<ApplyImpedimentEditCommand, ImpedimentEditOutcome>>(ImpedimentWriter);
            handlers.AddScoped<ICommandHandler<RaiseImpedimentCommand, Result<ImpedimentDto>>>(ImpedimentWriter);
            handlers.AddScoped<ICommandHandler<MoveImpedimentCommand, Result<ImpedimentDto>>>(ImpedimentWriter);
            handlers.AddScoped<ICommandHandler<SetCheckAgainCommand, Result<ImpedimentDto>>>(ImpedimentWriter);
            handlers.AddScoped<ICommandHandler<EditImpedimentNoteCommand, Result<ImpedimentDto>>>(ImpedimentWriter);
            handlers.AddScoped<ICommandHandler<HoldBackItemCommand, Result<ImpedimentDto>>>(ImpedimentWriter);
            handlers.AddScoped<ICommandHandler<ReleaseItemCommand, Result<ImpedimentDto>>>(ImpedimentWriter);
        });
        services.AddScoped<IImpediments>(sp => new Impediments(
            sp.GetRequiredService<IQueryHandler<ListImpedimentsQuery, IReadOnlyList<ImpedimentDto>>>(),
            sp.GetRequiredService<IQueryHandler<GetImpedimentQuery, Result<ImpedimentDto>>>(),
            sp.GetRequiredService<ICommandHandler<RaiseImpedimentCommand, Result<ImpedimentDto>>>(),
            sp.GetRequiredService<ICommandHandler<MoveImpedimentCommand, Result<ImpedimentDto>>>(),
            sp.GetRequiredService<ICommandHandler<SetCheckAgainCommand, Result<ImpedimentDto>>>(),
            sp.GetRequiredService<ICommandHandler<EditImpedimentNoteCommand, Result<ImpedimentDto>>>(),
            sp.GetRequiredService<ICommandHandler<HoldBackItemCommand, Result<ImpedimentDto>>>(),
            sp.GetRequiredService<ICommandHandler<ReleaseItemCommand, Result<ImpedimentDto>>>(),
            sp.GetRequiredService<ImpedimentSaved>()));

        // Each impediment as an `impediment` document on the task feed, as each goal is.
        services.TryAddSingleton<IImpedimentReplication>(sp => new ImpedimentReplication(
            sp.GetService<IImpedimentReplicaStore>(),
            sp.GetRequiredService<ImpedimentSaved>(),
            sp.GetRequiredService<GoalsGate>()));

        // What the phone reads the stand-up with and writes impediments through (local
        // ADR 0097 §7): the stand-up context document, and the impediment edits it queues.
        services.TryAddSingleton<IStandUpContextSource>(sp => new StandUpContextSource(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IGoalRepository>(),
            sp.GetRequiredService<IIterationSettings>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<IWorkingHoursSettings>()));
        services.TryAddSingleton<IImpedimentEditIntake>(sp => new ImpedimentEditIntake(
            sp.GetRequiredService<IServiceScopeFactory>()));

        return services;
    }
}
