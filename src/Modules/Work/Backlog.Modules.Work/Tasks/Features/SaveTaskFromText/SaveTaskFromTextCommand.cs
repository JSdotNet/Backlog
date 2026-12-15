using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Connectors;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks.DomainModels;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks.Features.SaveTaskFromText;

/// <summary>
/// Writes one block of entry markdown down as an entry — creating it when
/// <paramref name="Id"/> is null, updating it otherwise.
/// <para>
/// The whole editing model of this product is that an entry <em>is</em> its
/// text, so this is the use case behind nearly every keystroke. It is the module
/// that reads that text, not the editor: the format is the context's published
/// language and the rules for what a token means belong with the aggregate that
/// has to honour them.
/// </para>
/// </summary>
/// <param name="SourceInboxId">The inbox item this entry was routed from, or
/// null for an entry typed by hand. Read on create only: the aggregate holds it
/// as constructor-only provenance, so an update carries it for nothing and the
/// stored value stands.</param>
/// <param name="ExpectedUpdatedAt">The version the caller read the entry at, or
/// null to save on whatever the store holds. Read on update only: another version
/// refuses the save (<see cref="DomainModels.TaskItem.RequireLoadedAt"/>).</param>
public sealed record SaveTaskFromTextCommand(
    Guid? Id,
    string RawText,
    int Order,
    string? SourceInboxId = null,
    DateTimeOffset? ExpectedUpdatedAt = null);

