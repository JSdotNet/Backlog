using Backlog.Modules.Work.Adapters.Sync;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// A capture document is not a task. It goes to the Inbox's intake whole, never
/// to the task store, and how it is counted follows what the intake said —
/// which is the only thing about a capture the merge is allowed to know.
/// </summary>
public sealed class TaskReplicaMergeCaptureTests
{
    private static readonly Guid Phone = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_capture_goes_to_the_intake_and_not_to_the_task_store()
    {
        var tasks = new InMemoryTaskStore();
        var inbox = new RecordingInboxIntake();
        var capture = Captures.Change("Call the dentist", Noon);

        var merged = await new TaskFeedMerge(new TaskReplication(tasks), new NoteReplication(inbox))
            .ApplyAsync([Captures.Record(capture, Phone, 100)], TestContext.Current.CancellationToken);

        Assert.Equal(1, merged.Applied);
        Assert.Equal(0, merged.Skipped);
        Assert.Empty(tasks.Tasks);
        Assert.Empty(tasks.Writes);

        var received = Assert.Single(inbox.Received);
        Assert.Equal(capture.Id, received.Id);
        Assert.Equal("Call the dentist", received.Title);
        Assert.Equal("phone", received.Channel);
        Assert.Equal(Noon, received.CapturedAt);
        Assert.Null(received.WithdrawnAt);
    }

