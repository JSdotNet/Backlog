using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The stand-up reading on the desktop, for the goals and impediments a query read through its
/// read ports: one read of Tasks and one of the pull requests, handed with them to
/// <see cref="StandUpReading"/>, the rule code the phone reads the stand-up with too (local ADR
/// 0097 §7). Nothing read is kept, and the pull requests of tasks no goal counts are not read.
/// Shared by <c>ReadStandUp</c>, <c>read_iterations</c> and <c>list_goals</c>' forecasts, so
/// each reports the figures the person sees.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.impediment.md#stand-up-reading. Rule: .devbook/domain/work/requirements.goals.md#requirement-the-stand-up-has-four-blocks.
/// <see cref="ReadAsync"/> is virtual so tests can hand in a fixed reading, as <see cref="GoalTasks.ReadAsync"/> is.</remarks>
public class StandUpReader(
    GoalTasks tasks,
    IGoalPullRequestReader pullRequests,
    IIterationSettings iteration,
    StandUpPace pace,
    TimeProvider clock,
    IWorkingHoursSettings? workingHours = null)
{
    /// <summary>The host's today in local time, the day a reading that names none is read for.</summary>
    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>The stand-up over <paramref name="goals"/> and <paramref name="impediments"/> for
    /// <paramref name="today"/>, or the host's today, by <paramref name="length"/>, or the person's
    /// own length; two-week windows counted from <see cref="IIterationSettings.TwoWeekStart"/>.</summary>
    public virtual async Task<StandUpDto> ReadAsync(
        IReadOnlyList<GoalDto> goals,
        IReadOnlyList<ImpedimentDto> impediments,
        DateOnly? today = null,
        IterationLength? length = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(impediments);

        var day = today ?? Today;
        var by = length ?? iteration.Length;
        var week = workingHours?.Current ?? WorkingHours.Default;
        var twoWeekStart = iteration.TwoWeekStart;

        var read = await tasks.ReadAsync(
            StandUpReading.TaskQuery(goals, impediments, day, by, twoWeekStart, week),
            cancellationToken).ConfigureAwait(false);

        IReadOnlyList<PullRequestRefDto> asked =
        [
            .. GoalItems.PullRequestsOf(goals, read)
                .Concat(StandUpReading.PullRequestsHeldBack(impediments))
                .DistinctBy(GoalItems.KeyOf, StringComparer.OrdinalIgnoreCase)
        ];
        IReadOnlyList<LinkedPullRequestDto> answers = asked.Count == 0
            ? []
            : [.. (await pullRequests.ReadAsync(asked, cancellationToken).ConfigureAwait(false)).Select(LinkedPullRequestDto.Of)];

        var pointsPerWeek = await pace.PointsPerWeekAsync(cancellationToken).ConfigureAwait(false);

        return StandUpReading.Read(new StandUpInputs(
            day, by, twoWeekStart, week, goals, impediments, read, answers, pointsPerWeek));
    }
}
