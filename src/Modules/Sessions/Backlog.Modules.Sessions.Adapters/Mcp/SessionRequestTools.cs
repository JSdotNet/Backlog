using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Results;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions.Adapters.Mcp;

/// <summary>
/// The dispatcher tools of local ADR 0038 §4: claim a session request, report what came
/// of it, and list the queue.
/// <para>
/// Its own group (<see cref="SessionsMcpTools.SessionRequests"/>) behind
/// <c>session-requests</c>, so with the flag off the three leave <c>tools/list</c> and a
/// call to one is an unknown tool. The wait itself is not a tool: it is the
/// <c>GET /session-requests/wait</c> route beside <c>/telemetry</c>, because a tool call
/// held open for a minute would tie up the stateless transport.
/// </para>
/// <para>
/// <b>No tool here creates a request or takes a brief.</b> Only a click in the app
/// queues one, and the brief every answer carries is built by
/// <see cref="SessionRequests.BriefFor"/> from the kind and the id alone.
/// </para>
/// <para>
/// <b>No tool here pauses or resumes the queue</b> either: that is the person's act, in the
/// app or through a herdr mod (<see cref="QueueControlTools"/>, under <c>herdr:mods</c>). A
/// dispatcher only reads it — <c>paused</c> on the list — and is refused a claim while it holds.
/// </para>
/// </summary>
/// <param name="requests">This machine's session request queue.</param>
/// <param name="clock">What "now" is, for the state each request reads as; optional so
/// a test can pin it.</param>
/// <param name="questions">This machine's waiting questions, whose answer deliveries the
/// delivery tools claim and mark (local ADR 0041, Amends); null where the host composed no
/// relay, and then the delivery tools refuse.</param>
/// <param name="limits">Backlog's limits on the orchestrating agents (local ADR 0079 §4–§6): a
/// request they hold is refused a claim, and the list carries the kill switch and the paused
/// repositories; null where the host reads none, and then nothing is held.</param>
/// <param name="sessions">The session list, read for the desktop id each delivery is sent
/// to; null where the host composed none.</param>
/// <remarks>
/// The delivery tools sit beside the request tools, behind the same flag, rather than in a
/// group of their own: the Manager that dispatches requests is the one that delivers, on the
/// same wait route. They are separate tools so the request states stay as ADR 0038 records them.
/// </remarks>
[McpServerToolType]
public sealed class SessionRequestTools(
    ISessionRequestStore requests,
    TimeProvider? clock = null,
    IWaitingQuestionStore? questions = null,
    IAgentSessionSource? sessions = null,
    IAgentLimitsReader? limits = null)
{
    internal const string ClaimSessionRequest = "claim_session_request";
    internal const string MarkSessionRequest = "mark_session_request";
    internal const string ListSessionRequests = "list_session_requests";
    internal const string ClaimDelivery = "claim_delivery";
    internal const string MarkDelivery = "mark_delivery";
    internal const string ListDeliveries = "list_deliveries";

    /// <summary>The <c>outcome</c> that reports an answer sent to its session.</summary>
    internal const string Delivered = "delivered";

    /// <summary>The <c>outcome</c> that reports the session a dispatcher started.</summary>
    internal const string Started = "started";

    /// <summary>The <c>outcome</c> that gives a claim back without starting anything.</summary>
    internal const string Released = "released";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    [McpServerTool(Name = ClaimSessionRequest, Title = "Claim a session request", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Claims one Requested session request for this dispatcher under a 2-minute lease, so no other dispatcher "
        + "starts it. Answers claimed:false with the reason when it was taken already - leave that request alone - "
        + "or when the person paused the queue ('The session queue is paused.'), which starts nothing until resumed - "
        + "or when Backlog's limits hold it: the kill switch, its repository paused after three failed sessions in a "
        + "row, the daily token budget spent, or its entry's per-item cap spent. Start the session with the brief the answer carries, in its cloneFolder, then call mark_session_request "
        + "before the lease runs out. Not idempotent: a second claim of the same request is refused.")]
    public async Task<SessionRequestClaimPayload> ClaimSessionRequestAsync(
        [Description("The request's id, as the wait route or list_session_requests gave it.")]
        Guid id,
        [Description("A name for this dispatcher, the same on every call it makes, e.g. manager-1.")]
        string dispatcher,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var who = Required(dispatcher, nameof(dispatcher));

        if (await HoldAsync(id, cancellationToken).ConfigureAwait(false) is { } hold)
        {
            return new SessionRequestClaimPayload(false, hold.Refusal, SessionRequestPayload.From(hold.Request, _clock.GetUtcNow()));
        }

        var outcome = await requests.ClaimAsync(id, who, cancellationToken).ConfigureAwait(false);
        var request = Found(id, outcome);
        var now = _clock.GetUtcNow();

        // A dispatcher whose first answer was lost and that asks again already holds the
        // claim: telling it "taken" would have it leave its own request alone until the
        // lease ran out. The lease is not renewed; the answer says when it ends.
        var held = outcome.Succeeded
            || (request.StateAt(now) == SessionRequestState.Claimed && string.Equals(request.ClaimedBy, who, StringComparison.Ordinal));

        return new SessionRequestClaimPayload(held, held ? null : outcome.Refusal, SessionRequestPayload.From(request, now));
    }

    [McpServerTool(Name = MarkSessionRequest, Title = "Report what came of a claimed session request", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Reports what this dispatcher did with a request it claimed. outcome 'started' with the sessionId of the "
        + "session it started moves the request to Started; outcome 'released' gives the claim back, so the request "
        + "is Requested again for any dispatcher. 'started' still counts after this dispatcher's lease ran out, as "
        + "long as no other dispatcher claimed the request since; 'released' does not. Answers marked:false with the "
        + "reason otherwise - another dispatcher holds the claim, or the request was cancelled.")]
    public async Task<SessionRequestMarkPayload> MarkSessionRequestAsync(
        [Description("The request's id.")]
        Guid id,
        [Description("'started' or 'released'.")]
        string outcome,
        [Description("The dispatcher name the request was claimed with.")]
        string dispatcher,
        [Description("The id of the session started for the request. Required with 'started', ignored with 'released'.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var who = Required(dispatcher, nameof(dispatcher));
        var asked = (outcome ?? string.Empty).Trim().ToLowerInvariant();

        var result = asked switch
        {
            Started => await requests.ReportStartedAsync(id, who, await StartedSessionAsync(sessionId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
            Released => await requests.ReleaseAsync(id, who, cancellationToken).ConfigureAwait(false),
            _ => throw McpFailure.From(Error.Validation(
                "session_request.outcome",
                $"outcome must be '{Started}' or '{Released}', not '{outcome}'."))
        };

        var request = Found(id, result);

        return new SessionRequestMarkPayload(asked, result.Succeeded, result.Refusal, SessionRequestPayload.From(request, _clock.GetUtcNow()));
    }

    [McpServerTool(Name = ListSessionRequests, Title = "List session requests", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "This machine's session requests in queue order - the order the person set in the app, requests never "
        + "moved oldest first - each with its state, clone folder and brief - every one, or only those in one state - "
        + "and paused: true while the person has paused the queue, when every claim is refused and nothing should be "
        + "started; killSwitch: true while every orchestrating agent is stopped; and pausedRepositories, those paused "
        + "after three failed sessions in a row, whose requests are refused a claim until the person resumes them. For a dispatcher that restarts: what it claimed or started before. Read-only.")]
    public async Task<SessionRequestsPayload> ListSessionRequestsAsync(
        [Description("Optional. Only requests reading as this state now: requested, claimed, started, linked or cancelled. A claim whose lease ran out reads as requested.")]
        string? state = null,
        CancellationToken cancellationToken = default)
    {
        SessionRequestState? only = null;

        if (!string.IsNullOrWhiteSpace(state))
        {
            // Matched against the names, not Enum.TryParse: that would also take "1"
            // for Claimed and "claimed,started" for the OR of the two.
            var name = Enum.GetNames<SessionRequestState>()
                .FirstOrDefault(candidate => string.Equals(candidate, state.Trim(), StringComparison.OrdinalIgnoreCase));

            only = name is not null
                ? Enum.Parse<SessionRequestState>(name)
                : throw McpFailure.From(Error.Validation(
                    "session_request.state",
                    $"state must be requested, claimed, started, linked or cancelled, not '{state}'."));
        }

        var listed = await requests.ListAsync(only, cancellationToken).ConfigureAwait(false);
        var paused = await requests.IsPausedAsync(cancellationToken).ConfigureAwait(false);
        var (reading, _) = await ReadLimitsAsync(cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();

        return new SessionRequestsPayload(
            paused,
            only is { } narrowed ? SessionRequestPayload.WireName(narrowed) : null,
            listed.Count,
            [.. listed.Select(request => SessionRequestPayload.From(request, now))],
            reading?.Settings.KillSwitch ?? false,
            [.. (reading?.Paused ?? []).Select(pause => new PausedRepositoryPayload(pause.Repository, pause.FailuresInRow, pause.Since))]);
    }

    /// <summary>Why Backlog's limits hold the Requested request <paramref name="id"/>, with the
    /// request, or null: nothing holds it, it is not Requested — the claim's own refusal says
    /// why — or no limits are read.</summary>
    private async Task<(SessionRequest Request, string Refusal)?> HoldAsync(Guid id, CancellationToken cancellationToken)
    {
        if (limits is null) return null;

        if (await requests.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } request) return null;

        if (request.StateAt(_clock.GetUtcNow()) != SessionRequestState.Requested) return null;

        var (reading, unreadable) = await ReadLimitsAsync(cancellationToken).ConfigureAwait(false);

        if (unreadable) return (request, AgentLimits.UnreadableRefusal);

        return reading?.HoldOf(request) is { } refusal ? (request, refusal) : null;
    }

    /// <summary>Why no answer is delivered now, or null: the kill switch is on, or the settings
    /// that hold it cannot be read (local ADR 0079 §6: the agents deliver nothing).</summary>
    private async Task<string?> StoppedAsync(CancellationToken cancellationToken)
    {
        var (reading, unreadable) = await ReadLimitsAsync(cancellationToken).ConfigureAwait(false);

        return unreadable ? AgentLimits.UnreadableRefusal
            : reading?.Settings.KillSwitch == true ? AgentLimits.KillSwitchRefusal
            : null;
    }

    /// <summary>Backlog's limits, null where no reader is composed, and whether the read failed:
    /// a hold fails closed, a list reports what it could read.</summary>
    private async Task<(AgentLimitsReading? Reading, bool Unreadable)> ReadLimitsAsync(CancellationToken cancellationToken)
    {
        if (limits is null) return (null, false);

        try
        {
            return (await limits.ReadAsync(cancellationToken).ConfigureAwait(false), false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (null, true);
        }
    }

    [McpServerTool(Name = ClaimDelivery, Title = "Claim an answer delivery", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Claims one Pending answer delivery for this dispatcher under a 2-minute lease, so no other dispatcher "
        + "sends it. Answers claimed:false with the reason when it was taken or delivered already - leave it alone. "
        + "Send 'You asked: <question>. The answer from Backlog: <answer>' to its desktopSessionId, then call "
        + "mark_delivery before the lease runs out. Asking again while holding it answers claimed:true. "
        + "While Backlog's kill switch is on it answers claimed:false with the reason: deliver nothing.")]
    public async Task<DeliveryClaimPayload> ClaimDeliveryAsync(
        [Description("The delivery's id, as the wait route or list_deliveries gave it.")]
        Guid id,
        [Description("A name for this dispatcher, the same on every call it makes, e.g. manager-1.")]
        string dispatcher,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var who = Required(dispatcher, nameof(dispatcher));
        var store = Questions();
        var now = _clock.GetUtcNow();

        if (await StoppedAsync(cancellationToken).ConfigureAwait(false) is { } stopped
            && await store.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } waiting)
        {
            return new DeliveryClaimPayload(false, stopped, await DeliveryAsync(waiting, now, cancellationToken).ConfigureAwait(false));
        }

        var outcome = await store.ChangeAsync(id, question => WaitingQuestions.ClaimDelivery(question, who, now), cancellationToken).ConfigureAwait(false);
        var question = Found(id, outcome);

        // The holder asking again already holds it, as with a session request.
        var held = outcome.Succeeded
            || (question.DeliveryAt(now) == AnswerDeliveryState.Claimed && string.Equals(question.DeliveryClaimedBy, who, StringComparison.Ordinal));

        return new DeliveryClaimPayload(held, held ? null : outcome.Refusal, await DeliveryAsync(question, now, cancellationToken).ConfigureAwait(false));
    }

    [McpServerTool(Name = MarkDelivery, Title = "Report what came of a claimed answer delivery", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Reports what this dispatcher did with a delivery it claimed. outcome 'delivered' once the answer was sent "
        + "to the session - Delivered is final; outcome 'released' gives the claim back when the session no longer "
        + "exists or could not be reached, and the wait route offers it again after 2 minutes. Answers marked:false "
        + "with the reason when this dispatcher no longer holds the claim.")]
    public async Task<DeliveryMarkPayload> MarkDeliveryAsync(
        [Description("The delivery's id.")]
        Guid id,
        [Description("'delivered' or 'released'.")]
        string outcome,
        [Description("The dispatcher name the delivery was claimed with.")]
        string dispatcher,
        [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        var who = Required(dispatcher, nameof(dispatcher));
        var asked = (outcome ?? string.Empty).Trim().ToLowerInvariant();
        var store = Questions();
        var now = _clock.GetUtcNow();

        Func<WaitingQuestion, WaitingQuestionOutcome> transition = asked switch
        {
            Delivered => question => WaitingQuestions.MarkDelivered(question, who, now),
            Released => question => WaitingQuestions.ReleaseDelivery(question, who, now),
            _ => throw McpFailure.From(Error.Validation(
                "delivery.outcome",
                $"outcome must be '{Delivered}' or '{Released}', not '{outcome}'."))
        };

        var result = await store.ChangeAsync(id, transition, cancellationToken).ConfigureAwait(false);
        var question = Found(id, result);

        return new DeliveryMarkPayload(asked, result.Succeeded, result.Refusal, await DeliveryAsync(question, now, cancellationToken).ConfigureAwait(false));
    }

    [McpServerTool(Name = ListDeliveries, Title = "List answer deliveries", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "The answer deliveries not yet delivered, oldest answer first, each with its session's desktopSessionId "
        + "(null when the desktop app no longer holds the session open), the question and the answer - every one, "
        + "or only pending or claimed ones. A claim whose lease ran out reads as pending. Read-only.")]
    public async Task<DeliveriesPayload> ListDeliveriesAsync(
        [Description("Optional. Only deliveries reading as this state now: pending or claimed.")]
        string? state = null,
        CancellationToken cancellationToken = default)
    {
        AnswerDeliveryState? only = (state ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "" => null,
            "pending" => AnswerDeliveryState.Pending,
            "claimed" => AnswerDeliveryState.Claimed,
            _ => throw McpFailure.From(Error.Validation(
                "delivery.state",
                $"state must be pending or claimed, not '{state}'."))
        };

        var now = _clock.GetUtcNow();
        var listed = (await Questions().ListUndeliveredAsync(cancellationToken).ConfigureAwait(false))
            .Where(question => only is null || question.DeliveryAt(now) == only)
            .OrderBy(question => question.EndedAt ?? question.AskedAt)
            .ThenBy(question => question.Id)
            .ToList();
        var desktop = await new DesktopSessionIds(sessions)
            .ResolveAsync(listed.Select(question => question.SessionId), cancellationToken).ConfigureAwait(false);

        return new DeliveriesPayload(
            only is { } narrowed ? SessionRequestPayload.WireName(narrowed) : null,
            listed.Count,
            [.. listed.Select(question => AnswerDeliveryPayload.From(question, desktop[question.SessionId], now))]);
    }

    /// <summary>The session a <c>started</c> report names, by its canonical id: a Claude
    /// desktop app id (<c>local_&lt;guid&gt;</c>) is stored as the transcript id its record
    /// names, and stays as reported while the record names none yet — <c>link_session</c>
    /// still matches the request under that alias.</summary>
    private async Task<string> StartedSessionAsync(string? sessionId, CancellationToken cancellationToken) =>
        await new DesktopSessionIds(sessions)
            .CanonicalAsync(Required(sessionId, nameof(sessionId)), cancellationToken)
            .ConfigureAwait(false);

    private IWaitingQuestionStore Questions() =>
        questions ?? throw McpFailure.From(Error.Validation(
            "delivery.not_available",
            "Answer deliveries are not available: this host composed no question relay."));

    private async Task<AnswerDeliveryPayload> DeliveryAsync(WaitingQuestion question, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var targets = await new DesktopSessionIds(sessions).ResolveAsync([question.SessionId], cancellationToken).ConfigureAwait(false);

        return AnswerDeliveryPayload.From(question, targets[question.SessionId], now);
    }

    private static WaitingQuestion Found(Guid id, WaitingQuestionOutcome outcome) =>
        outcome.Question ?? throw McpFailure.From(Error.NotFound(
            "delivery.not_found",
            $"No answer delivery has the id '{id:D}'. Call {ListDeliveries} to see them."));

    private static SessionRequest Found(Guid id, SessionRequestOutcome outcome) =>
        outcome.Request ?? throw McpFailure.From(Error.NotFound(
            "session_request.not_found",
            $"No session request has the id '{id:D}'. Call {ListSessionRequests} to see the queue."));

    private static string Required(string? value, string name)
    {
        var trimmed = (value ?? string.Empty).Trim();

        return trimmed.Length == 0
            ? throw McpFailure.From(Error.Validation($"session_request.{name}_required", $"{name} is required."))
            : trimmed;
    }
}
