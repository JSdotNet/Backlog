using System.Runtime.CompilerServices;

using Backlog.SharedKernel.Domain;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>What a <see cref="SessionRequest"/> asks a session to run (local ADR 0038 §2).</summary>
public enum SessionRequestKind
{
    /// <summary>One prompt entry, briefed as <c>/backlog-tools:run-plan-item entry `&lt;id&gt;`:</c>.</summary>
    Entry,

    /// <summary>A whole plan, briefed as <c>/backlog-desktop:execute-plan +&lt;tag&gt; branch</c>.</summary>
    Plan,

    /// <summary>One ship flow block on a pull request of a run at Dark (local ADR 0081 §6),
    /// briefed from the repository, the pull request number, its head commit and the block
    /// alone (<see cref="ShipRequestTarget"/>). The app queues it itself, never a click.</summary>
    Ship
}

/// <summary>
/// What a ship request names (local ADR 0081 §6, ADR 0038 §2): the block the event calls for,
/// the pull request's number in the request's repository, and the head commit the event saw.
/// Nothing else of the pull request — no title, body, branch name, check log or comment — is
/// kept, so none of it can reach the brief.
/// </summary>
/// <param name="Block">The delivery block, without its plugin: <c>fix-pr-checks</c>,
/// <c>update-pr-branch</c> or <c>pr-merge-ready</c>.</param>
/// <param name="PullRequest">The pull request's number.</param>
/// <param name="Head">The head commit the event saw, as a hexadecimal SHA.</param>
public sealed record ShipRequestTarget(string Block, int PullRequest, string Head)
{
    /// <summary>The three blocks a ship event may name (devbook's engine contract, <b>Ship
    /// blocks</b>).</summary>
    public static IReadOnlyList<string> Blocks { get; } = ["fix-pr-checks", "update-pr-branch", "pr-merge-ready"];

    /// <summary>Whether every part is one a brief may carry: a known block, a positive number
    /// and a SHA of 7 to 40 hexadecimal digits.</summary>
    public bool IsWellFormed =>
        Blocks.Contains(Block, StringComparer.Ordinal)
        && PullRequest > 0
        && Head is { Length: >= 7 and <= 40 }
        && Head.All(char.IsAsciiHexDigit);
}

/// <summary>Where a <see cref="SessionRequest"/> stands (local ADR 0038 §3).</summary>
public enum SessionRequestState
{
    /// <summary>Waiting for a dispatcher.</summary>
    Requested,

    /// <summary>One dispatcher holds it under a lease.</summary>
    Claimed,

    /// <summary>The dispatcher reported the session it started.</summary>
    Started,

    /// <summary>That session called <c>link_session</c>. Final.</summary>
    Linked,

    /// <summary>The person cancelled it. Final.</summary>
    Cancelled
}

