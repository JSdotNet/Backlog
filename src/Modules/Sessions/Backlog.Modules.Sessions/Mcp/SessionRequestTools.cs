
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;


namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The names the dispatcher use cases of local ADR 0094 §4 publish — claim a session request,
/// report what came of it, list the queue — and the answer delivery use cases beside them (§9),
/// with the checks they share. Their groups (<see cref="SessionsMcpTools.SessionRequests"/>) sit
/// behind <c>session-requests</c>. The wait is the <c>GET /session-requests/wait</c> route, not a
/// tool, because a call held open would tie up the stateless transport.
/// <para>
/// No use case here creates a request, takes a brief (<see cref="Contracts.SessionRequests.BriefFor"/>
/// builds it), or pauses the queue (<see cref="SetDispatchPaused"/>).
/// </para>
/// </summary>
/// <remarks>
/// The delivery tools share the flag because the Manager that dispatches is the one that
/// delivers, on the same wait route.
/// Rule: .devbook/domain/sessions/domain.invariants.md#session-request-queue
/// </remarks>
public static class SessionRequestTools
{
    internal const string ClaimSessionRequest = global::Backlog.Modules.Sessions.ClaimSessionRequest.Tool.Name;
    internal const string MarkSessionRequest = global::Backlog.Modules.Sessions.MarkSessionRequest.Tool.Name;
    internal const string ListSessionRequests = global::Backlog.Modules.Sessions.ListSessionRequests.Tool.Name;
    internal const string ClaimDelivery = global::Backlog.Modules.Sessions.ClaimDelivery.Tool.Name;
    internal const string MarkDelivery = global::Backlog.Modules.Sessions.MarkDelivery.Tool.Name;
    internal const string ListDeliveries = global::Backlog.Modules.Sessions.ListDeliveries.Tool.Name;

    /// <summary>The <c>outcome</c> that reports an answer sent to its session.</summary>
    internal const string Delivered = "delivered";

    /// <summary>The <c>outcome</c> that reports the session a dispatcher started.</summary>
    internal const string Started = "started";

    /// <summary>The <c>outcome</c> that gives a claim back without starting anything.</summary>
    internal const string Released = "released";

    /// <summary>Why Backlog's limits hold the Requested request <paramref name="id"/>, with the
    /// request, or null: nothing holds it, it is not Requested — the claim's own refusal says
    /// why — or no limits are read.</summary>
    internal static async Task<(SessionRequest Request, string Refusal)?> HoldAsync(
        ISessionRequestStore requests, IAgentLimitsReader? limits, TimeProvider clock, Guid id, CancellationToken cancellationToken)
    {
        if (limits is null) return null;

        if (await requests.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } request) return null;

        if (request.StateAt(clock.GetUtcNow()) != SessionRequestState.Requested) return null;

        var (reading, unreadable) = await ReadLimitsAsync(limits, cancellationToken).ConfigureAwait(false);

        if (unreadable) return (request, AgentLimits.UnreadableRefusal);

        return reading?.HoldOf(request) is { } refusal ? (request, refusal) : null;
    }

    /// <summary>Why no answer is delivered now, or null: the kill switch is on, or the settings
    /// that hold it cannot be read (local ADR 0094 §20: the agents deliver nothing).</summary>
    internal static async Task<string?> StoppedAsync(IAgentLimitsReader? limits, CancellationToken cancellationToken)
    {
        var (reading, unreadable) = await ReadLimitsAsync(limits, cancellationToken).ConfigureAwait(false);

        return unreadable ? AgentLimits.UnreadableRefusal
            : reading?.Settings.KillSwitch == true ? AgentLimits.KillSwitchRefusal
            : null;
    }

    /// <summary>Backlog's limits, null where no reader is composed, and whether the read failed:
    /// a hold fails closed, a list reports what it could read.</summary>
    internal static async Task<(AgentLimitsReading? Reading, bool Unreadable)> ReadLimitsAsync(IAgentLimitsReader? limits, CancellationToken cancellationToken)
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

    /// <summary>The session a <c>started</c> report names, by its canonical id: a Claude
    /// desktop app id (<c>local_&lt;guid&gt;</c>) is stored as the transcript id its record
    /// names, and stays as reported while the record names none yet — <c>link_session</c>
    /// still matches the request under that alias.</summary>
    internal static async Task<string> StartedSessionAsync(IAgentSessionSource? sessions, string? sessionId, CancellationToken cancellationToken) =>
        await new DesktopSessionIds(sessions)
            .CanonicalAsync(Required(sessionId, nameof(sessionId)), cancellationToken)
            .ConfigureAwait(false);

    internal static IWaitingQuestionStore Questions(IWaitingQuestionStore? questions) =>
        questions ?? throw McpFailure.From(Error.Validation(
            "delivery.not_available",
            "Answer deliveries are not available: this host composed no question relay."));

    internal static async Task<AnswerDeliveryPayload> DeliveryAsync(
        IAgentSessionSource? sessions, WaitingQuestion question, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var targets = await new DesktopSessionIds(sessions).ResolveAsync([question.SessionId], cancellationToken).ConfigureAwait(false);

        return AnswerDeliveryPayload.From(question, targets[question.SessionId], now);
    }

    internal static WaitingQuestion Found(Guid id, WaitingQuestionOutcome outcome) =>
        outcome.Question ?? throw McpFailure.From(Error.NotFound(
            "delivery.not_found",
            $"No answer delivery has the id '{id:D}'. Call {ListDeliveries} to see them."));

    internal static SessionRequest Found(Guid id, SessionRequestOutcome outcome) =>
        outcome.Request ?? throw McpFailure.From(Error.NotFound(
            "session_request.not_found",
            $"No session request has the id '{id:D}'. Call {ListSessionRequests} to see the queue."));

    internal static string Required(string? value, string name)
    {
        var trimmed = (value ?? string.Empty).Trim();

        return trimmed.Length == 0
            ? throw McpFailure.From(Error.Validation($"session_request.{name}_required", $"{name} is required."))
            : trimmed;
    }
}
