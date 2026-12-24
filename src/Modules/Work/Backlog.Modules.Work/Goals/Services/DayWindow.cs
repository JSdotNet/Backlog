namespace Backlog.Modules.Work.Goals.Services;

/// <summary>A window of days, both ends included, that <see cref="GoalSummaries"/> counts the
/// items done in. The iteration windows themselves are built elsewhere.</summary>
public readonly record struct DayWindow(DateOnly First, DateOnly Last)
{
    public bool Contains(DateOnly day) => day >= First && day <= Last;
}
