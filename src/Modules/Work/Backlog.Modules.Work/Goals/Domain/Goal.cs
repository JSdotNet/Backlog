using System.Collections.Immutable;

using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Domain.Rules;
using JSdotNet.Domain.Entities;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Goals.Domain;

/// <summary>
/// Something a person is working towards, with an optional date it should be reached by; the
/// consistency boundary for its own attachments. Immutable: every behaviour returns the next
/// version of the goal and leaves this one as it was, and the use case swaps the reference and
/// saves the new version with the <see cref="ImmutableAggregateRoot{TSelf, TId}.Version"/> it
/// loaded. <see cref="Attach"/> and <see cref="PlaceAt"/> are internal because an item belongs to
/// at most one goal, which <see cref="Services.GoalAssignment"/> decides, and a place in the order
/// is counted among the other goals, which <see cref="Services.GoalOrdering"/> sees.
/// How far it has come is never stored (<see cref="Services.GoalSummaries"/>). Every behaviour that
/// changes it, and <see cref="Create"/>, raises <see cref="GoalChanged"/>, once per version however
/// many behaviours built it; <see cref="Restore"/> raises none.
/// </summary>
/// <remarks>Equal by <see cref="Id"/> alone: two versions of one goal are the same goal, so a reader
/// that must tell them apart compares <see cref="ImmutableAggregateRoot{TSelf, TId}.Version"/>.
/// Term: .devbook/domain/work/domain.goal.md#goal
/// Rule: .devbook/domain/work/domain.goal.invariants.md#goal
/// Decision: local ADR 0079 §10</remarks>
public sealed record Goal : ImmutableAggregateRoot<Goal, GoalId>
{
    private Goal(
        GoalId id,
        string title,
        string? outcome,
        DateOnly? dueDate,
        ImmutableArray<GoalAttachment> attachments,
        DateTimeOffset? createdAt,
        long? rank,
        uint version)
    {
        Id = id;
        Title = title;
        Outcome = outcome;
        DueDate = dueDate;
        Attachments = attachments;
        CreatedAt = createdAt;
        Rank = rank;
        Version = version;
    }

    public override GoalId Id { get; }

    public string Title { get; private init; }

    /// <summary>One line saying what is true once the goal is reached, or null.</summary>
    public string? Outcome { get; private init; }

    /// <summary>The day the goal should be reached by, or null for none; the forecast then reads
    /// the end of next (<see cref="GoalForecasting.DueOn"/>).</summary>
    public DateOnly? DueDate { get; private init; }

    /// <summary>The plans, tasks and pull requests whose work reaches the goal, in the
    /// order they were attached.</summary>
    public ImmutableArray<GoalAttachment> Attachments { get; private init; }

    /// <summary>When the goal was set, on the desktop that set it; it orders the goals
    /// alike on every device. Null for a goal restored without one.</summary>
    public DateTimeOffset? CreatedAt { get; }

    /// <summary>Where the person placed the goal in their order, or null for a goal never
    /// placed by hand — listed by when it was set. Set only by
    /// <see cref="Services.GoalOrdering"/>, which sees the other goals.</summary>
    public long? Rank { get; private init; }

    /// <summary>The goal's place in the person's order (<see cref="GoalOrder.Key"/>).</summary>
    public long OrderKey => GoalOrder.Key(Rank, CreatedAt);

    /// <summary>A new goal holding nothing, with or without a due date, at version 0. Refused
    /// without a title (<c>work.goal.has-a-title</c>), or with an outcome that is not one line
    /// (<c>work.goal.outcome-is-one-line</c>).</summary>
    public static Result<Goal> Create(
        GoalId id,
        string? title,
        string? outcome,
        DateOnly? dueDate,
        DateTimeOffset? createdAt = null)
    {
        var cleanTitle = CleanTitle(title);
        return cleanTitle switch
        {
            Ok<string>(var goalTitle) => WithOutcome(goalTitle),
            Failure failure => failure,
        };

        Result<Goal> WithOutcome(string goalTitle)
        {
            var cleanOutcome = CleanOutcome(outcome);
            return cleanOutcome switch
            {
                Ok<string?>(var goalOutcome) => new Goal(id, goalTitle, goalOutcome, dueDate, [], createdAt, rank: null, version: 0).Changed(),
                Failure failure => failure,
            };
        }
    }

