using System.Reflection;

using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem;

/// <summary>
/// The plans "Add to an existing plan…" offers the Inbox
/// (<c>.devbook/domain/inbox/features.md#ai-triage-cards</c>). What these pin is
/// where the list comes from: the plan's own Roadmap Items, by their tag and
/// title, never a tag an inbox item or a backlog entry happens to wear — that a
/// plan whose work is over, as the roadmap reads it, is not offered, and that a
/// tag the route would refuse is not offered either.
/// </summary>
public sealed class InboxBacklogPlanSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateOnly Today = new(2026, 12, 1);

    [Fact]
    public async Task Lists_each_open_plan_once_by_its_tag_and_title_sorted_by_title()
    {
        var plan = Plan(
            Item("Sync polish", "sync-polish"),
            Item("Atlas launch", "atlas-launch"),
            Item("Sync polish, phase two", "sync-polish"),
            Item("Untagged work", ""));

        var plans = await Source(plan).ListPlansAsync(Ct);

        Assert.Equal(
            [new InboxBacklogPlanDto("+atlas-launch", "Atlas launch"), new InboxBacklogPlanDto("+sync-polish", "Sync polish")],
            plans);
    }

    /// <summary>Whether a plan's work is over is the roadmap's own reading
    /// (<see cref="RoadmapItemCompletion.IsFinished"/> over what the item gathered,
    /// by link or by its tag in any spelling) — not a count of <c>+tag</c> entries.
    /// Entries tagged <c>#sync-polish</c>, all done, finish the plan; a hand-completed
    /// item whose gathered entries are still open does not.</summary>
    [Fact]
    public async Task Reads_whether_a_plan_is_over_from_what_the_roadmap_gathered()
    {
        var finishedByTasks = Item("Finished by its tasks", "sync-polish");
        var completedButOpen = Item("Completed by hand, work still open", "reopened", completedOn: Today);
        var completedByHand = Item("Completed by hand", "by-hand", completedOn: Today);
        var stillGoing = Item("Still going", "still-going");
        var plan = Plan(finishedByTasks, completedButOpen, completedByHand, stillGoing);
        var gathered = new Dictionary<Guid, RoadmapItemRollupDto>
        {
            [finishedByTasks.Id] = Gathered(RoadmapProgress.Done, RoadmapProgress.Done),
            [completedButOpen.Id] = Gathered(RoadmapProgress.Ready),
            [completedByHand.Id] = RoadmapItemRollupDto.Empty,
            [stillGoing.Id] = Gathered(RoadmapProgress.Done, RoadmapProgress.InProgress),
        };

        var plans = await Source(plan, gathered).ListPlansAsync(Ct);

        Assert.Equal(["+reopened", "+still-going"], plans.Select(found => found.Tag));
    }

    /// <summary>A plan shared by two items is open while either is.</summary>
    [Fact]
    public async Task A_plan_is_open_while_any_of_its_items_is()
    {
        var done = Item("Sync polish", "sync-polish", completedOn: Today);
        var open = Item("Sync polish, phase two", "sync-polish");

        var plans = await Source(Plan(done, open)).ListPlansAsync(Ct);

        Assert.Equal(["+sync-polish"], plans.Select(found => found.Tag));
    }

    /// <summary>The picker offers only tags the route accepts: one outside the
    /// plan-tag shape would always be refused, so it is never listed.</summary>
    [Fact]
    public async Task Leaves_out_a_tag_the_route_would_refuse()
    {
        var plans = await Source(Plan(Item("Dotted", "release.q4"), Item("Accented", "café"), Item("Plain", "plain"))).ListPlansAsync(Ct);

        Assert.Equal(["+plain"], plans.Select(found => found.Tag));
    }

    [Fact]
    public async Task Without_a_roadmap_there_is_no_plan_to_offer()
    {
        var plans = await new InboxBacklogPlanSource().ListPlansAsync(Ct);

        Assert.Empty(plans);
    }

    private static InboxBacklogPlanSource Source(RoadmapPlanDto plan, IReadOnlyDictionary<Guid, RoadmapItemRollupDto>? gathered = null) =>
        new(
            Answering<IRoadmapPlanning>(nameof(IRoadmapPlanning.GetPlanAsync), Task.FromResult(plan)),
            Answering<IRoadmapItemRollup>(
                nameof(IRoadmapItemRollup.GatherPlanAsync),
                Task.FromResult<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>>(
                    gathered ?? plan.Items.ToDictionary(item => item.Id, _ => RoadmapItemRollupDto.Empty))));

    private static RoadmapPlanDto Plan(params RoadmapItemDto[] items) => new(items, [], []);

    private static RoadmapItemDto Item(string title, string tag, DateOnly? completedOn = null) =>
        new(Guid.NewGuid(), title, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31), PlanningPriority.Medium, [], null, null, [], Tag: tag, CompletedOn: completedOn);

    private static RoadmapItemRollupDto Gathered(params RoadmapProgress[] entries) =>
        new([.. entries.Select((progress, index) => new RoadmapGatheredLink($"entry-{index}", $"Entry {index}", null, RollupOrigin.Tag, progress))], []);

    /// <summary>A port that answers one read and fails any other call: the
    /// adapter only ever reads.</summary>
    private static T Answering<T>(string method, object answer) where T : class
    {
        var proxy = DispatchProxy.Create<T, OneAnswer>();
        var one = (OneAnswer)(object)proxy;
        one.Method = method;
        one.Answer = answer;
        return proxy;
    }

    /// <summary>Public and unsealed because <see cref="DispatchProxy"/> derives from it.</summary>
    public class OneAnswer : DispatchProxy
    {
        public string Method { get; set; } = string.Empty;

        public object? Answer { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == Method
                ? Answer
                : throw new InvalidOperationException($"{targetMethod?.Name} was not expected to be called.");
    }
}
