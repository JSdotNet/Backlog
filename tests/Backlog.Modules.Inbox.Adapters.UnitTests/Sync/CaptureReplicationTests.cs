using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.Sync;

/// <summary>
/// A capture document as the Inbox's intake receives it (local ADR 0085 §11): the person the service
/// wrote among the tags, the body, the files it names and the withdrawal stamp, mapped by the
/// Inbox's answer to the task exchange. Moved from Sync's <c>TaskReplicaMergeCaptureTests</c>
/// with their names; the exchange's counting stays there.
/// </summary>
public sealed class CaptureReplicationTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The service writes the capture's person among the document's
    /// tags as <c>@name</c>, because the task shape has no field for one. The
    /// Inbox's answer hands it over as the person and the rest as tags, and the body as
    /// the capture's body — so the intake never sees a person among the tags.</summary>
    [Fact]
    public async Task A_captures_person_tag_arrives_as_its_person_and_its_body_as_its_body()
    {
        var inbox = new RecordingIntake();
        var capture = Capture("Ask about the offsite", Noon);
        capture = capture with { Task = capture.Task with { ContentMd = "Dates, budget.", Tags = ["planning", "@alex", "team"] } };

        await new NoteReplication(inbox).ReceiveCaptureAsync(capture, Cancellation);

        var received = Assert.Single(inbox.Received);
        Assert.Equal("@alex", received.Person);
        Assert.Equal(["planning", "team"], received.Tags);
        Assert.Equal("Dates, budget.", received.BodyMd);
    }

    /// <summary>The files a capture names travel to the intake as metadata —
    /// id, name, type, size, digest — and a capture that names none hands over
    /// none, so every capture from before ADR 0087 §9 reads as it did.</summary>
    [Fact]
    public async Task A_captures_files_arrive_as_its_attachments()
    {
        var inbox = new RecordingIntake();
        var capture = Capture("Whiteboard", Noon);
        var file = new AttachmentMetadata(Guid.NewGuid(), "board.jpg", "image/jpeg", 2048, new string('b', 64));
        capture = capture with { Task = capture.Task with { Attachments = [file] } };
        var replication = new NoteReplication(inbox);

        await replication.ReceiveCaptureAsync(capture, Cancellation);
        await replication.ReceiveCaptureAsync(Capture("No files", Noon), Cancellation);

        var attachment = Assert.Single(inbox.Received[0].Attachments!);
        Assert.Equal(file.Id, attachment.Id);
        Assert.Equal("board.jpg", attachment.Name);
        Assert.Equal("image/jpeg", attachment.ContentType);
        Assert.Equal(2048, attachment.SizeBytes);
        Assert.Equal(file.Sha256, attachment.Sha256);
        Assert.Null(inbox.Received[1].Attachments);
    }

    /// <summary>A capture from a client that sent neither — every capture before
    /// this change — arrives with no person, no tags and no body.</summary>
    [Fact]
    public async Task A_two_field_capture_arrives_with_no_person_tags_or_body()
    {
        var inbox = new RecordingIntake();

        await new NoteReplication(inbox).ReceiveCaptureAsync(Capture("Call the dentist", Noon), Cancellation);

        var received = Assert.Single(inbox.Received);
        Assert.Null(received.Person);
        Assert.Empty(received.Tags!);
        Assert.Null(received.BodyMd);
    }

    [Fact]
    public async Task A_tombstoned_capture_carries_its_withdrawal_stamp()
    {
        var inbox = new RecordingIntake { Answer = InboxIntakeOutcome.Withdrawn };
        var capture = Capture("Dismissed on the phone", Noon, deletedAt: Noon.AddMinutes(5));

        var intake = await new NoteReplication(inbox).ReceiveCaptureAsync(capture, Cancellation);

        Assert.Equal(NoteIntakeOutcome.Withdrawn, intake.Outcome);
        Assert.Equal(Noon.AddMinutes(5), Assert.Single(inbox.Received).WithdrawnAt);
    }

    /// <summary>A capture document as the phone writes one: kind <c>capture</c>, source
    /// <c>phone</c>, no body, tags or files.</summary>
    private static TaskChange Capture(string title, DateTimeOffset createdAt, DateTimeOffset? deletedAt = null) =>
        new(Guid.CreateVersion7(), createdAt, deletedAt, new TaskPayload(
            title,
            ContentMd: string.Empty,
            "capture",
            "draft",
            Priority: "medium",
            Order: 0,
            Area: null,
            createdAt,
            SourceInboxId: "phone",
            RecurrenceSourceId: null,
            DueOn: null,
            RemindAt: null,
            Recurrence: null,
            InMyDayOn: null,
            View: null,
            Effort: null,
            ImportPlanId: null,
            ImportItemId: null,
            AttachmentPath: null,
            Tags: [],
            RepoIds: [],
            DependsOn: [],
            SubItems: [],
            UsageEvents: [],
            ProjectionRefs: []));

    private sealed class RecordingIntake : IInboxIntake
    {
        public List<InboxCaptureDto> Received { get; } = [];

        public InboxIntakeOutcome Answer { get; init; } = InboxIntakeOutcome.Received;

        public Task<InboxIntakeOutcome> ReceiveAsync(InboxCaptureDto capture, CancellationToken cancellationToken = default)
        {
            Received.Add(capture);
            return Task.FromResult(Answer);
        }
    }
}
