using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Text.Json;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.Mcp;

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
/// <summary>
/// One agent session.
/// </summary>
/// <param name="Repository">What the agent recorded, and null when it recorded
/// nothing.</param>
/// <param name="ResolvedRepository">What this machine worked out from the working
/// folder lying inside a registered clone, or null
/// (.devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-resolved-repository-sits-beside-the-recorded-one).</param>
/// <param name="State">The session's state; <c>Waiting</c> while it holds an open waiting
/// question (local ADR 0094 §8), which the Manager's capacity count leaves out.</param>
/// <param name="DesktopSessionId">The Claude desktop app's id for the session — the id its
/// session tools take — where its session store holds a record on this machine, else null.
/// What the Manager matches its dispatched sessions against.</param>
public sealed record SessionPayload(
    string Id,
    string Agent,
    string Environment,
    string Title,
    string WorkingFolder,
    string? Repository,
    string? ResolvedRepository,
    string? Branch,
    DateTimeOffset? StartedAt,
    DateTimeOffset LastActivityAt,
    string State,
    int? TurnCount,
    string Origin,
    string? DesktopSessionId = null);

/// <summary>
/// The sessions this machine can describe.
/// </summary>
/// <param name="Repository">The <c>owner/name</c> the list was narrowed to, on
/// <see cref="SessionPayload.ResolvedRepository"/>, or null when it was not
/// narrowed at all.</param>
/// <param name="Count">How many sessions are in <paramref name="Sessions"/> —
/// after the filter, where there was one.</param>
/// <param name="Discovered">How many existed before the cap, over every agent and
/// every repository; not comparable with <paramref name="Count"/> under a
/// <paramref name="Repository"/> filter.</param>
/// <param name="Capped">Whether the catalog's cap took anything, never this list's
/// filtering; it stays true under a filter because the cap ran first.</param>
/// <param name="Unreadable">The sources that could not be read, by name; not
/// filtered, since such a source might have held this repository's sessions.</param>
/// <remarks>Rule: .devbook/domain/sessions/features.md#say-how-much-was-left-out</remarks>
public sealed record SessionsPayload(
    string? Repository,
    int Count,
    int Discovered,
    bool Capped,
    IReadOnlyList<string> Unreadable,
    IReadOnlyList<SessionPayload> Sessions);

/// <summary>One session request as a dispatcher sees it, the same on the wait route and
/// from every dispatcher tool (local ADR 0094 §4).</summary>
/// <param name="Id">The request's id: what the dispatcher claims and marks.</param>
/// <param name="Kind"><c>entry</c>, <c>plan</c> or <c>ship</c>.</param>
/// <param name="EntryId">The entry an entry request runs; null on a plan request.</param>
/// <param name="PlanTag">The plan a plan request runs, without its sigil; null on an
/// entry request.</param>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="CloneFolder">That repository's clone folder on this machine: where the
/// session starts.</param>
/// <param name="State"><c>requested</c>, <c>claimed</c>, <c>started</c>, <c>linked</c> or
/// <c>cancelled</c>, as it reads now; a lapsed claim reads <c>requested</c>.</param>
/// <param name="ClaimedBy">The dispatcher holding the claim, while claimed.</param>
/// <param name="LeaseEndsAt">When that claim's lease runs out, while claimed.</param>
/// <param name="SessionId">The session the dispatcher reported, once started.</param>
/// <param name="CreatedAt">When the person asked.</param>
/// <param name="Brief">The line to start the session with, built by the server from the
/// kind and the id alone. Passed on as it is; a dispatcher never writes its own.</param>
/// <param name="Ship">What a ship request names — block, pull request, head — or null on
/// any other kind.</param>
public sealed record SessionRequestPayload(
    Guid Id,
    string Kind,
    Guid? EntryId,
    string? PlanTag,
    string Repository,
    string CloneFolder,
    string State,
    string? ClaimedBy,
    DateTimeOffset? LeaseEndsAt,
    string? SessionId,
    DateTimeOffset CreatedAt,
    string Brief,
    SessionRequestShipPayload? Ship = null)
{
    /// <summary>The request as it reads at <paramref name="now"/>.</summary>
    public static SessionRequestPayload From(SessionRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);

        var state = request.StateAt(now);
        var claimed = state == SessionRequestState.Claimed;

        return new SessionRequestPayload(
            request.Id,
            WireName(request.Kind),
            request.EntryId,
            request.PlanTag,
            request.Repository,
            request.CloneFolder,
            WireName(state),
            claimed ? request.ClaimedBy : null,
            claimed ? request.LeaseEndsAt : null,
            request.SessionId,
            request.CreatedAt,
            SessionRequests.BriefFor(request),
            request.Ship is { } ship ? new SessionRequestShipPayload(ship.Block, ship.PullRequest, ship.Head) : null);
    }

    /// <summary>A kind or state as the wire spells it: its member name, lower-cased.</summary>
    public static string WireName<TEnum>(TEnum value)
        where TEnum : struct, Enum => value.ToString().ToLowerInvariant();
}

