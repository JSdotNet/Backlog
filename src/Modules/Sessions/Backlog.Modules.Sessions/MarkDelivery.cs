using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SessionRequestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>mark_delivery</c>: a dispatcher reports what it did with a delivery it claimed — sent, or
/// the claim given back (local ADR 0094 §9).
/// </summary>
public static class MarkDelivery
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(Guid Id, string Outcome, string Dispatcher, string? SessionId = null);

    /// <summary>Marks the delivery Delivered, or gives the claim back.</summary>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    /// <param name="questions">This machine's waiting questions; null where the host composed no
    /// relay, and then the tool refuses.</param>
    /// <param name="sessions">The session list, read for the desktop id the delivery is sent to;
    /// null where the host composed none.</param>
    public sealed class Handler(
        TimeProvider? clock = null,
        IWaitingQuestionStore? questions = null,
        IAgentSessionSource? sessions = null) : ICommandHandler<Command, DeliveryMarkPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<DeliveryMarkPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (id, outcome, dispatcher, _) = command;
            var who = Required(dispatcher, nameof(dispatcher));
            var asked = (outcome ?? string.Empty).Trim().ToLowerInvariant();
            var store = Questions(questions);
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

            return new DeliveryMarkPayload(asked, result.Succeeded, result.Refusal, await DeliveryAsync(sessions, question, now, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, DeliveryMarkPayload> handler)
    {
        public const string Name = "mark_delivery";

        [McpServerTool(Name = Name, Title = "Report what came of a claimed answer delivery", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Reports what this dispatcher did with a delivery it claimed. outcome 'delivered' once the answer was sent "
            + "to the session - Delivered is final; outcome 'released' gives the claim back when the session no longer "
            + "exists or could not be reached, and the wait route offers it again after 2 minutes. Answers marked:false "
            + "with the reason when this dispatcher no longer holds the claim.")]
        public Task<DeliveryMarkPayload> MarkDeliveryAsync(
            [Description("The delivery's id.")]
            Guid id,
            [Description("'delivered' or 'released'.")]
            string outcome,
            [Description("The dispatcher name the delivery was claimed with.")]
            string dispatcher,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, outcome, dispatcher, sessionId), cancellationToken);
    }
}
