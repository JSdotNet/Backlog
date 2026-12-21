using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Tests;

/// <summary>A goal's three fields as a test writes them, for <see cref="GoalCalls.CreateAsync"/>
/// and <see cref="GoalCalls.EditAsync"/>.</summary>
internal sealed record GoalFields(string Title, string? Outcome, DateOnly? DueDate);

/// <summary>What a test raises an impediment with, for <see cref="ImpedimentCalls.RaiseAsync"/>.</summary>
internal sealed record ImpedimentFields(string? Title, IReadOnlyList<HeldBackItemDto>? HoldsBack = null, string? Note = null);

/// <summary>
/// Sends the published goal use cases to the handlers <paramref name="services"/> resolves, one
/// call per use case, each answer unwrapped to the goal it carries: a test's shorthand for "send
/// this command", so a scenario reads as the person's steps. It maps nothing a screen relies on;
/// the screens inject the handlers themselves (local ADR 0085 §6).
/// </summary>
internal sealed class GoalCalls(IServiceProvider services)
{
    /// <summary>Raised after a goal is stored: <see cref="IGoalChangeNotice"/>.</summary>
    public event Action? Changed
    {
        add => services.GetRequiredService<IGoalChangeNotice>().Changed += value;
        remove => services.GetRequiredService<IGoalChangeNotice>().Changed -= value;
    }

    public async Task<Result<IReadOnlyList<ListGoals.Summary>>> ListAsync(
        DateOnly? windowStart = null,
        DateOnly? windowEnd = null,
        CancellationToken cancellationToken = default) =>
        Result.Success(await Query<ListGoals.Query, IReadOnlyList<ListGoals.Summary>>().Handle(new ListGoals.Query(windowStart, windowEnd), cancellationToken));

    public Task<Result<GoalDto>> GetAsync(Guid goalId, CancellationToken cancellationToken = default) =>
        Query<GetGoal.Query, Result<GoalDto>>().Handle(new GetGoal.Query(goalId), cancellationToken);

    public Task<Result<GoalDto?>> FindGoalOfAsync(GoalItemDto item, CancellationToken cancellationToken = default) =>
        Query<FindGoalOf.Query, Result<GoalDto?>>().Handle(new FindGoalOf.Query(item), cancellationToken);

    public async Task<Result<GoalDto>> CreateAsync(GoalFields fields, CancellationToken cancellationToken = default) =>
        Goal(await Command<CreateGoal.Command, Result<CreateGoal.Response>>()
            .Handle(new CreateGoal.Command(fields.Title, fields.Outcome, fields.DueDate), cancellationToken), created => created.Goal);

    public async Task<Result<GoalDto>> EditAsync(Guid goalId, GoalFields fields, CancellationToken cancellationToken = default) =>
        Goal(await Command<EditGoal.Command, Result<EditGoal.Response>>()
            .Handle(new EditGoal.Command(goalId, fields.Title, fields.Outcome, fields.DueDate), cancellationToken), edited => edited.Goal);

    public Task<Result> DeleteAsync(Guid goalId, CancellationToken cancellationToken = default) =>
        Command<DeleteGoal.Command, Result>().Handle(new DeleteGoal.Command(goalId), cancellationToken);

    public Task<Result> MoveAsync(Guid goalId, int toIndex, CancellationToken cancellationToken = default) =>
        Command<MoveGoal.Command, Result>().Handle(new MoveGoal.Command(goalId, toIndex), cancellationToken);

    public async Task<Result<GoalDto>> AttachAsync(
        Guid goalId,
        GoalItemDto item,
        bool moveFromOtherGoal = false,
        CancellationToken cancellationToken = default) =>
        Goal(await Command<AttachToGoal.Command, Result<AttachToGoal.Response>>()
            .Handle(new AttachToGoal.Command(goalId, item, moveFromOtherGoal), cancellationToken), attached => attached.Goal);

    public async Task<Result<GoalDto>> DetachAsync(Guid goalId, GoalItemDto item, CancellationToken cancellationToken = default) =>
        Goal(await Command<DetachFromGoal.Command, Result<DetachFromGoal.Response>>()
            .Handle(new DetachFromGoal.Command(goalId, item), cancellationToken), detached => detached.Goal);

    private IQueryHandler<TQuery, TResult> Query<TQuery, TResult>() => services.GetRequiredService<IQueryHandler<TQuery, TResult>>();

    private ICommandHandler<TCommand, TResult> Command<TCommand, TResult>() => services.GetRequiredService<ICommandHandler<TCommand, TResult>>();

    internal static Result<T> Goal<TResponse, T>(Result<TResponse> written, Func<TResponse, T> answer) => written switch
    {
        Ok<TResponse>(var response) => answer(response),
        Failure failure => failure,
    };
}