/// <summary>What a <c>ship</c> request names (local ADR 0094 §2), for the dispatcher's
/// session title: the brief already carries all three, and nothing else of the pull
/// request.</summary>
/// <param name="Block">The delivery block the brief runs.</param>
/// <param name="PullRequest">The pull request's number.</param>
/// <param name="Head">The head commit the event saw.</param>
public sealed record SessionRequestShipPayload(string Block, int PullRequest, string Head);

/// <summary>What <c>claim_session_request</c> answered.</summary>
/// <param name="Claimed">Whether this dispatcher now holds the request under the
/// 2-minute lease. False when it was taken — claimed, started, linked or cancelled
/// already — and then the dispatcher leaves it alone.</param>
/// <param name="Refusal">Why it was not claimed, or null.</param>
/// <param name="Request">The request as it now stands.</param>
public sealed record SessionRequestClaimPayload(bool Claimed, string? Refusal, SessionRequestPayload Request);

/// <summary>What <c>mark_session_request</c> answered.</summary>
/// <param name="Outcome"><c>started</c> or <c>released</c>, as asked.</param>
/// <param name="Marked">Whether the request moved. False when this dispatcher does not
/// hold the claim — its lease ran out, or another dispatcher holds it.</param>
/// <param name="Refusal">Why it did not move, or null.</param>
/// <param name="Request">The request as it now stands.</param>
public sealed record SessionRequestMarkPayload(string Outcome, bool Marked, string? Refusal, SessionRequestPayload Request);

/// <summary>What <c>list_session_requests</c> answered: the requests, oldest first.</summary>
/// <param name="Paused">Whether the person has paused the queue. While it is, every claim
/// is refused and the wait route hands out no request, so a dispatcher ends its turn.</param>
/// <param name="State">The state the list was narrowed to, or null for every request.</param>
/// <param name="KillSwitch">Whether the kill switch is on (local ADR 0094 §20): every claim is
/// refused until the person clears it.</param>
/// <param name="PausedRepositories">The repositories paused after three failed sessions in a
/// row (local ADR 0094 §19): a claim of one of their requests is refused until the person
/// resumes it. Empty when none is, or the host reads no limits.</param>
public sealed record SessionRequestsPayload(
    bool Paused,
    string? State,
    int Count,
    IReadOnlyList<SessionRequestPayload> Requests,
    bool KillSwitch = false,
    IReadOnlyList<PausedRepositoryPayload>? PausedRepositories = null);

/*
    The delivery surface's answers, and the three shapes its one rich argument
    takes.

    Inputs get project-local records here for the same reason answers do. The
    preamble above argues it about answers because that was all this file held,
    but the hazard is the argument's: a module DTO accepted as a tool parameter
    is a published schema a caller has already been given, and the module is free
    to reshape it for its own screens. An engine that wrote `update_stage` against
    last month's schema is exactly the caller that cannot be told it moved.
*/

/// <summary>What <c>open_dashboard</c> answered.</summary>
/// <param name="Activation">The member name of the activation — <c>Available</c>,
/// <c>Unattached</c> or <c>Disabled</c> — never its ordinal.</param>
/// <param name="Answer">The sentence to report, already written for a person.
/// It carries the reason an unattached or switched-off surface gives, which is
/// the part a caller is expected to pass on rather than summarize.</param>
public sealed record SurfaceOpenedPayload(string Activation, string Answer);

/// <summary>What <c>start_run</c> answered.</summary>
/// <param name="Resumed">True when this reattached to a run already under way
/// rather than starting one. A caller that ignores it restarts a flow from its
/// first stage and redoes work the run has already recorded as done.</param>
/// <param name="SessionTitle">A title the host may set on the session, where the
/// run has one to suggest, else null.</param>
public sealed record RunStartedPayload(string RunId, bool Resumed, string? SessionTitle)
{
    /// <summary>What the run was pinned on, when it started on a factory configuration: the
    /// version, lane, target branch and level, and the first step (local ADR 0094 §22). Left out
    /// of the answer for a run that follows the built-in order.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public System.Text.Json.Nodes.JsonObject? Sequencer { get; init; }
}

/// <summary>What <c>update_stage</c> answered.</summary>
/// <param name="DoneCount">How many times this stage has completed. It
/// increments on every transition to <c>done</c>, so a second pass after
/// requested changes is visible rather than indistinguishable from the
/// first.</param>
public sealed record StageUpdatedPayload(
    string RunId,
    int StageIndex,
    string Status,
    int DoneCount,
    string? SessionTitle);

/// <summary>One stage of a run, as a session reads it back.</summary>
/// <param name="Execution">How the stage ran, as <c>update_stage</c> last reported it:
/// the object it was sent, or null where none was.</param>
/// <param name="Output">What the stage did and produced, verbatim and uncut, or null
/// where it reported none (.devbook/domain/sessions/requirements.md#requirement-a-run-read-back-carries-each-stages-last-output).</param>
public sealed record RunStagePayload(string Name, string Status, long? DurationMs, int DoneCount, JsonElement? Execution = null, string? Output = null);

