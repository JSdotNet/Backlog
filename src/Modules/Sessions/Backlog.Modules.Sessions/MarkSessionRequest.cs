using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.SessionRequestTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>mark_session_request</c>: a dispatcher reports what it did with a request it claimed —
/// the session it started, or the claim given back (local ADR 0094 §4).
/// </summary>
public static class MarkSessionRequest
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(Guid Id, string Outcome, string Dispatcher, string? SessionId = null);

    /// <summary>Moves the request to Started, or gives the claim back.</summary>
    /// <param name="requests">This machine's session request queue.</param>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    /// <param name="sessions">The session list, read for the canonical id of the session
    /// started; null where the host composed none.</param>
    public sealed class Handler(
        ISessionRequestStore requests,
        TimeProvider? clock = null,
        IAgentSessionSource? sessions = null) : ICommandHandler<Command, SessionRequestMarkPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<SessionRequestMarkPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (id, outcome, dispatcher, sessionId) = command;
            var who = Required(dispatcher, nameof(dispatcher));
            var asked = (outcome ?? string.Empty).Trim().ToLowerInvariant();

            var result = asked switch
            {
                Started => await requests.ReportStartedAsync(id, who, await StartedSessionAsync(sessions, sessionId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
                Released => await requests.ReleaseAsync(id, who, cancellationToken).ConfigureAwait(false),
                _ => throw McpFailure.From(Error.Validation(
                    "session_request.outcome",
                    $"outcome must be '{Started}' or '{Released}', not '{outcome}'."))
            };

            var request = Found(id, result);

            return new SessionRequestMarkPayload(asked, result.Succeeded, result.Refusal, SessionRequestPayload.From(request, _clock.GetUtcNow()));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, SessionRequestMarkPayload> handler)
    {
        public const string Name = "mark_session_request";

        [McpServerTool(Name = Name, Title = "Report what came of a claimed session request", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Reports what this dispatcher did with a request it claimed. outcome 'started' with the sessionId of the "
            + "session it started moves the request to Started; outcome 'released' gives the claim back, so the request "
            + "is Requested again for any dispatcher. 'started' still counts after this dispatcher's lease ran out, as "
            + "long as no other dispatcher claimed the request since; 'released' does not. Answers marked:false with the "
            + "reason otherwise - another dispatcher holds the claim, or the request was cancelled.")]
        public Task<SessionRequestMarkPayload> MarkSessionRequestAsync(
            [Description("The request's id.")]
            Guid id,
            [Description("'started' or 'released'.")]
            string outcome,
            [Description("The dispatcher name the request was claimed with.")]
            string dispatcher,
            [Description("The id of the session started for the request. Required with 'started', ignored with 'released'.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, outcome, dispatcher, sessionId), cancellationToken);
    }
}
