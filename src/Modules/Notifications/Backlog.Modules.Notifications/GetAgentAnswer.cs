using System.ComponentModel;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Mcp;
using Backlog.SharedKernel.Handlers;
using ModelContextProtocol.Server;
using static Backlog.Modules.Notifications.Mcp.NotificationTools;

namespace Backlog.Modules.Notifications;

/// <summary><c>get_answer</c>: where a notification this server published stands, or a waiting question,
/// held at most <see cref="NotificationTools.MaxWaitSeconds"/> for its answer.</summary>
public static class GetAgentAnswer
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork(NotificationsMcpTools.ThroughTheUseCases)]
    public sealed record Command(
        Guid Id,
        string? SessionId = null,
        int? WaitSeconds = null);

    /// <summary>Does what the tool asks, as the tool always did.</summary>
    public sealed class Handler(IQueryHandler<GetNotificationStatus.Query, Result<NotificationStatus>> statuses, IQuestionRelay? relay = null)
        : ICommandHandler<Command, NotificationAnswerPayload>
    {
        public async Task<NotificationAnswerPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (id, sessionId, waitSeconds) = command;

            var wait = ReadWait(waitSeconds);

            if (await OwnWaitingQuestionAsync(relay, id, sessionId, cancellationToken).ConfigureAwait(false) is { } waiting)
            {
                var held = await relay!.WaitAsync(waiting.Id, wait, cancellationToken).ConfigureAwait(false) ?? waiting;

                return NotificationAnswerPayload.From(held);
            }

            var status = await OwnStatusAsync(statuses, id, sessionId, cancellationToken).ConfigureAwait(false);

            return NotificationAnswerPayload.From(status);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, NotificationAnswerPayload> handler)
    {
        public const string Name = NotificationTools.GetAnswer;

        [McpServerTool(Name = Name, Title = "Read the answer to a question", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Where a notification you published stands: pending while nobody has answered, answered with the chosen "
            + "choices and the open answer's text, closed with the reason it was closed with, or acknowledged for an "
            + "alert the person saw. Poll it after ask; once it is not pending it never changes again. "
            + "For a waiting question's id it answers open, answered with answers keyed by question text (several picked "
            + "labels comma-joined, and as an array per multi-select in selections), or closed with its reason; "
            + "waitSeconds holds the call until then, at most 55 seconds.")]
        public Task<NotificationAnswerPayload> GetAnswerAsync(
            [Description("The notification's id, as ask or notify answered it, or the waiting question's id.")]
            Guid id,
            [Description("Your Claude session id, when you passed one to ask or notify; required then.")]
            string? sessionId = null,
            [Description("For a waiting question: how long to hold the call for the answer, 1 to 55 seconds; a longer wait is held 55. Omit to answer at once.")]
            int? waitSeconds = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, sessionId, waitSeconds), cancellationToken);
    }
}