/// <summary>
/// A person's ask for a session that runs one entry or one plan — the record of the
/// Sessions context's Session Request Queue (local ADR 0038).
/// <para>
/// <b>It carries nothing of the entry's text</b>: no title, body or note, so no field
/// here can become a brief. The brief is fixed by <see cref="Kind"/> and the id alone.
/// </para>
/// <para>
/// <see cref="State"/> is the state as stored. A Claimed request whose lease has run
/// out still reads Claimed there, so every reader asks <see cref="StateAt"/> instead:
/// a lapsed claim reads as Requested again.
/// </para>
/// </summary>
/// <param name="Id">The request's own id.</param>
/// <param name="Kind">An entry request or a plan request.</param>
/// <param name="EntryId">The entry an entry request runs; null on a plan request.</param>
/// <param name="PlanTag">The tag of the plan a plan request runs, without its sigil;
/// null on an entry request.</param>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="CloneFolder">That repository's clone folder on this machine.</param>
/// <param name="State">The state as stored; read it through <see cref="StateAt"/>.</param>
/// <param name="ClaimedBy">The dispatcher that claimed it, once claimed.</param>
/// <param name="LeaseEndsAt">When the claim's lease runs out, while Claimed.</param>
/// <param name="SessionId">The session the dispatcher reported, once Started.</param>
/// <param name="CreatedAt">When the person asked; among requests the person never
/// moved, the older is handed out first.</param>
/// <param name="Rank">The request's place in the order the person set (local ADR 0038
/// §4, amended): lower is handed out first. Null until the person first moves a request
/// — a queue nobody ordered reads oldest first — and on a row written before the order
/// existed. A number, never text.</param>
/// <param name="Ship">What a ship request names; null on every other kind.</param>
public sealed record SessionRequest(
    Guid Id,
    SessionRequestKind Kind,
    Guid? EntryId,
    string? PlanTag,
    string Repository,
    string CloneFolder,
    SessionRequestState State,
    string? ClaimedBy,
    DateTimeOffset? LeaseEndsAt,
    string? SessionId,
    DateTimeOffset CreatedAt,
    int? Rank = null,
    ShipRequestTarget? Ship = null) : IEntity
{
    /// <summary>
    /// A request still Claimed when its lease ends reads as Requested to every reader, so
    /// the next dispatcher may claim it
    /// (<c>.devbook/domain/sessions/domain.invariants.md#session-request-queue</c>, local ADR
    /// 0079). The effect is that reading, in <see cref="StateAt"/>.
    /// </summary>
    public static readonly Effect ALapsedClaimReturnsTheRequestToRequested =
        Rule.Effect("sessions.session-request-queue.a-lapsed-claim-returns-the-request-to-requested");

    /// <summary>The state the request reads as at <paramref name="now"/>: a claim whose
    /// lease has ended reads as Requested.</summary>
    public SessionRequestState StateAt(DateTimeOffset now)
    {
        var read = new StrongBox<SessionRequestState>(State);
        ALapsedClaimReturnsTheRequestToRequested.Apply(read, (LeaseEndsAt, now), static (state, lease) =>
        {
            if (state.Value == SessionRequestState.Claimed && (lease.LeaseEndsAt is not { } end || end <= lease.now))
                state.Value = SessionRequestState.Requested;
        });

        return read.Value;
    }

    /// <summary>Whether the request is still waiting to be answered at
    /// <paramref name="now"/> — Requested, Claimed or Started — and so is the one a
    /// second ask for the same entry or plan gets back.</summary>
    public bool IsOpenAt(DateTimeOffset now) =>
        StateAt(now) is SessionRequestState.Requested or SessionRequestState.Claimed or SessionRequestState.Started;

    /// <summary>Whether this request asks for the same entry or plan as
    /// <paramref name="other"/>.</summary>
    public bool HasSameTargetAs(SessionRequest other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return Kind == other.Kind && Kind switch
        {
            SessionRequestKind.Entry => EntryId == other.EntryId,
            SessionRequestKind.Ship => Ship == other.Ship
                && string.Equals(Repository, other.Repository, StringComparison.OrdinalIgnoreCase),
            _ => string.Equals(PlanTag, other.PlanTag, StringComparison.OrdinalIgnoreCase)
        };
    }
}

/// <summary>What one operation on a request did: the request as it now stands, or
/// the reason it was refused and the request as it was.</summary>
/// <param name="Request">The request after the operation, or unchanged when refused;
/// null when no request has the id asked for.</param>
/// <param name="Refusal">Why the operation was refused, or null when it succeeded.</param>
public sealed record SessionRequestOutcome(SessionRequest? Request, string? Refusal)
{
    public bool Succeeded => Refusal is null;

    public static SessionRequestOutcome Done(SessionRequest request) => new(request, null);

    public static SessionRequestOutcome Refused(SessionRequest? request, string refusal) => new(request, refusal);
}

/// <summary>What a move in the queue did: the outcome for the request moved, and the
/// open requests in their new order, each carrying its new rank — empty when the move
/// was refused, so a store has nothing to write.</summary>
/// <param name="Outcome">The moved request with its new rank, or the refusal.</param>
/// <param name="Queue">Every open request (Requested, Claimed, Started) in the new
/// order, ranked 0, 1, 2 …</param>
public sealed record SessionQueueMove(SessionRequestOutcome Outcome, IReadOnlyList<SessionRequest> Queue);

