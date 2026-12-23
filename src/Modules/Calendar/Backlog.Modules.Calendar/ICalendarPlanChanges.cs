namespace Backlog.Modules.Calendar;

/// <summary>
/// When the Plans layer owes a read (local ADR 0099 §2): kept apart from its read port, which only
/// answers reads. <c>FileSystem/RoadmapCalendarPlans</c> answers both over the same instance.
/// </summary>
public interface ICalendarPlanChanges
{
    /// <summary>Raised after the plan, its gathered work or the pace changed. It may arrive on any thread.</summary>
    event Action? Changed;
}
