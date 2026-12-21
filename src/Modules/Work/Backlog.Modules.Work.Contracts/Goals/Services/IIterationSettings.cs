namespace Backlog.Modules.Work.Contracts.Goals.Services;

/// <summary>
/// The iteration a person reads their goals and stand-up in
/// (<c>.devbook/domain/work/context.md#iteration-length</c>,
/// <c>#two-week-start</c>): its length, Week until chosen, and the date two-week windows
/// count from, none until two weeks is first chosen.
/// </summary>
public interface IIterationSettings
{
    /// <summary>Raised after either choice changed. It may arrive on any thread.</summary>
    event Action? Changed;

    IterationLength Length { get; }

    DateOnly? TwoWeekStart { get; }

    /// <summary>Chooses the length. Choosing <see cref="IterationLength.TwoWeeks"/> with no
    /// start yet sets the start to the Monday of <paramref name="today"/>'s week.</summary>
    void SetLength(IterationLength length, DateOnly today);

    /// <summary>Moves every two-week window to count from <paramref name="start"/>.</summary>
    void SetTwoWeekStart(DateOnly start);
}
