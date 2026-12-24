using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SessionRequestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>claim_delivery</c>: a dispatcher claims one Pending answer delivery under a 2-minute lease
/// (local ADR 0094 §9); while the kill switch is on, nothing is delivered (§20).
/// </summary>
public static class ClaimDelivery
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(Guid Id, string Dispatcher, string? SessionId = null);

    /// <summary>Claims the delivery, or answers why it was not.</summary>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    /// <param name="questions">This machine's waiting questions; null where the host composed no
    /// relay, and then the tool refuses.</param>
    /// <param name="sessions">The session list, read for the desktop id the delivery is sent to;
    /// null where the host composed none.</param>
    /// <param name="limits">Backlog's limits on the orchestrating agents; null where the host reads none.</param>
    public sealed class Handler(
        TimeProvider? clock = null,
        IWaitingQuestionStore? questions = null,
        IAgentSessionSource? sessions = null,
        IAgentLimitsReader? limits = null) : ICommandHandler<Command, DeliveryClaimPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<DeliveryClaimPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (id, dispatcher, _) = command;
            var who = Required(dispatcher, nameof(dispatcher));
            var store = Questions(questions);
            var now = _clock.GetUtcNow();

            if (await StoppedAsync(limits, cancellationToken).ConfigureAwait(false) is { } stopped
                && await store.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } waiting)
            {
                return new DeliveryClaimPayload(false, stopped, await DeliveryAsync(sessions, waiting, now, cancellationToken).ConfigureAwait(false));
            }

            var outcome = await store.ChangeAsync(id, question => WaitingQuestions.ClaimDelivery(question, who, now), cancellationToken).ConfigureAwait(false);
            var question = Found(id, outcome);

            // The holder asking again already holds it, as with a session request.
            var held = outcome.Succeeded
                || (question.DeliveryAt(now) == AnswerDeliveryState.Claimed && string.Equals(question.DeliveryClaimedBy, who, StringComparison.Ordinal));

            return new DeliveryClaimPayload(held, held ? null : outcome.Refusal, await DeliveryAsync(sessions, question, now, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DeliveryClaimPayload> handler)
    {
        public const string Name = "claim_delivery";

        [McpServerTool(Name = Name, Title = "Claim an answer delivery", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Claims one Pending answer delivery for this dispatcher under a 2-minute lease, so no other dispatcher "
            + "sends it. Answers claimed:false with the reason when it was taken or delivered already - leave it alone. "
            + "Send 'You asked: <question>. The answer from Backlog: <answer>' to its desktopSessionId, then call "
            + "mark_delivery before the lease runs out. Asking again while holding it answers claimed:true. "
            + "While Backlog's kill switch is on it answers claimed:false with the reason: deliver nothing.")]
        public Task<DeliveryClaimPayload> ClaimDeliveryAsync(
            [Description("The delivery's id, as the wait route or list_deliveries gave it.")]
            Guid id,
            [Description("A name for this dispatcher, the same on every call it makes, e.g. manager-1.")]
            string dispatcher,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, dispatcher, sessionId), cancellationToken);
    }
}
