using System.ComponentModel;
using System.Security.Claims;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Mcp;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Notifications;

/// <summary><c>answer_question</c>: the herdr mods' answer to one question waiting on the person (local ADR 0093 §11).</summary>
public static class AnswerQuestion
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork(NotificationsMcpTools.ThroughTheUseCases)]
    public sealed record Command(
        Guid NotificationId,
        string[]? ChoiceIds = null,
        string? Text = null,
        string? Note = null,
        string? SessionId = null,
        ClaimsPrincipal? Caller = null,
        string? SettledBy = null);

    /// <summary>Answers through <see cref="AnswerNotification"/>, or — for a project manager's grant — only a question
    /// Backlog holds for it.</summary>
    public sealed class Handler(
        ICommandHandler<AnswerNotification.Command, Result<NotificationAnswer>> answer,
        NotificationsInstance instance,
        IHeldQuestions? held = null) : ICommandHandler<Command, NeedsYouAnswerPayload>
    {
        /// <summary><c>answer_question</c> as the caller gives it: a project manager's
        /// grant answers only a question Backlog holds for it, and is refused with
        /// <c>relay.hold_ended</c> for any other — one whose hold ended, or that was never held, has
        /// gone to the person (local ADR 0094 §17); every other caller answers through the centre alone,
        /// as before.</summary>
        public async Task<NeedsYouAnswerPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (notificationId, choiceIds, text, note, _, caller, _) = command;

            if (NeedsYouTools.IsProjectManager(caller))
            {
                // A question Backlog still holds for a project manager is answered there, before it is
                // ever published (local ADR 0094 §17).
                if (held is not null
                    && await held.AnswerAsync(notificationId, choiceIds ?? [], text, note, cancellationToken).ConfigureAwait(false) is { } heldAnswer)
                {
                    var taken = heldAnswer.ValueOrThrow();

                    return new NeedsYouAnswerPayload(taken.Id, taken.ChoiceIds, taken.Text, taken.Note, taken.AnsweredAt);
                }

                // Everything else waits on the person, and the first answer wins.
                throw McpFailure.From(NeedsYouTools.NotHeld());
            }

            if (instance.IsViewer) throw McpFailure.From(NotificationsErrors.NotAvailable());

            var answered = await answer
                .Handle(new AnswerNotification.Command(notificationId, choiceIds ?? [], text, note), cancellationToken)
                .ConfigureAwait(false);

            var given = answered.Published().ValueOrThrow();

            return new NeedsYouAnswerPayload(given.NotificationId, given.ChoiceIds, given.Text, given.Note, given.AnsweredAt);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, NeedsYouAnswerPayload> handler)
    {
        public const string Name = NeedsYouTools.AnswerQuestion;

        [McpServerTool(Name = Name, Title = "Answer a question waiting on the person", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Answers an open question from list_needs_you on the person's behalf, from this desktop, as the app's own "
            + "notification centre would: pick choiceIds, write text, or both where the question takes both, with an "
            + "optional note where it takes one. Refused with the centre's own error code when the question is already "
            + "settled, the choices do not fit it, or the text is missing or too long. Under a project manager's grant "
            + "it answers only a question Backlog holds for it; any other — its hold ended, or it was never held — has "
            + "gone to the person and is refused (relay.hold_ended): pass it on to the person instead.")]
        public Task<NeedsYouAnswerPayload> AnswerQuestionAsync(
            [Description("The question's id, as list_needs_you gave it.")]
            Guid notificationId,
            [Description("The ids of the choices picked, as list_needs_you gave them. Optional for a question answered in text alone.")]
            string[]? choiceIds = null,
            [Description("The open answer's text, or the text a picked choice takes. Optional.")]
            string? text = null,
            [Description("A note beside the answer, where the question takes one. Optional.")]
            string? note = null,
            [Description("Your session id, so this write joins your change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default,
            RequestContext<CallToolRequestParams>? request = null,
            [Description("A project manager's only: the line of the entry, plan or chapter that settled the answer, kept in its digest beside it and never sent to the session. Optional.")]
            string? settledBy = null) =>
            handler.Handle(new Command(notificationId, choiceIds, text, note, sessionId, request?.User, settledBy), cancellationToken);
    }
}
