using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Features.ReadStandUp;

/// <summary>The stand-up for <paramref name="Today"/>, read by <paramref name="Length"/>.</summary>
public sealed record ReadStandUpQuery(DateOnly Today, IterationLength Length);

/// <summary>
/// The <c>.devbook/domain/work/domain.impediment.md#stand-up-reading</c> on the desktop: it gathers
/// the goals, the impediments, one read of Tasks and one of the pull requests, and hands
/// them to <see cref="StandUpReading"/>, the rule code the phone reads the stand-up with too
/// (local ADR 0035 §8). Nothing read is kept.
/// <list type="bullet">
/// <item><b>Goals</b>: every goal with its progress — the items done inside last as its
/// <c>+n</c> — and its <see cref="GoalForecasting">forecast</see> from the four windows
/// ending with last.</item>
/// <item><b>Finished</b>: each goal's counted items done inside last. Work no goal counts is
/// not listed: the stand-up reports what the goals track.</item>
/// <item><b>Planned</b>: for each goal, its items in progress (a blocked one is not), its open
/// items due inside next, and for each plan it holds the first entry in plan order that is
/// open, not in progress, not blocked, not archived and waits on no open work; then under No
/// goal the open tasks no goal counts that are due inside next. Each item once.</item>
/// <item><b>Impediments</b>: the open ones in the order raised, each with its age in worked
/// days, the goal of the first item linked, its held-back items and whether it reads Ready
/// to resolve; and how many were resolved inside last.</item>
/// </list>
/// A group with no item is left out. The tasks, plans' entries and pull requests the open
/// impediments hold back are read beside the goals' work; the pull requests of tasks no goal
/// counts are not read.
/// </summary>
public sealed class ReadStandUpQueryHandler(
    IGoalRepository goals,
    IImpedimentRepository impediments,
    GoalTasks tasks,
    IGoalPullRequestReader pullRequests,
    IIterationSettings iteration,
    StandUpPace pace,
    IWorkingHoursSettings? workingHours = null)
    : IQueryHandler<ReadStandUpQuery, StandUpDto>
{
    public async Task<StandUpDto> Handle(ReadStandUpQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var week = workingHours?.Current ?? WorkingHours.Default;
        var twoWeekStart = iteration.TwoWeekStart;

        IReadOnlyList<GoalDto> all = [.. (await goals.ListAsync(cancellationToken).ConfigureAwait(false)).Select(goal => goal.ToDto())];
        IReadOnlyList<ImpedimentDto> raised = [.. (await impediments.ListAsync(cancellationToken).ConfigureAwait(false)).Select(impediment => impediment.ToDto())];
        var read = await tasks.ReadAsync(
            StandUpReading.TaskQuery(all, raised, query.Today, query.Length, twoWeekStart, week),
            cancellationToken).ConfigureAwait(false);

        IReadOnlyList<PullRequestRefDto> asked =
        [
            .. GoalItems.PullRequestsOf(all, read)
                .Concat(StandUpReading.PullRequestsHeldBack(raised))
                .DistinctBy(GoalItems.KeyOf, StringComparer.OrdinalIgnoreCase)
        ];
        IReadOnlyList<LinkedPullRequestDto> answers = asked.Count == 0
            ? []
            : [.. (await pullRequests.ReadAsync(asked, cancellationToken).ConfigureAwait(false)).Select(LinkedPullRequestDto.Of)];

        var pointsPerWeek = await pace.PointsPerWeekAsync(cancellationToken).ConfigureAwait(false);

        return StandUpReading.Read(new StandUpInputs(
            query.Today, query.Length, twoWeekStart, week, all, raised, read, answers, pointsPerWeek));
    }
}
