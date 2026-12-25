using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel;

namespace Backlog.Channel.Mcp;

/// <summary>
/// The long poll a dispatcher waits on: <c>GET /session-requests/wait</c>, behind <c>/mcp</c>'s
/// guard. Answers <c>200</c> with one item as soon as there is work, <c>204</c> once
/// <see cref="Hold"/> passes without any, and <c>404</c> while <c>session-requests</c> is off. The
/// item's <c>kind</c> is <c>delivery</c> (<see cref="AnswerDeliveryPayload"/>, first, for a session
/// the desktop app holds open) or <c>request</c> (<see cref="SessionRequestPayload"/>, the head of
/// the queue, none while paused). It hands a request out and never claims it. A <c>sessionId</c>
/// query parameter records the call as that Manager's check-in; a register failure never fails it.
/// </summary>
/// <remarks>Decision: local ADR 0094 §4</remarks>
public static class SessionRequestWaitEndpoint
{
    /// <summary>Where the route is served, under the listener's address.</summary>
    public const string RoutePath = "/session-requests/wait";

    /// <summary>How long a call is held open before it answers <c>204</c>.</summary>
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(50);

    /// <summary>How often the queue is asked while a call is held.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>How long a dispatcher is asked to wait after a <c>503</c>.</summary>
    public const int RetryAfterSeconds = 5;

    /// <summary>What to send: the status code, the request as JSON with a <c>200</c>,
    /// and with a <c>503</c> the failure for the head to log and the seconds for a
    /// <c>Retry-After</c>.</summary>
    public sealed record Reply(int StatusCode, byte[] Body, Exception? Failure = null, int? RetryAfterSeconds = null)
    {
        public const string ContentType = "application/json; charset=utf-8";
    }

    /// <summary>The <c>kind</c> a session request is handed out with.</summary>
    public const string RequestKind = "request";

    /// <summary>
    /// Waits for a delivery or the Requested request at the head of the queue, for up to <paramref name="hold"/>
    /// (<see cref="Hold"/> when null), asking the queue every
    /// <paramref name="pollInterval"/> (<see cref="PollInterval"/> when null). The flag is read on
    /// every poll, so a held call answers <c>404</c> once it goes off; an unreadable queue answers
    /// <c>503</c> with <c>Retry-After</c>. A delivery's desktop session is read once per call.
    /// </summary>
    /// <param name="questions">The waiting questions whose deliveries are handed out; null
    /// where the host composed no relay, and then only requests are.</param>
    /// <param name="sessions">The session list, for each delivery's desktop session id.</param>
    /// <param name="sessionId">The calling Manager's own session id, whose check-in the wait
    /// moves; null or blank when the call names none, and then nothing is recorded.</param>
    /// <param name="loops">The Loop Register the wait is recorded in; null where the host
    /// composed none.</param>
    /// <param name="contact">Where the call is recorded as dispatcher contact while held and
    /// when answered; a <c>404</c> is no contact. Null where the host keeps no record.</param>
    /// <param name="limits">Backlog's limits on the orchestrating agents (local ADR 0094 §18–§20); a
    /// request they hold is not handed out. Null where the host reads none.</param>
    public static async Task<Reply> WaitAsync(
        ISessionRequestStore requests,
        IAppFeatureSettings features,
        TimeProvider clock,
        CancellationToken cancellationToken,
        TimeSpan? hold = null,
        TimeSpan? pollInterval = null,
        IWaitingQuestionStore? questions = null,
        IAgentSessionSource? sessions = null,
        string? sessionId = null,
        ILoopRegister? loops = null,
        DispatcherContact? contact = null,
        IAgentLimitsReader? limits = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(clock);

        if (!features.IsEnabled(SessionFeatures.SessionRequests)) return new Reply(404, []);

        Reply reply;

        using (contact?.Hold())
        {
            reply = await HoldAsync(requests, features, clock, cancellationToken, hold, pollInterval, questions, sessions, sessionId, loops, limits).ConfigureAwait(false);
        }

        if (reply.StatusCode != 404) contact?.Heard();

        return reply;
    }

