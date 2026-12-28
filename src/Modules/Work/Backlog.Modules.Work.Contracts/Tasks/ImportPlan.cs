using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>ImportPlan</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>ImportPlanHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ImportPlan
{
    /// <summary>What an import does with the plan's stored steps nobody has started: draft or ready, and not ticked off.</summary>
    /// <remarks>Decision: local ADR 0096 §2</remarks>
    public enum UnstartedSteps
    {
        /// <summary>Tombstone them all and write this version's entries anew.</summary>
        Replace,

        /// <summary>Update each one this version lists under its own id and archive the rest. Matching
        /// needs both ids, so an entry with no <c>id:</c> or no <c>+</c> plan tag refuses the document, as
        /// does a step held only by an entry no import brought in or one filed under another plan id.</summary>
        UpdateInPlace
    }

    /// <summary>Brings in a plan as backlog entries in one step, the way a multi-entry paste does,
    /// adding only same-document <c>after:</c> resolution and replacing the plan's previous version.</summary>
    /// <remarks>Decision: local ADR 0096. Rule: .devbook/domain/work/features.task.md#re-importing-an-updated-plan</remarks>
    /// <param name="RawText">The plan's raw text, pasted or read from an uploaded file.</param>
    /// <param name="DefaultRepo">The Import dialog's optional "Target repository", applied as
    /// <c>repo:</c> only to an entry whose own text names none; null for none.</param>
    /// <param name="RepoMatches">Each repository name as the plan wrote it, mapped to the alias the
    /// reader matched it to in the Import dialog; consulted before the registry, as a person's look
    /// is the strongest signal. A name left alone is absent and resolved the ordinary way.</param>
    /// <param name="SourceInboxId">The inbox item this plan was drafted from, or null for a plan
    /// pasted or uploaded by hand; stamped only on the entries this run creates.</param>
    /// <param name="LayOutOnRoadmap">The Import dialog's "Lay out on the roadmap", off by default:
    /// lay out one roadmap item per plan tag a task-only document carries (local ADR 0096 §5).</param>
    /// <param name="SourceInboxIds">Per-entry provenance for a batch of inbox items: an entry's
    /// <c>id:</c> mapped to its inbox item. A created entry whose <c>id:</c> is no key takes
    /// <paramref name="SourceInboxId"/>.</param>
    /// <param name="Unstarted">What happens to the plan's stored steps nobody has started.</param>
    public sealed record Command(
        string RawText,
        string? DefaultRepo = null,
        IReadOnlyDictionary<string, string>? RepoMatches = null,
        string? SourceInboxId = null,
        bool LayOutOnRoadmap = false,
        IReadOnlyDictionary<string, string>? SourceInboxIds = null,
        UnstartedSteps Unstarted = UnstartedSteps.Replace);

    /// <summary>
    /// What bringing in a plan produced: one count per outcome for the task half, <see cref="Roadmap"/> for the plan half.
    /// A replacement is a create to storage, told apart by <c>import_item_id</c>, so an unchanged re-import
    /// does not read as every prompt created and removed.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/features.task.md#re-importing-an-updated-plan (local ADR 0096)</remarks>
    /// <param name="Created">Entries newly written to the backlog.</param>
    /// <param name="Replaced">Prompts already held, rewritten from this version.</param>
    /// <param name="Updated">Prompts brought up to date in place: those already under way and, with
    /// <see cref="UnstartedSteps.UpdateInPlace"/>, those nobody has started.</param>
    /// <param name="Skipped">Finished prompts the plan mentions, left alone.</param>
    /// <param name="Removed">Unstarted prompts this version drops, tombstoned or, with
    /// <see cref="UnstartedSteps.UpdateInPlace"/>, archived.</param>
    /// <param name="Entries">The entries the run wrote, as they now stand.</param>
    /// <param name="Roadmap">The roadmap half, or null when nothing in the run crossed to it.</param>
    /// <param name="UnresolvedTaskDependencies">Task-level <c>after:</c> values that named a <c>plan</c> entry, dropped.</param>
    /// <param name="ArchivedRepositories">The <c>owner/name</c> ids of the archived repositories the run filed
    /// entries under, or null when none; they stay archived (local ADR 0102).</param>
    /// <param name="UpdatedEntries">The ones among <paramref name="Entries"/> updated in place, or null when none.</param>
    /// <param name="ArchivedEntries">The entries the run archived, or null when none.</param>
    /// <param name="SkippedEntries">The settled entries the plan mentions, as they stand, or null when none.</param>
    public sealed record Response(
        int Created,
        int Replaced,
        int Updated,
        int Skipped,
        int Removed,
        IReadOnlyList<TaskView> Entries,
        RoadmapIntakeResultDto? Roadmap = null,
        IReadOnlyList<ImportUnresolvedDependencyDto>? UnresolvedTaskDependencies = null,
        IReadOnlyList<string>? ArchivedRepositories = null,
        IReadOnlyList<TaskView>? UpdatedEntries = null,
        IReadOnlyList<TaskView>? ArchivedEntries = null,
        IReadOnlyList<TaskView>? SkippedEntries = null);
}
