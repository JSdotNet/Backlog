using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Goals;

/// <summary>
/// The goal and stand-up handlers the Goals view and the goal control send their commands and
/// queries to, taken together so a screen holds one reference for them.
/// <para>
/// A parameter object, not a façade (local ADR 0085 §6): it maps nothing and answers nothing of
/// its own. Each member is the handler the host registered for that use case, pipeline and all,
/// and the screen builds the command and reads the use case's own <c>Response</c>.
/// </para>
/// </summary>
public sealed class GoalsDesktopHandlers(
    IQueryHandler<ReadStandUp.Query, StandUpDto> readStandUp,
    IQueryHandler<ListGoals.Query, IReadOnlyList<ListGoals.Summary>> list,
    IQueryHandler<FindGoalOf.Query, Result<GoalDto?>> findGoalOf,
    ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>> create,
    ICommandHandler<EditGoal.Command, Result<EditGoal.Response>> edit,
    ICommandHandler<DeleteGoal.Command, Result> delete,
    ICommandHandler<MoveGoal.Command, Result> move,
    ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>> attach,
    ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>> detach)
{
    /// <summary>The stand-up reading.</summary>
    public IQueryHandler<ReadStandUp.Query, StandUpDto> ReadStandUp { get; } = readStandUp;

    /// <summary>Every goal with its progress.</summary>
    public IQueryHandler<ListGoals.Query, IReadOnlyList<ListGoals.Summary>> List { get; } = list;

    /// <summary>The goal that holds an item.</summary>
    public IQueryHandler<FindGoalOf.Query, Result<GoalDto?>> FindGoalOf { get; } = findGoalOf;

    /// <summary>Sets a goal.</summary>
    public ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>> Create { get; } = create;

    /// <summary>Replaces a goal's title, outcome and due date.</summary>
    public ICommandHandler<EditGoal.Command, Result<EditGoal.Response>> Edit { get; } = edit;

    /// <summary>Deletes a goal.</summary>
    public ICommandHandler<DeleteGoal.Command, Result> Delete { get; } = delete;

    /// <summary>Moves a goal in the person's order.</summary>
    public ICommandHandler<MoveGoal.Command, Result> Move { get; } = move;

    /// <summary>Attaches a plan, task or pull request.</summary>
    public ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>> Attach { get; } = attach;

    /// <summary>Detaches a plan, task or pull request.</summary>
    public ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>> Detach { get; } = detach;

    /// <summary>The handlers <paramref name="services"/> composes, or null where it composes no
    /// goals, so a screen draws nothing rather than fails. Goals are always on (local ADR 0097 §9).</summary>
    public static GoalsDesktopHandlers? From(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return WorkGoalControl.IsOffered(services)
            ? ActivatorUtilities.GetServiceOrCreateInstance<GoalsDesktopHandlers>(services)
            : null;
    }
}

/// <summary>
/// The impediment handlers the Goals view sends its writes to, as <see cref="GoalsDesktopHandlers"/>
/// holds the goals': a parameter object that maps nothing.
/// </summary>
public sealed class ImpedimentsDesktopHandlers(
    ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>> raise,
    ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>> move,
    ICommandHandler<EditImpedimentNote.Command, Result<EditImpedimentNote.Response>> editNote,
    ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>> holdBack,
    ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>> release)
{
    /// <summary>Raises an impediment.</summary>
    public ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>> Raise { get; } = raise;

    /// <summary>Moves an impediment to another state.</summary>
    public ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>> Move { get; } = move;

    /// <summary>Replaces an impediment's note.</summary>
    public ICommandHandler<EditImpedimentNote.Command, Result<EditImpedimentNote.Response>> EditNote { get; } = editNote;

    /// <summary>Links an item an impediment holds back.</summary>
    public ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>> HoldBack { get; } = holdBack;

    /// <summary>Unlinks an item from an impediment.</summary>
    public ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>> Release { get; } = release;

    /// <summary>The handlers <paramref name="services"/> composes, or null where it composes no
    /// impediments.</summary>
    public static ImpedimentsDesktopHandlers? From(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return WorkGoalControl.Composes<ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>>>(services)
            ? ActivatorUtilities.GetServiceOrCreateInstance<ImpedimentsDesktopHandlers>(services)
            : null;
    }
}
