using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Goals.DomainModels.Rules;
using Backlog.SharedKernel.Domain;
using JSdotNet.Domain.Entities;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Goals.DomainModels;

/// <summary>
/// Something a person is working towards, with an optional date it should be reached by
/// (<c>.devbook/domain/work/domain.goal.md#goal</c>, local ADR 0035 §2). Without one it is
/// due at the end of next, read afresh on every reading and never stored
/// (<see cref="GoalForecasting.DueOn"/>). The consistency
/// boundary for its own attachments: one item is attached once, and the counting rules
/// see the whole set.
/// <para>
/// Its rules are <c>.devbook/domain/work/domain.goal.invariants.md#goal</c>, each a named rule in
/// <see cref="GoalRules"/> proved by a <c>[ProofFact]</c> in <c>Backlog.Modules.Work.UnitTests.Goals</c>
/// (local ADR 0079). The rule across goals — an item
/// belongs to at most one — is <see cref="Services.GoalAssignment"/>'s, which is why
/// <see cref="Attach"/> is internal: nothing else may attach without asking the others.
/// </para>
/// <para>
/// How far it has come and whether it lands in time are not stored; they are read from
/// the attached work on every reading (<see cref="Services.GoalCounting"/>).
/// </para>
/// </summary>
public sealed class Goal : AggregateRoot<Guid>
{
    private readonly List<GoalAttachment> _attachments;

    private Goal(Guid id, string title, string? outcome, DateOnly? dueDate, List<GoalAttachment> attachments, DateTimeOffset? createdAt, long? rank = null)
        : base(id)
    {
        Title = title;
        Outcome = outcome;
        DueDate = dueDate;
        _attachments = attachments;
        CreatedAt = createdAt;
        Rank = rank;
    }

    public string Title { get; private set; }

    /// <summary>One line saying what is true once the goal is reached, or null.</summary>
    public string? Outcome { get; private set; }

    /// <summary>The day the goal should be reached by, or null for none.</summary>
    public DateOnly? DueDate { get; private set; }

    /// <summary>The plans, tasks and pull requests whose work reaches the goal, in the
    /// order they were attached.</summary>
    public IReadOnlyList<GoalAttachment> Attachments => _attachments;

    /// <summary>When the goal was set, on the desktop that set it; it orders the goals
    /// alike on every device. Null for a goal restored without one.</summary>
    public DateTimeOffset? CreatedAt { get; }

    /// <summary>Where the person placed the goal in their order, or null for a goal never
    /// placed by hand — listed by when it was set. Set only by
    /// <see cref="Services.GoalOrdering"/>, which sees the other goals.</summary>
    public long? Rank { get; private set; }

    /// <summary>The goal's place in the person's order (<see cref="GoalOrder.Key"/>).</summary>
    public long OrderKey => GoalOrder.Key(Rank, CreatedAt);

    /// <summary>A new goal holding nothing, with or without a due date. Refused without a
    /// title (<c>work.goal.has-a-title</c>), or with an outcome that is not one line
    /// (<c>work.goal.outcome-is-one-line</c>).</summary>
    public static Result<Goal> Create(
        Guid id,
        string? title,
        string? outcome,
        DateOnly? dueDate,
        DateTimeOffset? createdAt = null)
    {
        var cleanTitle = CleanTitle(title);
        return cleanTitle switch
        {
            Ok<string>(var goalTitle) => WithOutcome(goalTitle),
            Error error => error,
            Failure failure => failure,
        };

        Result<Goal> WithOutcome(string goalTitle)
        {
            var cleanOutcome = CleanOutcome(outcome);
            return cleanOutcome switch
            {
                Ok<string?>(var goalOutcome) => new Goal(id, goalTitle, goalOutcome, dueDate, [], createdAt),
                Error error => error,
                Failure failure => failure,
            };
        }
    }

    /// <summary>Rehydration from storage. Trusted, as every stored aggregate is: the rules
    /// held when it was written. A repeated attachment is kept once.</summary>
    public static Goal Restore(
        Guid id,
        string title,
        string? outcome,
        DateOnly? dueDate,
        IEnumerable<GoalAttachment> attachments,
        DateTimeOffset? createdAt = null,
        long? rank = null) =>
        new(id, title, string.IsNullOrWhiteSpace(outcome) ? null : outcome, dueDate, [.. attachments.Distinct()], createdAt, rank);

    public Result Rename(string? title)
    {
        var cleaned = CleanTitle(title);
        return cleaned switch
        {
            Ok<string>(var clean) => Renamed(clean),
            Error error => Result.Failure(error),
            Failure failure => failure,
        };

        Result Renamed(string clean)
        {
            Title = clean;
            return Result.Success();
        }
    }

    /// <summary>Sets the outcome line, or clears it with null or blank text.</summary>
    public Result ChangeOutcome(string? outcome)
    {
        var cleaned = CleanOutcome(outcome);
        return cleaned switch
        {
            Ok<string?>(var clean) => Changed(clean),
            Error error => Result.Failure(error),
            Failure failure => failure,
        };

        Result Changed(string? clean)
        {
            Outcome = clean;
            return Result.Success();
        }
    }

    /// <summary>Sets the due date, or clears it with null.</summary>
    public Result ChangeDueDate(DateOnly? dueDate)
    {
        DueDate = dueDate;
        return Result.Success();
    }

    /// <summary>Whether the goal holds <paramref name="item"/>, by kind and identity.</summary>
    public bool Holds(GoalAttachment item) => _attachments.Contains(item);

    /// <summary>Attaches <paramref name="item"/>; attaching what the goal holds already
    /// changes nothing, and keeps the day it was first attached
    /// (<see cref="GoalRules.ItemAttachedOnce"/>). Whether another goal holds it is
    /// <see cref="Services.GoalAssignment"/>'s to check.</summary>
    internal void Attach(GoalAttachment item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (GoalRules.ItemAttachedOnce.Check((this, item))) _attachments.Add(item);
    }

    /// <summary>Places the goal at <paramref name="rank"/> in the person's order. Whether
    /// that is between the goals the person meant is <see cref="Services.GoalOrdering"/>'s.</summary>
    internal void PlaceAt(long rank) => Rank = rank;

    /// <summary>Detaches <paramref name="item"/>; nothing on the item changes. One the goal
    /// does not hold changes nothing and is answered as the rule's error
    /// (<see cref="GoalRules.DetachOfNothingChangesNothing"/>,
    /// <c>work.goal.detach-of-nothing-changes-nothing</c>), so a caller writes nothing.</summary>
    public Result Detach(GoalAttachment item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var held = GoalRules.DetachOfNothingChangesNothing.Enforce(Holds(item));
        if (held is Error nothing) return nothing;
        if (held is Failure failure) return failure;

        _attachments.Remove(item);
        return Result.Success();
    }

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
public sealed class GoalAttachment : IEquatable<GoalAttachment>, IValueObject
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
