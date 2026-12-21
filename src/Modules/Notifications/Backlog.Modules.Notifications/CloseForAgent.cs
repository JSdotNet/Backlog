using System.ComponentModel;
using System.Text.Json;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Mcp;
using Backlog.SharedKernel.Handlers;
using ModelContextProtocol.Server;
using static Backlog.Modules.Notifications.Mcp.NotificationTools;

namespace Backlog.Modules.Notifications;

/// <summary><c>close</c>: withdraws a notification this server published, or closes a waiting question.</summary>
public static class CloseForAgent
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork(NotificationsMcpTools.ThroughTheUseCases)]
    public sealed record Command(
        Guid Id,
        string? Reason = null,
        string? SessionId = null,
        Dictionary<string, JsonElement>? Answers = null);

    /// <summary>Does what the tool asks, as the tool always did.</summary>
    public sealed class Handler(ICommandHandler<CloseNotification.Command, Result> close, IQueryHandler<GetNotificationStatus.Query, Result<NotificationStatus>> statuses, IQuestionRelay? relay = null)
        : ICommandHandler<Command, NotificationAnswerPayload>
    {
        public async Task<NotificationAnswerPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (id, reason, sessionId, answers) = command;

            if (await OwnWaitingQuestionAsync(relay, id, sessionId, cancellationToken).ConfigureAwait(false) is { } waiting)
                return await RelayCloseAsync(relay!, waiting, reason, answers, cancellationToken).ConfigureAwait(false);

            _ = await OwnStatusAsync(statuses, id, sessionId, cancellationToken).ConfigureAwait(false);

            var closed = await close.Handle(new CloseNotification.Command(id, reason), cancellationToken).ConfigureAwait(false);
            if (closed is Failure { Error: var error }) throw McpFailure.From(NotificationsPublishedCodes.Published(error));

            return NotificationAnswerPayload.From(
                (await statuses.Handle(new GetNotificationStatus.Query(id), cancellationToken).ConfigureAwait(false)).ValueOrThrow());
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, NotificationAnswerPayload> handler)
    {
        public const string Name = NotificationTools.Close;

        [McpServerTool(Name = Name, Title = "Withdraw a notification", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Closes an open notification you published, with an optional reason, on every device: use it when you no "
            + "longer need the answer. A reply sent afterwards is rejected as closed. Refused for one already answered, "
            + "acknowledged or closed, and for one this server did not publish. "
            + "For a waiting question's id the reason is answered-in-session (with answers), timed-out or session-ended, "
            + "and every notification it was published as closes with it. Once Backlog has answered it, answered-in-session "
            + "or session-ended withdraws the answer's message if it is not sent yet, and the question stays answered with "
            + "Backlog's answers; timed-out is refused then.")]
        public Task<NotificationAnswerPayload> CloseAsync(
            [Description("The notification's id, as ask or notify answered it, or the waiting question's id.")]
            Guid id,
            [Description("Why it is withdrawn, in words, e.g. \"Decided without it\". Optional. For a waiting question: answered-in-session, timed-out or session-ended.")]
            string? reason = null,
            [Description("Your Claude session id, when you passed one to ask or notify; required then.")]
            string? sessionId = null,
            [Description("With answered-in-session: the answers the person gave in the session, keyed by question text - as the question dialog answers: a string, or for several picked labels an array of them or the labels comma-joined.")]
            Dictionary<string, JsonElement>? answers = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, reason, sessionId, answers), cancellationToken);
    }
}
