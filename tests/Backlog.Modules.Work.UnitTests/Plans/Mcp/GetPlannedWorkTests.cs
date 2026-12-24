using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;
using Backlog.Modules.Work.UnitTests.Tasks.Mcp;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
namespace Backlog.Modules.Work.UnitTests.Plans.Mcp;

/// <summary>
/// The planned-work tools, <c>get_planned_work</c> and its old name <c>get_roadmap</c>: which
/// slice of the plan belongs to a repository, and what they refuse.
/// </summary>
public class GetPlannedWorkTests
{
    private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");
    private static readonly TasksRepositoryRef Other = new("other", "JSdotNet", "Other");

    /// <summary>
    /// The plan files work under the alias a person types, where the backlog
    /// files it under the coordinate. Reading one with the other's key is the
    /// mistake this asserts against.
    /// </summary>
    [Fact]
    public async Task The_roadmap_narrows_on_the_alias_and_not_the_id()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        var release = Guid.NewGuid();
        var planWide = Guid.NewGuid();

        var plan = new RoadmapPlanDto(
            [
                Item(mine, "Ours", ["backlog"]),
                Item(theirs, "Theirs", ["other"]),
                Item(Guid.NewGuid(), "Filed by id", ["JSdotNet/Backlog"])
            ],
            [
                Milestone(release, "Ship", ["backlog"]),
                Milestone(Guid.NewGuid(), "Their freeze", ["other"]),
                Milestone(planWide, "Quarter close", [], isPlanWide: true)
            ],
            [
                new PlanContradictionDto(mine, release, "Opens before the milestone it waits on."),
                new PlanContradictionDto(theirs, mine, "Crosses into another repository's slice.")
            ]);

        var reads = new FakePlanReads(plan);
        var directory = new FakeRepositoryDirectory([Backlog, Other]);
        var tool = new GetPlannedWork.Tool(new GetPlannedWork.Handler(reads, directory));

        var answer = await tool.GetPlannedWorkAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal(["Ours"], answer.Items.Select(item => item.Title));

        // A plan-wide milestone is a line through every row, so it belongs to
        // this repository's reading of the plan as much as to anyone's.
        Assert.Equal(["Ship", "Quarter close"], answer.Milestones.Select(milestone => milestone.Title));

        // One end of an arrow is not a contradiction a reader can act on, so the
        // pair that reaches outside the slice does not travel.
        var contradiction = Assert.Single(answer.Contradictions);
        Assert.Equal(mine, contradiction.NodeId);
        Assert.Equal(release, contradiction.DependsOnId);

