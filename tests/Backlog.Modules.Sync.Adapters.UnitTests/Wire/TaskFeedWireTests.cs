using Backlog.Modules.Sync.Abstractions.DataTransferObjects.KnowledgeEvents;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;

namespace Backlog.Modules.Sync.Adapters.UnitTests.Wire;

/// <summary>
/// The documents an owner's mapping writes on the task feed, recorded before the mapping moves to
/// the owner (local ADR 0085 §11): an event attachment request, written through the wire copy Sync
/// publishes — the notes' moved to the Inbox's adapters with their mapping (<c>NoteWireTests</c>),
/// and every Work kind to Work's (<c>WorkFeedWireTests</c>). Each is
/// written from today's sample exactly as recorded, and the recorded payload reads back and goes out
/// again unchanged — so a move that renames a property, a kind token or a constant id fails here.
/// </summary>
public sealed class TaskFeedWireTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 6, 9, 30, 15, TimeSpan.FromHours(1));

    private static readonly Guid NoteId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c04");

    private static readonly Guid RequestId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c05");

    private static readonly Guid EventId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c06");

    /// <summary>Each recorded document: how today's mapping writes its sample, and how a
    /// recorded one reads back into the owner's shape and out again.</summary>
    private static readonly Dictionary<string, (Func<TaskChange> Write, Func<TaskChange, TaskChange> Again)> Documents = new()
    {
        ["task-feed-event-attachment-request"] = (
            () => EventAttachmentReplicaDocuments.ToChange(new EventAttachmentRequestDto(RequestId, EventId, NoteId, "Keynote"), Stamp),
            change => EventAttachmentReplicaDocuments.ToChange(EventAttachmentReplicaDocuments.ToRequest(change)!, change.UpdatedAt)),
    };

    public static TheoryData<string> Recorded => [.. Documents.Keys];

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_document_goes_out_as_recorded(string fixture) =>
        WireFixture.AssertRecorded(fixture, WireFixture.Write(Documents[fixture].Write()));

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_recorded_document_reads_back_and_goes_out_unchanged(string fixture)
    {
        var recorded = WireFixture.Read<TaskChange>(WireFixture.Recorded(fixture));

        Assert.Equal(WireFixture.Recorded(fixture), WireFixture.Write(Documents[fixture].Again(recorded)));
    }

    [Fact]
    public void The_kind_tokens_and_constant_ids_stay_as_stored()
    {
        Assert.Equal(
            ["capture", "note", "goal", "impediment", "impediment-edit", "iteration-settings", "my-day-preferences",
             "stand-up-context", "work-plan", "roadmap-plan", "planning-pace", "event-attachment-request", "sprint-series"],
            [TaskFeedKinds.Capture, TaskFeedKinds.Note, TaskFeedKinds.Goal,
             TaskFeedKinds.Impediment, TaskFeedKinds.ImpedimentEdit,
             TaskFeedKinds.IterationSettings, TaskFeedKinds.MyDayPreferences,
             TaskFeedKinds.StandUpContext, TaskFeedKinds.Plan,
             TaskFeedKinds.LegacyPlan, TaskFeedKinds.PlanningPace,
             EventAttachmentReplicaDocuments.RequestType, RetiredReplicaDocuments.SprintSeriesType]);

        Assert.Equal(Guid.Parse("7c3e1f5a-9d2b-4a6e-b8f0-3e5d7a9c1b36"), TaskFeedKinds.IterationSettingsId);
        Assert.Equal(Guid.Parse("4d7a9c2e-5b1f-4e3a-8c6d-2f0e1a3b5c01"), TaskFeedKinds.MyDayPreferencesId);
        Assert.Equal(Guid.Parse("8b3f2d61-7c4e-4a95-b0d8-5e1c9a7f3b02"), TaskFeedKinds.StandUpContextId);
        Assert.Equal(Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b01"), TaskFeedKinds.PlanId);
        Assert.Equal(Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b02"), TaskFeedKinds.PaceId);
    }
}
