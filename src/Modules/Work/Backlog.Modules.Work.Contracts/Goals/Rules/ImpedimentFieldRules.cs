using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Contracts.Goals.Rules;

/// <summary>
/// The impediment rules that judge one field and need no impediment (local ADR 0079), published for
/// the reason <see cref="GoalFieldRules"/> is: the aggregate enforces them, and the commands ask
/// them before an impediment is loaded.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.impediment.invariants.md#impediment</remarks>
public static class ImpedimentFieldRules
{
    /// <summary>An impediment's title is not blank.</summary>
    public static readonly Guard<string?> HasATitle = Rule.Guard<string?>(
        "work.impediment.has-a-title",
        title => !string.IsNullOrWhiteSpace(title),
        "An impediment needs a title.");

    /// <summary>A held-back task carries a task id, a held-back pull request a repository and a
    /// positive number, and a held-back plan a non-blank plan tag without its sigil: a bare pull
    /// request number names a different pull request in every repository.</summary>
    public static readonly Guard<(HeldBackKind Kind, Guid? TaskId, string? Repository, int? Number, string? PlanTag)> NamesItsWholeIdentity =
        Rule.Guard<(HeldBackKind Kind, Guid? TaskId, string? Repository, int? Number, string? PlanTag)>(
            "work.impediment.held-back-item-names-its-identity",
            item => item.Kind switch
            {
                HeldBackKind.Task => item.TaskId is { } id && id != Guid.Empty,
                HeldBackKind.PullRequest => !string.IsNullOrEmpty(item.Repository) && item.Number is > 0,
                HeldBackKind.Plan => !string.IsNullOrEmpty(item.PlanTag),
                _ => false,
            },
            "Name a held-back task by its id, a pull request by its repository and number, and a plan by its tag.");
}