/// <summary>
/// One run, as a session reads it back. Less than the pane shows: the measured figures
/// (tokens, context, per-tool insight) are left out so a flow never summarizes them as
/// its own claims.
/// </summary>
/// <param name="InProgress">Whether the run is still open, derived from
/// <paramref name="Status"/> so a caller need not know which spelling counts.</param>
/// <param name="SessionIds">The sessions that drove the run, where the writer
/// recorded any.</param>
/// <param name="Trigger">What started the run, where the caller said.</param>
/// <param name="Schedule">The schedule that fired it, for a scheduled run.</param>
/// <param name="Repo">The repository it worked in, where the caller said.</param>
/// <param name="RunContext">The run context <c>set_run_context</c> kept, as an
/// object.</param>
/// <param name="Approval">The run's Personal Validation decision, or null where none is
/// recorded yet.</param>
public sealed record RunPayload(
    string Id,
    string Worktree,
    string SkillId,
    string Title,
    string Status,
    string? ChangeKind,
    bool InProgress,
    DateTimeOffset? StartedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<RunStagePayload> Stages,
    IReadOnlyList<string> SessionIds,
    string? Trigger = null,
    string? Schedule = null,
    string? Repo = null,
    JsonElement? RunContext = null,
    RunApprovalPayload? Approval = null);

/// <summary>A run's Personal Validation decision, as <c>get_run</c> hands it back.</summary>
/// <param name="Decision"><c>pending</c>, <c>approved</c> or <c>rejected</c>, or null.</param>
/// <param name="Note">The note recorded with it: the person's words for Revise and
/// Approve + follow-up, a fixed note for Approve and Reject.</param>
/// <param name="DecidedAt">When it was decided.</param>
/// <param name="Choice">The answer a notification gave — <c>approve</c>,
/// <c>approve-follow-up</c>, <c>revise</c> or <c>reject</c> — or null for a decision
/// taken at the desktop; tells Revise from Reject, both <c>rejected</c>.</param>
/// <param name="FollowUpEntryId">The follow-up entry an Approve + follow-up filed, or null.</param>
public sealed record RunApprovalPayload(
    string? Decision,
    string? Note,
    DateTimeOffset? DecidedAt,
    string? Choice,
    Guid? FollowUpEntryId);

/// <summary>The runs of one worktree.</summary>
public sealed record RunsPayload(string Worktree, int Count, IReadOnlyList<RunPayload> Runs);

/// <summary>A link to show against a stage — the started application, a review
/// target — so a gate renders a button rather than asking a person to copy a
/// command.</summary>
public sealed record StageLinkInput(string? Label, string? Url, string? Description);

/// <summary>One QA scenario and how it went.</summary>
/// <param name="Evidence">Paths to the evidence that settles it, relative to the
/// worktree the run is in.</param>
public sealed record ScenarioInput(string Name, string Status, string? Notes, IReadOnlyList<string>? Evidence);

/// <summary>One journey part a verify stage ran, read from the journey's
/// <c>run.json</c> beside its scenarios file.</summary>
/// <param name="Stem">The journey's anchor: its run folder's name.</param>
/// <param name="Part">The part's anchor.</param>
/// <param name="Outcome"><c>passed</c>, <c>failed</c> or <c>not-run</c>.</param>
/// <param name="RunAt">The run's <c>ranAt</c>.</param>
public sealed record EvidenceInput(string? Stem, string? Part, string? Outcome, string? RunAt);

/// <summary>What a runtime monitor observed while a stage ran.</summary>
public sealed record MonitoringInput(string? Summary, IReadOnlyList<string>? Findings);

/// <summary>One chapter of a sync unit's verdict row.</summary>
/// <param name="Chapter">The chapter id, <c>path#anchor</c>.</param>
/// <param name="Verdict">aligned, code-ahead, spec-ahead, conflict or unresolved.</param>
/// <param name="Evidence">One line of evidence.</param>
public sealed record SyncChapterVerdictInput(string Chapter, string? Verdict, string? Evidence);

/// <summary>One unit row of a devbook sweep's <c>devbook-sync-report</c> block, as
/// <c>finish_run</c> takes it — the block's own keys.</summary>
/// <param name="Unit">The unit's root chapter id.</param>
/// <param name="Kind">The unit kind.</param>
/// <param name="Sync">The effective sync direction.</param>
/// <param name="SyncFrom">The block the direction came from, or null.</param>
/// <param name="Verdict">The rolled-up verdict.</param>
/// <param name="Action">pr, issue, flagged, waiting, deferred, skipped, failed,
/// not-assessed or none.</param>
/// <param name="Link">The pull request or drift issue URL, or null.</param>
/// <param name="Chapters">Each chapter's own verdict.</param>
public sealed record SyncUnitVerdictInput(
    string Unit,
    string? Kind,
    string? Sync,
    string? SyncFrom,
    string? Verdict,
    string? Action,
    string? Link,
    IReadOnlyList<SyncChapterVerdictInput>? Chapters);
