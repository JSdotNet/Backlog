using System.Text.Json.Serialization;

using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;

namespace Backlog.Modules.Work.Tasks.Mcp;

/*
    What a tool answers with.

    This project's own records rather than the modules' DTOs, and the difference
    is not ceremony. A DTO is a module's published shape and changes when the
    module's screens need it to; a tool's answer is a contract with a session
    that has no way to be told it moved. Projecting also lets a payload leave out
    the fields a reading session has no use for — an attachment, a recurrence
    rule, a band colour — which is the whole of what keeps a tool answer readable
    in a transcript.

    Enums cross as their published wire tokens (EnumMap) where the module has
    one, and as their member name where it does not. Never as an ordinal: a
    number would silently change meaning the day somebody inserts a member.
*/

/// <summary>One backlog entry, as a session reads it.</summary>
/// <param name="Body">The text under the title, or null, and then absent on the wire,
/// when the call did not ask for it.</param>
/// <param name="Repositories">The <c>owner/name</c> ids the entry is filed against, not aliases.</param>
/// <param name="PlanId">The import plan tag the entry was born under, sigil and all
/// (<c>+backlog-mcp-server</c>), or null for an entry typed by hand.</param>
/// <param name="StartedOn">The day work first moved to in progress, or null when it never has.</param>
/// <param name="BlockedSince">The day the entry was marked blocked by hand, or null when it is not
/// marked; not a status, nor the derived readiness (.devbook/domain/work/domain.task.md#readiness).</param>
public sealed record EntryPayload(
    Guid Id,
    string Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Body,
    string Type,
    string Status,
    string Priority,
    string? Area,
    IReadOnlyList<string> Tags,
    int Order,
    int TotalSubItems,
    int CompletedSubItems,
    DateOnly? DueOn,
    DateOnly? StartedOn,
    DateOnly? CompletedOn,
    DateOnly? BlockedSince,
    int? Effort,
    IReadOnlyList<string> Repositories,
    IReadOnlyList<string> DependsOn,
    string? PlanId,
    string? PlanItemId,
    DateTimeOffset? CreatedAt)
{
    /// <summary>Who the entry waits on — free text, its <c>waiting:</c> token — or
    /// null when it waits on nobody. Beside the positional fields so a caller that
    /// never asked for it reads the payload as before.</summary>
    public string? WaitingFor { get; init; }

    /// <summary>The day to follow up with <see cref="WaitingFor"/>, its
    /// <c>followup:</c> token, or null when none was set.</summary>
    public DateOnly? FollowUpOn { get; init; }
}

/// <summary>
/// One entry named: its id and where it stands. What every tracker operation that is not a read
/// of the text answers with; <c>read_item</c> answers with the entry itself.
/// </summary>
public sealed record EntryRefPayload(Guid Id, string Title, string Status);

/// <summary>
/// An entry's Devbook references, each resolved against the repository's
/// devbook as it stands now.
/// </summary>
/// <param name="Repository">The <c>owner/name</c> the references were resolved
/// in.</param>
/// <param name="References">In the order the entry keeps them.</param>
public sealed record DevbookReferencesPayload(Guid Id, string Repository, IReadOnlyList<DevbookReferencePayload> References)
{
    /// <summary>
    /// The entry's acceptance evidence over every reference: the scenario parts
    /// they stand for, how many of them pass, and whether the entry is proved —
    /// every part passed on a current signature. Null when no reference stands for
    /// a scenario part. A signal only: a proved entry keeps its status until
    /// somebody moves it.
    /// </summary>
    public AcceptancePayload? Acceptance { get; init; }
}

/// <summary>An entry's scenario parts, counted.</summary>
/// <param name="Passing">How many parts passed on a current signature.</param>
/// <param name="Total">How many distinct parts the references stand for.</param>
/// <param name="Proved">Whether every part passed — and there is at least one.</param>
/// <param name="Summary">"2 of 3 passing".</param>
public sealed record AcceptancePayload(int Passing, int Total, bool Proved, string Summary);

