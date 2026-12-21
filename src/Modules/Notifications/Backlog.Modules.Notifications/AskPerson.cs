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

/// <summary><c>ask</c>: a session asks the person a question (local ADR 0039), or relays its own through
/// <see cref="IQuestionRelay"/> (local ADR 0094 §8 and §9). It never blocks: the session polls.</summary>
public static class AskPerson
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork(NotificationsMcpTools.ThroughTheUseCases)]
    public sealed record Command(
        string? Title = null,
        string[]? Choices = null,
        bool AllowMultiple = false,
        bool OpenAnswer = false,
        string? Placeholder = null,
        string? Summary = null,
        string? Body = null,
        string? Severity = null,
        string? SessionId = null,
        string? ToolUseId = null,
        AskQuestion[]? Questions = null,
        string? Kind = null,
        Implementation? Client = null,
        string[]? Images = null);

    /// <summary>Does what the tool asks, as the tool always did.</summary>
    public sealed class Handler(ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>> publish, IQuestionRelay? relay = null, IRegisteredClones? clones = null)
        : ICommandHandler<Command, NotificationPublishedPayload>
    {
        public async Task<NotificationPublishedPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (title, choices, allowMultiple, openAnswer, placeholder, summary, body, severity, sessionId, toolUseId, questions, kind, client, images) = command;

            if (toolUseId is not null || questions is not null || kind is not null)
            {
                // Its content is the session's own dialog, which shows no images.
                if (images is { Length: > 0 })
                    throw McpFailure.From(NotificationsErrors.ImageInvalid("A session's relayed question takes no images."));

                return await RelayAskAsync(relay, sessionId, toolUseId, questions, kind, cancellationToken).ConfigureAwait(false);
            }

            if (string.IsNullOrWhiteSpace(title))
                throw McpFailure.From(Error.Validation("notification.title_required", "A question needs its title."));

            var key = NewKey();
            var labels = (choices ?? []).Select(label => label?.Trim() ?? string.Empty).ToList();
            if (labels.Any(string.IsNullOrEmpty)) throw InvalidChoices("Every choice has a label.");
            if (labels.Distinct(StringComparer.OrdinalIgnoreCase).Count() != labels.Count) throw InvalidChoices("Every choice has its own label.");
            var open = openAnswer || !string.IsNullOrWhiteSpace(placeholder)
                ? new OpenAnswer(string.IsNullOrWhiteSpace(placeholder) ? null : placeholder.Trim())
                : null;

            var attached = AgentImages.Check(images, body, clones).ValueOrThrow();
            var draft = new NotificationDraft(
                new NotificationSource(SourceContext, key),
                SessionSubject(sessionId) ?? new NotificationSubject(SourceContext, AskSubjectType, key),
                NotificationKind.Question,
                ReadSeverity(severity),
                title,
                summary ?? string.Empty,
                body ?? string.Empty,
                new AnswerSpec([.. labels.Select(label => new AnswerChoice(label, label))], allowMultiple, open),
                Origin: Origin(client, sessionId),
                Images: attached);

            var id = (await publish.Handle(new PublishNotification.Command(draft), cancellationToken).ConfigureAwait(false)).Published().ValueOrThrow().Id;

            return new NotificationPublishedPayload(id);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, NotificationPublishedPayload> handler)
    {
        public const string Name = NotificationTools.Ask;

        [McpServerTool(Name = Name, Title = "Ask the person a question", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Asks the person a question they can answer on this desktop or on any paired device. Offer 2 to 8 choices, "
            + "an open plain-text answer, or both (one choice, or the open answer instead). allowMultiple lets them pick "
            + "several choices, and takes no open answer. Answers the notification's id at once and never waits for the "
            + "answer: poll get_answer with the id. There is no deadline and no default answer. Pass sessionId - your "
            + "Claude session id - so the question is about your session; then pass it to get_answer and close too. "
            + "Calling it twice asks twice. "
            + "A session hook relaying its own question passes sessionId with questions (and toolUseId for a question "
            + "dialog) instead of title and choices: Backlog then decides from the person's presence whether the question "
            + "stays in the session for now or is published at once, and answers route (session or backlog) and the waiting "
            + "question's id. The question still shows in the session, and an answer given in Backlog reaches the session as "
            + "a message. Asked again for the same tool use, it answers the same question; a relayed question takes no images. "
            + ImagesHelp)]
        public Task<NotificationPublishedPayload> AskAsync(
            [Description("One line of plain text, at most 80 characters, shaped repository · change · what the person must do, e.g. \"Backlog · Notification titles · Approve or revise\". Required unless questions is given.")]
            string? title = null,
            [Description("The choices, as the labels the person reads, e.g. [\"Yes\", \"No\"]. Each label is also the choice's id get_answer answers with. Omit for an open question.")]
            string[]? choices = null,
            [Description("True to let the person pick several choices.")]
            bool allowMultiple = false,
            [Description("True to accept a plain-text answer, instead of a choice or on its own.")]
            bool openAnswer = false,
            [Description("The hint shown in the empty open answer, e.g. \"Name the module\". Implies openAnswer.")]
            string? placeholder = null,
            [Description("Plain text, at most 180 characters, shown under the question.")]
            string? summary = null,
            [Description("The context the person needs to answer, as Markdown, at most 32 KB.")]
            string? body = null,
            [Description("info, warning or critical. Defaults to info.")]
            string? severity = null,
            [Description("Your Claude session id, so the question is about this session. Optional; required with questions.")]
            string? sessionId = null,
            [Description("The question dialog's tool use id (AskUserQuestion), so asking again for it answers the same question. Omit for a prose question.")]
            string? toolUseId = null,
            [Description("The questions in the dialog's shape: one to four, each with question, header, options (2 to 4, each a label and a description) and multiSelect. A prose question is one question with no options.")]
            AskQuestion[]? questions = null,
            [Description("dialog or prose. Defaults to dialog with toolUseId, prose without.")]
            string? kind = null,
            CancellationToken cancellationToken = default,
            McpServer? server = null,
            [Description(ImagesParameterHelp)]
            string[]? images = null) =>
            handler.Handle(new Command(title, choices, allowMultiple, openAnswer, placeholder, summary, body, severity, sessionId, toolUseId, questions, kind, server?.ClientInfo, images), cancellationToken);
    }
}
