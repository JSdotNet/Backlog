using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SessionRequestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>list_session_requests</c>: this machine's session requests in queue order (local ADR 0094
/// §4), with the queue's paused state and the limits that hold claims (§18–§20).
/// </summary>
public static class ListSessionRequests
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    public sealed record Query(string? State = null);

    /// <summary>Reads the queue, narrowed to one state where asked.</summary>
    /// <param name="requests">This machine's session request queue.</param>
    /// <param name="clock">What "now" is, for the state each request reads as; optional so a test can pin it.</param>
    /// <param name="limits">Backlog's limits on the orchestrating agents; null where the host reads none.</param>
    public sealed class Handler(
        ISessionRequestStore requests,
        TimeProvider? clock = null,
        IAgentLimitsReader? limits = null) : IQueryHandler<Query, SessionRequestsPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<SessionRequestsPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var state = query.State;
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
            var (reading, _) = await ReadLimitsAsync(limits, cancellationToken).ConfigureAwait(false);
            var now = _clock.GetUtcNow();

            return new SessionRequestsPayload(
                paused,
                only is { } narrowed ? SessionRequestPayload.WireName(narrowed) : null,
                listed.Count,
                [.. listed.Select(request => SessionRequestPayload.From(request, now))],
                reading?.Settings.KillSwitch ?? false,
                [.. (reading?.Paused ?? []).Select(pause => new PausedRepositoryPayload(pause.Repository, pause.FailuresInRow, pause.Since))]);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Query"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, SessionRequestsPayload> handler)
    {
        public const string Name = "list_session_requests";

        [McpServerTool(Name = Name, Title = "List session requests", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "This machine's session requests in queue order - the order the person set in the app, requests never "
            + "moved oldest first - each with its state, clone folder and brief - every one, or only those in one state - "
            + "and paused: true while the person has paused the queue, when every claim is refused and nothing should be "
            + "started; killSwitch: true while every orchestrating agent is stopped; and pausedRepositories, those paused "
            + "after three failed sessions in a row, whose requests are refused a claim until the person resumes them. For a dispatcher that restarts: what it claimed or started before. Read-only.")]
        public Task<SessionRequestsPayload> ListSessionRequestsAsync(
            [Description("Optional. Only requests reading as this state now: requested, claimed, started, linked or cancelled. A claim whose lease ran out reads as requested.")]
            string? state = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(state), cancellationToken);
    }
}