    /// <summary>The held call itself, once the flag has let it in.</summary>
    private static async Task<Reply> HoldAsync(
        ISessionRequestStore requests,
        IAppFeatureSettings features,
        TimeProvider clock,
        CancellationToken cancellationToken,
        TimeSpan? hold,
        TimeSpan? pollInterval,
        IWaitingQuestionStore? questions,
        IAgentSessionSource? sessions,
        string? sessionId,
        ILoopRegister? loops,
        IAgentLimitsReader? limits)
    {
        var interval = pollInterval ?? PollInterval;
        var deadline = clock.GetUtcNow() + (hold ?? Hold);
        var desktop = new DesktopSessionIds(sessions);
        Exception? keptFailure = null;

        try
        {
            await RecordWaitAsync(sessionId, loops, features, clock, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The Loop Register could not be written: the wait is the Manager's way to its
            // work, so the queue is still served and the failure is kept for the head to log.
            keptFailure = failure;
        }

        while (true)
        {
            if (!features.IsEnabled(SessionFeatures.SessionRequests)) return new Reply(404, []);

            byte[]? body = null;

            // The limits' settings, read on every poll while a reader is composed. The kill switch,
            // or settings that cannot be read, hand out nothing: no delivery and no request
            // (local ADR 0094 §20).
            var (stopped, limitsFailure) = await StoppedAsync(limits, cancellationToken).ConfigureAwait(false);
            keptFailure ??= limitsFailure;

            try
            {
                if (!stopped) body = await NextDeliveryAsync(questions, desktop, clock, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // The deliveries could not be read: the session requests do not depend on
                // them, so the queue is still answered rather than held up behind them.
                keptFailure ??= failure;
                body = null;
            }

            try
            {
                if (!stopped)
                {
                    if (body is null)
                    {
                        var (next, unread) = await NextRequestAsync(requests, limits, clock, cancellationToken).ConfigureAwait(false);
                        keptFailure ??= unread;

                        if (next is not null) body = RequestItem(SessionRequestPayload.From(next, clock.GetUtcNow()));
                    }
                }
            }
            catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                return new Reply(503, [], failure, RetryAfterSeconds);
            }

            if (body is not null) return new Reply(200, body, keptFailure);

            var left = deadline - clock.GetUtcNow();

            if (left <= TimeSpan.Zero) return new Reply(204, [], keptFailure);

            await Task.Delay(left < interval ? left : interval, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Whether the wait hands out nothing: the kill switch is on, or the person's
    /// settings, the kill switch among them, could not be read, so the wait fails closed. Never
    /// where no reader is composed.</summary>
    private static async Task<(bool Stopped, Exception? Failure)> StoppedAsync(IAgentLimitsReader? limits, CancellationToken cancellationToken)
    {
        if (limits is null) return (false, null);

        try
        {
            return ((await limits.ReadSettingsAsync(cancellationToken).ConfigureAwait(false)).KillSwitch, null);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return (true, failure);
        }
    }

    /// <summary>
    /// The request to hand out: the head of the queue (<see cref="ISessionRequestStore.NextAsync"/>,
    /// none while the queue is paused), or, when Backlog's limits hold it, the first Requested
    /// one in queue order they do not hold. None, with the failure, while the limits cannot be read.
    /// </summary>
    /// <remarks>The limits are read only once a request waits: what was spent and what is paused
    /// takes a listing of every delivery run and session.</remarks>
    private static async Task<(SessionRequest? Request, Exception? LimitsFailure)> NextRequestAsync(
        ISessionRequestStore requests,
        IAgentLimitsReader? limits,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var next = await requests.NextAsync(cancellationToken).ConfigureAwait(false);

        if (next is null || limits is null) return (next, null);

        AgentLimitsReading reading;

        try
        {
            reading = await limits.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return (null, failure);
        }

        // Asked again: the limits can take seconds to read, and the request may have been claimed,
        // or the queue paused, meanwhile.
        next = await requests.NextAsync(cancellationToken).ConfigureAwait(false);

        if (next is null || reading.HoldOf(next) is null) return (next, null);

        var waiting = SessionRequests.Waiting(await requests.ListAsync(null, cancellationToken).ConfigureAwait(false), clock.GetUtcNow());

        return (waiting.FirstOrDefault(request => reading.HoldOf(request) is null), null);
    }

    /// <summary>The wait recorded as <paramref name="sessionId"/>'s check-in, when the call
    /// names a session, the host composed a register and <c>sessions</c> is on (local ADR
    /// 0094 §14). A session the register does not know is left unknown.</summary>
    private static async Task RecordWaitAsync(
        string? sessionId,
        ILoopRegister? loops,
        IAppFeatureSettings features,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (loops is null || string.IsNullOrWhiteSpace(sessionId) || !features.IsEnabled(SessionFeatures.Sessions)) return;

        await loops.RecordWaitAsync(sessionId.Trim(), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The oldest due delivery whose session the desktop app holds open, as JSON,
    /// or null.</summary>
    private static async Task<byte[]?> NextDeliveryAsync(
        IWaitingQuestionStore? questions,
        DesktopSessionIds desktop,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (questions is null) return null;

        var now = clock.GetUtcNow();
        var due = WaitingQuestions.DueDeliveries(await questions.ListUndeliveredAsync(cancellationToken).ConfigureAwait(false), now);

        if (due.Count == 0) return null;

        var ids = await desktop.ResolveAsync(due.Select(question => question.SessionId), cancellationToken).ConfigureAwait(false);

        return WaitingQuestions.FirstDeliverable(due, ids) is { } first
            ? JsonSerializer.SerializeToUtf8Bytes(AnswerDeliveryPayload.From(first, ids[first.SessionId], now), Json)
            : null;
    }

    /// <summary>A session request as the route hands it out: <c>kind</c> <c>request</c>, and
    /// the request's own entry-or-plan kind as <c>requestKind</c>.</summary>
    private static byte[] RequestItem(SessionRequestPayload request)
    {
        var item = JsonSerializer.SerializeToNode(request, Json)!.AsObject();
        var requestKind = item["kind"]?.DeepClone();

        item.Remove("kind");

        var shaped = new JsonObject { ["kind"] = RequestKind, ["requestKind"] = requestKind };

        foreach (var (name, value) in item.ToList())
        {
            item.Remove(name);
            shaped[name] = value;
        }

        return JsonSerializer.SerializeToUtf8Bytes(shaped, Json);
    }
}
