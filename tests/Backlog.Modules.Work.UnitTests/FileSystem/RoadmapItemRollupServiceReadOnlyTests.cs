using System.Reflection;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.FileSystem;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.UnitTests.FileSystem;

/// <summary>
/// Gathering never writes (<c>.devbook/domain/work/domain.invariants.md#invariant-gathering-never-writes</c>):
/// over every port it reads, the rollup asks only the reading members, and it leaves the
/// storage root as it found it.
/// </summary>
public sealed class RoadmapItemRollupServiceReadOnlyTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("rollup-read-only");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Gathering_an_item_and_a_whole_plan_only_reads()
    {
        var id = Guid.NewGuid();
        // Done, undated and linked to a session, so the session source is read too.
        var entry = new TaskView(id, "Worked", string.Empty, EntryType.Task, Priority.Medium, EntryStatus.Done, null, ["+sync"], 0, 0, 0,
            [new EntryProjectionDto("owner/repo", "worked", EntryProjectionDto.SessionTargetType)]);
        var backlog = Recording<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>.Answering(
            nameof(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>.Handle),
            Task.FromResult<IReadOnlyList<TaskView>>([entry]));
        var brain = Recording<IRoadmapBrainNotes>.Answering(
            nameof(IRoadmapBrainNotes.ReadAsync),
            Task.FromResult<IReadOnlyList<RoadmapBrainNote>?>([new RoadmapBrainNote("projects/sync.md", null, "Sync rework", 5, ["sync"])]));
        var sessions = Recording<IAgentSessionSource>.Answering(
            nameof(IAgentSessionSource.GetSessionsAsync),
            Task.FromResult(new AgentSessionCatalog([], [], 0)));
        var service = new RoadmapItemRollupService(backlog.Port, () => _temp.Path, sessions.Port, brainNotes: brain.Port);
        var item = new RoadmapItemDto(Guid.NewGuid(), "Ship it", new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30),
            PlanningPriority.Medium, [], Lane: null, TaskId: id, DependsOn: [], Tag: "sync", KnowledgeRefs: ["#brain:projects/sync.md"]);

        var one = await service.GatherAsync(item, TestContext.Current.CancellationToken);
        var all = await service.GatherPlanAsync(new RoadmapPlanDto([item], [], []), TestContext.Current.CancellationToken);

        Assert.Single(one.BacklogEntries);
        Assert.Single(Assert.Single(all.Values).BrainNotes);
        Assert.All(backlog.Calls, call => Assert.Equal(nameof(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>.Handle), call));
        Assert.All(brain.Calls, call => Assert.Equal(nameof(IRoadmapBrainNotes.ReadAsync), call));
        Assert.All(sessions.Calls, call => Assert.Equal(nameof(IAgentSessionSource.GetSessionsAsync), call));
        Assert.Equal(2, backlog.Calls.Count);
        Assert.Equal(2, brain.Calls.Count);
        Assert.NotEmpty(sessions.Calls);
        // Nothing it read — the actual dates included — is stored anywhere under the root.
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp.Path));
    }

    /// <summary>
    /// A port double that records every member asked of it, answers the one reading member
    /// it was given, and refuses every other — so a write gathering attempted would both
    /// show in <see cref="Calls"/> and fail the gathering.
    /// </summary>
    // Differs from RecordingTaskItems and the hand-written listing doubles: one proxy over
    // any port, so a member added to a port later is caught without editing this test.
    public class Recording<TPort> : DispatchProxy
        where TPort : class
    {
        private string _answers = string.Empty;
        private object? _answer;

        public List<string> Calls { get; } = [];

        public TPort Port { get; private set; } = null!;

        public static Recording<TPort> Answering(string member, object answer)
        {
            var port = Create<TPort, Recording<TPort>>();
            var recording = (Recording<TPort>)(object)port;
            recording._answers = member;
            recording._answer = answer;
            recording.Port = port;
            return recording;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            Calls.Add(targetMethod.Name);

            return targetMethod.Name == _answers
                ? _answer
                : throw new InvalidOperationException($"Gathering asked {typeof(TPort).Name}.{targetMethod.Name}, which is not the one read it may make.");
        }
    }
}