/// <summary>
/// The Session Request's states and transitions (local ADR 0038 §3), as pure
/// functions of the request and the clock. The store applies them inside one write,
/// so a claim checks and moves the request in the same transaction.
/// <code>
/// Requested → Claimed     a dispatcher claims it (2-minute lease)
/// Claimed   → Requested   the lease runs out, or the dispatcher releases it
/// Claimed   → Started     the dispatcher reports the session
/// Requested → Started     the lapsed holder reports, nobody else claimed it
/// Started   → Linked     that session calls link_session
/// Requested → Cancelled   the person cancels it
/// Claimed   → Cancelled   the person cancels it
/// Started   → Cancelled   the person clears it: its session never linked
/// </code>
/// No transition expires a request: it waits until it is answered or cancelled.
/// <para>
/// Beside the transitions, the person orders the Requested requests (<see cref="Move"/>):
/// the queue hands them out by the rank that sets, a request never moved after every
/// ranked one and oldest first among themselves (<see cref="InQueueOrder"/>).
/// </para>
/// </summary>
public static class SessionRequests
{
    /// <summary>The refresh notice every MCP write to the queue names, whichever context's tool
    /// set serves the write: none is raised, the Tasks pane polls the queue.</summary>
    public const string PolledNotice =
        "None raised: TasksSessionRequests polls the queue every 5 seconds and raises on a difference: the Tasks session queue and row offers, Roadmap plan requests";

    // The Session Request Queue's rules (.devbook/domain/sessions/domain.invariants.md
    // #session-request-queue, local ADR 0079). Each refusal keeps the wording it always
    // had: the session-request tools and the dispatch skill relay it as it is.

    /// <summary>A second ask for an entry or plan with a request in Requested, Claimed or
    /// Started answers that request and queues nothing. The effect is the lookup in
    /// <see cref="OpenDuplicateOf"/>.</summary>
    public static readonly Effect OneOpenRequestPerEntryOrPlan =
        Rule.Effect("sessions.session-request-queue.one-open-request-per-entry-or-plan");

    /// <summary>A claim succeeds only on a request that reads Requested, in
    /// <see cref="Claim"/>.</summary>
    public static readonly Guard<SessionRequestState> OnlyARequestedRequestCanBeClaimed =
        Rule.Guard<SessionRequestState>(
            "sessions.session-request-queue.only-a-requested-request-can-be-claimed",
            state => state == SessionRequestState.Requested,
            state => $"The request is {state}, and only a Requested request can be claimed.");

    /// <summary>A move succeeds only on a request that reads Requested, in
    /// <see cref="Move"/>.</summary>
    public static readonly Guard<SessionRequestState> OnlyARequestedRequestMoves =
        Rule.Guard<SessionRequestState>(
            "sessions.session-request-queue.only-a-requested-request-moves",
            state => state == SessionRequestState.Requested,
            state => $"The request is {state}, and only a Requested request can be moved.");

    /// <summary>While the queue is paused every claim on a Requested request is refused
    /// with <see cref="PausedRefusal"/>, in <see cref="Claim"/>.</summary>
    public static readonly Guard<bool> APausedQueueHandsOutNoRequest =
        Rule.Guard<bool>(
            "sessions.session-request-queue.a-paused-queue-hands-out-no-request",
            paused => !paused,
            PausedRefusal);

    /// <summary>A Linked or Cancelled request changes no further, so it cannot be
    /// cancelled, in <see cref="Cancel"/>; <see cref="Claim"/>, <see cref="Report"/> and
    /// <see cref="Link"/> answer only the states before them.</summary>
    public static readonly Guard<SessionRequestState> LinkedAndCancelledAreFinal =
        Rule.Guard<SessionRequestState>(
            "sessions.session-request-queue.linked-and-cancelled-are-final",
            state => state is not (SessionRequestState.Linked or SessionRequestState.Cancelled),
            state => $"The request is {state}, and only a Requested, Claimed or Started request can be cancelled.");

