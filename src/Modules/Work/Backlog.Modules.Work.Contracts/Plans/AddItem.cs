using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>AddItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>AddItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddItem
{
    /// <summary>
    /// Puts a piece of planned work on the plan. A backlog entry is not required, and that is the
    /// point of the plan: most planning happens before anything has been refined into an entry.
    /// Refused when it has no title or when the dates do not make a window.
    /// </summary>
    /// <param name="Start">First day, inclusive.</param>
    /// <param name="End">Last day, inclusive.</param>
    /// <param name="Tag">The tag, or null or blank to derive one from the title.</param>
    [ValidatableType]
    public sealed record Command(
        string Title,
        DateOnly Start,
        [Rule<PlannedItemDoesNotEndBeforeItStarts>] DateOnly End,
        PlanningPriority Priority = PlanningPriority.Medium,
        IReadOnlyList<string>? RepositoryAliases = null,
        string? Lane = null,
        Guid? TaskId = null,
        string? Notes = null,
        string? Tag = null,
        IReadOnlyList<string>? KnowledgeRefs = null) : IRoadmapItemSpec;

    /// <summary>The item as it was added.</summary>
    public sealed record Response(RoadmapItemDto Item);
}