    /// <summary>Rehydration from storage, at the <paramref name="version"/> the store holds it at.
    /// Trusted, as every stored aggregate is: the rules held when it was written. A repeated
    /// attachment is kept once.</summary>
    public static Goal Restore(
        GoalId id,
        string title,
        string? outcome,
        DateOnly? dueDate,
        IEnumerable<GoalAttachment> attachments,
        DateTimeOffset? createdAt = null,
        long? rank = null,
        uint version = 0)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return new(id, title, string.IsNullOrWhiteSpace(outcome) ? null : outcome, dueDate, [.. attachments.Distinct()], createdAt, rank, version);
    }

    /// <summary>The goal under a new title. Refused for a blank one (<c>work.goal.has-a-title</c>).</summary>
    public Result<Goal> Rename(string? title) =>
        CleanTitle(title) switch
        {
            Ok<string>(var clean) => (this with { Title = clean }).Changed(),
            Failure failure => failure,
        };

    /// <summary>The goal with its outcome line set, or cleared with null or blank text. Refused for
    /// an outcome that is not one line (<c>work.goal.outcome-is-one-line</c>).</summary>
    public Result<Goal> ChangeOutcome(string? outcome) =>
        CleanOutcome(outcome) switch
        {
            Ok<string?>(var clean) => (this with { Outcome = clean }).Changed(),
            Failure failure => failure,
        };

    /// <summary>The goal with its due date set, or cleared with null.</summary>
    public Result<Goal> ChangeDueDate(DateOnly? dueDate) => (this with { DueDate = dueDate }).Changed();

    /// <summary>The goal with its title, outcome and due date all replaced as <paramref name="edit"/>
    /// says, as one change. Checked whole before anything is copied, so a refused outcome never
    /// yields a renamed goal.</summary>
    public Result<Goal> Edit(IEditGoalSpec edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        if (CleanTitle(edit.Title) is not Ok<string>(var cleanTitle)) return GoalsErrors.GoalWithoutTitle();

        return CleanOutcome(edit.Outcome) switch
        {
            Ok<string?>(var cleanOutcome) => (this with { Title = cleanTitle, Outcome = cleanOutcome, DueDate = edit.DueDate }).Changed(),
            Failure failure => failure,
        };
    }

    /// <summary>Whether the goal holds <paramref name="item"/>, by kind and identity.</summary>
    public bool Holds(GoalAttachment item) => Attachments.Contains(item);

    /// <summary>The goal with <paramref name="item"/> attached; attaching what the goal holds
    /// already adds nothing, and keeps the day it was first attached
    /// (<see cref="GoalRules.ItemAttachedOnce"/>). Whether another goal holds it is
    /// <see cref="Services.GoalAssignment"/>'s to check.</summary>
    internal Result<Goal> Attach(GoalAttachment item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var attached = GoalRules.ItemAttachedOnce.Check((this, item)) ? this with { Attachments = Attachments.Add(item) } : this;
        return attached.Changed();
    }

    /// <summary>The goal at <paramref name="rank"/> in the person's order. Whether that is between
    /// the goals the person meant is <see cref="Services.GoalOrdering"/>'s.</summary>
    internal Result<Goal> PlaceAt(long rank) => (this with { Rank = rank }).Changed();

    /// <summary>The goal as it is deleted. The store's tombstone is the deletion; this raises
    /// <see cref="GoalChanged"/> for it, so its listeners hear a deletion as they hear a save.
    /// Never refused.</summary>
    public Result<Goal> Delete() => Changed();

    /// <summary>The goal with <paramref name="item"/> detached; nothing on the item changes. One the
    /// goal does not hold is answered as the rule's error
    /// (<see cref="GoalRules.DetachOfNothingChangesNothing"/>,
    /// <c>work.goal.detach-of-nothing-changes-nothing</c>), so a caller writes nothing.</summary>
    public Result<Goal> Detach(GoalAttachment item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var held = GoalRules.DetachOfNothingChangesNothing.Enforce(Holds(item));
        if (held is Failure failure) return failure;

        return (this with { Attachments = Attachments.Remove(item) }).Changed();
    }

    /// <summary>Whether <paramref name="other"/> is the same goal: by <see cref="Id"/>, whatever
    /// either version holds.</summary>
    public bool Equals(Goal? other) => base.Equals(other);

    public override int GetHashCode() => base.GetHashCode();

    // One GoalChanged per version, however many behaviours built it: a version made from one
    // that raised it already carries that event.
    private Goal Changed() =>
        PendingEvents.OfType<GoalChanged>().Any() ? this : Raise(new GoalChanged(Id.Value));

    private static Result<string> CleanTitle(string? title) =>
        GoalRules.HasATitle.Check(title) ? title!.Trim() : GoalsErrors.GoalWithoutTitle();

    private static Result<string?> CleanOutcome(string? outcome)
    {
        if (string.IsNullOrWhiteSpace(outcome)) return Result.Success<string?>(null);

        var trimmed = outcome.Trim();
        return GoalRules.OutcomeIsOneLine.Check(trimmed)
            ? Result.Success<string?>(trimmed)
            : Result.Failure<string?>(GoalsErrors.OutcomeNotOneLine());
    }
}

