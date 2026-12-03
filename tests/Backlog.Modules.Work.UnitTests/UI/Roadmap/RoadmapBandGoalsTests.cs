using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.SharedKernel.Results;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// The Goals band on the Roadmap (local ADR 0075 §4,
/// <c>.devbook/domain/work/requirements.md#requirement-the-roadmap-draws-a-goals-band-below-its-dates</c>):
/// a band below the Dates band with one read-only span per goal in goal order, its
/// landing marker, the goal marks and impediment warnings on the plan bars, and no band
/// without a goal. Drawn over the real plan, with the goals, the stand-up and the
/// impediments faked at Work's own ports.
/// </summary>
public class RoadmapBandGoalsTests : RoadmapBandHarness
{
    private static readonly Guid PaidId = Guid.Parse("6f1b7c1e-5d58-4f3a-9a52-1c3b0c6e2a11");
    private static readonly Guid SyncId = Guid.Parse("0d2e8c4a-71a9-4b05-8f6e-9e4d3b2c1a22");

    private static DateOnly Day(int month, int day) => new(2026, month, day);

    private FakeStandUp StandUp { get; } = new();

    private FakeGoals Goals { get; } = new();

    private FakeImpediments Impediments { get; } = new();

    private BunitContext GoalsContext()
    {
        var context = Context();
        context.Services.AddSingleton<IStandUp>(StandUp);
        context.Services.AddSingleton<IGoals>(Goals);
        context.Services.AddSingleton<IImpediments>(Impediments);
        return context;
    }

    /// <summary>Two plans, <c>+payments-export</c> and <c>+bank-files</c>, and a date.</summary>
    private async Task PlanAsync()
    {
        Configure("JSdotNet/Backlog");

        await Planning.AddItemAsync(
            "Payments export", Day(11, 23), Day(12, 9),
            repositoryAliases: ["backlog"], tag: "payments-export", cancellationToken: TestContext.Current.CancellationToken);
        await Planning.AddItemAsync(
            "Bank files", Day(12, 1), Day(12, 15),
            repositoryAliases: ["backlog"], tag: "bank-files", cancellationToken: TestContext.Current.CancellationToken);
        await Planning.AddMilestoneAsync(
            "Release 4.2", Day(12, 18), cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>An on-track goal holding both plans, landing before its due day, and an
    /// at-risk goal holding no plan, landing after it.</summary>
    private void TwoGoals()
    {
        StandUp.Goals =
        [
            new(PaidId, "Customers get paid faster", Day(12, 18), Progress(7, 12), GoalStanding.OnTrack, Day(12, 16)),
            new(SyncId, "Sync on every device", Day(12, 11), Progress(2, 9), GoalStanding.AtRisk, Day(12, 23)),
        ];
        Goals.Stored =
        [
            new(PaidId, "Customers get paid faster", null, Day(12, 18),
            [
                new(GoalItemDto.ForPlan("+payments-export"), Day(11, 20)),
                new(GoalItemDto.ForPlan("bank-files"), Day(11, 21)),
            ]),
            new(SyncId, "Sync on every device", null, Day(12, 11),
            [
                new(GoalItemDto.ForTask(Guid.NewGuid()), Day(11, 30)),
                new(GoalItemDto.ForTask(Guid.NewGuid()), Day(11, 26)),
            ]),
        ];
    }

    private static GoalProgressDto Progress(int done, int total) => new(done, total, 0, 0, total - done, 0);

    private static RoadmapTimeline Timeline(IRenderedComponent<RoadmapBand> band) => band.FindComponent<RoadmapTimeline>().Instance;

    private static RoadmapBar PlanBar(RoadmapTimeline timeline, string title) => timeline.Bars.Single(bar => bar.Title == title);

    private static RoadmapBar GoalBar(RoadmapTimeline timeline, Guid goal) =>
        timeline.Bars.Single(bar => bar.Id == RoadmapGoalsBand.BarIdOf(goal));

    [Fact]
    public async Task The_band_sits_below_the_dates_band_with_one_row_per_goal_in_goal_order()
    {
        await PlanAsync();
        TwoGoals();

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() =>
        {
            var groups = Timeline(band).Groups.Select(group => group.Id).ToList();
            Assert.Equal(RoadmapPlanView.MilestoneGroupId, groups[0]);
            Assert.Equal(RoadmapGoalsBand.GroupId, groups[1]);
        });

        var goals = Timeline(band).Groups.Single(group => group.Id == RoadmapGoalsBand.GroupId);
        Assert.Equal(
            [RoadmapGoalsBand.NameRowId, RoadmapGoalsBand.RowIdOf(PaidId), RoadmapGoalsBand.RowIdOf(SyncId)],
            goals.RowList.Select(row => row.Id));
        Assert.Equal(["", "Customers get paid faster", "Sync on every device"], goals.RowList.Select(row => row.Title));
        Assert.NotNull(band.Find($"[data-roadmap-row=\"{RoadmapGoalsBand.RowIdOf(PaidId)}\"]"));
    }

    [Fact]
    public async Task The_band_name_has_a_row_of_its_own_so_the_first_goal_title_reads_whole()
    {
        await PlanAsync();
        TwoGoals();

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.Contains(Timeline(band).Groups, group => group.Id == RoadmapGoalsBand.GroupId));

        var name = band.FindAll(".roadmap-timeline__group-name").Single(element => element.TextContent == RoadmapGoalsBand.GroupTitle);
        Assert.Null(name.ParentElement!.QuerySelector(".roadmap-timeline__lane-name"));

        var first = band.FindAll(".roadmap-timeline__lane-name").First(element => element.TextContent == "Customers get paid faster");
        Assert.Null(first.ParentElement!.QuerySelector(".roadmap-timeline__group-name"));
        Assert.True(RoadmapGoalsBand.IsGoalRow(RoadmapGoalsBand.NameRowId));
    }