    /// <summary>How long a claim holds a request before it reads as Requested again.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The brief a dispatcher starts the session with (local ADR 0038 §2): the fixed
    /// <c>run-plan-item</c> line for an entry request, the fixed <c>execute-plan</c> line
    /// for a plan request. Built from the kind and the id alone, so no entry text can
    /// become one; a dispatcher passes it on and never writes its own.
    /// <para>
    /// The plan line names the <c>branch</c> landing mode explicitly, so a dispatched
    /// plan lands its entries on the plan's integration branch; execute-plan always runs
    /// unattended and asks the person nothing.
    /// </para>
    /// <para>
    /// A plan tag is the one piece of a brief that started as text a person typed, so it
    /// is checked against the tag grammar here as well as when the request is made: a
    /// row that holds anything else — a space, a backtick, a line break — gets no brief.
    /// </para>
    /// </summary>
    /// <exception cref="InvalidOperationException">The request has no entry id or no
    /// well-formed plan tag for its kind.</exception>
    public static string BriefFor(SessionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.Kind switch
        {
            SessionRequestKind.Entry when request.EntryId is { } entryId && entryId != Guid.Empty =>
                $"/backlog-tools:run-plan-item entry `{entryId:D}`:",
            SessionRequestKind.Plan when IsPlanTag(request.PlanTag) =>
                $"/backlog-desktop:execute-plan +{request.PlanTag} branch",
            SessionRequestKind.Ship when request.Ship is { IsWellFormed: true } ship && IsRepository(request.Repository) =>
                ShipBrief(request.Repository, ship),
            _ => throw new InvalidOperationException(
                $"Session request {request.Id:D} has no well-formed target for a {request.Kind} brief.")
        };
    }

    /// <summary>Whether <paramref name="tag"/>, without its sigil, is a plan tag as the
    /// entry grammar writes one: a letter, then letters, digits, <c>_</c> or <c>-</c>.</summary>
    public static bool IsPlanTag(string? tag) =>
        !string.IsNullOrEmpty(tag)
        && char.IsAsciiLetter(tag[0])
        && tag.All(c => char.IsLetterOrDigit(c) || c is '_' or '-');

    /// <summary>
    /// The fixed brief of a ship request (local ADR 0081 §6): the block's skill, then the three
    /// things devbook's ship blocks are addressed by — <c>repository</c>, <c>pullRequest</c>
    /// and <c>head</c> — and nothing else.
    /// </summary>
    public static string ShipBrief(string repository, ShipRequestTarget ship)
    {
        ArgumentNullException.ThrowIfNull(ship);

        return $"/delivery:{ship.Block} repository `{repository}` pullRequest `{ship.PullRequest.ToString(System.Globalization.CultureInfo.InvariantCulture)}` head `{ship.Head}`";
    }

