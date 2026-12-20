using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Work.Adapters.Sync;

using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// One port for every Work document (local ADR 0085 §11, decision Q3): a head that keeps none of a
/// document answers <c>NotKept</c>, and the merge says and counts exactly what it did for a head
/// composed without that document's port — the same warning, the document skipped, nothing
/// written, the task store untouched. The stand-up context and an impediment edit are held, as
/// they were.
/// </summary>
public sealed class TaskReplicaMergeNotKeptTests
{
    private static readonly Guid OtherPc = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly DateTimeOffset Morning = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> Skipped => new()
    {
        { TaskFeedKinds.Plan, "this head keeps no roadmap" },
        { TaskFeedKinds.LegacyPlan, "this head keeps no roadmap" },
        { TaskFeedKinds.PlanningPace, "this head keeps no roadmap" },
        { TaskFeedKinds.Goal, "this head keeps no goals" },
        { TaskFeedKinds.Impediment, "this head keeps no impediments" },
        { TaskFeedKinds.MyDayPreferences, "this head keeps no My Day preferences" },
        { TaskFeedKinds.IterationSettings, "this head keeps no iteration settings" },
    };

    [Theory]
    [MemberData(nameof(Skipped))]
    public async Task A_document_this_head_keeps_none_of_is_skipped_with_the_line_it_always_had(string kind, string reason)
    {
        var tasks = new InMemoryTaskStore();
        var log = new CapturingLogger<TaskFeedMerge>();
        var change = WholeDocumentChange.Of(Guid.NewGuid(), "A document", kind, "{}", Morning);

        var merged = await new TaskFeedMerge(new TaskReplication(tasks), log: log)
            .ApplyAsync([TaskChanges.Record(change, OtherPc, 100)], Cancellation);

        Assert.Equal(new TaskMergeOutcome(0, 1), merged);
        Assert.Empty(tasks.Writes);
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal($"Skipping {kind} document {change.Id} from the replica: {reason}.", line.Message);
    }

    [Theory]
    [InlineData(TaskFeedKinds.StandUpContext)]
    [InlineData(TaskFeedKinds.ImpedimentEdit)]
    public async Task The_stand_up_context_and_an_edit_on_a_head_without_goals_are_held_and_logged_by_no_line(string kind)
    {
        var tasks = new InMemoryTaskStore();
        var log = new CapturingLogger<TaskFeedMerge>();
        var change = WholeDocumentChange.Of(Guid.NewGuid(), "A document", kind, "{}", Morning);

        var merged = await new TaskFeedMerge(new TaskReplication(tasks), log: log)
            .ApplyAsync([TaskChanges.Record(change, OtherPc, 100)], Cancellation);

        Assert.Equal(new TaskMergeOutcome(0, 0), merged);
        Assert.Empty(tasks.Writes);
        Assert.Empty(log.Lines);
    }
}
