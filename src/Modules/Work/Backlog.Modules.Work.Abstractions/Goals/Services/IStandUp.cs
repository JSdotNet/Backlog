using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Work.Abstractions.Goals.Services;

/// <summary>
/// The stand-up (<c>.devbook/domain/work/domain.impediment.md#stand-up-reading</c>,
/// <c>.devbook/domain/work/features.goals.md#the-stand-up</c>): the goals, what was finished
/// in the last window, what is planned for the next, and the open impediments, read afresh
/// from the work they name. It stores nothing.
/// </summary>
public interface IStandUp
{
    /// <summary>The stand-up for <paramref name="today"/> by <paramref name="length"/>,
    /// two-week windows counted from <see cref="IIterationSettings.TwoWeekStart"/>.</summary>
    Task<Result<StandUpDto>> ReadAsync(DateOnly today, IterationLength length, CancellationToken cancellationToken = default);

    /// <summary>The stand-up for the host's today, in local time, by the person's own
    /// <see cref="IIterationSettings.Length"/>.</summary>
    Task<Result<StandUpDto>> ReadAsync(CancellationToken cancellationToken = default);
}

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
