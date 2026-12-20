using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Adapters.Sync;
using Backlog.Tests;

namespace Backlog.Modules.Work.Adapters.UnitTests.Sync;

/// <summary>
/// The Work documents the task feed carries, recorded before their mapping moved here from Sync's
/// adapters (local ADR 0085 §11): goal, impediment, impediment edit, iteration settings, My Day
/// preferences, stand-up context, plan and pace. Each is written from today's sample exactly as
/// recorded, and the recorded payload reads back and goes out again unchanged — so a move that
/// renames a property, a kind token or a constant id fails here.
/// </summary>
public sealed class WorkFeedWireTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 6, 9, 30, 15, TimeSpan.FromHours(1));

    private static readonly Guid GoalId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c01");

    private static readonly Guid ImpedimentId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c02");

    private static readonly Guid EditId = Guid.Parse("0b1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c03");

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
    public void The_kind_tokens_and_constant_ids_are_the_ones_sync_routes_by()
    {
        Assert.Equal(
            [TaskFeedKinds.Goal, TaskFeedKinds.Impediment, TaskFeedKinds.ImpedimentEdit, TaskFeedKinds.IterationSettings,
             TaskFeedKinds.MyDayPreferences, TaskFeedKinds.StandUpContext, TaskFeedKinds.Plan, TaskFeedKinds.LegacyPlan,
             TaskFeedKinds.PlanningPace],
            [GoalReplicaDocuments.GoalType, ImpedimentReplicaDocuments.ImpedimentType, ImpedimentEditReplicaDocuments.EditType,
             IterationReplicaDocuments.SettingsType, MyDayReplicaDocuments.PreferencesType,
             StandUpContextReplicaDocuments.ContextType, RoadmapReplicaDocuments.PlanType,
             RoadmapReplicaDocuments.LegacyPlanType, RoadmapReplicaDocuments.PaceType]);

        Assert.Equal(TaskFeedKinds.IterationSettingsId, IterationReplicaDocuments.SettingsId);
        Assert.Equal(TaskFeedKinds.MyDayPreferencesId, MyDayReplicaDocuments.PreferencesId);
        Assert.Equal(TaskFeedKinds.StandUpContextId, StandUpContextReplicaDocuments.ContextId);
        Assert.Equal(TaskFeedKinds.PlanId, RoadmapReplicaDocuments.PlanId);
        Assert.Equal(TaskFeedKinds.PaceId, RoadmapReplicaDocuments.PaceId);
    }
}
