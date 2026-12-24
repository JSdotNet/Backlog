using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;

namespace Backlog.Modules.Work.Tasks.Mcp;

/// <summary>
/// The modules' DTOs as this project's payloads, in one place.
/// <para>
/// One file rather than a static method beside each tool, because the projection
/// is the thing most likely to be copied badly: two tools answer with an entry
/// and both have to answer with the same entry.
/// </para>
/// </summary>
internal static class Projections
{
    internal static EntryPayload Entry(TaskView entry, bool includeBody) => new(
        entry.Id,
        entry.Title,
        includeBody ? entry.Body : null,
        EnumMap.ToWire(entry.Type),
        EnumMap.ToWire(entry.Status),
        EnumMap.ToWire(entry.Priority),
        entry.Area,
        entry.Tags,
        entry.Order,
        entry.TotalSubItems,
        entry.CompletedSubItems,
        entry.DueOn,
        entry.StartedOn,
        entry.CompletedOn,
        entry.BlockedSince,
        entry.Effort,
        entry.RepoIds ?? [],
        entry.DependsOn ?? [],
        entry.ImportPlanId,
        entry.ImportItemId,
        entry.CreatedAt)
    {
        WaitingFor = entry.WaitingFor?.Who,
        FollowUpOn = entry.WaitingFor?.FollowUpOn
    };

    internal static DevbookReferencePayload DevbookReference(ResolvedDevbookReference reference) => new(
        reference.Reference,
        reference.Path,
        reference.Anchor,
        reference.State.ToWire(),
        reference.Title,
        reference.Status,
        reference.Folder)
    {
        Parts = reference.ScenarioParts.Count == 0 ? null : [.. reference.ScenarioParts.Select(ScenarioPart)],
        Scope = reference.IsBrainNote ? BrainNoteAddress.Scope : null
    };

    internal static ScenarioPartPayload ScenarioPart(ScenarioPartEvidence part) => new(
        part.Reference,
        part.PagePath,
        part.PageTitle,
        part.Stem,
        part.Anchor,
        part.Title,
        part.State.ToWire(),
        part.LastRun)
    {
        FailedStep = part.FailedStep
    };

    internal static AcceptancePayload? Acceptance(ScenarioAcceptance acceptance) =>
        acceptance.Total == 0 ? null : new AcceptancePayload(acceptance.Passing, acceptance.Total, acceptance.IsProved, acceptance.Summary);

    internal static RoadmapItemPayload RoadmapItem(RoadmapItemDto item) => new(
        item.Id,
        item.Title,
        item.Tag,
        item.Start,
        item.End,
        item.Priority.ToString(),
        item.RepositoryAliases,
        item.Lane,
        item.TaskId,
        item.DependsOn,
        item.Notes,
        item.Knowledge);

    internal static RoadmapMilestonePayload Milestone(RoadmapMilestoneDto milestone) => new(
        milestone.Id,
        milestone.Title,
        milestone.On,
        milestone.Kind.ToString(),
        milestone.RepositoryAliases,
        milestone.Lane,
        milestone.DependsOn,
        milestone.IsPlanWide);

    internal static RoadmapContradictionPayload Contradiction(PlanContradictionDto contradiction) =>
        new(contradiction.NodeId, contradiction.DependsOnId, contradiction.Reason);
}