    /// <summary>Whether <paramref name="repository"/> reads as GitHub's <c>owner/name</c>:
    /// letters, digits, <c>.</c>, <c>_</c> and <c>-</c> either side of one slash. Checked
    /// before it goes into a ship brief, the one brief that names a repository.</summary>
    public static bool IsRepository(string? repository)
    {
        var parts = (repository ?? string.Empty).Split('/');

        return parts.Length == 2
            && parts.All(part => part.Length > 0 && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'));
    }

    /// <summary>
    /// A new ship request, Requested (local ADR 0081 §6): the app's own, for a ship event on a
    /// pull request of a run at Dark that a session request started. <paramref name="entryId"/>
    /// is that run's entry, so the request reads in the queue beside it and closes once the
    /// entry is finished; the brief never names it.
    /// </summary>
    /// <exception cref="ArgumentException">The target or the repository is not one a brief
    /// may carry.</exception>
    public static SessionRequest ForShip(Guid entryId, ShipRequestTarget target, string repository, string cloneFolder, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (entryId == Guid.Empty) throw new ArgumentException("A ship request needs the run's entry.", nameof(entryId));
        if (!target.IsWellFormed) throw new ArgumentException("A ship request needs a known block, a pull request number and a head commit.", nameof(target));
        if (!IsRepository(repository)) throw new ArgumentException($"'{repository}' is not an owner/name repository.", nameof(repository));

        return New(SessionRequestKind.Ship, entryId, null, repository, cloneFolder, now) with { Ship = target };
    }

    /// <summary>A new entry request, Requested.</summary>
    public static SessionRequest ForEntry(Guid entryId, string repository, string cloneFolder, DateTimeOffset now)
    {
        if (entryId == Guid.Empty) throw new ArgumentException("An entry request needs the entry's id.", nameof(entryId));

        return New(SessionRequestKind.Entry, entryId, null, repository, cloneFolder, now);
    }

    /// <summary>A new plan request, Requested. The tag is kept without its <c>+</c> or
    /// <c>#</c> sigil, so <c>+plan</c> and <c>plan</c> ask for the same plan.</summary>
    public static SessionRequest ForPlan(string planTag, string repository, string cloneFolder, DateTimeOffset now)
    {
        var tag = NormalizeTag(planTag);

        if (tag.Length == 0) throw new ArgumentException("A plan request needs the plan's tag.", nameof(planTag));
        if (!IsPlanTag(tag)) throw new ArgumentException($"'{tag}' is not a plan tag: a letter, then letters, digits, '_' or '-'.", nameof(planTag));

        return New(SessionRequestKind.Plan, null, tag, repository, cloneFolder, now);
    }

    /// <summary>A plan tag without its sigil and surrounding space.</summary>
    public static string NormalizeTag(string? tag) => (tag ?? string.Empty).Trim().TrimStart('+', '#').Trim();

    /// <summary>Why a claim is refused while the person has paused the queue.</summary>
    public const string PausedRefusal = "The session queue is paused.";

    /// <summary>Requested → Claimed by <paramref name="dispatcher"/> until
    /// <see cref="Lease"/> from <paramref name="now"/>. Refused on any other state, so
    /// two dispatchers never both hold one request — and refused on a Requested one
    /// while the queue is <paramref name="paused"/>, so a paused queue starts nothing
    /// new. The pause is the queue's, not a request state: the request stays Requested.</summary>
    /// <param name="request">The request to claim.</param>
    /// <param name="dispatcher">The dispatcher claiming it.</param>
    /// <param name="now">The clock.</param>
    /// <param name="paused">Whether the person has paused the queue.</param>
    public static SessionRequestOutcome Claim(SessionRequest request, string dispatcher, DateTimeOffset now, bool paused = false)
    {
        ArgumentNullException.ThrowIfNull(request);

        var who = Required(dispatcher, nameof(dispatcher));
        var state = request.StateAt(now);

        var notRequestedVerdict = OnlyARequestedRequestCanBeClaimed.Enforce(state);
        if (notRequestedVerdict is Error notRequested)
        {
            return SessionRequestOutcome.Refused(request, notRequested.Message);
        }

        if (notRequestedVerdict is Failure { Error: var firstNotRequested })
        {
            return SessionRequestOutcome.Refused(request, firstNotRequested.Message);
        }

        var isPausedVerdict = APausedQueueHandsOutNoRequest.Enforce(paused);
        if (isPausedVerdict is Error isPaused) return SessionRequestOutcome.Refused(request, isPaused.Message);
        if (isPausedVerdict is Failure { Error: var isPausedFirst }) return SessionRequestOutcome.Refused(request, isPausedFirst.Message);

        return SessionRequestOutcome.Done(request with
        {
            State = SessionRequestState.Claimed,
            ClaimedBy = who,
            LeaseEndsAt = now + Lease
        });
    }

    /// <summary>Claimed → Requested, given up early by the dispatcher holding the
    /// claim — what a lapsed lease does, without the wait.</summary>
    public static SessionRequestOutcome Release(SessionRequest request, string dispatcher, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);

        var who = Required(dispatcher, nameof(dispatcher));

        if (HeldBy(request, who, now) is { } refusal) return SessionRequestOutcome.Refused(request, refusal);

        return SessionRequestOutcome.Done(Unclaimed(request));
    }

    /// <summary>Claimed → Started, reported by the dispatcher that claimed it with the
    /// session it started. Taken from that dispatcher after its lease ran out too, as
    /// long as no other claimed it since: the session was started, and refusing the
    /// report would only have the request dispatched again and start a second one.
    /// Refused once another dispatcher holds the claim, or the request was cancelled.</summary>
    public static SessionRequestOutcome Report(SessionRequest request, string dispatcher, string sessionId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);

        var who = Required(dispatcher, nameof(dispatcher));
        var session = Required(sessionId, nameof(sessionId));
        var lapsedButStillTheirs = request.State == SessionRequestState.Claimed
            && string.Equals(request.ClaimedBy, who, StringComparison.Ordinal);

