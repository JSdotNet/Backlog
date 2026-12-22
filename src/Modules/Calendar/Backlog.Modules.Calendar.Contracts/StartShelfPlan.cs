using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Contracts;

/// <summary>
/// Start a plan still on the shelf on the day it is dropped (local ADR 0085 §6, §7): the
/// Calendar's Plans layer sends it when a shelf chip lands on a day. The module's
/// <c>StartShelfPlanHandler</c> runs it, through the roadmap's own import, so the window is the
/// one the roadmap places; a caller injects
/// <c>ICommandHandler&lt;StartShelfPlan.Command, Result&gt;</c>.
/// </summary>
/// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-a-shelf-plan-starts-where-it-is-dropped</remarks>
public static class StartShelfPlan
{
    /// <summary>Start the shelf plan <paramref name="Tag"/> on <paramref name="Start"/>.</summary>
    /// <param name="Tag">The plan's tag, with or without its leading <c>+</c>.</param>
    /// <param name="Start">The day the person dropped it on.</param>
    [OutsideUnitOfWork(CalendarWrites.WorksOwnCommand)]
    public sealed record Command(string Tag, DateOnly Start);
}
