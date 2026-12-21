using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Work.Goals.Mcp;

/// <summary>
/// The tokens and the selector wording the goal and impediment tools share: how a length, a kind
/// and a state read on the wire, and the descriptions of the arguments that name one item. Kept
/// once so every use case's tool reads and writes them alike.
/// </summary>
internal static class GoalWire
{
    /// <summary>A goal tool's plan selector.</summary>
    public const string GoalPlanTagDescription =
        "Selector. A plan's tag, with or without its + sigil, e.g. +goals. Attaches every entry filed under it.";

    /// <summary>An impediment tool's plan selector.</summary>
    public const string ImpedimentPlanTagDescription = "Selector. A plan's tag, with or without its + sigil, e.g. +bank-integration.";

    public const string TaskIdDescription = "Selector. A backlog entry's id, as a GUID.";

    /// <summary>A goal tool's repository selector.</summary>
    public const string GoalRepositoryDescription =
        "Selector, with number. A pull request's repository in owner/name form, e.g. JSdotNet/Backlog.";

    /// <summary>An impediment tool's repository selector.</summary>
    public const string ImpedimentRepositoryDescription =
        "Selector, with number. A pull request's repository in owner/name form, e.g. acme/invoicing.";

    public const string NumberDescription = "Selector, with repository. The pull request's number.";

    public const string SessionIdDescription = "Your Claude session id, so this write joins your session's change set. Optional.";

    /// <summary>The length tokens a call names, as the setting stores them
    /// (<c>.devbook/domain/work/context.md#iteration-length</c>).</summary>
    public static readonly IReadOnlyDictionary<string, IterationLength> Lengths =
        new Dictionary<string, IterationLength>(StringComparer.OrdinalIgnoreCase)
        {
            ["day"] = IterationLength.Day,
            ["week"] = IterationLength.Week,
            ["two-weeks"] = IterationLength.TwoWeeks,
            ["month"] = IterationLength.Month,
        };

    /// <summary>The state tokens a call names, as the wire carries them.</summary>
    public static readonly IReadOnlyDictionary<string, ImpedimentState> States =
        new Dictionary<string, ImpedimentState>(StringComparer.OrdinalIgnoreCase)
        {
            ["new"] = ImpedimentState.New,
            ["reported"] = ImpedimentState.Reported,
            ["escalated"] = ImpedimentState.Escalated,
            ["being-handled"] = ImpedimentState.BeingHandled,
            ["resolved"] = ImpedimentState.Resolved,
        };

    public static string ToWire(IterationLength length) => length switch
    {
        IterationLength.Day => "day",
        IterationLength.Week => "week",
        IterationLength.TwoWeeks => "two-weeks",
        _ => "month",
    };

    public static string ToWire(GoalAttachmentKind kind) => kind switch
    {
        GoalAttachmentKind.Plan => "plan",
        GoalAttachmentKind.Task => "task",
        _ => "pull-request",
    };

    public static string ToWire(ImpedimentState state) => state switch
    {
        ImpedimentState.New => "new",
        ImpedimentState.Reported => "reported",
        ImpedimentState.Escalated => "escalated",
        ImpedimentState.BeingHandled => "being-handled",
        _ => "resolved",
    };

    /// <summary>The one goal item the selectors name (<see cref="ItemSelector"/>): an attach
    /// refuses a repository the registry does not know, a detach (<paramref name="registeredOnly"/>
    /// false) passes it on as given.</summary>
    public static GoalItemDto GoalItem(IRepositoryDirectory repositories, string? planTag, Guid? taskId, string? repository, int? number, bool registeredOnly) =>
        ItemSelector.One(
            repositories,
            planTag,
            taskId,
            repository,
            number,
            registeredOnly,
            GoalItemDto.ForPlan,
            GoalItemDto.ForTask,
            GoalItemDto.ForPullRequest);

    /// <summary>The one held-back item the selectors name, as <see cref="GoalItem"/>: a link refuses
    /// a repository the registry does not know, an unlink passes it on as given.</summary>
    public static HeldBackItemDto HeldBackItem(IRepositoryDirectory repositories, string? planTag, Guid? taskId, string? repository, int? number, bool registeredOnly) =>
        ItemSelector.One(
            repositories,
            planTag,
            taskId,
            repository,
            number,
            registeredOnly,
            HeldBackItemDto.ForPlan,
            HeldBackItemDto.ForTask,
            HeldBackItemDto.ForPullRequest);
}
