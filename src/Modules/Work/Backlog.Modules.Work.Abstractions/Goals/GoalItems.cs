using System.Globalization;

using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;

namespace Backlog.Modules.Work.Abstractions.Goals;

/// <summary>Where one item a goal counts stands: the first that applies of done, blocked,
/// doing and to do (<see cref="GoalItems"/>).</summary>
public enum GoalItemState
{
    ToDo,
    Doing,
    Blocked,
    Done
}

/// <summary>One item a goal counts: a task — an attached one or a plan's entry — or an
/// attached pull request no counted task links. Exactly one of <see cref="Task"/> and
/// <see cref="PullRequest"/> is set.</summary>
/// <param name="DoneOn">The day it was done, when it is: its task's completion day, or the
/// day its last pull request merged.</param>
public sealed record GoalItem(GoalsTaskDto? Task, PullRequestRefDto? PullRequest, GoalItemState State, DateOnly? DoneOn);

/// <summary>
/// Counts a goal's items, each once, from the current state of its work, and says where each
/// open item stands. A plan's entries are gathered by <see cref="GoalsTaskDto.PlanTags"/>.
/// <para>
/// Pure and published so every head counts alike, the desktop and the phone (local ADR 0097 §7).
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.goal.md#goal-progress and .devbook/domain/work/domain.md#delivered</remarks>
public static class GoalItems
{
    /// <summary>What a reading of <paramref name="goals"/> has to ask Tasks for: every
    /// attached task's id and every attached plan's tag, in any repository.</summary>
    public static GoalsTaskQuery TaskQuery(IEnumerable<GoalDto> goals)
    {
        ArgumentNullException.ThrowIfNull(goals);

        var items = goals.SelectMany(goal => goal.Attachments).Select(attachment => attachment.Item).ToList();
        return new GoalsTaskQuery(
            [.. items.Where(item => item.Kind == GoalAttachmentKind.Task && item.TaskId is not null).Select(item => item.TaskId!.Value).Distinct()],
            [.. items.Where(item => item.Kind == GoalAttachmentKind.Plan).Select(item => Bare(item.PlanTag)).Where(tag => tag.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)],
            [],
            AnyRepository: true);
    }

    /// <summary>The tasks <paramref name="goal"/> counts, among <paramref name="tasks"/>:
    /// its own and its plans' entries, less the entries another goal holds directly.</summary>
    public static IReadOnlyList<GoalsTaskDto> TasksOf(GoalDto goal, IReadOnlyList<GoalDto> all, IReadOnlyList<GoalsTaskDto> tasks)
    {
        ArgumentNullException.ThrowIfNull(goal);
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(tasks);

        var direct = TaskIdsOf(goal).ToHashSet();

        var plans = goal.Attachments
            .Select(attachment => attachment.Item)
            .Where(item => item.Kind == GoalAttachmentKind.Plan)
            .Select(item => Bare(item.PlanTag))
            .Where(tag => tag.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var heldElsewhere = all
            .Where(other => other.Id != goal.Id)
            .SelectMany(TaskIdsOf)
            .ToHashSet();

        return
        [
            .. tasks
                .Where(task => direct.Contains(task.Id)
                    || (!heldElsewhere.Contains(task.Id) && task.PlanTags.Any(tag => plans.Contains(Bare(tag)))))
                .DistinctBy(task => task.Id)
        ];
    }

    /// <summary>The pull requests a reading has to ask GitHub about for
    /// <paramref name="goal"/>: those its counted tasks link, and those attached.</summary>
    public static IReadOnlyList<PullRequestRefDto> PullRequestsOf(GoalDto goal, IReadOnlyList<GoalsTaskDto> countedTasks)
    {
        ArgumentNullException.ThrowIfNull(goal);
        ArgumentNullException.ThrowIfNull(countedTasks);

        return
        [
            .. countedTasks.SelectMany(task => task.PullRequests)
                .Concat(AttachedPullRequests(goal))
                .DistinctBy(KeyOf, StringComparer.OrdinalIgnoreCase)
        ];
    }

    /// <summary>Every pull request a reading of <paramref name="goals"/> has to ask about,
    /// each once: the ones each goal's counted tasks link, and the ones attached.</summary>
    public static IReadOnlyList<PullRequestRefDto> PullRequestsOf(IReadOnlyList<GoalDto> goals, IReadOnlyList<GoalsTaskDto> tasks)
    {
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(tasks);

        return
        [
            .. goals.SelectMany(goal => PullRequestsOf(goal, TasksOf(goal, goals, tasks)))
                .DistinctBy(KeyOf, StringComparer.OrdinalIgnoreCase)
        ];
    }

    /// <summary>
    /// Each item <paramref name="goal"/> counts, once, with where it stands: its counted
    /// tasks first, then the attached pull requests no counted task links. A task id no
    /// answer has is a task that is gone, and is not counted; a pull request with
    /// no answer reads as not merged.
    /// </summary>
    public static IReadOnlyList<GoalItem> Items(
        GoalDto goal,
        IReadOnlyList<GoalDto> all,
        IReadOnlyList<GoalsTaskDto> tasks,
        IReadOnlyList<LinkedPullRequestDto> pullRequests)
    {
        ArgumentNullException.ThrowIfNull(pullRequests);

        var answers = new Dictionary<string, LinkedPullRequestDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var answer in pullRequests) answers.TryAdd(Key(answer.Repository, answer.Number), answer);

        var counted = TasksOf(goal, all, tasks);
        var items = new List<GoalItem>();

        foreach (var task in counted)
        {
            var (state, doneOn) = StateOf(task, answers);
            items.Add(new GoalItem(task, null, state, doneOn));
        }

        var ridingAlong = counted.SelectMany(task => task.PullRequests).Select(KeyOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var pull in AttachedPullRequests(goal))
        {
            if (ridingAlong.Contains(KeyOf(pull))) continue;

            answers.TryGetValue(KeyOf(pull), out var answer);
            var (state, doneOn) = StateOf(answer);
            items.Add(new GoalItem(null, pull, state, doneOn));
        }

        return items;
    }

