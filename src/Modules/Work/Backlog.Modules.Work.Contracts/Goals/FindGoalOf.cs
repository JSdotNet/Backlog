using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>FindGoalOf</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>FindGoalOfHandler</c> (local ADR 0085 §6, §7).</summary>
public static class FindGoalOf
{
    /// <summary>The goal that holds <paramref name="Item"/>, or null when none does — the
    /// question an attach button asks before it offers to attach.</summary>
    public sealed record Query(GoalItemDto Item);
}
