namespace Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

/// <summary>
/// What bringing in a plan produced: one count per outcome for the task half, <see cref="Roadmap"/> for the plan half.
/// A replacement is a create to storage, told apart by <c>import_item_id</c>, so an unchanged re-import
/// does not read as every prompt created and removed.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/features.task.md#re-importing-an-updated-plan (local ADR 0013)</remarks>
/// <param name="Created">Entries newly written to the backlog.</param>
/// <param name="Replaced">Prompts already held, rewritten from this version.</param>
/// <param name="Updated">Prompts already under way, brought up to date.</param>
/// <param name="Skipped">Finished prompts the plan mentions, left alone.</param>
/// <param name="Removed">Unstarted prompts this version drops.</param>
/// <param name="Roadmap">The roadmap half, or null when nothing in the run crossed to it.</param>
/// <param name="UnresolvedTaskDependencies">Task-level <c>after:</c> values that named a <c>plan</c> entry, dropped.</param>
/// <param name="ArchivedRepositories">The <c>owner/name</c> ids of the archived repositories the run filed
/// entries under, or null when none; they stay archived (local ADR 0029).</param>
public sealed record ImportPlanResultDto(
    int Created,
    int Replaced,
    int Updated,
    int Skipped,
    int Removed,
    IReadOnlyList<TaskItemDto> Entries,
    RoadmapIntakeResultDto? Roadmap = null,
    IReadOnlyList<ImportUnresolvedDependencyDto>? UnresolvedTaskDependencies = null,
    IReadOnlyList<string>? ArchivedRepositories = null);
