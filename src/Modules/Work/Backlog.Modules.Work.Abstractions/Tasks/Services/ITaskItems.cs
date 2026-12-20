using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// Everything a host may do to the backlog, in one port: a plain delegation to the feature-slice handlers.
/// <para>
/// No general way to set a field: changing an entry means saving its text. Each fact
/// the text does not carry has a use case of its own.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0096</remarks>
public interface ITaskItems
{
    /// <summary>Everything in the backlog, in rank order.</summary>
    Task<IReadOnlyList<TaskItemDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>One entry, or null when no live entry has that id — the read for a
    /// caller that already knows which entry it means, so it does not map the
    /// whole backlog to find one.
    /// <para>
    /// Implemented by default over <see cref="ListAsync"/>, so a host or a test
    /// double that keeps the list alone still composes; the module's own port
    /// overrides it with a single-row read.
    /// </para></summary>
    async Task<TaskItemDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(entry => entry.Id == id);

    /// <summary>How many live entries there are — what appending at the end of
    /// the backlog needs, and nothing more.
    /// <para>
    /// Implemented by default over <see cref="ListAsync"/>, as
    /// <see cref="GetAsync"/> is; the module's own port overrides it with a count
    /// the store answers without reading a row.
    /// </para></summary>
    async Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken).ConfigureAwait(false)).Count;

    /// <summary>Writes one block of entry markdown down — creating the entry when
    /// <paramref name="id"/> is null. Fails with a validation error while the
    /// text still has no title, which is an ordinary state for something
    /// half-typed. Answers a <see cref="SavedTaskDto"/>, since completing a repeating entry also creates its next occurrence.
    /// <paramref name="sourceInboxId"/> is the inbox item an entry was routed from, null for one typed by hand,
    /// and read on create only.</summary>
    /// <remarks>Rule: .devbook/domain/work/domain.invariants.md#invariant-the-next-occurrence-carries-the-repeat-and-starts-fresh;
    /// term: .devbook/domain/work/model.task.md#links-and-provenance</remarks>
    Task<Result<SavedTaskDto>> SaveFromTextAsync(
        Guid? id,
        string rawText,
        int order,
        string? sourceInboxId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Creates an entry from one block of entry markdown under the caller's
    /// <paramref name="id"/>, only when this machine holds no task with that id, live or deleted.
    /// Answers <see langword="true"/> when it created the entry, <see langword="false"/> when one
    /// was already held (a deleted one stays deleted) and nothing was written. Refuses what
    /// <see cref="SaveFromTextAsync"/> refuses; the default body refuses every call.
    /// <para>
    /// For a caller that derives the id from what the entry is for, so the replica folds two
    /// machines' copies into one.
    /// </para></summary>
    Task<Result<bool>> CreateFromTextIfAbsentAsync(
        Guid id,
        string rawText,
        int order,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<bool>>(Error.Validation(
            "entry.create_under_id_unavailable",
            "An entry cannot be created under a given id here."));

    /// <summary>Tombstones the entry. An id the backlog does not list is success.
    /// Refused as <c>tasks.stale_write</c> when somebody saved the entry between the
    /// read the delete was made on and its write; nothing was written then.</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Position in the list becomes the entry's rank. Refused as
    /// <c>tasks.stale_write</c> when an entry it moves was saved elsewhere between
    /// the read and the write; the caller puts the stored order back on screen.</summary>
    Task<Result> ReorderAsync(IReadOnlyList<Guid> idsInOrder, CancellationToken cancellationToken = default);

    /// <summary>Records that an entry became an external artifact. The host
    /// creates the issue; the module only remembers it.</summary>
    Task<Result<TaskItemDto>> LinkToIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        CancellationToken cancellationToken = default);

    /// <summary>Forgets that an entry became an external artifact — the counterpart
    /// of <see cref="LinkToIssueAsync"/>, matched on the repository, the external id
    /// and the target type without regard to case. A link the entry does not hold
    /// leaves it as it was and still succeeds; the entry's repositories stay.</summary>
    Task<Result<TaskItemDto>> UnlinkFromIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        CancellationToken cancellationToken = default);

    /// <summary>Replaces the Devbook pages and chapters an entry points at with
    /// <paramref name="references"/> — <c>path</c> or <c>path#anchor</c>, normalised,
    /// order kept, repeats dropped; an empty list clears them. Answers the entry as
    /// it now stands. <see cref="SaveFromTextAsync"/> leaves them alone: they are never tokens in the text.
    /// A value naming no page fails the whole call and writes nothing; whether the page exists is not asked.</summary>
    Task<Result<TaskItemDto>> SetDevbookReferencesAsync(
        Guid id,
        IReadOnlyList<string> references,
        CancellationToken cancellationToken = default);

    /// <summary>Replaces the hours set aside for an entry on given days with
    /// <paramref name="blocks"/> — one block a day, the last given for a day winning;
    /// an empty list clears them. Answers the entry as it now stands.
    /// A figure out of range fails the whole call as a validation error and writes nothing.
    /// <para>
    /// A refusal by default, so a double that keeps no planned hours still composes.
    /// </para></summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#planned-hours</remarks>
    Task<Result<TaskItemDto>> SetPlannedHoursAsync(
        Guid id,
        IReadOnlyList<PlannedHoursDto> blocks,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskItemDto>>(Error.Validation(
            "entry.planned_hours_unavailable",
            "Planned hours cannot be kept here."));

    /// <summary>Sets the day an entry is due on, or clears it for null. Answers the entry
    /// as it now stands; only the due date moves.
    /// <para>
    /// For a caller that holds no text to rewrite, such as the Calendar moving a task
    /// to the day it was dropped on (local ADR 0099 §2).
    /// </para>
    /// <para>
    /// A refusal by default, so a double that keeps no due-date command still composes.
    /// </para></summary>
    Task<Result<TaskItemDto>> SetDueAsync(
        Guid id,
        DateOnly? dueOn,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskItemDto>>(Error.Validation(
            "entry.due_unavailable",
            "A due date cannot be set here."));

    /// <summary>Moves an entry to <paramref name="to"/> along the lifecycle — an agent's move,
    /// unlike a person's typed status, which <see cref="SaveFromTextAsync(Guid?, string, int, string?, CancellationToken)"/>
    /// saves as written. Answers the entry as it now stands. A move the lifecycle does not draw is
    /// refused with <c>work.task.status-lifecycle</c> and writes nothing; moving an entry to the
    /// status it has writes nothing either. With <paramref name="expectedUpdatedAt"/>, any other
    /// version held is refused with <see cref="StaleTaskWrites.StaleWrite"/>.
    /// <para>
    /// A refusal by default, so a double that keeps no status command still composes.
    /// </para></summary>
    /// <remarks>Rule: .devbook/domain/work/domain.task.invariants.md#invariant-status-changes-follow-the-lifecycle</remarks>
    Task<Result<TaskItemDto>> ChangeStatusAsync(
        Guid id,
        EntryStatus to,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<TaskItemDto>>(Error.Validation(
            "entry.status_change_unavailable",
            "A status cannot be changed here."));

    /// <summary>Notes that an entry was actually used for something.</summary>
    Task RecordUsageAsync(Guid id, string action, CancellationToken cancellationToken = default);

    /// <summary>The version the store holds of one live entry — the instant it was
    /// last written — or null when no live entry has that id, and by default.
    /// The token the versioned writes below take back (<see cref="TaskEntryErrorCodes.StaleWrite"/>).
    /// <para>
    /// Read it <em>before</em> the entry: a save landing between the two reads then
    /// refuses the caller's write rather than letting it overwrite the save it never saw.
    /// </para></summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-write-made-on-an-older-version-is-refused</remarks>
    Task<DateTimeOffset?> GetUpdatedAtAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DateTimeOffset?>(null);

    /// <summary>Saves an existing entry's text as <see cref="SaveFromTextAsync"/> does,
    /// only while the store still holds <paramref name="expectedUpdatedAt"/> — the
    /// <see cref="GetUpdatedAtAsync"/> the caller read before building
    /// <paramref name="rawText"/>. Any other version is refused with
    /// <see cref="StaleTaskWrites.StaleWrite"/> and nothing is written.
    /// <para>
    /// The module checks and writes in one conditional save. The default here is for a
    /// double: it compares first and writes after, so it is not atomic.
    /// </para></summary>
    async Task<Result<SavedTaskDto>> SaveFromTextAsync(
        Guid id,
        string rawText,
        int order,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        await GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false) == expectedUpdatedAt
            ? await SaveFromTextAsync(id, rawText, order, cancellationToken: cancellationToken).ConfigureAwait(false)
            : StaleTaskWrites.StaleWrite;

    /// <summary><see cref="LinkToIssueAsync(Guid, string, string, string, CancellationToken)"/>,
    /// only while the store still holds <paramref name="expectedUpdatedAt"/>; on the
    /// terms of the versioned <see cref="SaveFromTextAsync(Guid, string, int, DateTimeOffset, CancellationToken)"/>.</summary>
    async Task<Result<TaskItemDto>> LinkToIssueAsync(
        Guid id,
        string repoId,
        string externalId,
        string targetType,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        await GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false) == expectedUpdatedAt
            ? await LinkToIssueAsync(id, repoId, externalId, targetType, cancellationToken).ConfigureAwait(false)
            : StaleTaskWrites.StaleWrite;

    /// <summary><see cref="SetDevbookReferencesAsync(Guid, IReadOnlyList{string}, CancellationToken)"/>,
    /// only while the store still holds <paramref name="expectedUpdatedAt"/>; on the
    /// terms of the versioned <see cref="SaveFromTextAsync(Guid, string, int, DateTimeOffset, CancellationToken)"/>.</summary>
    async Task<Result<TaskItemDto>> SetDevbookReferencesAsync(
        Guid id,
        IReadOnlyList<string> references,
        DateTimeOffset expectedUpdatedAt,
        CancellationToken cancellationToken = default) =>
        await GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false) == expectedUpdatedAt
            ? await SetDevbookReferencesAsync(id, references, cancellationToken).ConfigureAwait(false)
            : StaleTaskWrites.StaleWrite;

    /// <summary>
    /// Brings every entry's <c>repo_ids</c> up to the identity the registry
    /// states, and answers how many entries changed.
    /// A host calls this before it first reads the list, and again after the workspace root moves.
    /// <para>
    /// Idempotent, so it needs no once-flag: a run against a registry not yet reloaded
    /// settles fewer values and leaves the rest for the next run.
    /// </para></summary>
    /// <remarks>Rule: .devbook/domain/repositories/features.md#following-a-repository-rename</remarks>
    Task<Result<int>> ReconcileRepositoryIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-points every entry that names <paramref name="oldId"/> — in its
    /// repository assignments or in an issue link — at <paramref name="newId"/>,
    /// and answers how many entries moved. Idempotent.
    /// <para>
    /// Without it <see cref="ReconcileRepositoryIdsAsync"/> would find
    /// <paramref name="oldId"/> on the next start and register it back as a directory-less repository.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/requirements.md#requirement-a-rename-re-points-what-was-filed-against-the-old-name (local ADR 0102)</remarks>
    Task<Result<int>> RenameRepositoryAsync(string oldId, string newId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves the open tasks — Draft, Ready, In progress — filed under
    /// <paramref name="repositoryId"/> to <paramref name="moveToId"/>, or, with
    /// <paramref name="drop"/>, sets their Task Status to archived, and answers how
    /// many tasks changed. Exactly one of the two is asked for; anything else is refused.
    /// A move keeps every issue link; a drop deletes nothing; finished work is left alone. Idempotent.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/requirements.md#requirement-archiving-offers-to-move-or-drop-the-open-tasks (local ADR 0102)</remarks>
    Task<Result<int>> RefileRepositoryTasksAsync(string repositoryId, string? moveToId, bool drop, CancellationToken cancellationToken = default);

    /// <summary>Brings in a plan — a block of entry text naming more than one
    /// prompt — and turns it into backlog entries in one step (local ADR 0096, local ADR 0096).
    /// <paramref name="defaultRepo"/> is the dialog's target repository, for an entry naming no <c>repo:</c>;
    /// <paramref name="repoMatches"/> maps a repository name as written to the alias the reader meant.
    /// <paramref name="sourceInboxId"/> is stamped on created entries only; <paramref name="sourceInboxIds"/>
    /// maps an entry's <c>id:</c> to its own inbox item and wins over it.</summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-the-batchs-target-repository-fills-only-the-entries-naming-none
    /// and .devbook/domain/work/requirements.task.md#requirement-an-entry-drafted-from-an-inbox-item-arrives-as-a-draft</remarks>
    Task<Result<ImportPlanResultDto>> ImportPlanAsync(
        string rawText,
        string? defaultRepo = null,
        IReadOnlyDictionary<string, string>? repoMatches = null,
        string? sourceInboxId = null,
        IReadOnlyDictionary<string, string>? sourceInboxIds = null,
        bool layOutOnRoadmap = false,
        CancellationToken cancellationToken = default);
}
