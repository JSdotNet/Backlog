namespace Backlog.Modules.Work.Adapters.Mcp;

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
/// <param name="Repositories">The <c>owner/name</c> ids the entry is filed
/// against — <c>repo_ids</c>, not aliases.</param>
/// <param name="PlanId">The import plan tag the entry was born under, sigil and
/// all (<c>+backlog-mcp-server</c>), or null for an entry typed by hand.</param>
/// <param name="StartedOn">The day work first moved to in progress, or null
/// when it never has.</param>
/// <param name="BlockedSince">The day a person marked the entry blocked by hand,
/// or null when it is not marked. Not a status and not the derived "blocked" of an
/// unfinished <c>after:</c> chain, which is never stored: a marked entry keeps its
/// status and still counts as ready to the entries waiting on it.</param>
public sealed record EntryPayload(
    Guid Id,
    string Title,
    string Body,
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

/// <summary>The entries filed against one repository, in rank order.</summary>
public sealed record EntryListPayload(string Repository, string RepositoryAlias, int Count, IReadOnlyList<EntryPayload> Entries);

/// <summary>The entries of one import plan — imported or filed under its tag since — in rank order.</summary>
public sealed record PlanItemsPayload(string PlanId, int Count, IReadOnlyList<EntryPayload> Entries);

/// <summary>
/// One entry named: its id and where it stands.
/// <para>
/// What every tracker operation that is not a read of the text answers with, so
/// a session that found, moved or created an entry has the two facts it needs to
/// do the next thing — the id it will pass back, and the status it is now
/// reasoning from. The whole <see cref="EntryPayload"/> would be a page of
/// scheduling fields to say "it is in progress"; <c>read_item</c> is the tool
/// for a session that wants the entry itself.
/// </para>
/// </summary>
public sealed record EntryRefPayload(Guid Id, string Title, string Status);

/// <summary>
/// One entry as the text it is, which in this product is the entry itself.
/// </summary>
/// <param name="Markdown">Exactly what <c>EntryTextParser.ToRawText</c> composes,
/// metadata line and all — byte for byte what the pane would save. A session
/// reading anything less would be editing against a shape it could not write
/// back.</param>
/// <param name="DevbookReferences">The Devbook pages and chapters the entry
/// points at, as stored (<c>path</c> or <c>path#anchor</c>). Beside the text
/// rather than in it, because they are never part of it: saving the markdown
/// leaves them alone, and <c>set_devbook_references</c> is how they change.</param>
public sealed record EntryTextPayload(Guid Id, string Title, string Status, string Markdown, IReadOnlyList<string> DevbookReferences)
{
    /// <summary>Who the entry waits on, or null — the <c>waiting:</c> token the
    /// markdown already carries, read out so a session need not parse the line.</summary>
    public string? WaitingFor { get; init; }

    /// <summary>The day to follow up, or null — the <c>followup:</c> token.</summary>
    public DateOnly? FollowUpOn { get; init; }

    /// <summary>The version of the entry this read is — when the store last wrote
    /// it. A write tool given it back as <c>expectedUpdatedAt</c> is refused with
    /// <c>tasks.stale_write</c> once somebody has saved the entry since, so a change
    /// built on this read never overwrites one it did not see. Null where the store
    /// keeps no versions.</summary>
    public DateTimeOffset? UpdatedAt { get; init; }
}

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

/// <summary>One scenario part a reference stands for, with the state of its last
/// run.</summary>
/// <param name="Reference">The part as <c>&lt;scenarios file&gt;#&lt;anchor&gt;</c>.</param>
/// <param name="Page">The scenarios file the part's journey is in, repository-relative.</param>
/// <param name="PageTitle">The journey's heading.</param>
/// <param name="Stem">The journey's anchor: its run folder's name.</param>
/// <param name="Part">The part's anchor.</param>
/// <param name="Title">The part's heading.</param>
/// <param name="State"><c>passed</c>, <c>failed</c>, <c>stale</c> — the journey
/// changed since its last run — or <c>never-run</c>.</param>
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
/// <param name="State"><c>chapter</c> or <c>page</c> when found;
/// <c>unknown-heading</c>, <c>unknown-page</c> or <c>outside-devbook</c> when
/// broken; <c>unverified</c> when the devbook could not be read.</param>
/// <param name="Title">The heading or page title, else the reference.</param>
/// <param name="Status">The chapter's <c>meta</c> status, or null.</param>
/// <param name="Folder">The devbook folder (<c>domain</c>, <c>arc42</c>, …), or
/// null outside every one.</param>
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
    /// <c>#brain:&lt;path&gt;[#slug]</c> (local ADR 0053): <see cref="Path"/> is then the
    /// note's path from the Brain's root, and the note is read with
    /// <c>read_knowledge_chapter</c>, this value as its <c>repository</c> and that path
    /// as its <c>chapterPath</c>. Null for a chapter of the repository's devbook. Added
    /// beside the positional fields so a caller that never asked reads the payload as
    /// before.</summary>
    public string? Scope { get; init; }
}