        if (!lapsedButStillTheirs && HeldBy(request, who, now) is { } refusal) return SessionRequestOutcome.Refused(request, refusal);

        return SessionRequestOutcome.Done(request with
        {
            State = SessionRequestState.Started,
            LeaseEndsAt = null,
            SessionId = session
        });
    }

    /// <summary>Started → Linked, when <paramref name="sessionId"/> — the session the
    /// dispatcher reported — calls <c>link_session</c> on this request's entry, or for a
    /// plan request on an entry carrying its plan's tag. Answers null when the call
    /// does not link this request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="entryId">The entry the session linked itself to.</param>
    /// <param name="planTags">The plan tags that entry carries, with or without sigil.</param>
    /// <param name="sessionId">The session that linked itself.</param>
    /// <param name="now">The clock.</param>
    public static SessionRequest? Link(
        SessionRequest request,
        Guid entryId,
        IEnumerable<string> planTags,
        string sessionId,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(planTags);

        if (request.StateAt(now) != SessionRequestState.Started) return null;
        if (!string.Equals(request.SessionId, (sessionId ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)) return null;

        var answers = request.Kind switch
        {
            SessionRequestKind.Entry or SessionRequestKind.Ship => request.EntryId == entryId,
            _ => planTags.Any(tag => string.Equals(NormalizeTag(tag), request.PlanTag, StringComparison.OrdinalIgnoreCase))
        };

        return answers ? request with { State = SessionRequestState.Linked } : null;
    }

    /// <summary>Requested, Claimed or Started → Cancelled, by the person. Cancelling a
    /// Started request clears a row whose session never called <c>link_session</c>: it
    /// stops no session, and a late <c>link_session</c> links nothing, because
    /// <see cref="Link"/> answers only a Started request. Linked and Cancelled are
    /// final.</summary>
    public static SessionRequestOutcome Cancel(SessionRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);

        var state = request.StateAt(now);

        var finalVerdict = LinkedAndCancelledAreFinal.Enforce(state);
        if (finalVerdict is Error final)
        {
            return SessionRequestOutcome.Refused(request, final.Message);
        }

        if (finalVerdict is Failure { Error: var firstFinal })
        {
            return SessionRequestOutcome.Refused(request, firstFinal.Message);
        }

        return SessionRequestOutcome.Done(Unclaimed(request) with { State = SessionRequestState.Cancelled });
    }

    /// <summary>The open request among <paramref name="held"/> that asks for the same
    /// entry or plan as <paramref name="candidate"/>, or null — a second ask returns it
    /// rather than queueing a duplicate.</summary>
    public static SessionRequest? OpenDuplicateOf(SessionRequest candidate, IEnumerable<SessionRequest> held, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(held);

        var open = new StrongBox<SessionRequest?>();
        OneOpenRequestPerEntryOrPlan.Apply(open, (candidate, held, now), static (found, ask) =>
            found.Value = ask.held
                .Where(request => request.IsOpenAt(ask.now) && request.HasSameTargetAs(ask.candidate))
                .OrderBy(request => request.CreatedAt)
                .FirstOrDefault());

        return open.Value;
    }

    /// <summary>The Requested requests among <paramref name="held"/>, a lapsed claim
    /// included, in queue order: the order a dispatcher is handed them in.</summary>
    public static IReadOnlyList<SessionRequest> Waiting(IEnumerable<SessionRequest> held, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(held);

        return InQueueOrder(held.Where(request => request.StateAt(now) == SessionRequestState.Requested));
    }

    /// <summary><paramref name="held"/> in queue order: by the rank the person set, a
    /// request never ranked after every ranked one, then oldest first, then by id so two
    /// requests made in the same instant keep one order.</summary>
    public static IReadOnlyList<SessionRequest> InQueueOrder(IEnumerable<SessionRequest> held)
    {
        ArgumentNullException.ThrowIfNull(held);

        return
        [
            .. held
                .OrderBy(request => request.Rank is null)
                .ThenBy(request => request.Rank)
                .ThenBy(request => request.CreatedAt)
                .ThenBy(request => request.Id)
        ];
    }

    /// <summary>How many requests among <paramref name="held"/> wait for a dispatcher: the
    /// <see cref="Waiting"/> ones, or none while the queue is <paramref name="paused"/> — a
    /// paused queue hands out no request, so what it holds waits for the person, not for a
    /// dispatcher. The one rule <c>check_in</c> and the loop alerts count work by.</summary>
    public static int WaitingWork(IEnumerable<SessionRequest> held, bool paused, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(held);

        return paused ? 0 : Waiting(held, now).Count;
    }

    /// <summary><paramref name="candidate"/> placed after every request already ranked,
    /// so a new request joins the end of the queue the person ordered. In a queue nobody
    /// ordered it stays unranked — the newest, so already last — and is returned as it is.</summary>
    public static SessionRequest RankedLast(SessionRequest candidate, IEnumerable<SessionRequest> held)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(held);

        var highest = held.Max(request => request.Rank);

        return highest is { } rank ? candidate with { Rank = rank + 1 } : candidate;
    }

    /// <summary>
    /// The person's Reorder (local ADR 0038 §4, amended): moves the Requested request
    /// <paramref name="id"/> to <paramref name="toIndex"/> among the Requested requests —
    /// a lapsed claim included — and ranks every open request 0, 1, 2 … in the new order.
    /// A Claimed or Started request keeps its slot, so if it returns to Requested it is
    /// back where its age put it. A position past either end lands at that end.
    /// <para>
    /// Refused for a Claimed, Started, Linked or Cancelled request: a dispatcher already
    /// has it, or nobody ever will again, so its place in the queue means nothing.
    /// </para>
    /// </summary>
    public static SessionQueueMove Move(IEnumerable<SessionRequest> held, Guid id, int toIndex, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(held);

        var all = held as IReadOnlyCollection<SessionRequest> ?? [.. held];

        if (all.FirstOrDefault(request => request.Id == id) is not { } moving)
        {
            return new SessionQueueMove(SessionRequestOutcome.Refused(null, $"No session request has the id '{id}'."), []);
        }

        var state = moving.StateAt(now);

        var notRequestedVerdict = OnlyARequestedRequestMoves.Enforce(state);
        if (notRequestedVerdict is Error notRequested)
        {
            return new SessionQueueMove(SessionRequestOutcome.Refused(moving, notRequested.Message), []);
        }

        if (notRequestedVerdict is Failure { Error: var firstNotRequested })
        {
            return new SessionQueueMove(SessionRequestOutcome.Refused(moving, firstNotRequested.Message), []);
        }

        // Every open request is ranked, not only the Requested ones: a Claimed or Started
        // request keeps the slot it stands in, so one whose claim lapses or is released
        // comes back at the place its age gave it rather than behind every ranked one.
        // The move happens among the Requested slots alone.
        var open = InQueueOrder(all.Where(request => request.IsOpenAt(now))).ToList();
        var waiting = open.Where(request => request.StateAt(now) == SessionRequestState.Requested && request.Id != id).ToList();
        waiting.Insert(Math.Clamp(toIndex, 0, waiting.Count), moving);

        var next = 0;
        var order = open
            .Select(request => request.StateAt(now) == SessionRequestState.Requested ? waiting[next++] : request)
            .ToList();

        IReadOnlyList<SessionRequest> queue = [.. order.Select((request, rank) => request.Rank == rank ? request : request with { Rank = rank })];

        return new SessionQueueMove(SessionRequestOutcome.Done(queue.First(request => request.Id == id)), queue);
    }

    private static SessionRequest New(SessionRequestKind kind, Guid? entryId, string? tag, string repository, string cloneFolder, DateTimeOffset now) =>
        new(
            Guid.NewGuid(),
            kind,
            entryId,
            tag,
            Required(repository, nameof(repository)),
            Required(cloneFolder, nameof(cloneFolder)),
            SessionRequestState.Requested,
            ClaimedBy: null,
            LeaseEndsAt: null,
            SessionId: null,
            now);

    private static string? HeldBy(SessionRequest request, string dispatcher, DateTimeOffset now)
    {
        var state = request.StateAt(now);

        if (state != SessionRequestState.Claimed)
        {
            return request.State == SessionRequestState.Claimed
                ? "The claim's lease has run out, so the request is Requested again."
                : $"The request is {state}, not Claimed.";
        }

        return string.Equals(request.ClaimedBy, dispatcher, StringComparison.Ordinal)
            ? null
            : "Another dispatcher holds the claim.";
    }

    private static SessionRequest Unclaimed(SessionRequest request) =>
        request with { State = SessionRequestState.Requested, ClaimedBy = null, LeaseEndsAt = null };

    private static string Required(string? value, string name)
    {
        var trimmed = (value ?? string.Empty).Trim();

        return trimmed.Length == 0 ? throw new ArgumentException($"{name} is required.", name) : trimmed;
    }
}