    /// <summary>The service writes the capture's person among the document's
    /// tags as <c>@name</c>, because the task shape has no field for one. The
    /// merge hands it over as the person and the rest as tags, and the body as
    /// the capture's body — so the intake never sees a person among the tags.</summary>
    [Fact]
    public async Task A_captures_person_tag_arrives_as_its_person_and_its_body_as_its_body()
    {
        var inbox = new RecordingInboxIntake();
        var capture = Captures.Change("Ask about the offsite", Noon);
        capture = capture with { Task = capture.Task with { ContentMd = "Dates, budget.", Tags = ["planning", "@alex", "team"] } };

        await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox))
            .ApplyAsync([Captures.Record(capture, Phone, 100)], TestContext.Current.CancellationToken);

        var received = Assert.Single(inbox.Received);
        Assert.Equal("@alex", received.Person);
        Assert.Equal(["planning", "team"], received.Tags);
        Assert.Equal("Dates, budget.", received.BodyMd);
    }

    /// <summary>The files a capture names travel to the intake as metadata —
    /// id, name, type, size, digest — and a capture that names none hands over
    /// none, so every capture from before ADR 0014 reads as it did.</summary>
    [Fact]
    public async Task A_captures_files_arrive_as_its_attachments()
    {
        var inbox = new RecordingInboxIntake();
        var capture = Captures.Change("Whiteboard", Noon);
        var file = new AttachmentMetadata(Guid.NewGuid(), "board.jpg", "image/jpeg", 2048, new string('b', 64));
        capture = capture with { Task = capture.Task with { Attachments = [file] } };
        var plain = Captures.Change("No files", Noon);

        await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox))
            .ApplyAsync([Captures.Record(capture, Phone, 100), Captures.Record(plain, Phone, 101)], TestContext.Current.CancellationToken);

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
        var inbox = new RecordingInboxIntake();

        await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox))
            .ApplyAsync([Captures.Record(Captures.Change("Call the dentist", Noon), Phone, 100)], TestContext.Current.CancellationToken);

        var received = Assert.Single(inbox.Received);
        Assert.Null(received.Person);
        Assert.Empty(received.Tags!);
        Assert.Null(received.BodyMd);
    }

    [Fact]
    public async Task A_tombstoned_capture_carries_its_withdrawal_stamp()
    {
        var inbox = new RecordingInboxIntake { Answer = InboxIntakeOutcome.Withdrawn };
        var capture = Captures.Change("Dismissed on the phone", Noon, deletedAt: Noon.AddMinutes(5));

        var merged = await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox))
            .ApplyAsync([Captures.Record(capture, Phone, 100)], TestContext.Current.CancellationToken);

        Assert.Equal(1, merged.Applied);
        Assert.Equal(Noon.AddMinutes(5), Assert.Single(inbox.Received).WithdrawnAt);
    }

    /// <summary>A capture the Inbox took is in the log as received; one it took
    /// back is there too, marked withdrawn; one whose rewording it took, marked
    /// edited; one it already knew is not, because
    /// nothing changed here and the log is a record of what did.</summary>
    [Theory]
    [InlineData(InboxIntakeOutcome.Received, null)]
    [InlineData(InboxIntakeOutcome.Withdrawn, "withdrawn")]
    [InlineData(InboxIntakeOutcome.Updated, "edited")]
    public async Task A_capture_the_inbox_wrote_is_recorded_as_received(InboxIntakeOutcome answer, string? note)
    {
        var inbox = new RecordingInboxIntake { Answer = answer };
        var activity = new SyncActivityLog();
        var capture = Captures.Change("Call the dentist", Noon);

        await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox), activity: activity)
            .ApplyAsync([Captures.Record(capture, Phone, 100)], TestContext.Current.CancellationToken);

        var entry = Assert.Single(activity.Snapshot());
        Assert.Equal(SyncDirection.Received, entry.Direction);
        Assert.Equal(SyncItemKind.Capture, entry.Kind);
        Assert.Equal(capture.Id.ToString("D"), entry.Id);
        Assert.Equal("Call the dentist", entry.Title);
        Assert.Equal(note, entry.Note);
    }

    [Fact]
    public async Task A_capture_the_inbox_already_knew_is_not_recorded_as_received()
    {
        var inbox = new RecordingInboxIntake { Answer = InboxIntakeOutcome.AlreadyKnown };
        var activity = new SyncActivityLog();

        await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox), activity: activity)
            .ApplyAsync([Captures.Record(Captures.Change("Echo", Noon), Phone, 100)], TestContext.Current.CancellationToken);

        Assert.Empty(activity.Snapshot());
    }

    [Theory]
    [InlineData(InboxIntakeOutcome.AlreadyKnown)]
    [InlineData(InboxIntakeOutcome.Ignored)]
    public async Task A_capture_the_inbox_had_nothing_to_do_with_is_held_not_applied(InboxIntakeOutcome answer)
    {
        var inbox = new RecordingInboxIntake { Answer = answer };

        var merged = await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox))
            .ApplyAsync([Captures.Record(Captures.Change("Echo", Noon), Phone, 100)], TestContext.Current.CancellationToken);

        Assert.Equal(0, merged.Applied);
        Assert.Equal(0, merged.Skipped);
        Assert.Single(inbox.Received);
    }

    /// <summary>The phone, or any head composed without an inbox store: the
    /// capture stays on the replica and the task store is untouched. Not
    /// counted as unreadable — nothing is wrong with the document.</summary>
    [Fact]
    public async Task Without_an_intake_a_capture_is_held_and_the_task_store_untouched()
    {
        var tasks = new InMemoryTaskStore();

        var merged = await new TaskFeedMerge(new TaskReplication(tasks))
            .ApplyAsync([Captures.Record(Captures.Change("Call the dentist", Noon), Phone, 100)], TestContext.Current.CancellationToken);

        Assert.Equal(0, merged.Applied);
        Assert.Equal(0, merged.Skipped);
        Assert.Empty(tasks.Tasks);
    }

    /// <summary>The intake never parses a token, so a capture carrying a status
    /// this build has no member for still lands — where the same token on a task
    /// would have it skipped as unreadable.</summary>
    [Fact]
    public async Task A_capture_with_an_unreadable_status_still_reaches_the_intake()
    {
        var inbox = new RecordingInboxIntake();

        var merged = await new TaskFeedMerge(new TaskReplication(new InMemoryTaskStore()), new NoteReplication(inbox))
            .ApplyAsync(
                [Captures.Record(Captures.Change("From a newer phone", Noon, status: "hovering"), Phone, 100)],
                TestContext.Current.CancellationToken);

        Assert.Equal(1, merged.Applied);
        Assert.Equal(0, merged.Skipped);
        Assert.Single(inbox.Received);
    }

    /// <summary>The intake can refuse a document — a blank title the push
    /// endpoint let through, say — and it does so by throwing. That has to be
    /// the same skip a task the build cannot read gets: counted, logged, and
    /// the rest of the page applied. An exception escaping here would leave
    /// the pull cursor where it was, and the same page would throw again on
    /// every sync after.</summary>
    [Fact]
    public async Task A_capture_the_intake_refuses_is_skipped_and_the_rest_of_the_page_still_applies()
    {
        var tasks = new InMemoryTaskStore();
        var inbox = new RecordingInboxIntake
        {
            Refuse = capture => capture.Title.Length == 0 ? new ArgumentException("Title is required.") : null
        };

        var merged = await new TaskFeedMerge(new TaskReplication(tasks), new NoteReplication(inbox)).ApplyAsync(
            [
                Captures.Record(Captures.Change(string.Empty, Noon), Phone, 100),
                Captures.Record(Captures.Change("Kept", Noon), Phone, 101),
                TaskChanges.Record(TaskChanges.Change("A task", Noon), Phone, 102),
            ],
            TestContext.Current.CancellationToken);

        Assert.Equal(2, merged.Applied);
        Assert.Equal(1, merged.Skipped);
        Assert.Equal(2, inbox.Received.Count);
        Assert.Equal("A task", Assert.Single(tasks.Tasks.Values).Title);
    }

    /// <summary>
    /// A capture written before the <c>capture</c> kind existed is a
    /// <c>task</c> document with <c>sourceInboxId: "mobile"</c>, and nothing
    /// tells it apart from a task now. It lands as the draft task it claims to
    /// be, with the phone's name kept as its source — accepted once, as
    /// documented on the merge's capture branch: one user, both ends upgraded
    /// together, and the handful of such documents are a draft each to tidy
    /// rather than a rule to carry for ever. Once, because the same stamps
    /// arriving again are an echo.
    /// </summary>
    [Fact]
    public async Task A_legacy_capture_document_becomes_a_draft_task_once()
    {
        var tasks = new InMemoryTaskStore();
        var inbox = new RecordingInboxIntake();
        var page = new[] { Captures.Record(Captures.LegacyChange("Call the dentist", Noon), Phone, 100) };
        var merge = new TaskFeedMerge(new TaskReplication(tasks), new NoteReplication(inbox));

        var first = await merge.ApplyAsync(page, TestContext.Current.CancellationToken);
        var again = await merge.ApplyAsync(page, TestContext.Current.CancellationToken);

        Assert.Equal(1, first.Applied);
        Assert.Equal(0, again.Applied);
        Assert.Empty(inbox.Received);

        var task = Assert.Single(tasks.Tasks.Values);
        Assert.Equal("Call the dentist", task.Title);
        Assert.Equal(EntryStatus.Draft, task.Status);
        Assert.Equal("mobile", task.SourceInboxId);
        Assert.Single(tasks.Writes);
    }

    /// <summary>A page that mixes both kinds keeps both paths apart: the task
    /// lands in the store, the capture in the inbox, and the counts add up.</summary>
    [Fact]
    public async Task Tasks_and_captures_on_one_page_each_go_their_own_way()
    {
        var tasks = new InMemoryTaskStore();
        var inbox = new RecordingInboxIntake();

        var merged = await new TaskFeedMerge(new TaskReplication(tasks), new NoteReplication(inbox)).ApplyAsync(
            [
                TaskChanges.Record(TaskChanges.Change("A task", Noon), Phone, 100),
                Captures.Record(Captures.Change("A capture", Noon), Phone, 101),
            ],
            TestContext.Current.CancellationToken);

        Assert.Equal(2, merged.Applied);
        Assert.Equal("A task", Assert.Single(tasks.Tasks.Values).Title);
        Assert.Equal("A capture", Assert.Single(inbox.Received).Title);
    }
}
