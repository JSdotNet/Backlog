using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Events.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

/// <summary>
/// Applies one <c>event-attachment-request</c> the phone wrote: builds the <see cref="AttachmentRequest"/>,
/// loads its event, and links the note as a Talk note (<c>.devbook/domain/events/domain.md#attachment-request</c>).
/// The event's own <see cref="KnowledgeEvent.LinkNote"/> keeps a note once whatever its title, so a request met
/// twice saves nothing the second time and the first title stands. Sent by Events' own <c>Sync/</c>, the
/// exchange's answer; no other context sends it.
/// </summary>
public static class ApplyAttachmentRequest
{
    public sealed record Command(EventAttachmentRequestDto Request);

    /// <summary>What applying the request did.</summary>
    public sealed record Response(EventAttachmentOutcome Outcome);

    /// <summary>Transient: the sync loop sends it from the root provider.</summary>
    public sealed class Handler(IKnowledgeEventRepository events) : ICommandHandler<Command, Response>
    {
        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var request = command.Request ?? throw new ArgumentException("The command carries the request to apply.", nameof(command));

            var created = AttachmentRequest.Create(request.RequestId, request.EventId, request.NoteId, request.NoteTitle);
            if (created is not Ok<AttachmentRequest>(var attachment)) return new(EventAttachmentOutcome.Incomplete);

            if (await events.GetAsync(attachment.EventId, cancellationToken).ConfigureAwait(false) is not { } knowledgeEvent)
            {
                // Absent and removed read alike through GetAsync; only an absent event may still arrive.
                return new(await events.IsRemovedAsync(attachment.EventId, cancellationToken).ConfigureAwait(false)
                    ? EventAttachmentOutcome.RemovedEvent
                    : EventAttachmentOutcome.UnknownEvent);
            }

            var link = attachment.ToNoteLink();
            if (knowledgeEvent.Notes.Contains(link)) return new(EventAttachmentOutcome.AlreadyAttached);

            // Nothing refuses a link, so an Error here is a rule this answer does not know yet:
            // the request is left for a later pass rather than called incomplete.
            if (knowledgeEvent.LinkNote(link) is Failure) return new(EventAttachmentOutcome.UnknownEvent);

            // The desktop's answer to the phone travels on the knowledge event feed, so the save is
            // announced, after the commit, as a person's change would be.
            await events.SaveAsync(knowledgeEvent, cancellationToken).ConfigureAwait(false);
            return new(EventAttachmentOutcome.Attached);
        }
    }
}