/// <summary>
/// One piece of work attached to a goal, of one of three kinds
/// (<c>.devbook/domain/work/domain.goal.md#goal-attachment</c>): a plan by its tag without
/// the <c>+</c> sigil, a task by its id, or a pull request by its repository and number.
/// <para>
/// Equality is by kind and identity alone — a plan tag and a repository without regard to
/// case — so the same item attached on two days is one attachment. It also keeps the day
/// it was made, which equality ignores.
/// </para>
/// </summary>
public sealed class GoalAttachment : IEquatable<GoalAttachment>
{
    private GoalAttachment(GoalAttachmentKind kind, string? plan, Guid? task, string? repository, int? number, DateOnly attachedOn)
    {
        Kind = kind;
        Plan = plan;
        TaskId = task;
        Repository = repository;
        Number = number;
        AttachedOn = attachedOn;
    }

    public GoalAttachmentKind Kind { get; }

    /// <summary>The plan's tag without its sigil, for a <see cref="GoalAttachmentKind.Plan"/>.</summary>
    public string? Plan { get; }

    /// <summary>The task's id, for a <see cref="GoalAttachmentKind.Task"/>.</summary>
    public Guid? TaskId { get; }

    /// <summary>The pull request's repository, as <c>owner/name</c>, for a
    /// <see cref="GoalAttachmentKind.PullRequest"/>.</summary>
    public string? Repository { get; }

    /// <summary>The pull request's number, for a <see cref="GoalAttachmentKind.PullRequest"/>.</summary>
    public int? Number { get; }

    public DateOnly AttachedOn { get; }

    /// <summary>A pull request attachment carries a repository and a positive number: a bare
    /// number names a different pull request in every repository.</summary>
    public static readonly Guard<(string Repository, int? Number)> PullRequestNamesItsRepository =
        Rule.Guard<(string Repository, int? Number)>(
            "work.goal.pull-request-names-its-repository",
            pull => pull.Repository.Length > 0 && pull.Number is > 0,
            "A pull request is named by its repository and a number above zero.");

    /// <summary>A plan by its tag; refused without one (<c>work.plan_tag_required</c>).</summary>
    public static Result<GoalAttachment> ForPlan(string? planTag, DateOnly attachedOn)
    {
        var bare = PlanTags.Bare(planTag);
        return bare.Length == 0
            ? GoalsErrors.PlanTagRequired()
            : new GoalAttachment(GoalAttachmentKind.Plan, bare, null, null, null, attachedOn);
    }

    /// <summary>A task by its id; refused for the empty id (<c>work.task_required</c>).</summary>
    public static Result<GoalAttachment> ForTask(Guid taskId, DateOnly attachedOn) =>
        taskId == Guid.Empty
            ? GoalsErrors.TaskRequired()
            : new GoalAttachment(GoalAttachmentKind.Task, null, taskId, null, null, attachedOn);

    /// <summary>A pull request by its repository and a number above zero; refused
    /// otherwise (<c>work.goal.pull-request-names-its-repository</c>) — a bare number names a
    /// different pull request in every repository.</summary>
    public static Result<GoalAttachment> ForPullRequest(string? repository, int? number, DateOnly attachedOn)
    {
        var trimmed = repository?.Trim() ?? string.Empty;
        return PullRequestNamesItsRepository.Check((trimmed, number))
            ? new GoalAttachment(GoalAttachmentKind.PullRequest, null, null, trimmed, number, attachedOn)
            : GoalsErrors.PullRequestWithoutRepository();
    }

    /// <summary>The attachment of the kind <paramref name="kind"/> names, from whichever
    /// fields that kind reads.</summary>
    public static Result<GoalAttachment> Of(
        GoalAttachmentKind kind,
        string? planTag,
        Guid? taskId,
        string? repository,
        int? number,
        DateOnly attachedOn) =>
        kind switch
        {
            GoalAttachmentKind.Plan => ForPlan(planTag, attachedOn),
            GoalAttachmentKind.Task => ForTask(taskId ?? Guid.Empty, attachedOn),
            GoalAttachmentKind.PullRequest => ForPullRequest(repository, number, attachedOn),
            _ => GoalsErrors.AttachmentKindNotAllowed(kind),
        };

    public bool Equals(GoalAttachment? other) =>
        other is not null
        && Kind == other.Kind
        && TaskId == other.TaskId
        && Number == other.Number
        && string.Equals(Plan, other.Plan, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Repository, other.Repository, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as GoalAttachment);

    public override int GetHashCode() =>
        HashCode.Combine(
            Kind,
            TaskId,
            Number,
            Plan is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Plan),
            Repository is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Repository));

    public override string ToString() => Kind switch
    {
        GoalAttachmentKind.Plan => $"+{Plan}",
        GoalAttachmentKind.Task => $"task {TaskId:D}",
        _ => $"{Repository}#{Number}",
    };
}
