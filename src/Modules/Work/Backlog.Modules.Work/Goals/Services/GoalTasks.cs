using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The tasks goals and the stand-up name, read in process through Tasks' read port
/// <see cref="ITaskReads"/>, the one <c>ListTasks</c> answers through, with the aliases their
/// repository ids are known by. Reads and never writes (local ADR 0097 §1, local ADR 0085 §6).
/// </summary>
/// <remarks>
/// Both ports are resolved per call, so a host that composes no task store reads no tasks.
/// <see cref="ReadAsync"/> is virtual so tests can hand in fixed tasks.
/// </remarks>
public class GoalTasks(Func<ITaskReads?> tasks, Func<IRepositoryDirectory?> repositories)
{
    /// <summary>A read with no task port behind it, for a test double to override.</summary>
    protected GoalTasks() : this(() => null, () => null)
    {
    }

    /// <summary>The tasks <paramref name="query"/> asks for (<see cref="GoalsTaskQuery"/>).</summary>
    public virtual async Task<IReadOnlyList<GoalsTaskDto>> ReadAsync(GoalsTaskQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // A cancelled read resolves nothing: its caller may be gone, and the scope with it.
        cancellationToken.ThrowIfCancellationRequested();
        if (tasks() is not { } reads) return [];

        var backlog = await reads.ListAsync(cancellationToken).ConfigureAwait(false);
        return Select(backlog, query, repositories()?.Repositories ?? []);
    }

    /// <summary>The tasks <paramref name="query"/> asks for, in the goals' words.</summary>
    internal static IReadOnlyList<GoalsTaskDto> Select(
        IReadOnlyList<TaskView> backlog,
        GoalsTaskQuery query,
        IReadOnlyList<TasksRepositoryRef> registry)
    {
        var aliasById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var repository in registry) aliasById.TryAdd(repository.Id, repository.Alias);

        var ids = query.TaskIds.ToHashSet();
        var plans = query.PlanTags.Select(Bare).Where(tag => tag.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var repos = query.RepositoryAliases.Select(alias => alias.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var selected = backlog
            .Select(entry => (Entry: entry, Task: ToGoalsTask(entry, aliasById)))
            .Where(pair =>
                ids.Contains(pair.Task.Id)
                || (pair.Task.PlanTags.Any(plans.Contains) && (query.AnyRepository || pair.Task.RepositoryAliases.Any(repos.Contains)))
                || query.CompletedInRange(pair.Task.CompletedOn)
                || query.DueInRange(pair.Task.DueOn))
            .DistinctBy(pair => pair.Task.Id)
            .ToList();

        if (!selected.Any(pair => pair.Entry.DependsOn is { Count: > 0 })) return [.. selected.Select(pair => pair.Task)];

        // Dependencies resolve against the whole backlog, as the pane and the roadmap
        // resolve them, so a slug the import left behind still finds its step.
        var index = new DependencyResolution.CandidateIndex(
            [.. backlog.Select(entry => new DependencyResolution.Candidate(entry.Id, entry.ImportItemId, entry.ImportPlanId))]);
        var byId = new Dictionary<Guid, TaskView>();
        foreach (var entry in backlog) byId.TryAdd(entry.Id, entry);

        return [.. selected.Select(pair => pair.Task with { WaitsOnOpenWork = WaitsOnOpenWork(pair.Entry, index, byId) })];
    }

    /// <summary>Whether one of <paramref name="entry"/>'s dependencies names a task that is
    /// not done — neither Done nor completed — or names no live task at all.</summary>
    private static bool WaitsOnOpenWork(
        TaskView entry,
        DependencyResolution.CandidateIndex index,
        Dictionary<Guid, TaskView> byId)
    {
        if (entry.DependsOn is not { Count: > 0 } declared) return false;

        return DependencyResolution.ResolveAll(declared, index, entry.ImportPlanId, entry.Tags)
            .Any(value => !Guid.TryParse(value, out var id)
                || !byId.TryGetValue(id, out var predecessor)
                || (predecessor.Status != EntryStatus.Done && predecessor.CompletedOn is null));
    }

    internal static GoalsTaskDto ToGoalsTask(TaskView entry, IReadOnlyDictionary<string, string> aliasById) =>
        new(
            entry.Id,
            entry.Title,
            entry.Status switch
            {
                EntryStatus.Draft => GoalsTaskStatus.Draft,
                EntryStatus.Ready => GoalsTaskStatus.Ready,
                EntryStatus.InProgress => GoalsTaskStatus.InProgress,
                EntryStatus.Done => GoalsTaskStatus.Done,
                _ => GoalsTaskStatus.Archived
            },
            entry.BlockedSince is not null,
            PlanTagMatch.SlugsCarried(entry.Tags),
            [.. (entry.RepoIds ?? [])
                .Select(id => aliasById.TryGetValue(id, out var alias) ? alias : id)
                .Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. entry.Tags],
            entry.CompletedOn,
            entry.CreatedAt is { } created ? DateOnly.FromDateTime(created.LocalDateTime) : null,
            [.. entry.Projections
                .Where(projection => projection.TargetType == EntryProjectionDto.PullRequestTargetType)
                .Select(projection => new PullRequestRefDto(projection.RepoId, projection.ExternalId))
                .Distinct()],
            entry.StartedOn,
            entry.BlockedSince,
            entry.DueOn,
            entry.Effort,
            entry.Order);

    private static string Bare(string tag)
    {
        var trimmed = tag.Trim();
        return trimmed.StartsWith('+') ? trimmed[1..].Trim() : trimmed;
    }
}

/// <summary>
/// The person's pace for the stand-up's points tag
/// (<c>.devbook/domain/work/domain.md#pace</c>): the story points they get done in a
/// working week, read in process from the plan's <see cref="IPlanningVelocity"/> — the
/// global pace, the one every plan filed under no configured repository is placed at
/// (local ADR 0097 §1). Resolved per call, so a host without the plan's pace answers no
/// pace, which reads as no capacity figure. <see cref="PointsPerWeekAsync"/> is virtual
/// so the module's tests can fix the pace.
/// </summary>
public class StandUpPace(Func<Contracts.Plans.Services.IPlanningVelocity?> velocity)
{
    /// <summary>A pace with no plan behind it, for a test double to override.</summary>
    protected StandUpPace() : this(() => null)
    {
    }

    /// <summary>Points a working week, or null when no pace is known. A cancelled read
    /// resolves nothing: its caller may be gone, and the scope with it.</summary>
    public virtual async Task<decimal?> PointsPerWeekAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return velocity() is { } plan
            ? await plan.GetStoryPointsPerWeekAsync(null, cancellationToken).ConfigureAwait(false)
            : null;
    }
}
