using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.Sync;
using Backlog.SharedKernel.Replication;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Sync;

/// <summary>
/// Work's answer to the task exchange for its whole documents and the phone's impediment edits
/// (local ADR 0085 §11): each document goes to the module's own port and its answer comes back as
/// the exchange's outcome, and a head composed without a document's port keeps none of it —
/// <see cref="TaskFeedDocumentOutcome.NotKept"/>, nothing listed, not kept — so the exchange logs
/// and counts it exactly as it did a head without the port (decision Q3).
/// </summary>
public sealed class TaskReplicationTests : IDisposable
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static readonly Guid ImpedimentId = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private readonly TemporaryDirectory _temp = new("backlog-task-replication-tests");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<TaskFeedDocument> Documents => [.. Enum.GetValues<TaskFeedDocument>()];

    public void Dispose() => _temp.Dispose();

    /// <summary>The store is never opened: the documents under test are not tasks.</summary>
    private TaskReplication Replication(
        IRoadmapReplication? roadmap = null,
        IGoalReplication? goals = null,
        IImpedimentReplication? impediments = null,
        IImpedimentEditIntake? impedimentEdits = null,
        IStandUpContextSource? standUpContext = null,
        IMyDayPreferencesReplication? myDay = null,
        IIterationSettingsReplication? iteration = null) =>
        new(new SqliteTaskRepository(_temp.Path), roadmap: roadmap, goals: goals, impediments: impediments,
            impedimentEdits: impedimentEdits, standUpContext: standUpContext, myDay: myDay, iteration: iteration);

    private static TaskChange Document(string type, string content = "{}") =>
        WholeDocumentChange.Of(Guid.NewGuid(), "A document", type, content, Morning);

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task A_head_without_a_documents_port_keeps_none_of_it(TaskFeedDocument document)
    {
        var replication = Replication();

        Assert.False(replication.Keeps(document));
        Assert.Empty(await replication.ListDocumentsAsync(document, Cancellation));

        var expected = document == TaskFeedDocument.StandUpContext ? TaskFeedDocumentOutcome.Refused : TaskFeedDocumentOutcome.NotKept;
        Assert.Equal(expected, await replication.ApplyDocumentAsync(document, Document("goal"), Cancellation));
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void A_head_with_every_port_keeps_every_document(TaskFeedDocument document) =>
        Assert.True(Replication(
            new RecordingRoadmap(), new RecordingGoals(), new RecordingImpediments(), new RecordingEdits(),
            new StandUpContext(), new RecordingMyDay(), new RecordingIteration()).Keeps(document));

    [Theory]
    [InlineData(ReplicaOutcome.Taken, TaskFeedDocumentOutcome.Taken)]
    [InlineData(ReplicaOutcome.Echo, TaskFeedDocumentOutcome.Echo)]
    [InlineData(ReplicaOutcome.Refused, TaskFeedDocumentOutcome.Refused)]
    [InlineData(ReplicaOutcome.Unreadable, TaskFeedDocumentOutcome.Unreadable)]
    public async Task A_documents_answer_comes_back_as_the_port_gave_it(ReplicaOutcome answer, TaskFeedDocumentOutcome expected)
    {
        var goals = new RecordingGoals { Answer = answer };
        var change = GoalReplicaDocuments.ToChange(new GoalReplicaCopyDto(Guid.NewGuid(), "Ship it", "{}", Morning));

        Assert.Equal(expected, await Replication(goals: goals).ApplyDocumentAsync(TaskFeedDocument.Goal, change, Cancellation));
        Assert.Equal(GoalReplicaDocuments.ToCopy(change), Assert.Single(goals.Offered));
    }

    [Theory]
    [InlineData(TaskFeedDocument.Plan, RoadmapReplicaDocument.Plan)]
    [InlineData(TaskFeedDocument.Pace, RoadmapReplicaDocument.Pace)]
    public async Task A_roadmap_document_goes_to_the_document_it_names_whole(TaskFeedDocument document, RoadmapReplicaDocument expected)
    {
        var roadmap = new RecordingRoadmap();
        var change = RoadmapReplicaDocuments.ToChange(expected, "{\"version\":1}", Morning);

        await Replication(roadmap: roadmap).ApplyDocumentAsync(document, change, Cancellation);

        var offer = Assert.Single(roadmap.Offered);
        Assert.Equal(expected, offer.Document);
        Assert.Equal(new RoadmapReplicaCopyDto("{\"version\":1}", Morning), offer.Copy);
    }

    [Fact]
    public async Task Every_held_document_is_listed_as_the_push_sends_it_and_one_never_saved_is_not()
    {
        var roadmap = new RecordingRoadmap();
        roadmap.Held[RoadmapReplicaDocument.Pace] = new RoadmapReplicaCopyDto("{}", Morning);
        var goals = new RecordingGoals();
        goals.Held.Add(new GoalReplicaCopyDto(Guid.NewGuid(), "One", "{}", Morning));
        goals.Held.Add(new GoalReplicaCopyDto(Guid.NewGuid(), "Two", "{}", Morning));
        var context = new StandUpContext { Copy = new StandUpContextCopyDto("{}", Morning) };
        var replication = Replication(roadmap: roadmap, goals: goals, standUpContext: context, myDay: new RecordingMyDay());

        Assert.Empty(await replication.ListDocumentsAsync(TaskFeedDocument.Plan, Cancellation));
        Assert.Equal(TaskFeedKinds.PlanningPace, Assert.Single(await replication.ListDocumentsAsync(TaskFeedDocument.Pace, Cancellation)).Task.Type);
        Assert.Equal(["One", "Two"], (await replication.ListDocumentsAsync(TaskFeedDocument.Goal, Cancellation)).Select(change => change.Task.Title));
        Assert.Equal(TaskFeedKinds.StandUpContextId, Assert.Single(await replication.ListDocumentsAsync(TaskFeedDocument.StandUpContext, Cancellation)).Id);
        Assert.Empty(await replication.ListDocumentsAsync(TaskFeedDocument.MyDayPreferences, Cancellation));
    }

    [Fact]
    public async Task A_head_that_applies_no_impediment_edit_keeps_none()
    {
        var edit = ImpedimentEditReplicaDocuments.ToChange(Guid.NewGuid(), Edit());

        Assert.Equal(ImpedimentEditRequestResult.NotKept, await Replication().ApplyImpedimentEditAsync(edit, Cancellation));
    }

    [Fact]
    public async Task An_edit_that_does_not_read_is_unreadable_and_never_reaches_the_impediment()
    {
        var edits = new RecordingEdits();

        var result = await Replication(impedimentEdits: edits)
            .ApplyImpedimentEditAsync(Document(TaskFeedKinds.ImpedimentEdit, "not json"), Cancellation);

        Assert.Equal(ImpedimentEditRequestOutcome.Unreadable, result.Outcome);
        Assert.Empty(edits.Applied);
    }

    [Theory]
    [InlineData(ImpedimentEditOutcome.Applied, ImpedimentEditRequestOutcome.Applied)]
    [InlineData(ImpedimentEditOutcome.Unchanged, ImpedimentEditRequestOutcome.Unchanged)]
    [InlineData(ImpedimentEditOutcome.Stale, ImpedimentEditRequestOutcome.Stale)]
    [InlineData(ImpedimentEditOutcome.Refused, ImpedimentEditRequestOutcome.Refused)]
    [InlineData(ImpedimentEditOutcome.Unknown, ImpedimentEditRequestOutcome.Unknown)]
    public async Task An_edits_answer_comes_back_by_name_with_the_impediment_it_names(
        ImpedimentEditOutcome answer,
        ImpedimentEditRequestOutcome expected)
    {
        var edits = new RecordingEdits { Answer = answer };

        var result = await Replication(impedimentEdits: edits)
            .ApplyImpedimentEditAsync(ImpedimentEditReplicaDocuments.ToChange(Guid.NewGuid(), Edit()), Cancellation);

        Assert.Equal(new ImpedimentEditRequestResult(expected, ImpedimentId), result);
        Assert.Equal(Edit(), Assert.Single(edits.Applied));
        Assert.Equal(answer.ToString(), expected.ToString());
    }

    [Fact]
    public void A_change_to_any_kept_document_is_heard_and_unsubscribing_stops_it()
    {
        var roadmap = new RecordingRoadmap();
        var goals = new RecordingGoals();
        var replication = Replication(roadmap: roadmap, goals: goals);
        var heard = 0;
        void OnChanged() => heard++;

        replication.Changed += OnChanged;
        roadmap.RaiseChanged();
        goals.RaiseChanged();
        replication.Changed -= OnChanged;
        goals.RaiseChanged();

        Assert.Equal(2, heard);
    }

    [Fact]
    public async Task The_roadmap_waits_for_the_loops_first_pull_for_three_seconds_and_at_once_without_one()
    {
        var trigger = new RecordingTrigger();

        await new RoadmapCatchUp(trigger).CatchUpAsync(Cancellation);
        await new RoadmapCatchUp().CatchUpAsync(Cancellation);

        Assert.Equal(TimeSpan.FromSeconds(3), Assert.Single(trigger.Asked));
    }

    [Fact]
    public void AddWorkSync_registers_the_answer_and_the_roadmap_catch_up_once()
    {
        var services = new ServiceCollection();

        services.AddWorkSync();
        services.AddWorkSync();

        Assert.Single(services, service => service.ServiceType == typeof(ITaskReplication));
        Assert.Single(services, service => service.ServiceType == typeof(IRoadmapCatchUp) && service.ImplementationType == typeof(RoadmapCatchUp));
    }

    private static ImpedimentEditDto Edit() =>
        new(ImpedimentId, ImpedimentEditKind.Note, null, null, null, "Asked twice", Morning);

    private sealed class RecordingTrigger : ITaskFeedTrigger
    {
        public List<TimeSpan> Asked { get; } = [];

        public Task CatchUpAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            Asked.Add(timeout);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingRoadmap : IRoadmapReplication
    {
        public event Action? Changed;

        public Dictionary<RoadmapReplicaDocument, RoadmapReplicaCopyDto> Held { get; } = [];

        public List<(RoadmapReplicaDocument Document, RoadmapReplicaCopyDto Copy)> Offered { get; } = [];

        public void RaiseChanged() => Changed?.Invoke();

        public Task<RoadmapReplicaCopyDto?> ReadAsync(RoadmapReplicaDocument document, CancellationToken cancellationToken = default) =>
            Task.FromResult(Held.TryGetValue(document, out var copy) ? copy : null);

        public Task<ReplicaOutcome> ApplyAsync(RoadmapReplicaDocument document, RoadmapReplicaCopyDto inbound, CancellationToken cancellationToken = default)
        {
            Offered.Add((document, inbound));
            return Task.FromResult(ReplicaOutcome.Taken);
        }
    }

    private sealed class RecordingGoals : IGoalReplication
    {
        public event Action? Changed;

        public List<GoalReplicaCopyDto> Held { get; } = [];

        public List<GoalReplicaCopyDto> Offered { get; } = [];

        public ReplicaOutcome Answer { get; set; } = ReplicaOutcome.Taken;

        public void RaiseChanged() => Changed?.Invoke();

        public Task<IReadOnlyList<GoalReplicaCopyDto>> ReadAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GoalReplicaCopyDto>>([.. Held]);

        public Task<ReplicaOutcome> ApplyAsync(GoalReplicaCopyDto inbound, CancellationToken cancellationToken = default)
        {
            Offered.Add(inbound);
            return Task.FromResult(Answer);
        }
    }

    private sealed class RecordingImpediments : IImpedimentReplication
    {
        public event Action? Changed { add { } remove { } }

        public Task<IReadOnlyList<ImpedimentReplicaCopyDto>> ReadAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ImpedimentReplicaCopyDto>>([]);

        public Task<ReplicaOutcome> ApplyAsync(ImpedimentReplicaCopyDto inbound, CancellationToken cancellationToken = default) =>
            Task.FromResult(ReplicaOutcome.Taken);
    }

    private sealed class RecordingEdits : IImpedimentEditIntake
    {
        public List<ImpedimentEditDto> Applied { get; } = [];

        public ImpedimentEditOutcome Answer { get; set; } = ImpedimentEditOutcome.Applied;

        public Task<ImpedimentEditOutcome> ApplyAsync(ImpedimentEditDto edit, CancellationToken cancellationToken = default)
        {
            Applied.Add(edit);
            return Task.FromResult(Answer);
        }
    }

    private sealed class StandUpContext : IStandUpContextSource
    {
        public StandUpContextCopyDto? Copy { get; set; }

        public Task<StandUpContextCopyDto?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Copy);
    }

    private sealed class RecordingMyDay : IMyDayPreferencesReplication
    {
        public event Action? Changed { add { } remove { } }

        public Task<MyDayPreferencesCopyDto?> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<MyDayPreferencesCopyDto?>(null);

        public Task<ReplicaOutcome> ApplyAsync(MyDayPreferencesCopyDto inbound, CancellationToken cancellationToken = default) =>
            Task.FromResult(ReplicaOutcome.Taken);
    }

    private sealed class RecordingIteration : IIterationSettingsReplication
    {
        public event Action? Changed { add { } remove { } }

        public Task<IterationSettingsCopyDto?> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IterationSettingsCopyDto?>(null);

        public Task<ReplicaOutcome> ApplyAsync(IterationSettingsCopyDto inbound, CancellationToken cancellationToken = default) =>
            Task.FromResult(ReplicaOutcome.Taken);
    }
}