    /// <summary>The progress of a goal whose <see cref="Items"/> a reading resolved: its
    /// <c>done/total</c>, how the open ones stand, and how many were done from
    /// <paramref name="from"/> through <paramref name="through"/> when both are given.</summary>
    public static GoalProgressDto Count(IReadOnlyList<GoalItem> items, DateOnly? from = null, DateOnly? through = null)
    {
        ArgumentNullException.ThrowIfNull(items);

        return new GoalProgressDto(
            items.Count(item => item.State == GoalItemState.Done),
            items.Count,
            items.Count(item => item.State == GoalItemState.Doing),
            items.Count(item => item.State == GoalItemState.Blocked),
            items.Count(item => item.State == GoalItemState.ToDo),
            from is { } first && through is { } last
                ? items.Count(item => item.DoneOn is { } on && on >= first && on <= last)
                : 0);
    }

    /// <summary>The key a pull request is told apart by: its repository and number, the
    /// number without a leading <c>#</c>. Compare without regard to case.</summary>
    public static string KeyOf(PullRequestRefDto pull)
    {
        ArgumentNullException.ThrowIfNull(pull);
        return Key(pull.Repository, pull.Number);
    }

    /// <summary>The key a pull request is told apart by, from its two parts.</summary>
    public static string Key(string repository, string number)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(number);
        return $"{repository.Trim()}#{number.Trim().TrimStart('#')}";
    }

    /// <summary>A plan tag without its <c>+</c> sigil, trimmed.</summary>
    public static string Bare(string? tag)
    {
        var trimmed = tag?.Trim() ?? string.Empty;
        return trimmed.StartsWith('+') ? trimmed[1..].Trim() : trimmed;
    }

    private static IEnumerable<Guid> TaskIdsOf(GoalDto goal) =>
        goal.Attachments
            .Select(attachment => attachment.Item)
            .Where(item => item.Kind == GoalAttachmentKind.Task && item.TaskId is not null)
            .Select(item => item.TaskId!.Value);

    /// <summary>The pull request attachments in the words Tasks and GitHub use for one.</summary>
    private static IEnumerable<PullRequestRefDto> AttachedPullRequests(GoalDto goal) =>
        goal.Attachments
            .Select(attachment => attachment.Item)
            .Where(item => item.Kind == GoalAttachmentKind.PullRequest && item.Repository is not null && item.Number is not null)
            .Select(item => new PullRequestRefDto(item.Repository!.Trim(), item.Number!.Value.ToString(CultureInfo.InvariantCulture)));

    private static (GoalItemState, DateOnly?) StateOf(GoalsTaskDto task, Dictionary<string, LinkedPullRequestDto> answers)
    {
        var linked = task.PullRequests
            .Select(pull => answers.TryGetValue(KeyOf(pull), out var answer) ? answer : null)
            .ToList();

        if (task.Status == GoalsTaskStatus.Done) return (GoalItemState.Done, task.CompletedOn);

        if (linked.Count > 0 && linked.All(answer => answer?.State == LinkedPullRequestState.Merged))
        {
            return (GoalItemState.Done, linked.Max(answer => answer!.MergedOn));
        }

        if (task.IsBlocked) return (GoalItemState.Blocked, null);
        return task.Status == GoalsTaskStatus.InProgress ? (GoalItemState.Doing, null) : (GoalItemState.ToDo, null);
    }

    private static (GoalItemState, DateOnly?) StateOf(LinkedPullRequestDto? answer) =>
        answer?.State switch
        {
            LinkedPullRequestState.Merged => (GoalItemState.Done, answer.MergedOn),
            LinkedPullRequestState.Open or LinkedPullRequestState.Draft => (GoalItemState.Doing, null),
            _ => (GoalItemState.ToDo, null),
        };
}
