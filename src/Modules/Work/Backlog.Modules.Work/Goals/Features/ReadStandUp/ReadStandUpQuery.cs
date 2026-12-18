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
/// The stand-up reading on the desktop: it gathers the goals, the impediments, one read of
/// Tasks and one of the pull requests, and hands them to <see cref="StandUpReading"/>, the rule
/// code the phone reads the stand-up with too (local ADR 0035 §8). Nothing read is kept, and
/// the pull requests of tasks no goal counts are not read.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.impediment.md#stand-up-reading. Rule: .devbook/domain/work/requirements.goals.md#requirement-the-stand-up-has-four-blocks</remarks>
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