/// <param name="writeBack">Where a save that finishes a linked task asks for its item
/// to be finished at the source too, or null in a composition that registers no
/// linked-task sync, where the save asks nobody.</param>
public sealed class SaveTaskFromTextCommandHandler(
    ITaskRepository entries,
    IRepositoryDirectory repositories,
    ILinkedTaskWriteBack? writeBack = null,
    TimeProvider? clock = null)
    : ICommandHandler<SaveTaskFromTextCommand, Result<SavedTaskDto>>
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>An entry needs a title before it can exist. Somebody halfway
    /// through typing one has not failed at anything, so this is an ordinary
    /// outcome the editor holds on to rather than an error it reports.</summary>
    public static readonly Error NeedsTitle = Error.Validation(
        "entry.needs_title",
        "An entry needs a title line before it can be saved.");

    public static readonly Error NotFound = Error.NotFound(
        "entry.not_found",
        "That entry no longer exists.");

    /// <summary>
    /// The text says <c>`plan`</c>, and a plan entry is a roadmap item rather
    /// than a task. This is the choke point every hand-written entry passes
    /// through — the editor, a paste, quick-add, a sub-item — so refusing here
    /// is what makes ADR 0013 ruling 2's "a <c>plan</c> entry never becomes a
    /// Task" true of all of them at once.
    /// <para>
    /// It has to be an outright refusal rather than a fallback, because the
    /// fallback is silent and wrong: <c>TaskEntryFields</c> reads
    /// <c>parsed.Type ?? EntryType.Task</c>, so a plan entry allowed through
    /// would be stored as an ordinary task whose text still says <c>`plan`</c>,
    /// and the next save that sets a type would strip the word. The person
    /// would lose a roadmap item to a typo-shaped accident with nothing said.
    /// </para>
    /// </summary>
    public static readonly Error PlanBelongsToImport = Error.Validation(
        TaskEntryErrorCodes.PlanBelongsToImport,
        "A `plan` entry is a roadmap item, not a task — bring it in through Import.");

    public async Task<Result<SavedTaskDto>> Handle(
        SaveTaskFromTextCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var parsed = EntryTextParser.Parse(command.RawText);

        // Before ResolveRepos for the same reason Import refuses before its own
        // resolution: this path never registers a repository, but it does ask
        // the registry, and nothing about an entry this module will not save is
        // worth asking about.
        if (parsed.Kind == EntryKind.Plan) return PlanBelongsToImport;

        parsed = ResolveRepos(parsed);

        return command.Id is { } id
            ? await UpdateAsync(id, parsed, command.ExpectedUpdatedAt, cancellationToken)
            : await CreateAsync(parsed, command.Order, command.SourceInboxId, cancellationToken);
    }

    /// <summary>
    /// Replaces the repository names the text wrote with the ids the registry
    /// says they are, before any of them reaches the aggregate.
    /// <para>
    /// Here rather than in <see cref="TaskEntryFields"/> or the parser, because
    /// this is the one step that needs to ask something outside the text. The
    /// parser may not see a registry (ADR 0002) and the field applier is about
    /// what a parsed value means to an entry, not about what a name means to the
    /// workspace — so the value that arrives at <c>SetRepoIds</c> is already
    /// canonical and that line stays exactly as it was.
    /// </para>
    /// <para>
    /// This path never registers. That is the guard that keeps ADR 0007's
    /// sentence true: Import triggers registration, and a `repo:` token somebody
    /// typed does not. A name the registry has never seen is stored as it was
    /// typed and reads as "No repo" until somebody configures it.
    /// </para>
    /// </summary>
    private EntryTextParser.ParsedEntry ResolveRepos(EntryTextParser.ParsedEntry parsed)
    {
        if ((parsed.RepoIds?.Count ?? 0) == 0) return parsed;

        return parsed with { RepoIds = new RepositoryIdResolver(repositories).Resolve(parsed.RepoIds) };
    }

    private async Task<Result<SavedTaskDto>> CreateAsync(
        EntryTextParser.ParsedEntry parsed,
        int order,
        string? sourceInboxId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(parsed.Title)) return NeedsTitle;

        var entry = TaskEntryFields.CreateFrom(parsed, order, _clock, sourceInboxId);

        await entries.SaveAsync(entry, cancellationToken);

        // Deliberately no successor here, even for an entry typed straight in
        // ticked (`completed:`) with a repeat on it. Spawning is what happens when
        // a save *completes* an occurrence, and a create has no previous state for
        // the save to have moved it from — an entry arriving already ticked is a
        // record of something done, not an occurrence just now finishing.
        return new SavedTaskDto(entry.ToDto());
    }

    private async Task<Result<SavedTaskDto>> UpdateAsync(
        Guid id,
        EntryTextParser.ParsedEntry parsed,
        DateTimeOffset? expectedUpdatedAt,
        CancellationToken cancellationToken)
    {
        var entry = await entries.GetAsync(id, cancellationToken);
        if (entry is null) return NotFound;

        _ = entry.RequireLoadedAt(expectedUpdatedAt) switch
        {
            Ok => true,
            Error => throw new StaleTaskWriteException(entry.Id),
            Failure => throw new StaleTaskWriteException(entry.Id),
        };

        // Read before anything is applied, because "this save completed the
        // entry" is a statement about the step from unticked to ticked. The tick,
        // not the status: Done says the work is over, and the person may leave a
        // Done occurrence on the list until they have ticked it — the next one is
        // owed when they do (.devbook/domain/work/flow.md#recurring-task-occurrences).
        // An entry that was already ticked stays ticked and spawns nothing:
        // without this the next keystroke on a finished repeating entry would
        // spawn a second successor, and the one after that a third.
        var wasCompleted = entry.IsCompleted;

        // The status, not the tick, for the write-back: Done is what the source is
        // told, and it is the step into Done this save made that asks — a save of a
        // task already Done says nothing new to the source.
        var previousStatus = entry.Status;

        TaskEntryFields.ApplyToExisting(entry, parsed);

        if (parsed.Status is { } targetStatus) entry.SetStatus(targetStatus, TaskEntryFields.LocalToday(_clock));

        // Reopening a task takes back the refusal it carried: the person is no longer
        // asking the source to finish anything, and a task finished again is asked
        // afresh.
        if (previousStatus == EntryStatus.Done
            && entry.Status != EntryStatus.Done
            && entry.SourceRef is { WriteBackRefusal: not null } refused)
        {
            entry.SetSourceRef(refused with { WriteBackRefusal = null });
        }

        await entries.SaveAsync(entry, cancellationToken);

        // After the save, so the write-back reads the task as finished; and only ever
        // asked, never awaited — the source is on the network and this is a keystroke.
        // The sync walks a task to Done through the aggregate, never through here, so a
        // Done the source brought asks nothing.
        if (previousStatus != EntryStatus.Done && entry.Status == EntryStatus.Done && entry.SourceRef is not null)
        {
            writeBack?.Request(entry.Id);
        }

        // Saved after the completed occurrence, so a failure here cannot lose the
        // completion that has already been recorded. Occurrence Spawning answers
        // null when the successor already exists — an untick and a second tick,
        // or a tick the replica merge already spawned for — so a repeat gets one
        // next occurrence however often it is ticked.
        if (!wasCompleted && entry.IsCompleted
            && await OccurrenceSpawning.SpawnAsync(entry, entries, _clock, cancellationToken) is { } successor)
        {
            // Named in the result rather than left for the caller to notice. A
            // list that only ever refreshes the row it saved has no other way to
            // learn that a second entry now exists.
            return new SavedTaskDto(entry.ToDto(), successor.Id);
        }

        return new SavedTaskDto(entry.ToDto());
    }
}
