using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.FileSystem;

/// <summary>
/// Answers Work's <see cref="IRoadmapProjectNoteArchive"/> (local ADR 0092 §12) through
/// the plan's handlers, Work's own ports and <see cref="IRoadmapProjectNotes"/>. Which plans were offered the
/// move is kept in <see cref="ShellNavigationStore"/>, or for this instance's life.
/// </summary>
/// <remarks>The move comes first, so a refused move leaves the refs as they were. The ref
/// is rewritten with every other field as just read; an edit landing between the two
/// calls is overwritten.</remarks>
public sealed class RoadmapProjectNoteArchive : IRoadmapProjectNoteArchive
{
    private readonly IQueryHandler<GetPlan.Query, RoadmapPlanDto> _getPlan;
    private readonly ICommandHandler<UpdateItem.Command, Result<UpdateItem.Response>> _updateItem;
    private readonly IRoadmapItemRollup _rollup;
    private readonly IRoadmapProjectNotes? _notes;
    private readonly ShellNavigationStore? _store;
    private readonly HashSet<string> _offered = new(StringComparer.OrdinalIgnoreCase);

    public RoadmapProjectNoteArchive(
        IQueryHandler<GetPlan.Query, RoadmapPlanDto> getPlan,
        ICommandHandler<UpdateItem.Command, Result<UpdateItem.Response>> updateItem,
        IRoadmapItemRollup rollup,
        IRoadmapProjectNotes? notes = null,
        ShellNavigationStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(getPlan);
        ArgumentNullException.ThrowIfNull(updateItem);
        ArgumentNullException.ThrowIfNull(rollup);
        _getPlan = getPlan;
        _updateItem = updateItem;
        _rollup = rollup;
        _notes = notes;
        _store = store;
    }

    public async Task<IReadOnlyList<FinishedProjectNote>> FinishedAsync(CancellationToken cancellationToken = default) =>
        _notes is null ? [] : (await FinishedPlansAsync(cancellationToken).ConfigureAwait(false)).Notes;

    public async Task<RoadmapFinishedPlans> FinishedPlansAsync(CancellationToken cancellationToken = default)
    {
        var plan = await _getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);
        var rollups = await _rollup.GatherPlanAsync(plan, cancellationToken).ConfigureAwait(false);
        var finished = rollups.Where(rollup => rollup.Value.IsFinished).Select(rollup => rollup.Key).ToHashSet();
        var notes = _notes is null ? [] : FinishedProjectNote.Select(plan.Items, rollups, _notes.CanArchive);
        return new RoadmapFinishedPlans(finished, notes);
    }

    public async Task<Result<string>> ArchiveAsync(FinishedProjectNote note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (_notes is null)
        {
            return Result.Failure<string>(Error.NotFound("roadmap.brain_unavailable", "No Brain is readable on this device."));
        }

        var moved = await _notes.ArchiveAsync(note.NotePath, cancellationToken).ConfigureAwait(false);
        if (!moved.Moved)
        {
            return Result.Failure<string>(Error.Validation("roadmap.archive_refused", moved.Error ?? "The note was not moved."));
        }

        var plan = await _getPlan.Handle(new GetPlan.Query(), cancellationToken).ConfigureAwait(false);
        var item = plan.Items.FirstOrDefault(candidate => candidate.Id == note.ItemId);
        var refs = item is null ? null : FinishedProjectNote.Repoint(item.Knowledge, note.NotePath, moved.NewPath!);
        if (item is null || refs is null) return Result.Success(moved.NewPath!);

        var updated = await _updateItem.Handle(
            new UpdateItem.Command(
                item.Id,
                item.Title,
                item.Start,
                item.End,
                item.Priority,
                item.RepositoryAliases,
                item.Lane,
                item.TaskId,
                item.Notes,
                item.Tag,
                refs),
            cancellationToken).ConfigureAwait(false);

        return updated switch
        {
            Ok<UpdateItem.Response> => Result.Success(moved.NewPath!),
            Failure { Error: var error } => Result.Failure<string>(Error.Validation(
                "roadmap.archive_ref_not_repointed",
                $"{note.NotePath} moved to {moved.NewPath}, but the plan still names the old path: {error.Message}")),
        };
    }

    public bool WasOffered(Guid itemId)
    {
        var key = Key(itemId);
        return _store?.RoadmapArchiveOffered.Contains(key, StringComparer.OrdinalIgnoreCase) ?? _offered.Contains(key);
    }

    public void MarkOffered(Guid itemId)
    {
        var key = Key(itemId);
        if (_store is null)
        {
            _offered.Add(key);
            return;
        }

        _store.MarkRoadmapArchiveOffered(key);
    }

    private static string Key(Guid itemId) => itemId.ToString("D");
}