/// <summary>
/// What a requested status change did, or did not do.
/// </summary>
/// <param name="Status">Where the entry stands <em>now</em>. On a refusal this is
/// the status it kept, not the one that was asked for — a refusal that echoed
/// the target back would read as a success to anything skimming the field.</param>
/// <param name="Changed">Whether the entry moved. False both for a refused move
/// and for one that asked for the status the entry already had, which are
/// different events and the <paramref name="Refusal"/> field is what tells them
/// apart.</param>
/// <param name="Refusal">Why the move was refused, in words, or null when there
/// was nothing to refuse.</param>
/// <param name="NextStatuses">Where the entry may go from
/// <paramref name="Status"/>, off the module's own graph. Present on every
/// answer rather than only on a refusal: a session that has just started work
/// wants to know that <c>done</c> is the next step as much as one that was
/// stopped wants to know why.</param>
public sealed record TransitionPayload(
    Guid Id,
    string Status,
    bool Changed,
    string? Refusal,
    IReadOnlyList<string> NextStatuses);

/// <summary>
/// Whether an entry is marked blocked after a <c>set_blocked</c> call, and
/// whether the call changed anything.
/// </summary>
/// <param name="Status">The lifecycle status, unchanged by the call and reported
/// so a session can see that it was: marking an entry blocked is not a status
/// move.</param>
/// <param name="BlockedSince">The day the entry was marked blocked, or null when
/// it is not marked. An entry that was already marked keeps its original
/// day.</param>
/// <param name="Changed">False when the entry was already where the call asked —
/// the call was then a read, and nothing was saved.</param>
public sealed record BlockedPayload(
    Guid Id,
    string Title,
    string Status,
    DateOnly? BlockedSince,
    bool Changed);

/// <summary>
/// A note left on an entry, and the sub-items that survived it.
/// </summary>
/// <param name="SubItems">How many the entry has now. Reported because the
/// failure this tool's construction guards against — rewriting the entry's own
/// prose and taking its steps with it — is invisible in a success message, and
/// a session that appended one line has a right to see that it cost nothing.</param>
public sealed record CommentPayload(Guid Id, string Title, string Status, int SubItems);

/// <summary>
/// The external object an entry's work produced, recorded against the entry.
/// </summary>
/// <param name="TargetType">The vocabulary this context keeps for what was
/// linked — <c>pull-request</c> here, never <c>issue</c>, which is a different
/// object with its own screen reading it.</param>
public sealed record LinkPayload(Guid Id, string Repository, string ExternalId, string TargetType);

/// <summary>
/// The AI session recorded against an entry.
/// </summary>
/// <param name="AlreadyLinked">True when the entry already named this session and
/// nothing was written, so a session that records itself again learns it was a
/// no-op rather than wondering whether it now appears twice.</param>
public sealed record SessionLinkPayload(Guid Id, string Repository, string SessionId, bool AlreadyLinked);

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
