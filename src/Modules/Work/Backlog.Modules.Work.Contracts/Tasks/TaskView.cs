using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>A backlog entry as anything outside the module sees it: what it says, not what it can do.
/// <paramref name="CreatedAt"/> is null only on a hand-built record, read as "not saved yet".</summary>
/// <remarks>
/// The one read record of a task the module publishes (local ADR 0085 §6): the screens, the
/// Calendar, the Inbox, Insights, Factory and the Brain read the same fields, so they share it,
/// and every task query and every task command's <c>Response</c> carries it rather than a shape
/// of its own. <c>TaskViewProjection.ToView</c> in the module is its one projection.
/// <para>
/// The metadata line is rebuilt from this record (<see cref="EntryTextParser.ToRawText"/>), so a
/// text-carried field it omits is lost on the next save; <c>UpdatedAt</c> and <c>DeletedAt</c> are
/// never text-carried. Members from <paramref name="CreatedAt"/> on sit last so positional callers compile.
/// Fields: .devbook/domain/work/model.task.md#fields
/// </para>
/// </remarks>
public sealed record TaskView(
    Guid Id,
    string Title,
    string Body,
    EntryType Type,
    Priority Priority,
    EntryStatus Status,
    string? Area,
    IReadOnlyList<string> Tags,
    int Order,
    int TotalSubItems,
    int CompletedSubItems,
    IReadOnlyList<EntryProjectionDto> Projections,
    DateOnly? DueOn = null,
    DateTime? RemindAt = null,
    Recurrence? Recurrence = null,
    DateOnly? InMyDayOn = null,
    DateOnly? CompletedOn = null,
    IReadOnlyList<string>? DependsOn = null,
    EntryView? View = null,
    Attachment? Attachment = null,
    int? Effort = null,
    IReadOnlyList<string>? RepoIds = null,
    string? ImportPlanId = null,
    string? ImportItemId = null,
    DateTimeOffset? CreatedAt = null,
    DateOnly? StartedOn = null,
    string? SourceInboxId = null,
    IReadOnlyList<string>? DevbookReferences = null,
    DateOnly? BlockedSince = null,
    SourceRef? SourceRef = null,
    AgendaTime? AgendaTime = null,
    IReadOnlyList<PlannedHoursDto>? PlannedHours = null,
    Guid? SourceNotificationId = null,
    WaitingFor? WaitingFor = null)
{
    /// <summary>The hours the person set aside for the entry on given days, one block
    /// per day, in date order — the Calendar's planned hours. Published on
    /// <see cref="DevbookReferences"/>' terms: the entry's own field, never rebuilt
    /// from the text, and empty rather than null. The person's own plan, which the
    /// roadmap never reads. Last, for the reason <see cref="StartedOn"/> is.</summary>
    public IReadOnlyList<PlannedHoursDto> PlannedHours { get; init; } = PlannedHours ?? [];

    /// <summary>The Devbook pages and chapters the entry is about, as normalised
    /// references (<c>path</c> or <c>path#anchor</c>), in order. Published on
    /// <see cref="SourceInboxId"/>'s terms — the entry's own field, read from its
    /// own column and never rebuilt from the text, so the round-trip rule does not
    /// reach it — and empty rather than null, so a reader never has to ask which of
    /// the two "none" is. Last, for the reason <see cref="StartedOn"/> is.</summary>
    public IReadOnlyList<string> DevbookReferences { get; init; } = DevbookReferences ?? [];
}

/// <summary>Where an entry has been projected to outside this system — today a
/// GitHub issue. Kept as data rather than a typed link so the module does not
/// have to know what GitHub is.</summary>
public sealed record EntryProjectionDto(string RepoId, string ExternalId, string TargetType)
{
    /// <summary>The <see cref="TargetType"/> an entry carries once it has been
    /// pushed to a GitHub issue. The value is this context's vocabulary rather
    /// than the adapter's: what an entry was projected onto is a fact about the
    /// entry, and a caller comparing against it should not have to reference the
    /// adapter that happened to create it.</summary>
    public const string IssueTargetType = "issue";

    /// <summary>
    /// The <see cref="TargetType"/> an entry carries once the work on it opened a
    /// pull request (local ADR 0093 §5).
    /// </summary>
    /// <remarks>Not a reuse of <see cref="IssueTargetType"/>: <c>TasksIssues.FindLink</c> filters on
    /// it, so an entry with only a pull request still reads unpushed and may still file its issue.</remarks>
    public const string PullRequestTargetType = "pull-request";

    /// <summary>
    /// The <see cref="TargetType"/> an entry carries for an AI session that worked
    /// on it; the <see cref="ExternalId"/> is the session's id.
    /// </summary>
    /// <remarks>A projection rather than a field: the projection list already persists, replicates
    /// and merges what outside the backlog the entry's work touched.</remarks>
    public const string SessionTargetType = "session";
}
