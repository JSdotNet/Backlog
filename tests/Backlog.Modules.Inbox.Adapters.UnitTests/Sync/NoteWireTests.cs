using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.Sync;

/// <summary>
/// A note's document on the task feed, recorded in Sync's adapters before the note mapping moved
/// here (local ADR 0085 §11): a plain note and a meeting with tags and a file. Each goes out as
/// recorded, and a recorded one reads back into the Inbox's note and goes out unchanged.
/// </summary>
public sealed class NoteWireTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 6, 9, 30, 15, TimeSpan.FromHours(1));

    private static readonly Guid NoteId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c04");

    private static readonly Guid FileId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c07");

    private static readonly Dictionary<string, Func<TaskChange>> Documents = new()
    {
        ["task-feed-note"] = () => NoteReplicaDocuments.ToChange(new InboxNoteDto(
            NoteId, "Hallway idea", "Try the **pairing** flow first.", "phone", Stamp.AddHours(-1), Stamp, Tags: ["idea"])),
        ["task-feed-meeting-note"] = () => NoteReplicaDocuments.ToChange(new InboxNoteDto(
            NoteId, "Planning", "Decided: ship Friday.", "desktop", Stamp.AddHours(-2), Stamp, DeletedAt: null, Tags: ["team", "planning"],
            Attachments: [new InboxCaptureAttachmentDto(FileId, "whiteboard.png", "image/png", 48213, "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")],
            Kind: InboxEnumMap.MeetingKind)),
    };

    public static TheoryData<string> Recorded => [.. Documents.Keys];

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_document_goes_out_as_recorded(string fixture) =>
        WireFixture.AssertRecorded(fixture, WireFixture.Write(Documents[fixture]()));

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_recorded_document_reads_back_and_goes_out_unchanged(string fixture)
    {
        var recorded = WireFixture.Read<TaskChange>(WireFixture.Recorded(fixture));

        Assert.Equal(WireFixture.Recorded(fixture), WireFixture.Write(NoteReplicaDocuments.ToChange(NoteReplicaDocuments.ToNote(recorded))));
    }

    [Fact]
    public void A_note_document_is_of_the_kind_the_inbox_names_a_note()
    {
        Assert.Equal(InboxEnumMap.NoteKind, TaskFeedKinds.Note);
        Assert.Equal(TaskFeedKinds.Note, NoteReplicaDocuments.NoteType);
    }
}
