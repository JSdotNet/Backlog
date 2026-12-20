using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.Sync;

/// <summary>
/// The Inbox's answer to the task exchange (local ADR 0085 §11): a head with no inbox store keeps
/// nothing and lists nothing, so its documents stay on the replica; a document the Inbox refuses
/// comes back unreadable with the refusal rather than thrown; and a meeting keeps its kind on the
/// note document.
/// </summary>
public sealed class NoteReplicationTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_head_without_an_inbox_store_keeps_neither_captures_nor_notes()
    {
        var replication = new NoteReplication();
        var note = NoteReplicaDocuments.ToChange(new InboxNoteDto(Guid.CreateVersion7(), "Standup", null, "mobile", Noon, Noon));

        Assert.Equal(NoteIntakeOutcome.NotKept, (await replication.ReceiveCaptureAsync(note, Cancellation)).Outcome);
        Assert.Equal(NoteIntakeOutcome.NotKept, (await replication.ReceiveNoteAsync(note, Cancellation)).Outcome);
        Assert.Empty(await replication.ListPendingNotesAsync(Cancellation));
        Assert.Empty(await replication.ListPendingAcknowledgementsAsync(Cancellation));
    }

    [Fact]
    public async Task A_capture_the_intake_refuses_comes_back_unreadable_with_the_refusal()
    {
        var refusal = new ArgumentException("Title is required.");
        var replication = new NoteReplication(intake: new RefusingIntake(refusal));
        var note = NoteReplicaDocuments.ToChange(new InboxNoteDto(Guid.CreateVersion7(), string.Empty, null, "phone", Noon, Noon));

        var intake = await replication.ReceiveCaptureAsync(note with { Task = note.Task with { Type = "capture" } }, Cancellation);

        Assert.Equal(NoteIntakeOutcome.Unreadable, intake.Outcome);
        Assert.Same(refusal, intake.Refusal);
    }

    [Fact]
    public async Task A_note_or_meeting_acknowledgement_is_listed_as_a_notes()
    {
        var outbox = new SeededOutbox(
            new InboxCaptureAckDto(Guid.CreateVersion7(), "Weekly sync", Noon, Noon.AddHours(1), Kind: "meeting"),
            new InboxCaptureAckDto(Guid.CreateVersion7(), "Call the dentist", Noon, Noon.AddHours(1)));

        var listed = await new NoteReplication(outbox: outbox).ListPendingAcknowledgementsAsync(Cancellation);

        Assert.Equal([true, false], listed.Select(ack => ack.IsNote));
        Assert.Equal(["Weekly sync", "Call the dentist"], listed.Select(ack => ack.Title));
    }

    /// <summary>A meeting travels as a note does — a <c>note</c> document — with its
    /// kind beside the type, so the other side keeps it a meeting; a plain note's
    /// document carries no kind, and reads as it did before meetings existed.</summary>
    [Fact]
    public void A_meeting_travels_as_a_note_document_that_names_its_kind()
    {
        var meeting = new InboxNoteDto(Guid.CreateVersion7(), "Weekly sync", null, "mobile", Noon, Noon, Kind: "meeting");
        var note = new InboxNoteDto(Guid.CreateVersion7(), "Standup", null, "mobile", Noon, Noon);

        var meetingChange = NoteReplicaDocuments.ToChange(meeting);
        var noteChange = NoteReplicaDocuments.ToChange(note);

        Assert.Equal("note", meetingChange.Task.Type);
        Assert.Equal("meeting", meetingChange.Task.NoteKind);
        Assert.Null(noteChange.Task.NoteKind);
        Assert.Equal("meeting", NoteReplicaDocuments.ToNote(meetingChange).Kind);
        Assert.Equal("note", NoteReplicaDocuments.ToNote(noteChange).Kind);
    }

    private sealed class RefusingIntake(Exception refusal) : IInboxIntake
    {
        public Task<InboxIntakeOutcome> ReceiveAsync(InboxCaptureDto capture, CancellationToken cancellationToken = default) =>
            throw refusal;
    }

    private sealed class SeededOutbox(params InboxCaptureAckDto[] pending) : IInboxCaptureOutbox
    {
        public Task<IReadOnlyList<InboxCaptureAckDto>> ListPendingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<InboxCaptureAckDto>>(pending);

        public Task MarkSentAsync(IReadOnlyList<Guid> captureIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