    [Fact]
    public async Task A_span_runs_from_the_earliest_plan_start_to_the_due_day_and_says_title_and_done_of_total()
    {
        await PlanAsync();
        TwoGoals();

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.Contains(Timeline(band).Bars, bar => bar.Id == RoadmapGoalsBand.BarIdOf(PaidId)));
        var timeline = Timeline(band);
        var span = GoalBar(timeline, PaidId);

        var earliest = new[] { PlanBar(timeline, "Payments export"), PlanBar(timeline, "Bank files") }.Min(bar => bar.Start);
        Assert.Equal(earliest, span.Start);
        Assert.Equal(Day(12, 18), span.End);
        Assert.Equal("Customers get paid faster 7/12", span.Title);
        Assert.True(span.Locked);
        Assert.False(span.EndResizable);
        Assert.Null(span.Warning);
    }

    [Fact]
    public async Task A_goal_holding_no_plan_starts_on_its_first_attachment_day_and_at_risk_is_drawn_in_the_warning_colour()
    {
        await PlanAsync();
        TwoGoals();

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.Contains(Timeline(band).Bars, bar => bar.Id == RoadmapGoalsBand.BarIdOf(SyncId)));
        var span = GoalBar(Timeline(band), SyncId);

        Assert.Equal(Day(11, 26), span.Start);
        Assert.Equal(Day(12, 11), span.End);
        Assert.Equal("Sync on every device 2/9", span.Title);
        Assert.Equal("At risk", span.Warning);
        Assert.True(span.WarningInWords);

        var drawn = band.Find($"[data-roadmap-bar=\"{span.Id}\"]");
        Assert.Contains("roadmap-bar--warning", drawn.ClassList);

        // The chip reads the words on a pill, so At risk never reads as an impediment's ⚠.
        var chip = drawn.QuerySelector(".roadmap-bar__warning");
        Assert.Equal("At risk", chip?.TextContent);
        Assert.Contains("roadmap-bar__warning--words", chip!.ClassList);
        Assert.Contains("roadmap-bar--locked", drawn.ClassList);
    }

    [Fact]
    public async Task A_plan_bar_hidden_with_its_archived_repository_still_sets_the_goals_start()
    {
        // A part of an archived repository is off the chart while show archived is off
        // (local ADR 0029), yet the goal holding its plan still starts where it starts.
        Configure("JSdotNet/Backlog", "innovadis-dev/Budgetbeheer");
        Assert.Null(RepositorySettings.SetRepositoryArchived("budgetbeheer", archived: true));
        await Planning.AddItemAsync(
            "Migrate the ledger", Day(10, 19), Day(11, 13),
            repositoryAliases: ["budgetbeheer"], tag: "ledger", cancellationToken: TestContext.Current.CancellationToken);
        StandUp.Goals = [new(PaidId, "Customers get paid faster", Day(12, 18), Progress(0, 3), GoalStanding.OnTrack, null)];
        Goals.Stored = [new(PaidId, "Customers get paid faster", null, Day(12, 18), [new(GoalItemDto.ForPlan("+ledger"), Day(11, 20))])];

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() =>
        {
            var timeline = Timeline(band);
            Assert.DoesNotContain(timeline.Bars, bar => bar.Title == "Migrate the ledger");
            Assert.Equal(Day(10, 19), GoalBar(timeline, PaidId).Start);
        });
    }

    [Fact]
    public async Task A_goal_whose_plans_start_after_its_due_day_starts_on_the_due_day()
    {
        await PlanAsync();
        StandUp.Goals = [new(PaidId, "Customers get paid faster", Day(11, 25), Progress(0, 3), GoalStanding.AtRisk, null)];
        Goals.Stored = [new(PaidId, "Customers get paid faster", null, Day(11, 25), [new(GoalItemDto.ForPlan("+bank-files"), Day(11, 20))])];

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() =>
        {
            var span = GoalBar(Timeline(band), PaidId);
            Assert.Equal(Day(11, 25), span.Start);
            Assert.Equal(Day(11, 25), span.End);
        });
    }

    [Fact]
    public async Task The_landing_marker_follows_the_due_day_when_late_and_is_absent_without_a_landing_date()
    {
        await PlanAsync();
        TwoGoals();
        StandUp.Goals = [StandUp.Goals[0] with { LandsOn = null }, StandUp.Goals[1]];

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.Contains(Timeline(band).Milestones, marker => marker.Id == RoadmapGoalsBand.LandingIdOf(SyncId)));
        var timeline = Timeline(band);

        var late = timeline.Milestones.Single(marker => marker.Id == RoadmapGoalsBand.LandingIdOf(SyncId));
        Assert.Equal(Day(12, 23), late.On);
        Assert.True(late.On > GoalBar(timeline, SyncId).End);
        Assert.Equal("lands 23 Dec, after its due day", late.Title);
        Assert.Equal(RoadmapGoalsBand.RowIdOf(SyncId), late.RowId);

        Assert.DoesNotContain(timeline.Milestones, marker => marker.Id == RoadmapGoalsBand.LandingIdOf(PaidId));
        Assert.Contains("No landing date", GoalBar(timeline, PaidId).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_plan_the_goal_holds_by_tag_carries_its_mark_and_selecting_the_span_picks_them_out()
    {
        await PlanAsync();
        TwoGoals();

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.NotNull(PlanBar(Timeline(band), "Payments export").Mark));
        var timeline = Timeline(band);

        Assert.Equal(new RoadmapBarMark("◆1", "Goal 1: Customers get paid faster"), PlanBar(timeline, "Payments export").Mark);
        Assert.Equal("◆1", PlanBar(timeline, "Bank files").Mark?.Text);
        Assert.Equal("◆1", band.Find($"[data-roadmap-bar=\"{PlanBar(timeline, "Bank files").Id}\"] .roadmap-bar__mark").TextContent);

        band.Find($"[data-roadmap-bar=\"{RoadmapGoalsBand.BarIdOf(PaidId)}\"] .roadmap-bar__body").Click();

        band.WaitForAssertion(() =>
        {
            Assert.Contains("roadmap-bar--related", band.Find($"[data-roadmap-bar=\"{PlanBar(Timeline(band), "Payments export").Id}\"]").ClassList);
            Assert.Contains("roadmap-bar--related", band.Find($"[data-roadmap-bar=\"{PlanBar(Timeline(band), "Bank files").Id}\"]").ClassList);
        });

        // Opening a span opens no plan editor: a due day is changed in the goal's editor.
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
    }

    [Fact]
    public async Task A_plan_whose_entry_another_goal_holds_as_a_task_keeps_its_own_goals_mark()
    {
        await PlanAsync();
        TwoGoals();
        Goals.Stored =
        [
            Goals.Stored[0],
            Goals.Stored[1] with { Attachments = [new(GoalItemDto.ForTask(Guid.NewGuid()), Day(11, 26))] },
        ];

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.Equal("◆1", PlanBar(Timeline(band), "Bank files").Mark?.Text));
        Assert.DoesNotContain(Timeline(band).Bars, bar => bar.Mark?.Text == "◆2" && !RoadmapGoalsBand.IsGoal(bar.Id));
    }

    [Fact]
    public async Task A_plan_an_open_impediment_holds_back_by_its_tag_carries_a_warning_titled_with_it()
    {
        await PlanAsync();
        TwoGoals();
        Impediments.Listed =
        [
            Impediment("Bank sample files missing", ImpedimentState.Reported, HeldBackItemDto.ForPlan("+bank-files")),
            Impediment("Long since settled", ImpedimentState.Resolved, HeldBackItemDto.ForPlan("payments-export")),
        ];

        using var context = GoalsContext();
        var band = Drawn(context);

        band.WaitForAssertion(() => Assert.Equal("Bank sample files missing", PlanBar(Timeline(band), "Bank files").Warning));
        var timeline = Timeline(band);

        Assert.Null(PlanBar(timeline, "Payments export").Warning);
        Assert.Contains("Held back: Bank sample files missing", PlanBar(timeline, "Bank files").Detail, StringComparison.Ordinal);

        var chip = band.Find($"[data-roadmap-bar=\"{PlanBar(timeline, "Bank files").Id}\"] .roadmap-bar__warning");
        Assert.Equal("Bank sample files missing", chip.GetAttribute("title"));
        Assert.Equal("⚠︎", chip.TextContent);
        Assert.DoesNotContain("roadmap-bar__warning--words", chip.ClassList);
    }

    [Fact]
    public async Task No_goal_draws_no_band_and_marks_no_bar()
    {
        await PlanAsync();

        using var context = GoalsContext();
        var band = Drawn(context);

        var timeline = Timeline(band);
        Assert.DoesNotContain(timeline.Groups, group => group.Id == RoadmapGoalsBand.GroupId);
        Assert.DoesNotContain(timeline.Bars, bar => RoadmapGoalsBand.IsGoal(bar.Id) || bar.Mark is not null);
        Assert.Empty(band.FindAll("[data-roadmap-row^=\"goals::\"]"));
    }

    [Fact]
    public async Task A_stand_up_read_that_lands_after_the_plan_is_drawn_draws_the_band()
    {
        await PlanAsync();
        TwoGoals();
        StandUp.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var context = GoalsContext();
        var band = Drawn(context);
        Assert.DoesNotContain(Timeline(band).Groups, group => group.Id == RoadmapGoalsBand.GroupId);

        StandUp.Hold.SetResult();

        band.WaitForAssertion(() => Assert.Contains(Timeline(band).Groups, group => group.Id == RoadmapGoalsBand.GroupId));
    }

    [Fact]
    public async Task A_goals_read_still_pending_when_the_band_is_disposed_is_dropped_without_a_warning()
    {
        await PlanAsync();
        TwoGoals();
        StandUp.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // What a prerender leaves behind: the read outlives the request, and the scope it
        // resolves its pace from is gone by the time it gets there.
        StandUp.AfterHold = _ => throw new ObjectDisposedException("IServiceProvider");

        var log = new RecordingLogger<RoadmapBand>();
        using var context = GoalsContext();
        context.Services.AddSingleton<ILogger<RoadmapBand>>(log);
        var band = Drawn(context);

        var pending = Assert.IsType<Task<Result<StandUpDto>>>(StandUp.LastRead, exactMatch: false);

        // Disposed as the renderer disposes it, then the read is let go.
        var disposing = Record.Exception(band.Instance.Dispose);
        StandUp.Hold.SetResult();
        await Task.WhenAny(pending).WaitAsync(TestContext.Current.CancellationToken);

        // The band's own continuation on the read runs on the renderer's dispatcher;
        // queuing behind it lets it finish before anything is asserted.
        await band.InvokeAsync(() => { });

        Assert.Null(disposing);
        Assert.Empty(log.Warnings);
        Assert.True(StandUp.CancelledBeforeRead);
    }

    [Fact]
    public async Task Nothing_is_placed_on_a_goals_row()
    {
        await PlanAsync();
        TwoGoals();

        using var context = GoalsContext();
        var band = Drawn(context);
        band.WaitForAssertion(() => Assert.Contains(Timeline(band).Groups, group => group.Id == RoadmapGoalsBand.GroupId));

        var timeline = band.FindComponent<RoadmapTimeline>();
        await band.InvokeAsync(() => timeline.Instance.OnSlotActivated.InvokeAsync(
            new RoadmapSlot(RoadmapGoalsBand.RowIdOf(PaidId), Day(12, 7), RoadmapRowKind.Milestones)));

        Assert.Empty(band.FindAll("[data-testid=\"roadmap-milestone-editor\"]"));
        Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]"));
    }

    [Fact]
    public async Task A_goal_set_while_the_roadmap_is_open_draws_the_band()
    {
        await PlanAsync();

        using var context = GoalsContext();
        var band = Drawn(context);
        Assert.DoesNotContain(Timeline(band).Groups, group => group.Id == RoadmapGoalsBand.GroupId);

        TwoGoals();
        Goals.RaiseChanged();

        band.WaitForAssertion(() => Assert.Contains(Timeline(band).Groups, group => group.Id == RoadmapGoalsBand.GroupId));
    }

    private static ImpedimentDto Impediment(string title, ImpedimentState state, params HeldBackItemDto[] holds) =>
        new(Guid.NewGuid(), title, state, null, null, null, null,
            state == ImpedimentState.Resolved
                ? [new(ImpedimentState.New, Day(11, 20), null), new(ImpedimentState.Resolved, Day(11, 25), null)]
                : [new(ImpedimentState.New, Day(11, 24), null)],
            holds);

    internal sealed class FakeStandUp : IStandUp
    {
        public IReadOnlyList<StandUpGoalDto> Goals { get; set; } = [];

        /// <summary>Holds every read until set, as a slow stand-up would.</summary>
        public TaskCompletionSource? Hold { get; set; }

        public Task<Result<StandUpDto>> ReadAsync(DateOnly today, IterationLength length, CancellationToken cancellationToken = default) =>
            ReadAsync(cancellationToken);

        /// <summary>Runs once a held read is let go, before it answers.</summary>
        public Action<CancellationToken>? AfterHold { get; set; }

        /// <summary>The last read asked for, as the band awaits it.</summary>
        public Task<Result<StandUpDto>>? LastRead { get; private set; }

        /// <summary>Whether the last held read was cancelled by the time it was let go.</summary>
        public bool CancelledBeforeRead { get; private set; }

        public Task<Result<StandUpDto>> ReadAsync(CancellationToken cancellationToken = default) =>
            LastRead = ReadHeldAsync(cancellationToken);

        private async Task<Result<StandUpDto>> ReadHeldAsync(CancellationToken cancellationToken)
        {
            if (Hold is not { } hold) return Read();

            await hold.Task;
            CancelledBeforeRead = cancellationToken.IsCancellationRequested;
            AfterHold?.Invoke(cancellationToken);
            return Read();
        }

        private Result<StandUpDto> Read() =>
            Result.Success(new StandUpDto(
                new IterationWindowDto(IterationLength.Week, Day(11, 23), Day(11, 27)),
                new IterationWindowDto(IterationLength.Week, Day(11, 30), Day(12, 4)),
                Goals, [], [], 0, null, [], 0));
    }

    internal sealed class FakeGoals : IGoals
    {
        public event Action? Changed;

        public IReadOnlyList<GoalDto> Stored { get; set; } = [];

        public void RaiseChanged() => Changed?.Invoke();

        public Task<Result<IReadOnlyList<GoalSummaryDto>>> ListAsync(DateOnly? windowStart = null, DateOnly? windowEnd = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success<IReadOnlyList<GoalSummaryDto>>([.. Stored.Select(goal => new GoalSummaryDto(goal, Progress(0, 0)))]));

        public Task<Result<GoalDto>> GetAsync(Guid goalId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<GoalDto?>> FindGoalOfAsync(GoalItemDto item, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<GoalDto>> CreateAsync(SetGoalRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<GoalDto>> EditAsync(Guid goalId, SetGoalRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> DeleteAsync(Guid goalId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> MoveAsync(Guid goalId, int toIndex, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<GoalDto>> AttachAsync(Guid goalId, GoalItemDto item, bool moveFromOtherGoal = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<GoalDto>> DetachAsync(Guid goalId, GoalItemDto item, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    internal sealed class FakeImpediments : IImpediments
    {
#pragma warning disable CS0067 // Raised by the real port only; the band's subscription is what is under test elsewhere.
        public event Action? Changed;
#pragma warning restore CS0067

        public IReadOnlyList<ImpedimentDto> Listed { get; set; } = [];

        public Task<Result<IReadOnlyList<ImpedimentDto>>> ListAsync(DateOnly? resolvedFrom = null, DateOnly? resolvedTo = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(Listed));

        public Task<Result<ImpedimentDto>> GetAsync(Guid impedimentId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<ImpedimentDto>> RaiseAsync(RaiseImpedimentRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<ImpedimentDto>> MoveAsync(Guid impedimentId, ImpedimentState state, string? with = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<ImpedimentDto>> SetCheckAgainAsync(Guid impedimentId, DateOnly? checkAgain, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<ImpedimentDto>> EditNoteAsync(Guid impedimentId, string? note, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<ImpedimentDto>> HoldBackAsync(Guid impedimentId, HeldBackItemDto item, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<ImpedimentDto>> ReleaseAsync(Guid impedimentId, HeldBackItemDto item, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