/// <summary>As <see cref="GoalCalls"/>, for the published impediment use cases.</summary>
internal sealed class ImpedimentCalls(IServiceProvider services)
{
    /// <summary>Raised after an impediment is stored: <see cref="IImpedimentChangeNotice"/>.</summary>
    public event Action? Changed
    {
        add => services.GetRequiredService<IImpedimentChangeNotice>().Changed += value;
        remove => services.GetRequiredService<IImpedimentChangeNotice>().Changed -= value;
    }

    public async Task<Result<IReadOnlyList<ImpedimentDto>>> ListAsync(
        DateOnly? resolvedFrom = null,
        DateOnly? resolvedTo = null,
        CancellationToken cancellationToken = default) =>
        Result.Success(await services.GetRequiredService<IQueryHandler<ListImpediments.Query, IReadOnlyList<ImpedimentDto>>>()
            .Handle(new ListImpediments.Query(resolvedFrom, resolvedTo), cancellationToken));

    public Task<Result<ImpedimentDto>> GetAsync(Guid impedimentId, CancellationToken cancellationToken = default) =>
        services.GetRequiredService<IQueryHandler<GetImpediment.Query, Result<ImpedimentDto>>>()
            .Handle(new GetImpediment.Query(impedimentId), cancellationToken);

    public async Task<Result<ImpedimentDto>> RaiseAsync(ImpedimentFields fields, CancellationToken cancellationToken = default) =>
        GoalCalls.Goal(await Command<RaiseImpediment.Command, Result<RaiseImpediment.Response>>()
            .Handle(new RaiseImpediment.Command(fields.Title, fields.HoldsBack, fields.Note), cancellationToken), raised => raised.Impediment);

    public async Task<Result<ImpedimentDto>> MoveAsync(
        Guid impedimentId,
        ImpedimentState state,
        string? with = null,
        CancellationToken cancellationToken = default) =>
        GoalCalls.Goal(await Command<MoveImpediment.Command, Result<MoveImpediment.Response>>()
            .Handle(new MoveImpediment.Command(impedimentId, state, with), cancellationToken), moved => moved.Impediment);

    public async Task<Result<ImpedimentDto>> SetCheckAgainAsync(Guid impedimentId, DateOnly? checkAgain, CancellationToken cancellationToken = default) =>
        GoalCalls.Goal(await Command<SetCheckAgain.Command, Result<SetCheckAgain.Response>>()
            .Handle(new SetCheckAgain.Command(impedimentId, checkAgain), cancellationToken), set => set.Impediment);

    public async Task<Result<ImpedimentDto>> EditNoteAsync(Guid impedimentId, string? note, CancellationToken cancellationToken = default) =>
        GoalCalls.Goal(await Command<EditImpedimentNote.Command, Result<EditImpedimentNote.Response>>()
            .Handle(new EditImpedimentNote.Command(impedimentId, note), cancellationToken), edited => edited.Impediment);

    public async Task<Result<ImpedimentDto>> HoldBackAsync(Guid impedimentId, HeldBackItemDto item, CancellationToken cancellationToken = default) =>
        GoalCalls.Goal(await Command<HoldBackItem.Command, Result<HoldBackItem.Response>>()
            .Handle(new HoldBackItem.Command(impedimentId, item), cancellationToken), linked => linked.Impediment);

    public async Task<Result<ImpedimentDto>> ReleaseAsync(Guid impedimentId, HeldBackItemDto item, CancellationToken cancellationToken = default) =>
        GoalCalls.Goal(await Command<ReleaseItem.Command, Result<ReleaseItem.Response>>()
            .Handle(new ReleaseItem.Command(impedimentId, item), cancellationToken), released => released.Impediment);

    private ICommandHandler<TCommand, TResult> Command<TCommand, TResult>() => services.GetRequiredService<ICommandHandler<TCommand, TResult>>();
}

/// <summary>As <see cref="GoalCalls"/>, for the <c>ReadStandUp</c> query.</summary>
internal sealed class StandUpCalls(IServiceProvider services)
{
    public async Task<Result<StandUpDto>> ReadAsync(DateOnly today, IterationLength length, CancellationToken cancellationToken = default) =>
        Result.Success(await Read().Handle(new ReadStandUp.Query(today, length), cancellationToken));

    public async Task<Result<StandUpDto>> ReadAsync(CancellationToken cancellationToken = default) =>
        Result.Success(await Read().Handle(new ReadStandUp.Query(), cancellationToken));

    private IQueryHandler<ReadStandUp.Query, StandUpDto> Read() =>
        services.GetRequiredService<IQueryHandler<ReadStandUp.Query, StandUpDto>>();
}