/// <summary>One scenario part a reference stands for, with the state of its last run.</summary>
/// <param name="Reference">The part as <c>&lt;scenarios file&gt;#&lt;anchor&gt;</c>.</param>
/// <param name="Page">The scenarios file the part's journey is in, repository-relative.</param>
/// <param name="PageTitle">The journey's heading.</param>
/// <param name="Stem">The journey's anchor: its run folder's name.</param>
/// <param name="Part">The part's anchor.</param>
/// <param name="Title">The part's heading.</param>
/// <param name="State"><c>passed</c>, <c>failed</c>, <c>stale</c> (changed since its last run) or <c>never-run</c>.</param>
/// <param name="LastRun">When the journey last ran, or null.</param>
public sealed record ScenarioPartPayload(
    string Reference,
    string Page,
    string PageTitle,
    string Stem,
    string Part,
    string Title,
    string State,
    DateTimeOffset? LastRun)
{
    /// <summary>The 1-based step the last run stopped on, for a <c>failed</c> part
    /// whose run recorded one; null otherwise. Added beside the positional fields
    /// so a caller that never asked for it reads the payload as before.</summary>
    public int? FailedStep { get; init; }
}

/// <summary>One Devbook reference and what it points at.</summary>
/// <param name="Reference">As the entry stores it.</param>
/// <param name="Path">The page, repository-relative.</param>
/// <param name="Anchor">The heading slug, or null for a whole page.</param>
/// <param name="State"><c>chapter</c> or <c>page</c> when found; <c>unknown-heading</c>,
/// <c>unknown-page</c> or <c>outside-devbook</c> when broken; <c>unverified</c> when unreadable.</param>
/// <param name="Title">The heading or page title, else the reference.</param>
/// <param name="Status">The chapter's <c>meta</c> status, or null.</param>
/// <param name="Folder">The devbook folder (<c>domain</c>, <c>arc42</c>, …), or null outside every one.</param>
public sealed record DevbookReferencePayload(
    string Reference,
    string Path,
    string? Anchor,
    string State,
    string Title,
    string? Status,
    string? Folder)
{
    /// <summary>The scenario parts this reference stands for — the part, every part
    /// of a journey or of a scenarios file, or the parts a requirement's
    /// <c>Proved by:</c> lines name — each with its run state. Null when it stands for none.</summary>
    public IReadOnlyList<ScenarioPartPayload>? Parts { get; init; }

    /// <summary><c>#brain</c> for a note in the owner's Brain, written
    /// <c>#brain:&lt;path&gt;[#slug]</c> (local ADR 0092 §13): <see cref="Path"/> is then the
    /// note's path from the Brain's root, and the note is read with
    /// <c>devbook_read_chapter</c>, this value as its <c>repository</c> and that path
    /// as its <c>chapterPath</c>. Null for a chapter of the repository's devbook. Added
    /// beside the positional fields so a caller that never asked reads the payload as
    /// before.</summary>
    public string? Scope { get; init; }
}

/// <summary>One piece of planned work. Both days are inclusive — "through the
/// 31st" means the 31st.</summary>
public sealed record RoadmapItemPayload(
    Guid Id,
    string Title,
    string Tag,
    DateOnly Start,
    DateOnly End,
    string Priority,
    IReadOnlyList<string> RepositoryAliases,
    string? Lane,
    Guid? TaskId,
    IReadOnlyList<Guid> DependsOn,
    string? Notes,
    IReadOnlyList<string> KnowledgeRefs);

/// <summary>A single day the plan is read against.</summary>
public sealed record RoadmapMilestonePayload(
    Guid Id,
    string Title,
    DateOnly On,
    string Kind,
    IReadOnlyList<string> RepositoryAliases,
    string? Lane,
    IReadOnlyList<Guid> DependsOn,
    bool IsPlanWide);

/// <summary>Somewhere the plan disagrees with itself about dates. Reported,
/// never corrected.</summary>
public sealed record RoadmapContradictionPayload(Guid NodeId, Guid DependsOnId, string Reason);

/// <summary>One repository's slice of the plan.</summary>
public sealed record RoadmapPayload(
    string Repository,
    string RepositoryAlias,
    IReadOnlyList<RoadmapItemPayload> Items,
    IReadOnlyList<RoadmapMilestonePayload> Milestones,
    IReadOnlyList<RoadmapContradictionPayload> Contradictions);