/// <summary>
/// PORT — this machine's session request queue (local ADR 0038). One row per request in
/// the app's local database; it does not replicate.
/// <para>
/// Every operation reads and writes in one transaction, so a claim checks the state
/// and moves it in the same write. Every read treats a lapsed claim as Requested.
/// Nothing here expires or deletes a request.
/// </para>
/// </summary>
public interface ISessionRequestStore
{
    /// <summary>Queues <paramref name="candidate"/>, or answers the request already open
    /// for the same entry or plan — Requested, Claimed or Started — and stores nothing.
    /// Called only by the app's own Start session action, and by the Factory's ship flow for
    /// a run such a request started (local ADR 0081 §6) — never by an MCP tool.</summary>
    Task<SessionRequest> RequestAsync(SessionRequest candidate, CancellationToken cancellationToken = default);

    /// <summary>The request with <paramref name="id"/>, or null.</summary>
    Task<SessionRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Every request, or those reading as <paramref name="state"/> now, in
    /// queue order (<see cref="SessionRequests.InQueueOrder"/>).</summary>
    Task<IReadOnlyList<SessionRequest>> ListAsync(SessionRequestState? state = null, CancellationToken cancellationToken = default);

    /// <summary>The request the queue hands a dispatcher next: the one at the head of the
    /// queue among those reading as Requested now, or null — none waits, or the queue is
    /// paused.</summary>
    Task<SessionRequest?> NextAsync(CancellationToken cancellationToken = default);

