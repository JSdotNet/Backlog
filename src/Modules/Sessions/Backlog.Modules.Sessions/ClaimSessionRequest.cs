using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SessionRequestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>claim_session_request</c>: a dispatcher claims one Requested session request under a
/// 2-minute lease (local ADR 0094 §4), unless Backlog's limits hold it (§18–§20).
/// </summary>
public static class ClaimSessionRequest
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(Guid Id, string Dispatcher, string? SessionId = null);

    /// <summary>Claims the request, or answers why it was not.</summary>
    /// <param name="requests">This machine's session request queue.</param>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    /// <param name="limits">Backlog's limits on the orchestrating agents: a request they hold is
    /// refused a claim; null where the host reads none, and then nothing is held.</param>
    public sealed class Handler(
        ISessionRequestStore requests,
        TimeProvider? clock = null,
        IAgentLimitsReader? limits = null) : ICommandHandler<Command, SessionRequestClaimPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<SessionRequestClaimPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (id, dispatcher, _) = command;
            var who = Required(dispatcher, nameof(dispatcher));

            if (await HoldAsync(requests, limits, _clock, id, cancellationToken).ConfigureAwait(false) is { } hold)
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
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, SessionRequestClaimPayload> handler)
    {
        public const string Name = "claim_session_request";

        [McpServerTool(Name = Name, Title = "Claim a session request", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Claims one Requested session request for this dispatcher under a 2-minute lease, so no other dispatcher "
            + "starts it. Answers claimed:false with the reason when it was taken already - leave that request alone - "
            + "or when the person paused the queue ('The session queue is paused.'), which starts nothing until resumed - "
            + "or when Backlog's limits hold it: the kill switch, its repository paused after three failed sessions in a "
            + "row, the daily token budget spent, or its entry's per-item cap spent. Start the session with the brief the answer carries, in its cloneFolder, then call mark_session_request "
            + "before the lease runs out. Not idempotent: a second claim of the same request is refused.")]
        public Task<SessionRequestClaimPayload> ClaimSessionRequestAsync(
            [Description("The request's id, as the wait route or list_session_requests gave it.")]
            Guid id,
            [Description("A name for this dispatcher, the same on every call it makes, e.g. manager-1.")]
            string dispatcher,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, dispatcher, sessionId), cancellationToken);
    }
}