        // get_roadmap, the tool's name before the Work merge (local ADR 0085 §4), is an
        // alias: it answers exactly what get_planned_work answers.
        var alias = await new GetRoadmap.Tool(new GetRoadmap.Handler(reads, directory))
            .GetRoadmapAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);
        Assert.Equal(answer.Items.Select(item => item.Title), alias.Items.Select(item => item.Title));
        Assert.Equal(answer.Milestones.Select(milestone => milestone.Title), alias.Milestones.Select(milestone => milestone.Title));
        Assert.Equal(answer.Contradictions, alias.Contradictions);
    }

    /// <summary>Tuesday 1 September 2026 — the day the windows below are read on.</summary>
    private static FakeTimeProvider OnFirstSeptember() => new(new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero));

    /// <summary>A window sized by effort is answered as the roadmap lays it out — its
    /// gathered effort at the pace in use from today — not with the end stored when the
    /// import placed it (ADR 0096 §7). A hand-placed one is answered as
    /// stored.</summary>
    [Fact]
    public async Task A_window_sized_by_effort_is_answered_at_the_pace_in_use()
    {
        var sized = Item(Guid.NewGuid(), "Sized", ["backlog"]) with { PlacedByImport = ImportPlacement.Effort };
        var placed = Item(Guid.NewGuid(), "Placed", ["backlog"]);
        var plan = new RoadmapPlanDto([sized, placed], [], []);

        var tools = new GetPlannedWork.Tool(new GetPlannedWork.Handler(
            new FakePlanReads(plan),
            new FakeRepositoryDirectory([Backlog]),
            rollups: new EveryItemGathers(14),
            velocity: new GlobalPace(7m),
            clock: OnFirstSeptember()));

        var answer = await tools.GetPlannedWorkAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);

        // 14 points at 7 a week: two weeks from 1 September.
        var drawn = Assert.Single(answer.Items, item => item.Title == "Sized");
        Assert.Equal(new DateOnly(2026, 9, 1), drawn.Start);
        Assert.Equal(new DateOnly(2026, 9, 14), drawn.End);
        Assert.Equal(new DateOnly(2026, 9, 30), Assert.Single(answer.Items, item => item.Title == "Placed").End);
    }

    /// <summary>A window sized by effort waits on its predecessor even when that one is
    /// filed under another repository and is not answered itself: the predecessor's
    /// window, as the roadmap lays it out, still holds it back.</summary>
    [Fact]
    public async Task A_window_sized_by_effort_starts_after_a_predecessor_in_another_repository()
    {
        var theirs = Item(Guid.NewGuid(), "Theirs", ["other"]) with { PlacedByImport = ImportPlacement.Effort };
        var mine = Item(Guid.NewGuid(), "Mine", ["backlog"]) with { PlacedByImport = ImportPlacement.Effort, DependsOn = [theirs.Id] };
        var plan = new RoadmapPlanDto([mine, theirs], [], []);

        var tools = new GetPlannedWork.Tool(new GetPlannedWork.Handler(
            new FakePlanReads(plan),
            new FakeRepositoryDirectory([Backlog, Other]),
            rollups: new EveryItemGathers(14),
            velocity: new GlobalPace(7m),
            clock: OnFirstSeptember()));

        var answer = await tools.GetPlannedWorkAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);

        // Theirs runs 1 to 14 September; mine the two weeks after.
        var drawn = Assert.Single(answer.Items);
        Assert.Equal(new DateOnly(2026, 9, 15), drawn.Start);
        Assert.Equal(new DateOnly(2026, 9, 28), drawn.End);
    }

    private sealed class EveryItemGathers(int effort) : IRoadmapItemRollup
    {
        private RoadmapItemRollupDto Rollup => new([new RoadmapGatheredLink("task-1", "Task", effort, RollupOrigin.Tag)], []);

        public Task<RoadmapItemRollupDto> GatherAsync(RoadmapItemDto item, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rollup);

        public Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherPlanAsync(
            RoadmapPlanDto plan,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>>(plan.Items.ToDictionary(item => item.Id, _ => Rollup));
    }

    private sealed class GlobalPace(decimal pointsPerWeek) : IPlanningVelocity
    {
        public Task<PacesInUseDto> ReadPacesInUseAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new PacesInUseDto(pointsPerWeek, new Dictionary<string, decimal>()));

        public Task<decimal> GetStoryPointsPerWeekAsync(
            string? repository = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(pointsPerWeek);
    }

    /// <summary>The same as every other scoped tool: the mapping is one helper
    /// and refusing is what it does — and it never registers what it was
    /// asked about.</summary>
    [Fact]
    public async Task The_roadmap_refuses_an_unknown_repository_without_registering_it()
    {
        var directory = new FakeRepositoryDirectory([Backlog]);
        var tools = new GetPlannedWork.Tool(new GetPlannedWork.Handler(new FakePlanReads(RoadmapPlanDto.Empty), directory));

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            tools.GetPlannedWorkAsync("JSdotNet/Nowhere", TestContext.Current.CancellationToken));

        Assert.Contains("repository.not_found", failure.Message, StringComparison.Ordinal);
        Assert.Empty(directory.Registered);
    }

    /// <summary>The tool reads the plan as the roadmap does: after the host's catch-up, so an agent
    /// is not answered the plan this device held before the other PC's edit arrived (local ADR 0088 §4).</summary>
    [Fact]
    public async Task The_planned_work_is_read_after_the_catch_up()
    {
        var reads = new FakePlanReads(RoadmapPlanDto.Empty);
        var catchUp = new CountingCatchUp(reads);
        var tool = new GetPlannedWork.Tool(new GetPlannedWork.Handler(reads, new FakeRepositoryDirectory([Backlog]), catchUp));

        await tool.GetPlannedWorkAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal(0, catchUp.ReadsBefore);
        Assert.Equal(1, reads.Reads);
    }

    private sealed class CountingCatchUp(FakePlanReads reads) : IRoadmapCatchUp
    {
        public int? ReadsBefore { get; private set; }

        public Task CatchUpAsync(CancellationToken cancellationToken = default)
        {
            ReadsBefore = reads.Reads;
            return Task.CompletedTask;
        }
    }

    private static RoadmapItemDto Item(Guid id, string title, IReadOnlyList<string> aliases) => new(
        id,
        title,
        new DateOnly(2026, 9, 1),
        new DateOnly(2026, 9, 30),
        PlanningPriority.Medium,
        aliases,
        Lane: null,
        TaskId: null,
        DependsOn: [],
        Tag: title.ToLowerInvariant());

    private static RoadmapMilestoneDto Milestone(Guid id, string title, IReadOnlyList<string> aliases, bool isPlanWide = false) => new(
        id,
        title,
        new DateOnly(2026, 9, 30),
        MilestoneKind.Release,
        aliases,
        Lane: null,
        DependsOn: [],
        isPlanWide);
}
