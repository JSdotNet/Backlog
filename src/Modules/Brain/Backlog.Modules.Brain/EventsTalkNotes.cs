using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Answers Events' <see cref="IEventTalkNotes"/> over the Inbox's <see cref="GetInbox"/> and <see cref="ArchiveItem"/> handlers and the Brain's
/// <see cref="WriteNote"/> use case (local ADR 0085 §3), whose note is written at once and tried again, since the harvest runs in no unit of work and links and archives only a note that is there: on harvest, an open Talk note's title and body become a note in the Brain's inbox area, source
/// <c>inbox</c>, and the Inbox note is archived, which the Inbox module announces on <see cref="IInboxChangeNotice"/> once it commits. A note with files
/// attached stays in the Inbox, and a host without the Inbox moves nothing.</summary>
/// <remarks>Rule: .devbook/domain/capture/features.md#talk-note. Only Unprocessed or Deferred moves: a routed note has its home, an archived one was dismissed.</remarks>
public sealed class EventsTalkNotes(
    IQueryHandler<GetInbox.Query, InboxSnapshotDto>? snapshot,
    ICommandHandler<WriteNote.Command, BrainNoteWrite> write,
    ICommandHandler<ArchiveItem.Command, Result>? archive = null) : IEventTalkNotes
{
    /// <summary>Over the note writer itself, through the module's own <see cref="WriteNoteHandler"/>.</summary>
    public EventsTalkNotes(
        IQueryHandler<GetInbox.Query, InboxSnapshotDto>? snapshot,
        IBrainNoteWriter writer,
        ICommandHandler<ArchiveItem.Command, Result>? archive = null)
        : this(snapshot, new WriteNoteHandler(writer), archive)
    {
    }

    public async Task<EventBrainNoteDto?> FileIntoBrainAsync(Guid noteId, CancellationToken cancellationToken = default)
    {
        if (snapshot is null || archive is null) return null;

        var inbox = await snapshot.Handle(new GetInbox.Query(), cancellationToken).ConfigureAwait(false);
        if (inbox.Items.FirstOrDefault(item => item.Id == noteId) is not { } note
            || note.Status is not (InboxStatus.Unprocessed or InboxStatus.Deferred)
            || note.Attachments.Count > 0)
        {
            return null;
        }

        // The body as To Brain writes it: the note's words, and its source link when it has one.
        var body = InboxBrainTarget.BodyOf(new InboxBrainNoteRequestDto(note.Id, note.Title, note.BodyMd, note.SourceUrl));
        var written = await write
            .Handle(new WriteNote.Command(new BrainNoteDraft(note.Title, body, BrainNoteSource.Inbox), Retried: true), cancellationToken)
            .ConfigureAwait(false);

        return written.Written
            ? new EventBrainNoteDto(written.RelativePath!, BrainNoteText.TitleOf(note.Title) ?? note.Title)
            : null;
    }

    public async Task<Result> ArchiveAsync(Guid noteId, CancellationToken cancellationToken = default)
    {
        if (snapshot is null || archive is null) return Result.Failure(NoInbox);

        return await archive.Handle(new ArchiveItem.Command(noteId), cancellationToken).ConfigureAwait(false);
    }

    private static readonly Error NoInbox =
        Error.Unexpected("event_talk_note.no_inbox", "There is no Inbox here to archive the note in.");
}
