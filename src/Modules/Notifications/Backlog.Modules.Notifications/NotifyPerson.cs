using System.ComponentModel;
using Backlog.Modules.Sessions.Abstractions;
using ModelContextProtocol.Protocol;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Mcp;
using Backlog.SharedKernel.Handlers;
using ModelContextProtocol.Server;
using static Backlog.Modules.Notifications.Mcp.NotificationTools;

namespace Backlog.Modules.Notifications;

/// <summary><c>notify</c>: a session tells the person something, under the <c>mcp</c> source with a fresh key
/// (local ADR 0039); its images are checked by <see cref="AgentImages"/> first.</summary>
public static class NotifyPerson
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork(NotificationsMcpTools.ThroughTheUseCases)]
    public sealed record Command(
        string Title,
        string? Summary = null,
        string? Body = null,
        string? Severity = null,
        string? SessionId = null,
        Implementation? Client = null,
        string[]? Images = null);

    /// <summary>Does what the tool asks, as the tool always did.</summary>
    public sealed class Handler(ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>> publish, IRegisteredClones? clones = null)
        : ICommandHandler<Command, NotificationPublishedPayload>
    {
        public async Task<NotificationPublishedPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (title, summary, body, severity, sessionId, client, images) = command;

            var attached = AgentImages.Check(images, body, clones).ValueOrThrow();
            var key = NewKey();
            var draft = new NotificationDraft(
                new NotificationSource(SourceContext, key),
                SessionSubject(sessionId),
                NotificationKind.Alert,
                ReadSeverity(severity),
                title,
                summary ?? string.Empty,
                body ?? string.Empty,
                Origin: Origin(client, sessionId, NotificationOrigins.McpNotify),
                Images: attached);

            var id = (await publish.Handle(new PublishNotification.Command(draft), cancellationToken).ConfigureAwait(false)).Published().ValueOrThrow().Id;

            return new NotificationPublishedPayload(id);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, NotificationPublishedPayload> handler)
    {
        public const string Name = NotificationTools.Notify;

        [McpServerTool(Name = Name, Title = "Tell the person something", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Publishes an alert: something the person should know, on this desktop and on every paired device. Nothing "
            + "waits on it. Answers the notification's id, which close takes. Pass sessionId - your Claude session id - "
            + "so the alert is about your session; then pass it to close too. Calling it twice publishes two. "
            + ImagesHelp)]
        public Task<NotificationPublishedPayload> NotifyAsync(
            [Description("One line of plain text, at most 80 characters, shaped repository · change · what the person must do, e.g. \"Backlog · Notification titles · Approve or revise\".")]
            string title,
            [Description("Plain text, at most 180 characters, shown under the title.")]
            string? summary = null,
            [Description("The full message as Markdown, at most 32 KB.")]
            string? body = null,
            [Description("info, warning or critical. Defaults to info.")]
            string? severity = null,
            [Description("Your Claude session id, so the alert is about this session. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default,
            McpServer? server = null,
            [Description(ImagesParameterHelp)]
            string[]? images = null) =>
            handler.Handle(new Command(title, summary, body, severity, sessionId, server?.ClientInfo, images), cancellationToken);
    }
}
