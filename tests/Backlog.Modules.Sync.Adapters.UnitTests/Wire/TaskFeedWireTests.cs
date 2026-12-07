using Backlog.Modules.Events.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

namespace Backlog.Modules.Sync.Adapters.UnitTests.Wire;

/// <summary>
/// The documents an owner's mapping writes on the task feed, recorded before the mapping moves to
/// the owner (local ADR 0078): a note, an event attachment request, and every Work kind. Each is
/// written from today's sample exactly as recorded, and the recorded payload reads back and goes out
/// again unchanged — so a move that renames a property, a kind token or a constant id fails here.
/// </summary>
public sealed class TaskFeedWireTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 6, 9, 30, 15, TimeSpan.FromHours(1));

    private static readonly Guid GoalId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c01");

    private static readonly Guid ImpedimentId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c02");

    private static readonly Guid EditId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c03");

    private static readonly Guid NoteId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c04");

    private static readonly Guid RequestId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c05");

    private static readonly Guid EventId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c06");

    private static readonly Guid FileId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c07");

    /// <summary>Each recorded document: how today's mapping writes its sample, and how a
    /// recorded one reads back into the owner's shape and out again.</summary>
    private static readonly Dictionary<string, (Func<TaskChange> Write, Func<TaskChange, TaskChange> Again)> Documents = new()
    {
        ["task-feed-goal"] = (
            () => GoalReplicaDocuments.ToChange(new GoalReplicaCopyDto(GoalId, "Ship the phone's stand-up", "## Why\nThe team asks.", Stamp)),
            change => GoalReplicaDocuments.ToChange(GoalReplicaDocuments.ToCopy(change))),
        ["task-feed-impediment"] = (
            () => ImpedimentReplicaDocuments.ToChange(new ImpedimentReplicaCopyDto(ImpedimentId, "Waiting on the signing key", "Asked IT on Monday.", Stamp)),
            change => ImpedimentReplicaDocuments.ToChange(ImpedimentReplicaDocuments.ToCopy(change))),
        ["task-feed-impediment-edit"] = (
            () => ImpedimentEditReplicaDocuments.ToChange(EditId, new ImpedimentEditDto(
                ImpedimentId, ImpedimentEditKind.State, ImpedimentState.Escalated, "IT lead", new DateOnly(2026, 12, 9), "Chased twice", Stamp,
                WasState: ImpedimentState.Reported, WasCheckAgain: new DateOnly(2026, 12, 7), WasNote: "Asked once"), "Waiting on the signing key"),
            change => ImpedimentEditReplicaDocuments.ToChange(change.Id, ImpedimentEditReplicaDocuments.ToEdit(change)!, change.Task.Title)),
        ["task-feed-iteration-settings"] = (
            () => IterationReplicaDocuments.ToChange(new IterationSettingsCopyDto("{\"lengthDays\":14,\"start\":\"2026-11-30\"}", Stamp)),
            change => IterationReplicaDocuments.ToChange(IterationReplicaDocuments.ToCopy(change))),
        ["task-feed-my-day-preferences"] = (
            () => MyDayReplicaDocuments.ToChange(new MyDayPreferencesCopyDto("{\"capacity\":5,\"carryOver\":true}", Stamp)),
            change => MyDayReplicaDocuments.ToChange(MyDayReplicaDocuments.ToCopy(change))),
        ["task-feed-stand-up-context"] = (
            () => StandUpContextReplicaDocuments.ToChange(new StandUpContextCopyDto("{\"pace\":3.5,\"workingDays\":[\"mon\",\"tue\"]}", Stamp)),
            change => StandUpContextReplicaDocuments.ToChange(new StandUpContextCopyDto(change.Task.ContentMd, change.UpdatedAt))),
        ["task-feed-work-plan"] = (
            () => RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocument.Plan, "# Plan\n- [ ] Phone stand-up", Stamp),
            change => RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocuments.KindOf(change.Task.Type)!.Value, change.Task.ContentMd, change.UpdatedAt)),
        ["task-feed-planning-pace"] = (
            () => RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocument.Pace, "{\"pointsPerDay\":2}", Stamp),
            change => RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocuments.KindOf(change.Task.Type)!.Value, change.Task.ContentMd, change.UpdatedAt)),
        ["task-feed-note"] = (
            () => NoteReplicaDocuments.ToChange(new InboxNoteDto(
                NoteId, "Hallway idea", "Try the **pairing** flow first.", "phone", Stamp.AddHours(-1), Stamp, Tags: ["idea"])),
            change => NoteReplicaDocuments.ToChange(NoteReplicaDocuments.ToNote(change))),
        ["task-feed-meeting-note"] = (
            () => NoteReplicaDocuments.ToChange(new InboxNoteDto(
                NoteId, "Planning", "Decided: ship Friday.", "desktop", Stamp.AddHours(-2), Stamp, DeletedAt: null, Tags: ["team", "planning"],
                Attachments: [new InboxCaptureAttachmentDto(FileId, "whiteboard.png", "image/png", 48213, "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")],
                Kind: InboxEnumMap.MeetingKind)),
            change => NoteReplicaDocuments.ToChange(NoteReplicaDocuments.ToNote(change))),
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
            [TaskFeedKinds.Capture, NoteReplicaDocuments.NoteType, GoalReplicaDocuments.GoalType,
             ImpedimentReplicaDocuments.ImpedimentType, ImpedimentEditReplicaDocuments.EditType,
             IterationReplicaDocuments.SettingsType, MyDayReplicaDocuments.PreferencesType,
             StandUpContextReplicaDocuments.ContextType, RoadmapReplicaDocuments.PlanType,
             RoadmapReplicaDocuments.LegacyPlanType, RoadmapReplicaDocuments.PaceType,
             EventAttachmentReplicaDocuments.RequestType, RetiredReplicaDocuments.SprintSeriesType]);

        Assert.Equal(Guid.Parse("7c3e1f5a-9d2b-4a6e-b8f0-3e5d7a9c1b36"), IterationReplicaDocuments.SettingsId);
        Assert.Equal(Guid.Parse("4d7a9c2e-5b1f-4e3a-8c6d-2f0e1a3b5c01"), MyDayReplicaDocuments.PreferencesId);
        Assert.Equal(Guid.Parse("8b3f2d61-7c4e-4a95-b0d8-5e1c9a7f3b02"), StandUpContextReplicaDocuments.ContextId);
        Assert.Equal(Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b01"), RoadmapReplicaDocuments.PlanId);
        Assert.Equal(Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b02"), RoadmapReplicaDocuments.PaceId);
    }

    [Fact]
    public void A_note_document_is_of_the_kind_the_inbox_names_a_note() =>
        Assert.Equal(InboxEnumMap.NoteKind, NoteReplicaDocuments.NoteType);
}