    /// <summary><see cref="SessionRequests.Move"/>, in one write: the Requested request
    /// <paramref name="id"/> to <paramref name="toIndex"/> among the Requested requests.
    /// Called only by the app's own queue; no MCP tool moves a request.</summary>
    Task<SessionRequestOutcome> MoveAsync(Guid id, int toIndex, CancellationToken cancellationToken = default);

    /// <summary><see cref="SessionRequests.Claim"/> with the queue's paused state, read
    /// in the same write, so a claim racing a pause cannot slip through.</summary>
    Task<SessionRequestOutcome> ClaimAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default);

    /// <summary>Whether the person has paused the queue. A queue nobody ever paused runs.</summary>
    Task<bool> IsPausedAsync(CancellationToken cancellationToken = default);

    /// <summary>Pauses or resumes the queue as a whole. Called by the app's own Pause and
    /// Resume action and by <c>set_dispatch_paused</c>, the herdr mods' tool: no dispatcher
    /// tool pauses. A pause holds every request
    /// where it is and revokes no claim already held.</summary>
    Task SetPausedAsync(bool paused, CancellationToken cancellationToken = default);

    /// <summary><see cref="SessionRequests.Release"/>, in one write.</summary>
    Task<SessionRequestOutcome> ReleaseAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default);

    /// <summary><see cref="SessionRequests.Report"/>, in one write.</summary>
    Task<SessionRequestOutcome> ReportStartedAsync(Guid id, string dispatcher, string sessionId, CancellationToken cancellationToken = default);

    /// <summary><see cref="SessionRequests.Cancel"/>, in one write.</summary>
    Task<SessionRequestOutcome> CancelAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary><see cref="SessionRequests.Link"/> over every Started request, in one
    /// write: what <c>link_session</c> calls once it has linked
    /// <paramref name="sessionId"/> to <paramref name="entryId"/>. Answers the requests
    /// it linked.</summary>
    Task<IReadOnlyList<SessionRequest>> LinkAsync(
        Guid entryId,
        IReadOnlyCollection<string> planTags,
        string sessionId,
        CancellationToken cancellationToken = default);
}
