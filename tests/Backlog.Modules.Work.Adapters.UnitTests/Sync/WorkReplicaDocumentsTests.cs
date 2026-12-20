using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Adapters.Sync;

namespace Backlog.Modules.Work.Adapters.UnitTests.Sync;

/// <summary>
/// How Work's documents are written on the task feed — the mapping half that moved here from
/// Sync's adapters (local ADR 0085 §11), tests and names kept: a goal's and an impediment's kind token
/// and per-document mark, the roadmap's two documents, both plan tokens, the ids that are never
/// changed, and the phone's impediment edit.
/// </summary>
public sealed class WorkReplicaDocumentsTests
{
    private static readonly DateTimeOffset Morning = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private const string GoalJson = """{"version":1,"title":"Customers get paid faster","dueDate":"2026-10-31","attachments":[]}""";

    private const string ImpedimentJson = """{"version":1,"title":"Bank sample files missing","history":[{"state":"New","on":"2026-10-14"}]}""";

    private const string PlanJson = """{"version":1,"items":[],"milestones":[],"bands":{}}""";

    private const string PaceJson = """{"storyPointsPerWeek":12,"source":"Manual"}""";

    private static readonly Guid ImpedimentId = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private static ImpedimentEditDto Edit(ImpedimentEditKind kind = ImpedimentEditKind.Note) =>
        new(ImpedimentId, kind, kind == ImpedimentEditKind.State ? ImpedimentState.Reported : null, null, null, "Asked twice", Morning);

    [Fact]
    public void The_kind_token_is_goal_and_the_mark_is_keyed_per_goal()
    {
        var copy = new GoalReplicaCopyDto(Guid.NewGuid(), "Customers get paid faster", GoalJson, Morning);
        var change = GoalReplicaDocuments.ToChange(copy);

        Assert.Equal("goal", change.Task.Type);
        Assert.Equal(GoalJson, change.Task.ContentMd);
        Assert.Equal(copy.Id, change.Id);
        Assert.Equal($"goal/{copy.Id:D}", GoalReplicaDocuments.MarkOf(copy.Id));
        Assert.Equal(copy, GoalReplicaDocuments.ToCopy(change));
    }

    [Fact]
    public void The_kind_token_is_impediment_and_the_mark_is_keyed_per_impediment()
    {
        var copy = new ImpedimentReplicaCopyDto(Guid.NewGuid(), "Bank sample files missing", ImpedimentJson, Morning);
        var change = ImpedimentReplicaDocuments.ToChange(copy);

        Assert.Equal("impediment", change.Task.Type);
        Assert.Equal(ImpedimentJson, change.Task.ContentMd);
        Assert.Equal($"impediment/{copy.Id:D}", ImpedimentReplicaDocuments.MarkOf(copy.Id));
        Assert.Equal(copy, ImpedimentReplicaDocuments.ToCopy(change));
    }

    /// <summary>The wire shape of local ADR 0018 Decision §1: one constant id, the stamp, the
    /// kind token, the text verbatim, a title, the Tasks defaults, and never a
    /// tombstone.</summary>
    [Fact]
    public void A_roadmap_document_is_written_as_a_task_shaped_change()
    {
        var plan = RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocument.Plan, PlanJson, Morning);
        var pace = RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocument.Pace, PaceJson, Morning);

        Assert.Equal(RoadmapReplicaDocuments.PlanId, plan.Id);
        Assert.Equal(RoadmapReplicaDocuments.PaceId, pace.Id);
        Assert.NotEqual(plan.Id, pace.Id);
        Assert.Equal(Morning, plan.UpdatedAt);
        Assert.Null(plan.DeletedAt);
        Assert.Equal("work-plan", plan.Task.Type);
        Assert.Equal("planning-pace", pace.Task.Type);
        Assert.Equal(PlanJson, plan.Task.ContentMd);
        Assert.Equal("Roadmap plan", plan.Task.Title);
        Assert.Equal("Planning pace", pace.Task.Title);
        Assert.Equal("draft", plan.Task.Status);
        Assert.Equal("medium", plan.Task.Priority);
        Assert.Empty(plan.Task.Tags);
        Assert.Null(plan.Task.SourceInboxId);
    }

    [Fact]
    public void Both_plan_kinds_read_as_the_plan_and_the_new_one_is_written()
    {
        // The second of two steps (local ADR 0085 §4): every paired device reads both, so
        // the new token is written and the old one is still read from a replica that kept it.
        Assert.Equal("work-plan", RoadmapReplicaDocuments.TypeOf(RoadmapReplicaDocument.Plan));
        Assert.Equal(RoadmapReplicaDocument.Plan, RoadmapReplicaDocuments.KindOf("work-plan"));
        Assert.Equal(RoadmapReplicaDocument.Plan, RoadmapReplicaDocuments.KindOf("roadmap-plan"));
        Assert.Equal(RoadmapReplicaDocument.Pace, RoadmapReplicaDocuments.KindOf("planning-pace"));
    }

    /// <summary>The ids are written on every device and a changed one forks the plan,
    /// so the literals are pinned here: a test that fails is the only warning anyone
    /// gets before two plans exist on the replica.</summary>
    [Fact]
    public void The_document_ids_never_change()
    {
        Assert.Equal(Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b01"), RoadmapReplicaDocuments.PlanId);
        Assert.Equal(Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b02"), RoadmapReplicaDocuments.PaceId);
    }

    [Fact]
    public void An_edit_travels_under_its_own_id_stamped_when_it_was_asked_and_reads_back_whole()
    {
        var id = Guid.NewGuid();
        var change = ImpedimentEditReplicaDocuments.ToChange(id, Edit(ImpedimentEditKind.State));

        Assert.Equal(id, change.Id);
        Assert.Equal("impediment-edit", change.Task.Type);
        Assert.Equal(Morning, change.UpdatedAt);
        Assert.Equal(Edit(ImpedimentEditKind.State), ImpedimentEditReplicaDocuments.ToEdit(change));

        // A desktop clock behind the phone's still retires it as the later write.
        var behind = ImpedimentEditReplicaDocuments.Retire(change, Morning.AddMinutes(-3));
        Assert.True(behind.UpdatedAt > change.UpdatedAt);
    }
}
