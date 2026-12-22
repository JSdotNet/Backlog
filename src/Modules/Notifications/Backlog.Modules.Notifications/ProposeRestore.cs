using System.ComponentModel;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Mcp;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.Notifications;

/// <summary><c>propose_restore</c>: asks the person whether to restore one change set (local ADR 0086 §10).</summary>
public static class ProposeRestore
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork(NotificationsMcpTools.ThroughTheUseCases)]
    public sealed record Command(
        Guid ChangeSetId,
        string? SessionId = null,
        Implementation? Client = null);

    /// <summary>Asks the person an <c>mcp</c>-source question about one change set; the host's
    /// <see cref="RestoreProposals"/> handler takes the answer, and no tool restores.</summary>
    public sealed class Handler(
        ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>> publish,
        IChangeJournal? journal = null,
        McpCallContext? call = null) : ICommandHandler<Command, NotificationPublishedPayload>
    {
        public async Task<NotificationPublishedPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (changeSetId, sessionId, client) = command;


            var read = ChangeTools.Journal(journal);

            var entry = await read.FindAsync(changeSetId, cancellationToken).ConfigureAwait(false)
                ?? throw McpFailure.From(Error.NotFound("change_set.not_found", $"The journal holds no change set {changeSetId}."));

            if (entry.ChangeSet.UndoneBy is { } undoneBy)
            {
                throw McpFailure.From(Error.Conflict(
                    "change_set.already_restored", $"Change set {changeSetId} was already restored, by change set {undoneBy}."));
            }

            if (entry.DocumentCount == 0)
            {
                throw McpFailure.From(Error.Validation(
                    "change_set.nothing_to_restore", $"Change set {changeSetId} changed no document the journal keeps."));
            }

            var key = RestoreProposals.Key(changeSetId);
            var subject = string.IsNullOrWhiteSpace(sessionId)
                ? new NotificationSubject(NotificationTools.SourceContext, NotificationTools.AskSubjectType, key)
                : new NotificationSubject(NotificationTools.SessionsContext, NotificationTools.SessionSubjectType, sessionId.Trim());

            var draft = new NotificationDraft(
                new NotificationSource(NotificationTools.SourceContext, key),
                subject,
                NotificationKind.Question,
                NotificationSeverity.Info,
                RestoreProposalText.Title(entry),
                RestoreProposalText.Summary,
                RestoreProposalText.Body(entry),
                new AnswerSpec([
                    new AnswerChoice(RestoreProposals.RestoreAnswer, RestoreProposals.RestoreAnswer),
                    new AnswerChoice(RestoreProposals.KeepAnswer, RestoreProposals.KeepAnswer),
                ]),
                Origin: NotificationTools.CallerOrigin(call?.Caller, client));

            var id = (await publish.Handle(new PublishNotification.Command(draft), cancellationToken).ConfigureAwait(false)).ValueOrThrow().Id;

            return new NotificationPublishedPayload(id);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, NotificationPublishedPayload> handler)
    {
        public const string Name = "propose_restore";

        [McpServerTool(Name = Name, Title = "Propose restoring a change set", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Asks the person whether to restore one change set: \"Restore <n> changes made by <caller> (<label>)?\", "
            + "answered Restore or Keep. It restores nothing. Restore opens Backlog's Changes view on that change set's "
            + "confirmation panel, where the person still confirms; Keep leaves everything as it is. Answers the "
            + "notification's id at once, as ask does: poll get_answer with it. Refused for a change set the journal "
            + "does not hold, one already restored, or one that changed nothing. Pass sessionId - your Claude session id "
            + "- so the question is about your session; then pass it to get_answer and close too.")]
        public Task<NotificationPublishedPayload> ProposeRestoreAsync(
            [Description("The change set's id, as list_change_sets answers it.")]
            Guid changeSetId,
            [Description("Your Claude session id, so the question is about this session. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default,
            McpServer? server = null) =>
            handler.Handle(new Command(changeSetId, sessionId, server?.ClientInfo), cancellationToken);
    }
}
