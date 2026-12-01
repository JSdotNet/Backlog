using System.ComponentModel;

using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Results;

using ModelContextProtocol.Server;

namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// The operations a session performs on the tracker: find the entry it is about
/// to work on, read it, move it along the lifecycle, mark it blocked or unblock
/// it, leave a note on it, record the pull request its work produced, file a new
/// one, and say which Devbook pages and chapters it is about.
/// <para>
/// <b>A second class rather than six more methods on <see cref="WorkTools"/>.</b>
/// That class's own doc says what it is: "one read: the entries, narrowed two
/// ways". These are not a narrowing of anything and four of them write, so
/// putting them there would make its description false about half its surface —
/// and a tool class's description is what a model reads to decide what it is
/// looking at.
/// </para>
/// <para>
/// <b>Their own group, behind no key.</b> These are registered as their own
/// <see cref="BacklogMcpTools.McpToolGroup"/>, always listed as
/// <see cref="BacklogMcpTools.Work"/> is: the backlog is not switchable.
/// </para>
/// <para>
/// <b>There is no delete tool, and its absence is a decision.</b>
/// <see cref="ITaskItems.DeleteAsync"/> exists and is never reached from this
/// assembly. A session that has misunderstood an instruction can undo a status
/// change, a comment and a link by making the opposite request; a deleted entry
/// is gone from every device the moment the tombstone replicates, and no
/// sequence of tool calls brings it back — only a person restoring the change
/// set in the Changes surface does. <c>TrackerToolsTests</c> holds the
/// absence rather than leaving it to be noticed.
/// </para>
/// <para>
/// <b>An instance per call</b>, for the reason <see cref="WorkTools"/> states at
/// length: <c>ITaskItems</c> is registered <c>AddScoped</c> and the SDK builds
/// this class out of the request's own scope on every invocation. Nothing here
/// may be held on a singleton.
/// </para>
/// </summary>
/// <param name="entries">The Tasks port. Every write in this class goes through
/// it, and every one of those goes through the text grammar — local ADR 0002 put
/// the whole use-case surface behind one grammar, so a tool that set a field
/// would be a second place an entry is decided.</param>
/// <param name="repositories">Where an <c>owner/name</c> becomes a repository
/// this product knows. Resolved, never registered (ADR 0012 §4).</param>
/// <param name="devbookReferences">What an entry's Devbook references point at,
/// resolved in the repository a call names. Tasks' own port, so this class still
/// sees no Devbook type.</param>
/// <param name="clock">Where "today" comes from when a comment is dated.
/// Defaulted rather than required because the solution registers no
/// <see cref="TimeProvider"/> in the container the tools are built from — the
/// one registration that exists is <c>TryAddSingleton</c> inside the Cosmos
/// replica wiring, which a desktop without sync never runs. The default is the
/// shape every other adapter here uses for the same reason (
/// <c>DevbookAnnotationStore</c>, <c>GhCliAccountSource</c>,
/// <c>GitHubSettingsStore</c>): optional, so a test can pin the date, and
/// <see cref="TimeProvider.System"/> when nobody does.</param>
/// <param name="sessionRequests">The session request queue (local ADR 0038), which
/// <c>link_session</c> tells that a session picked its entry up. Optional, like
/// <paramref name="clock"/>, so a host without the queue still links sessions.</param>
/// <param name="features">The feature switches; the queue is told only while
/// <c>session-requests</c> is on. Null reads as on, for a test that passes a queue.</param>
[McpServerToolType]
public sealed class TrackerTools(
    ITaskItems entries,
    IRepositoryDirectory repositories,
    IDevbookReferenceResolver devbookReferences,
    TimeProvider? clock = null,
    ISessionRequestStore? sessionRequests = null,
    IAppFeatureSettings? features = null,
    IAgentSessionSource? sessions = null)
{
    internal const string FindItem = "find_item";
    internal const string ReadItem = "read_item";
    internal const string Transition = "transition";
    internal const string SetBlocked = "set_blocked";
    internal const string Comment = "comment";
    internal const string LinkChange = "link_change";
    internal const string LinkSession = "link_session";
    internal const string CreateItem = "create_item";
    internal const string SetDevbookReferences = "set_devbook_references";
    internal const string ListDevbookReferences = "list_devbook_references";

    /// <summary>
    /// What a comment records in the entry's usage history.
    /// <para>
    /// A constant rather than a literal at the call site, and the same shape
    /// <c>TasksCopilotCli.UsageAction</c> uses: usage actions are read back as a
    /// set, so a value spelled at its only call site is a value that becomes two
    /// values the day a second caller appears.
    /// </para>
    /// </summary>
    internal const string CommentUsageAction = "mcp-comment";

    /// <summary>
    /// What every write's <c>expectedUpdatedAt</c> says to a model. One wording for
    /// all of them, so the contract reads the same wherever a session meets it.
    /// </summary>
    internal const string ExpectedUpdatedAtDescription =
        "Optional. The updatedAt read_item answered, when your change is built on that read. If the entry was "
        + "saved since, nothing is written and the call is refused with tasks.stale_write: read the entry again "
        + "and redo the change on what you read. Omitted, the change applies to the entry as it stands when the "
        + "call reads it, and is still refused the same way if the entry is saved during the call.";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    [McpServerTool(Name = FindItem, Title = "Find one backlog entry", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "The one backlog entry matching exactly one selector - its id, the repository and number of an external "
        + "object linked to it, or its whole title - optionally narrowed by status, repository or tag. Answers with "
        + "one entry or refuses; it never chooses between two matches. Read-only.")]
    public async Task<EntryRefPayload> FindItemAsync(
        [Description("Selector. The entry's own id, as a GUID.")]
        Guid? id = null,
        [Description(
            "Selector, with externalId. The repository an external object was linked under, in owner/name form, "
            + "exactly as the link recorded it.")]
        string? repoId = null,
        [Description("Selector, with repoId. The number or key of the linked object, e.g. an issue number.")]
        string? externalId = null,
        [Description(
            "Selector. The entry's whole title. Matched trimmed and without regard to case, never as a substring.")]
        string? title = null,
        [Description("Optional filter. A status token: draft, ready, in-progress, done or archived.")]
        string? status = null,
        [Description("Optional filter. The repository in owner/name form, e.g. JSdotNet/Backlog.")]
        string? repository = null,
        [Description("Optional filter. A tag the entry carries, without its # sigil.")]
        string? tag = null,
        CancellationToken cancellationToken = default)
    {
        var selector = Selector(id, repoId, externalId, title);
        var wanted = status is null ? null : (EntryStatus?)ParseStatus(status);

        // Resolved before the backlog is read, so an owner/name nobody registered
        // is the same refusal here as in every other tool rather than an empty
        // list that reads as "no such entry".
        var scope = string.IsNullOrWhiteSpace(repository)
            ? null
            : RepositoryScope.Resolve(repositories, repository).ValueOrThrow();

        var all = await entries.ListAsync(cancellationToken).ConfigureAwait(false);

        var matched = all
            .Where(selector)
            .Where(entry => wanted is null || entry.Status == wanted)
            .Where(entry => scope is null
                || (entry.RepoIds is { } ids && ids.Contains(scope.Id, StringComparer.OrdinalIgnoreCase)))
            .Where(entry => string.IsNullOrWhiteSpace(tag)
                || entry.Tags.Any(carried => string.Equals(carried.Trim(), tag.Trim(), StringComparison.OrdinalIgnoreCase)))
            .OrderBy(entry => entry.Order)
            .ToList();

        if (matched.Count == 0)
        {
            throw RepositoryScope.Failure(Error.NotFound(
                "item.not_found",
                "No backlog entry matches that selector and those filters."));
        }

        // Never the first of several. A session asking to move "the entry called
        // Fix the parser" when there are two of them has not said which piece of
        // work it means, and picking one is a guess whose consequence is a status
        // change on somebody else's entry. The candidates come back so the next
        // call can be made by id, which is the one selector that cannot be
        // ambiguous.
        if (matched.Count > 1)
        {
            var candidates = string.Join("; ", matched.Select(entry => $"{entry.Id} {entry.Title}"));

            throw RepositoryScope.Failure(Error.Conflict(
                "item.ambiguous",
                $"{matched.Count} backlog entries match. Ask again with one of these ids: {candidates}."));
        }

        return Reference(matched[0]);
    }

    [McpServerTool(Name = ReadItem, Title = "Read a backlog entry", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "One backlog entry as its markdown, metadata line and sub-items included - byte for byte what the app "
        + "would save - plus the Devbook pages and chapters it points at, which are not part of the markdown - and "
        + "updatedAt, the version read: hand it back to a write tool as expectedUpdatedAt so the write is refused "
        + "if the entry changed since. Read-only.")]
    public async Task<EntryTextPayload> ReadItemAsync(
        [Description("The entry's id, as a GUID. find_item is how you get one.")]
        Guid id,
        CancellationToken cancellationToken = default)
    {
        // The version before the entry, so a save landing between the two reads
        // leaves the answer pinned to the older version: a write built on it is
        // refused rather than allowed to overwrite the save it never saw.
        var version = await entries.GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false);
        var entry = await RequireAsync(id, cancellationToken).ConfigureAwait(false);

        // ToRawText and not the Body alone. The body omits the title and the
        // metadata line, so a session editing what it was given here would hand
        // back an entry with no status, no priority and no repository - and the
        // grammar would read that as an edit that removed them.
        return new EntryTextPayload(
            entry.Id,
            entry.Title,
            EnumMap.ToWire(entry.Status),
            EntryTextParser.ToRawText(entry),
            entry.DevbookReferences)
        {
            WaitingFor = entry.WaitingFor?.Who,
            FollowUpOn = entry.WaitingFor?.FollowUpOn,
            UpdatedAt = version
        };
    }

    /// <summary>
    /// Moves an entry along the lifecycle, or explains why it stayed.
    /// <para>
    /// <b>A refusal is an answer.</b> It comes back as a
    /// <see cref="TransitionPayload"/> carrying the status the entry kept and
    /// where it may go instead, not as an <see cref="ModelContextProtocol.McpException"/>
    /// — the same way an unknown repository is an ordinary answer. A jump the
    /// lifecycle does not draw is not a malformed request or a broken tool; it is
    /// the graph doing its job, and a session that meets it has a next move to
    /// make rather than a failure to report.
    /// </para>
    /// <para>
    /// <b>The graph is asked before anything is rewritten.</b> The save path
    /// applies status through <c>TaskItem.SetStatus</c>, which walks past the
    /// graph on purpose — a person's typed <c>!done</c> is an edit. So the refusal
    /// is this tool's to make, and it has to be made first: a rewrite followed by
    /// a check would have already written the entry it was about to refuse.
    /// </para>
    /// </summary>
    [McpServerTool(Name = Transition, Title = "Move a backlog entry along its lifecycle", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Moves one backlog entry to a status the lifecycle allows from where it stands. A move the lifecycle does "
        + "not draw changes nothing and comes back with the status the entry kept and the moves that were legal. "
        + "Sub-items are left alone.")]
    public async Task<TransitionPayload> TransitionAsync(
        [Description("The entry's id, as a GUID.")]
        Guid id,
        [Description("The status to move to: draft, ready, in-progress, done or archived.")]
        string status,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        [Description(ExpectedUpdatedAtDescription)]
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
    {
        var (entry, version) = await ReadPinnedAsync(id, expectedUpdatedAt, cancellationToken).ConfigureAwait(false);
        var target = ParseStatus(status);

        if (!EntryStatusFlow.IsAllowed(entry.Status, target))
        {
            return Standing(
                entry.Id,
                entry.Status,
                changed: false,
                $"A {EnumMap.ToWire(entry.Status)} entry cannot move straight to {EnumMap.ToWire(target)}.");
        }

        // Allowed, and already there. EntryStatusFlow lets a status reach itself
        // so that a repeated request is an answer rather than an error, and the
        // honest answer is "nothing happened": saving would restamp the entry,
        // which is a change every other device would pull, for an edit nobody
        // made. This is what makes the tool idempotent in the sense the hint
        // claims - the second call is a read.
        if (entry.Status == target) return Standing(entry.Id, entry.Status, changed: false, refusal: null);

        // cascadeSubItems stays false. The pane cascades when a person ticks the
        // entry itself, because that is a person saying they are finished with
        // the whole of it; a session moving an entry to in-progress is saying
        // where the work is, and silently marking every step done would destroy
        // the record of which ones actually were.
        var rewritten = EntryTextParser.WithStatus(EntryTextParser.ToRawText(entry), target);

        var saved = await SavePinnedAsync(entry, rewritten, version, cancellationToken).ConfigureAwait(false);

        var result = saved.ValueOrThrow();

        return Standing(result.Entry.Id, result.Entry.Status, changed: true, refusal: null);
    }

    /// <summary>
    /// Marks an entry blocked by hand, or unblocks it.
    /// <para>
    /// <b>This is the stored block, not the derived one.</b> The lifecycle is left
    /// exactly where it was, and so is the Blocked readiness a chain of
    /// <c>after:</c> tokens derives — that one is worked out from the other entries
    /// and never stored (<c>.devbook/domain/work/domain.task.md#readiness</c>), where
    /// this is a person or a session saying something outside the backlog is in
    /// the way. So there is no graph to consult and no refusal to make: any entry
    /// can be marked and any marked entry unblocked.
    /// </para>
    /// <para>
    /// <b>Written through the grammar, like every other write here.</b> The mark is
    /// a <c>blocked:</c> token on the metadata line, so the tool rewrites the text
    /// and saves it through the same port <see cref="TransitionAsync"/> uses. The
    /// day is the local date off the injected clock, the way a comment is dated.
    /// </para>
    /// <para>
    /// <b>Idempotent in the sense the hint claims.</b> Asking for the state an
    /// entry already has is a read: nothing is saved, and an entry already marked
    /// keeps the day it was marked rather than being re-dated — "since when" would
    /// otherwise mean "since a session last asked".
    /// </para>
    /// </summary>
    [McpServerTool(Name = SetBlocked, Title = "Mark a backlog entry blocked, or unblock it", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Marks one backlog entry blocked as of today, or unblocks it. Use it when something outside the backlog is "
        + "in the way; waiting on another entry is said with that entry's id instead. The status, the sub-items and "
        + "the dependencies are left alone. Asking for the state the entry already has changes nothing, and an "
        + "entry already marked keeps its day.")]
    public async Task<BlockedPayload> SetBlockedAsync(
        [Description("The entry's id, as a GUID.")]
        Guid id,
        [Description("True to mark the entry blocked, false to unblock it.")]
        bool blocked,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        [Description(ExpectedUpdatedAtDescription)]
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
    {
        var (entry, version) = await ReadPinnedAsync(id, expectedUpdatedAt, cancellationToken).ConfigureAwait(false);

        // Already where the call asked. Saving anyway would restamp the entry and
        // push an edit nobody made to every other device - and on the marking side
        // it would re-date a block that already had its day.
        if ((entry.BlockedSince is not null) == blocked)
        {
            return new BlockedPayload(entry.Id, entry.Title, EnumMap.ToWire(entry.Status), entry.BlockedSince, Changed: false);
        }

        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var rewritten = EntryTextParser.WithBlocked(EntryTextParser.ToRawText(entry), blocked ? today : null);

        var saved = await SavePinnedAsync(entry, rewritten, version, cancellationToken).ConfigureAwait(false);

        var result = saved.ValueOrThrow().Entry;

        return new BlockedPayload(result.Id, result.Title, EnumMap.ToWire(result.Status), result.BlockedSince, Changed: true);
    }

    /// <summary>
    /// Appends a dated line to an entry's own prose, leaving its steps where they
    /// are.
    /// <para>
    /// <b>The text is rebuilt rather than written through a note-scoped
    /// helper.</b> <c>EntryTextParser.WithNote</c> was deliberately deleted, and
    /// the comment standing in its place says why: a writer scoped to the note
    /// region "would be a supported-looking way to discard half of" an entry
    /// whose body is a block over the whole document. So <see cref="TaskComments"/> cuts the parent
    /// block out with <c>GetParentText</c>, appends to that, and splices it back
    /// with <c>ReplaceParentText</c> — the pair that is defined in terms of each
    /// other and therefore cannot disagree about where the sub-items start.
    /// <c>A_comment_keeps_every_sub_item</c> is the assertion, because the failure
    /// this shape avoids is silent: the save succeeds and the steps are gone.
    /// </para>
    /// <para>
    /// <b>The usage event is recorded after the save, not instead of it.</b>
    /// Acceptance asks for both: the note is what a person reads, the usage event
    /// is what the entry's history shows. Recording usage on a save that failed
    /// would claim the entry was used for something it never was.
    /// </para>
    /// </summary>
    [McpServerTool(Name = Comment, Title = "Comment on a backlog entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Appends a dated line to one backlog entry's notes and records that the entry was used. Sub-items and "
        + "everything already written are kept. Calling it twice leaves two lines.")]
    public async Task<CommentPayload> CommentAsync(
        [Description("The entry's id, as a GUID.")]
        Guid id,
        [Description(
            "What to record, as prose. It is dated for you. It may run to several lines, but no line may be a "
            + "markdown heading, a `- [ ]` checklist item or a ``` fence - those are how the entry's own structure "
            + "is written, and a comment carrying one is refused rather than allowed to rewrite the entry.")]
        string text,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        [Description(ExpectedUpdatedAtDescription)]
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
    {
        // Pinned to the version read before the comment rule reads the entry, so a
        // save landing in between refuses the comment rather than being rebuilt over.
        var version = expectedUpdatedAt
            ?? await entries.GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false);

        // Written through the one comment rule Tasks publishes, which the
        // Inbox's "merge into a task" writes through as well.
        var commented = await entries
            .CommentAsync(id, text, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime), CommentUsageAction, version, cancellationToken)
            .ConfigureAwait(false);

        var result = commented.ValueOrThrow();

        return new CommentPayload(
            result.Id,
            result.Title,
            EnumMap.ToWire(result.Status),
            result.TotalSubItems);
    }

    /// <summary>
    /// Records that the work on an entry opened a pull request.
    /// <para>
    /// <b>Not idempotent, and the hint says so.</b>
    /// <c>TaskItem.AddProjectionRef</c> appends without looking at what is
    /// already there, so linking the same pull request twice leaves two identical
    /// projections on the entry. The honest hint is the one that matches the
    /// aggregate; claiming idempotency here would invite a client to retry a call
    /// whose retry is a second row.
    /// </para>
    /// <para>
    /// <b>The target type is <c>pull-request</c>, never <c>issue</c>.</b>
    /// <c>TasksIssues.FindLink</c> filters projections on
    /// <see cref="EntryProjectionDto.IssueTargetType"/>, so a pull request
    /// recorded under that value would show the detail pane a GitHub issue number
    /// that is a different object, and would take away its offer to file the
    /// issue that was never filed.
    /// </para>
    /// </summary>
    [McpServerTool(Name = LinkChange, Title = "Link a pull request to a backlog entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Records the pull request one backlog entry's work produced, against that entry. Not idempotent: linking "
        + "the same pull request twice records it twice.")]
    public async Task<LinkPayload> LinkChangeAsync(
        [Description("The entry's id, as a GUID.")]
        Guid id,
        [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
        string repository,
        [Description("The pull request number, e.g. 582.")]
        string externalId,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        [Description(ExpectedUpdatedAtDescription)]
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
    {
        var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();
        var number = (externalId ?? string.Empty).Trim();

        if (number.Length == 0)
        {
            throw RepositoryScope.Failure(Error.Validation(
                "change.required",
                "A pull request number is required."));
        }

        // The entry's existence is the module's answer rather than a read of our
        // own: LinkToIssueAsync already refuses a missing id with
        // `entry.not_found`, and a pre-read here would be a second opinion about
        // the same fact that could disagree with it under a concurrent delete.
        var linked = await (expectedUpdatedAt is { } version
                ? entries.LinkToIssueAsync(id, scope.Id, number, EntryProjectionDto.PullRequestTargetType, version, cancellationToken)
                : entries.LinkToIssueAsync(id, scope.Id, number, EntryProjectionDto.PullRequestTargetType, cancellationToken))
            .ConfigureAwait(false);

        var entry = linked.ValueOrThrow();

        return new LinkPayload(entry.Id, scope.Id, number, EntryProjectionDto.PullRequestTargetType);
    }

    /// <summary>
    /// Records the AI session that is working on an entry, so the entry can open it.
    /// <para>
    /// <b>Idempotent, unlike <see cref="LinkChangeAsync"/>.</b> A session records
    /// itself at the start of its work and may well be resumed, handed off or
    /// re-pasted the same entry, and every one of those would otherwise stack a
    /// second identical session on the entry. So the entry is read first and a
    /// session it already names is answered with <c>AlreadyLinked</c> rather than
    /// written again. Two different sessions on one entry are two links: an entry
    /// worked across sessions was worked in each of them.
    /// </para>
    /// </summary>
    [McpServerTool(Name = LinkSession, Title = "Link an AI session to a backlog entry", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description(
        "Records the AI session working on one backlog entry, so the entry can open that session. Call it once "
        + "the work starts. Idempotent: a session the entry already names is not recorded twice.")]
    public async Task<SessionLinkPayload> LinkSessionAsync(
        [Description("The entry's id, as a GUID.")]
        Guid id,
        [Description("The repository in owner/name form, e.g. JSdotNet/Backlog.")]
        string repository,
        [Description("The host's id for this session - for Claude Code, the session id its transcript is named after.")]
        string sessionId,
        [Description(ExpectedUpdatedAtDescription)]
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
    {
        var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();
        var given = (sessionId ?? string.Empty).Trim();

        if (given.Length == 0)
        {
            throw RepositoryScope.Failure(Error.Validation(
                "session.required",
                "A session id is required."));
        }

        // The transcript id is the key; a Claude desktop app id is an alias of it.
        var aliases = await new DesktopSessionIds(sessions).AliasesAsync(given, cancellationToken).ConfigureAwait(false);
        var session = aliases[0];

        var (existing, version) = await ReadPinnedAsync(id, expectedUpdatedAt, cancellationToken).ConfigureAwait(false);

        if (existing.Projections.Any(p =>
                string.Equals(p.TargetType, EntryProjectionDto.SessionTargetType, StringComparison.OrdinalIgnoreCase)
                && aliases.Contains((p.ExternalId ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)))
        {
            await LinkSessionRequestsAsync(existing, aliases, cancellationToken).ConfigureAwait(false);

            return new SessionLinkPayload(existing.Id, scope.Id, session, AlreadyLinked: true);
        }

        var linked = await (version is { } pinned
                ? entries.LinkToIssueAsync(id, scope.Id, session, EntryProjectionDto.SessionTargetType, pinned, cancellationToken)
                : entries.LinkToIssueAsync(id, scope.Id, session, EntryProjectionDto.SessionTargetType, cancellationToken))
            .ConfigureAwait(false);

        var entry = linked.ValueOrThrow();

        await LinkSessionRequestsAsync(entry, aliases, cancellationToken).ConfigureAwait(false);

        return new SessionLinkPayload(entry.Id, scope.Id, session, AlreadyLinked: false);
    }

    /// <summary>
    /// Moves the session request this link answers to Linked (local ADR 0038 §3): an
    /// entry request on this entry, or a plan request for a plan the entry belongs to,
    /// that a dispatcher reported as Started with this very session. A link already
    /// recorded still tells the queue, because the request may have been reported
    /// after the session first linked itself. A request is stored under the transcript id
    /// once the dispatcher's report resolves to one, and under the Claude desktop app's id
    /// (<c>local_…</c>) when it was reported before the desktop record named its session,
    /// or before the transcript id was canonical, so the queue is told under every id the
    /// session is known by, the canonical one first.
    /// </summary>
    private async Task LinkSessionRequestsAsync(TaskItemDto entry, IReadOnlyList<string> aliases, CancellationToken cancellationToken)
    {
        if (sessionRequests is null) return;
        if (features is not null && !features.IsEnabled(SessionFeatures.SessionRequests)) return;

        // The plan an entry belongs to is its import plan and any `+plan` tag it
        // carries; an ordinary tag names no plan.
        IReadOnlyCollection<string> plans =
        [
            .. entry.Tags.Where(tag => tag.StartsWith('+'))
                .Append(entry.ImportPlanId ?? string.Empty)
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
        ];

        foreach (var alias in aliases)
            await sessionRequests.LinkAsync(entry.Id, plans, alias, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Files a new entry from a block of entry markdown.
    /// <para>
    /// <b>The text is the entry, so the text is the argument.</b> There is no
    /// title parameter and no status parameter: <c>SaveFromTextAsync</c> with a
    /// null id is the one way an entry is created in this product, and a tool
    /// taking fields would be a second grammar for what an entry is — the exact
    /// thing local ADR 0002 rules out. A block with no title comes back as the
    /// module's own validation error, unaltered.
    /// </para>
    /// <para>
    /// <b><paramref name="repository"/> is a default and not an override</b>,
    /// which is the rule <c>ImportPlanCommand</c> already applies to the Import
    /// dialog's target repository: it reaches an entry whose own text names no
    /// <c>repo:</c>, and an entry that names one keeps what it says. A session
    /// that pasted a plan item complete with its repository token should not have
    /// that token rewritten by an argument it supplied for the entries that had
    /// none.
    /// </para>
    /// </summary>
    [McpServerTool(Name = CreateItem, Title = "Create a backlog entry", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Files a new backlog entry from a block of entry markdown - a `# Title` line, an optional metadata line of "
        + "`task` `*high` `!ready` tokens, prose, and `##` headings for steps. Every metadata token is wrapped in "
        + "its own backticks; a line of bare tokens is refused, since it would be saved as prose. A plan entry "
        + "carries its plan tag on the metadata line as `+plan` and names its plan item with `id:<slug>`. "
        + "Appended to the end of the backlog. Not idempotent: calling it twice files two entries.")]
    public async Task<EntryRefPayload> CreateItemAsync(
        [Description(
            "The entry as markdown, starting with a `# Title` line, then optionally a metadata line whose tokens are "
            + "each in backticks, e.g. `prompt` `!ready` `+plan` `id:<slug>` `effort:3` - the plan tag as `+plan`, "
            + "the plan item as `id:<slug>`.")]
        string rawText,
        [Description(
            "Optional. The repository in owner/name form to file it against, applied only when the text names no "
            + "`repo:` token of its own.")]
        string? repository = null,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var text = rawText ?? string.Empty;

        // Refused before anything is resolved or counted, the way Import refuses
        // before resolution. The grammar reads a bare-token line as prose, so saving
        // it would file the entry without its plan tag, id or type and with no word
        // said; a session can retry in one step with the rewrite.
        if (EntryTextParser.BareMetadataLine(text) is { } rewrite)
        {
            throw RepositoryScope.Failure(Error.Validation(
                TaskEntryErrorCodes.MetadataLineNotBackticked,
                "The line after the title is a metadata line written without backticks, so it would be saved as "
                + "prose and the entry would lose its type, status, plan tag and id. Wrap every token in its own "
                + $"backticks and send it again: {rewrite}"));
        }

        var scope = string.IsNullOrWhiteSpace(repository)
            ? null
            : RepositoryScope.Resolve(repositories, repository).ValueOrThrow();

        var count = await entries.CountAsync(cancellationToken).ConfigureAwait(false);

        if (scope is not null && (EntryTextParser.Parse(text).RepoIds ?? []).Count == 0)
        {
            text = EntryTextParser.WithRepoIds(text, [scope.Id]);
        }

        // The count and not the highest order plus one. Order is a rank the pane
        // rewrites wholesale on a drag, so what "append" means is "after
        // everything currently listed" - and a new entry the person has not
        // ranked belongs at the bottom, not wherever an old gap in the numbering
        // happens to put it.
        var saved = await entries
            .SaveFromTextAsync(null, text, count, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return Reference(saved.ValueOrThrow().Entry);
    }

    /// <summary>
    /// Replaces the Devbook pages and chapters an entry points at, and answers
    /// them resolved.
    /// <para>
    /// <b>The whole list, every time.</b> The list sent is the list the entry
    /// keeps — an empty one clears it — so a session adds a reference by sending
    /// the ones it read from <see cref="ListDevbookReferencesAsync"/> with the new
    /// one appended. A tool per reference would make "the entry is about these"
    /// a sequence of calls that can stop halfway.
    /// </para>
    /// <para>
    /// <b>Existence is not checked on write</b>, by the module rather than by this
    /// tool: a reference outlives a rename of the chapter it names. So the answer
    /// is resolved after the write, and a broken reference comes back marked as
    /// one in the same call rather than being refused or silently kept. A value
    /// that names no page at all is the module's validation error, unaltered.
    /// </para>
    /// <para>
    /// Idempotent: the same list twice is the same entry. Not destructive in the
    /// hint's sense — nothing is deleted, and the list it replaced is one
    /// <see cref="ListDevbookReferencesAsync"/> away before the call.
    /// </para>
    /// </summary>
    [McpServerTool(Name = SetDevbookReferences, Title = "Set the Devbook references of a backlog entry", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = true)]
    [Description(
        "Replaces the whole list of Devbook pages and chapters one backlog entry points at, and answers the list "
        + "resolved. Send every reference the entry should keep - an empty list clears them; to add one, send the "
        + "current list (list_devbook_references) with it appended. Existence is not checked on write: a reference "
        + "to a page or heading that is not there is kept and comes back with a broken state. A part of a journey "
        + "is referenced as <context>/scenarios.md#<part> and comes back with its run state, as list_devbook_references "
        + "answers it. A note in the person's own Brain is referenced as #brain:<path from the Brain's root>[#heading] "
        + "and comes back with scope #brain.")]
    public async Task<DevbookReferencesPayload> SetDevbookReferencesAsync(
        [Description("The entry's id, as a GUID.")]
        Guid id,
        [Description("The repository in owner/name form whose devbook the references are resolved in, e.g. JSdotNet/Backlog.")]
        string repository,
        [Description(
            "Every reference the entry should keep, in order: a repository-relative page path, optionally followed "
            + "by #heading-slug for one chapter, e.g. .devbook/domain/work/domain.task.md#task, or a Brain note as "
            + "#brain:<path>[#heading-slug], e.g. #brain:projects/sync.md. Repeats are dropped; a value with neither a "
            + "folder nor a .md ending, and a #brain: value naming no note, is refused.")]
        string[] references,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        [Description(ExpectedUpdatedAtDescription)]
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default)
    {
        // Before the write, so an owner/name nobody registered changes nothing.
        var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();

        var saved = await (expectedUpdatedAt is { } version
                ? entries.SetDevbookReferencesAsync(id, references ?? [], version, cancellationToken)
                : entries.SetDevbookReferencesAsync(id, references ?? [], cancellationToken))
            .ConfigureAwait(false);

        // What the entry kept, not what was sent: the module drops repeats and
        // normalises spellings, and the answer has to describe the entry.
        return await ResolvedAsync(saved.ValueOrThrow(), scope, cancellationToken).ConfigureAwait(false);
    }

    [McpServerTool(Name = ListDevbookReferences, Title = "List the Devbook references of a backlog entry", ReadOnly = true, Idempotent = true, OpenWorld = true)]
    [Description(
        "The Devbook pages and chapters one backlog entry points at, each resolved against the repository's "
        + "devbook as it stands now: chapter or page when found, with its title and the chapter's status; "
        + "unknown-heading, unknown-page or outside-devbook when the link is broken - a chapter renamed since, "
        + "a page that is gone, a path under no devbook folder; unverified when the devbook could not be read. "
        + "A reference to a journey part (scenarios.md#<part>), a whole journey (scenarios.md#<journey>), a whole "
        + "scenarios file, or a requirement whose "
        + "Proved by: lines name parts carries parts: each part's run state (passed, failed, stale, never-run) and "
        + "last run; acceptance counts them and says proved when every part passed on a current signature. "
        + "Proved never changes the entry's status. A reference written #brain:<path>[#heading] is a note in the "
        + "person's own Brain, never looked up in the repository: it carries scope #brain and path, the note's path "
        + "from the Brain's root - read it with read_knowledge_chapter, repository #brain and that path as chapterPath; "
        + "page or chapter when this device's Brain holds it, unknown-page or unknown-heading when it does not, "
        + "unverified where no Brain is readable here. Read-only.")]
    public async Task<DevbookReferencesPayload> ListDevbookReferencesAsync(
        [Description("The entry's id, as a GUID.")]
        Guid id,
        [Description("The repository in owner/name form whose devbook the references are resolved in, e.g. JSdotNet/Backlog.")]
        string repository,
        CancellationToken cancellationToken = default)
    {
        var scope = RepositoryScope.Resolve(repositories, repository).ValueOrThrow();
        var entry = await RequireAsync(id, cancellationToken).ConfigureAwait(false);

        return await ResolvedAsync(entry, scope, cancellationToken).ConfigureAwait(false);
    }

    private async Task<DevbookReferencesPayload> ResolvedAsync(
        TaskItemDto entry,
        TasksRepositoryRef scope,
        CancellationToken cancellationToken)
    {
        var resolved = await devbookReferences
            .ResolveAsync(scope.Alias, entry.DevbookReferences, cancellationToken)
            .ConfigureAwait(false);

        return new DevbookReferencesPayload(entry.Id, scope.Id, [.. resolved.Select(Projections.DevbookReference)])
        {
            Acceptance = Projections.Acceptance(ScenarioAcceptance.From(resolved))
        };
    }

    /// <summary>The entry, or the refusal that names the id. One read of one entry
    /// for the tools that start with "the entry you mean is this one" - never the
    /// whole backlog, mapped, to find it.</summary>
    private async Task<TaskItemDto> RequireAsync(Guid id, CancellationToken cancellationToken)
    {
        return await entries.GetAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw RepositoryScope.Failure(Error.NotFound(
                "item.not_found",
                $"No backlog entry has the id '{id}'."));
    }

    /// <summary>
    /// The entry a write is about to rebuild, and the version that write is pinned to.
    /// <para>
    /// <b>The caller's version when it gave one.</b> A change built on an earlier
    /// <c>read_item</c> is refused here, before anything is decided, once the entry has
    /// moved on: the answer a no-op would otherwise give ("already there") would be an
    /// answer about a version the caller never read. The save is pinned to it as well, so
    /// a write landing after this check is refused there; a no-op, which writes nothing,
    /// is decided on the entry read just after the check.
    /// </para>
    /// <para>
    /// <b>Otherwise the version read here, before the entry.</b> The tool rebuilds the
    /// text from its own read, and the save's handler reads again: pinning the save to
    /// this read is what stops a write landing between the two from being overwritten.
    /// Null only on a port that keeps no versions, where the save is unpinned.
    /// </para>
    /// </summary>
    private async Task<(TaskItemDto Entry, DateTimeOffset? Version)> ReadPinnedAsync(
        Guid id,
        DateTimeOffset? expectedUpdatedAt,
        CancellationToken cancellationToken)
    {
        var current = await entries.GetUpdatedAtAsync(id, cancellationToken).ConfigureAwait(false);
        var entry = await RequireAsync(id, cancellationToken).ConfigureAwait(false);

        if (expectedUpdatedAt is { } expected && current != expected)
        {
            throw RepositoryScope.Failure(StaleTaskWrites.StaleWrite);
        }

        return (entry, expectedUpdatedAt ?? current);
    }

    /// <summary>Saves the text a tool rebuilt from <paramref name="entry"/>, pinned to
    /// <paramref name="version"/> when there is one (<see cref="ReadPinnedAsync"/>).</summary>
    private Task<Result<SavedTaskDto>> SavePinnedAsync(
        TaskItemDto entry,
        string rawText,
        DateTimeOffset? version,
        CancellationToken cancellationToken) =>
        version is { } pinned
            ? entries.SaveFromTextAsync(entry.Id, rawText, entry.Order, pinned, cancellationToken)
            : entries.SaveFromTextAsync(entry.Id, rawText, entry.Order, cancellationToken: cancellationToken);

    /// <summary>
    /// Exactly one selector, as a predicate over the backlog.
    /// <para>
    /// The count is checked before anything is read, and a request naming none or
    /// two is refused with the rule spelled out rather than resolved by
    /// precedence. A tool that preferred the id when both were given would answer
    /// a question the caller did not ask, and would do it silently.
    /// </para>
    /// <para>
    /// <paramref name="repoId"/> is compared against what the projection stored
    /// rather than resolved through the directory, which is why it is a separate
    /// argument from the <c>repository</c> filter. A projection records the
    /// coordinate the link was made under; resolving it would refuse an
    /// <c>owner/name</c> the registry has since forgotten while the entry still
    /// names it, and then answer "no such entry" about an entry that is right
    /// there.
    /// </para>
    /// </summary>
    private static Func<TaskItemDto, bool> Selector(Guid? id, string? repoId, string? externalId, string? title)
    {
        var byId = id is not null;
        var byLink = !string.IsNullOrWhiteSpace(repoId) || !string.IsNullOrWhiteSpace(externalId);
        var byTitle = !string.IsNullOrWhiteSpace(title);

        if (new[] { byId, byLink, byTitle }.Count(given => given) != 1)
        {
            throw RepositoryScope.Failure(Error.Validation(
                "selector.required",
                "Name exactly one selector: id, or repoId and externalId together, or title."));
        }

        if (byId) return entry => entry.Id == id;

        if (byLink)
        {
            if (string.IsNullOrWhiteSpace(repoId) || string.IsNullOrWhiteSpace(externalId))
            {
                throw RepositoryScope.Failure(Error.Validation(
                    "selector.incomplete",
                    "repoId and externalId are one selector and have to be given together."));
            }

            // Both fields, on one projection. Matching them against the entry
            // separately would find an entry linked to issue 42 in one repository
            // and to something else in the one asked about, and call it a hit.
            return entry => entry.Projections.Any(projection =>
                string.Equals(projection.RepoId, repoId.Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(projection.ExternalId, externalId.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        // The whole title, never a substring. A substring that happens to return
        // one row today returns two the day somebody files a longer entry with
        // the same words in it, and the one it would have picked is whichever
        // sorted first. Trimmed and case-insensitive because those are typing,
        // not identity.
        return entry => string.Equals(entry.Title.Trim(), title!.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The wire token as a status, or the refusal naming it. Deliberately
    /// this assembly's error rather than the <c>FormatException</c>
    /// <see cref="EnumMap.ParseStatus"/> throws: an exception that is not an
    /// <c>McpException</c> reaches the client as a generic failure with no code in
    /// it, and "unknown status" is precisely the sort of thing a model needs told
    /// in words it can act on.</summary>
    private static EntryStatus ParseStatus(string status)
    {
        try
        {
            return EnumMap.ParseStatus(status);
        }
        catch (FormatException)
        {
            throw RepositoryScope.Failure(Error.Validation(
                "status.unknown",
                $"'{status}' is not a status. Use draft, ready, in-progress, done or archived."));
        }
    }

    /// <summary>Where an entry stands and where it may go, as the one shape both
    /// halves of <see cref="TransitionAsync"/> answer in — so a refusal and a move
    /// are the same record with different values rather than two shapes a caller
    /// has to tell apart.</summary>
    private static TransitionPayload Standing(Guid id, EntryStatus status, bool changed, string? refusal) =>
        new(
            id,
            EnumMap.ToWire(status),
            changed,
            refusal,
            [.. EntryStatusFlow.NextFrom(status).Select(EnumMap.ToWire)]);

    private static EntryRefPayload Reference(TaskItemDto entry) =>
        new(entry.Id, entry.Title, EnumMap.ToWire(entry.Status));
}
