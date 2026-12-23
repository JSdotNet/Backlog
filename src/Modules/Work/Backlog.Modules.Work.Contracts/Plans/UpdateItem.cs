using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>UpdateItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>UpdateItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class UpdateItem
{
    /// <summary>
    /// Writes an edited item back: title, window, priority, repositories, lane, link, notes, tag
    /// and Knowledge Refs, all of them, every time, because a partial update cannot tell "leave
    /// this alone" from "clear this". Dependencies keep their own commands. Refused for an unknown
    /// item, a blank title or dates that make no window.
    /// </summary>
    /// <param name="Tag">The tag, or null or blank to derive one from the title.</param>
    [ValidatableType]
    public sealed record Command(
        Guid ItemId,
        string Title,
        DateOnly Start,
        [Rule<PlannedItemDoesNotEndBeforeItStarts>] DateOnly End,
        PlanningPriority Priority,
        IReadOnlyList<string>? RepositoryAliases = null,
        string? Lane = null,
        Guid? TaskId = null,
        string? Notes = null,
        string? Tag = null,
        IReadOnlyList<string>? KnowledgeRefs = null) : IRoadmapItemSpec;

    /// <summary>The item as it stands once edited.</summary>
    public sealed record Response(RoadmapItemDto Item);
}
