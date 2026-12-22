using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SessionRequestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>list_deliveries</c>: the answer deliveries not yet delivered, oldest answer first (local
/// ADR 0094 §9), each with the desktop id of the session it is sent to.
/// </summary>
public static class ListDeliveries
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string? State = null);

    /// <summary>Reads the undelivered answers, narrowed to one state where asked.</summary>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    /// <param name="questions">This machine's waiting questions; null where the host composed no
    /// relay, and then the tool refuses.</param>
    /// <param name="sessions">The session list, read for the desktop id each delivery is sent to;
    /// null where the host composed none.</param>
    public sealed class Handler(
        TimeProvider? clock = null,
        IWaitingQuestionStore? questions = null,
        IAgentSessionSource? sessions = null) : IQueryHandler<Query, DeliveriesPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<DeliveriesPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var state = query.State;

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
            var listed = (await Questions(questions).ListUndeliveredAsync(cancellationToken).ConfigureAwait(false))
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
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, DeliveriesPayload> handler)
    {
        public const string Name = "list_deliveries";

        [McpServerTool(Name = Name, Title = "List answer deliveries", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The answer deliveries not yet delivered, oldest answer first, each with its session's desktopSessionId "
            + "(null when the desktop app no longer holds the session open), the question and the answer - every one, "
            + "or only pending or claimed ones. A claim whose lease ran out reads as pending. Read-only.")]
        public Task<DeliveriesPayload> ListDeliveriesAsync(
            [Description("Optional. Only deliveries reading as this state now: pending or claimed.")]
            string? state = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(state), cancellationToken);
    }
}
