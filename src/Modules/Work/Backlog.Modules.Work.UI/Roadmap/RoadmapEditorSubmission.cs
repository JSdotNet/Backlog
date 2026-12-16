using Backlog.Modules.Work.Abstractions.Plans;

namespace Backlog.Modules.Work.UI.Roadmap;

/// <summary>
/// What the editor hands back on save: every field, touched or not. A null
/// <paramref name="ItemId"/> plans something new; a value edits that item.
/// </summary>
/// <param name="Start">First day, inclusive.</param>
/// <param name="End">Last day, inclusive.</param>
/// <param name="Tag">The item's tag; blank means "derive it from the title"
/// (<c>.devbook/domain/work/domain.plan.md#roadmap-tag</c>).</param>
/// <param name="KnowledgeRefs">The devbook chapters this item points at, as opaque
/// reference strings.</param>
public sealed record RoadmapEditorSubmission(
    Guid? ItemId,
    string Title,
    DateOnly Start,
    DateOnly End,
    PlanningPriority Priority,
    IReadOnlyList<string> RepositoryAliases,
    string? Lane,
    Guid? TaskId,
    string? Notes,
    string? Tag = null,
    IReadOnlyList<string>? KnowledgeRefs = null);

/// <summary>
/// One dependency added or taken away, answered at once rather than on save, so a refused
/// edge — one that would close a cycle — is heard while its tick is still in view.
/// </summary>
/// <param name="NodeId">The thing that waits.</param>
/// <param name="DependsOnId">The thing it waits for.</param>
/// <param name="Added">True to record the dependency, false to take it away.</param>
public sealed record RoadmapDependencyChange(Guid NodeId, Guid DependsOnId, bool Added);

/// <summary>
/// What the milestone editor hands back on save: a null <paramref name="MilestoneId"/>
/// adds a date, a value edits one.
/// </summary>
/// <param name="IsPlanWide">Whether the whole plan is read against this date, and so
/// whether a line is drawn through every band at it.</param>
public sealed record RoadmapMilestoneSubmission(
    Guid? MilestoneId,
    string Title,
    DateOnly On,
    MilestoneKind Kind,
    IReadOnlyList<string> RepositoryAliases,
    bool IsPlanWide);
