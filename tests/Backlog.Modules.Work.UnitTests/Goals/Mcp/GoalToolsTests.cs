using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using ModelContextProtocol;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Mcp;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;
using Backlog.Tests;
using Backlog.Modules.Work.Mcp;
using Backlog.Modules.Work.Plans.Mcp;
using Backlog.Modules.Work.Tasks.Mcp;
namespace Backlog.Modules.Work.UnitTests.Goals.Mcp;

/// <summary>
/// The goal tools: <c>list_goals</c>, <c>create_goal</c>, <c>update_goal</c>,
/// <c>attach_to_goal</c>, <c>detach_from_goal</c> and <c>delete_goal</c>. Each hands its
/// arguments to its use case, which sends Work's published goal command, answers the goal as a session reads it,
/// and turns a refusal into the failure a client sees with its code unaltered.
/// </summary>
public sealed class GoalToolsTests
{
    private static readonly DateOnly Due = new(2026, 11, 2);

    private static readonly Guid LaunchGoal = Guid.NewGuid();
    private static readonly Guid SyncGoal = Guid.NewGuid();
    private static readonly Guid FinishedTask = Guid.NewGuid();
    private static readonly Guid PlannedTask = Guid.NewGuid();
    private static readonly Guid BankImpediment = Guid.NewGuid();

    /// <summary>One full reading: two goals, one at risk and one due at the iteration's end,
    /// a task and a pull request finished, a planned task under No goal, and an impediment
    /// being handled whose three held-back items are all settled.</summary>
    private static readonly StandUpDto Reading = new(
        new IterationWindowDto(IterationLength.Week, new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 23)),
        new IterationWindowDto(IterationLength.Week, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 30)),
        [
            new StandUpGoalDto(LaunchGoal, "Launch", new DateOnly(2026, 11, 20),
                new GoalProgressDto(Done: 2, Total: 5, Doing: 1, Blocked: 1, ToDo: 1, DoneInWindow: 2),
                GoalStanding.AtRisk, new DateOnly(2026, 11, 27)),
            new StandUpGoalDto(SyncGoal, "Sync", new DateOnly(2026, 11, 8),
                new GoalProgressDto(Done: 0, Total: 1, Doing: 0, Blocked: 0, ToDo: 1, DoneInWindow: 0),
                GoalStanding.OnTrack, LandsOn: null, DueIsIterationEnd: true)
        ],
        [
            new StandUpGroupDto(LaunchGoal, "Launch",
            [
                new StandUpItemDto(GoalAttachmentKind.Task, FinishedTask, "Ship the installer", "backlog", null, 3, null, new DateOnly(2026, 10, 21)),
                new StandUpItemDto(GoalAttachmentKind.PullRequest, null, "JSdotNet/Backlog#1477", "JSdotNet/Backlog", 1477, null, null, new DateOnly(2026, 10, 23))
            ])
        ],
        [
            new StandUpGroupDto(LaunchGoal, "Launch", []),
            new StandUpGroupDto(null, null,
            [
                new StandUpItemDto(GoalAttachmentKind.Task, PlannedTask, "Write the release notes", "backlog", null, 5, new DateOnly(2026, 11, 6), null)
            ])
        ],
        PlannedEffort: 8,
        Capacity: 13,
        [
            new StandUpImpedimentDto(BankImpediment, "Bank sample files missing", ImpedimentState.BeingHandled, "bank support",
                DaysOpen: 4, CheckAgain: new DateOnly(2026, 10, 28), LaunchGoal, "Launch", "Asked twice", ReadyToResolve: true,
                [
                    new StandUpHeldBackItemDto(HeldBackItemDto.ForTask(FinishedTask), "Ship the installer", Settled: true),
                    new StandUpHeldBackItemDto(HeldBackItemDto.ForPullRequest("JSdotNet/Backlog", 1477), "JSdotNet/Backlog#1477", Settled: true),
                    new StandUpHeldBackItemDto(HeldBackItemDto.ForPlan("bank-integration"), "+bank-integration", Settled: true)
                ])
        ],
        ResolvedInLast: 2);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static GoalToolCalls Tools(FakeGoals goals, params string[] repositories) =>
        new(goals, new FakeRepositoryDirectory([.. repositories.Select(Repository)]), new FakeStandUp());

    private static GoalToolCalls Tools(FakeStandUp standUp) =>
        new(new FakeGoals(), new FakeRepositoryDirectory(), standUp);

    /// <summary>Each goal tool as the server builds it: its use case's handler over the fakes,
    /// called with the tool's own arguments.</summary>
    private sealed class GoalToolCalls(FakeGoals goals, IRepositoryDirectory repositories, FakeStandUp standUp)
    {
        public Task<ListGoalsForAgent.Response> ListAsync(CancellationToken cancellationToken = default) =>
            new ListGoalsForAgent.Tool(new ListGoalsForAgent.Handler(goals, new NoImpediments(), goals.Summaries, standUp)).ListAsync(cancellationToken);

        public Task<IterationsPayload> ReadIterationsAsync(string? length = null, CancellationToken cancellationToken = default) =>
            new ReadIterations.Tool(new ReadIterations.Handler(goals, new NoImpediments(), standUp)).ReadIterationsAsync(length, cancellationToken);

        public Task<GoalPayload> CreateAsync(string title, DateOnly? dueDate = null, string? outcome = null, string? sessionId = null, CancellationToken cancellationToken = default) =>
            new CreateGoalForAgent.Tool(new CreateGoalForAgent.Handler(goals)).CreateAsync(title, dueDate, outcome, sessionId, cancellationToken);

        public Task<GoalPayload> UpdateAsync(
            Guid id,
            string? title = null,
            string? outcome = null,
            DateOnly? dueDate = null,
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            new UpdateGoal.Tool(new UpdateGoal.Handler(goals, goals)).UpdateAsync(id, title, outcome, dueDate, sessionId, cancellationToken);

        public Task<GoalPayload> AttachAsync(
            Guid goalId,
            string? planTag = null,
            Guid? taskId = null,
            string? repository = null,
            int? number = null,
            bool moveFromOtherGoal = false,
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            new AttachToGoalForAgent.Tool(new AttachToGoalForAgent.Handler(repositories, goals))
                .AttachAsync(goalId, planTag, taskId, repository, number, moveFromOtherGoal, sessionId, cancellationToken);

        public Task<GoalPayload> DetachAsync(
            Guid goalId,
            string? planTag = null,
            Guid? taskId = null,
            string? repository = null,
            int? number = null,
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            new DetachFromGoalForAgent.Tool(new DetachFromGoalForAgent.Handler(repositories, goals))
                .DetachAsync(goalId, planTag, taskId, repository, number, sessionId, cancellationToken);

        public Task<DeleteGoalForAgent.Response> DeleteAsync(Guid id, string? sessionId = null, CancellationToken cancellationToken = default) =>
            new DeleteGoalForAgent.Tool(new DeleteGoalForAgent.Handler(goals)).DeleteAsync(id, sessionId, cancellationToken);
    }

    /// <summary>No impediments: the fake reading answers the impediments itself.</summary>
    private sealed class NoImpediments : IImpedimentReads
    {
        public Task<IReadOnlyList<ImpedimentDto>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ImpedimentDto>>([]);

        public Task<ImpedimentDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<ImpedimentDto?>(null);
    }

    private static TasksRepositoryRef Repository(string id)
    {
        var parts = id.Split('/');
        return new TasksRepositoryRef(parts[1].ToLowerInvariant(), parts[0], parts[1]);
    }

    // --- list_goals --------------------------------------------------------------

    [Fact]
    public async Task List_answers_every_goal_with_its_fields_its_items_and_its_progress()
    {
        var goals = new FakeGoals();
        var task = Guid.NewGuid();
        var goal = goals.Seed("Local development", "Runs on one machine", Due,
            GoalItemDto.ForPlan("+goals"), GoalItemDto.ForTask(task), GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1477));
        goals.ProgressOf[goal] = new GoalProgressDto(Done: 1, Total: 3, Doing: 1, Blocked: 0, ToDo: 1, DoneInWindow: 0);

        var payload = await Tools(goals).ListAsync(Cancellation);

        var listed = Assert.Single(payload.Goals);
        Assert.Equal(goal, listed.Id);
        Assert.Equal("Local development", listed.Title);
        Assert.Equal("Runs on one machine", listed.Outcome);
        Assert.Equal(Due, listed.DueDate);
        Assert.Equal(
            [
                new GoalItemPayload("plan", "+goals", null, null, null, FakeGoals.Today),
                new GoalItemPayload("task", null, task, null, null, FakeGoals.Today),
                new GoalItemPayload("pull-request", null, null, "JSdotNet/Backlog", 1477, FakeGoals.Today)
            ],
            listed.Items);
        Assert.Equal(new GoalProgressPayload(Done: 1, Total: 3, Doing: 1, Blocked: 0, ToDo: 1), listed.Progress);
    }

    [Fact]
    public async Task List_carries_each_goals_forecast_from_the_reading_the_goals_view_draws()
    {
        var goals = new FakeGoals();
        var launch = goals.Seed("Launch", null, Due);
        var sync = goals.Seed("Sync", null, Due);
        var unread = goals.Seed("Set after the reading", null, Due);
        var standUp = new FakeStandUp
        {
            Answer = Reading with
            {
                Goals =
                [
                    Reading.Goals[0] with { Id = launch },
                    Reading.Goals[1] with { Id = sync },
                ],
            },
        };

        var payload = await new GoalToolCalls(goals, new FakeRepositoryDirectory(), standUp).ListAsync(Cancellation);

        var forecasts = payload.Goals.ToDictionary(goal => goal.Id, goal => goal.Forecast);
        Assert.Equal(new GoalForecastPayload("at-risk", new DateOnly(2026, 11, 27), new DateOnly(2026, 11, 20), DueIsIterationEnd: false), forecasts[launch]);
        Assert.Equal(new GoalForecastPayload("on-track", LandsOn: null, new DateOnly(2026, 11, 8), DueIsIterationEnd: true), forecasts[sync]);
        Assert.Null(forecasts[unread]);
        Assert.Equal(1, standUp.Reads);
    }

    [Fact]
    public async Task List_still_answers_the_goals_without_a_forecast_when_the_reading_fails()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Launch", null, Due);
        var standUp = new FakeStandUp { Fails = true };

        var payload = await new GoalToolCalls(goals, new FakeRepositoryDirectory(), standUp).ListAsync(Cancellation);

        var listed = Assert.Single(payload.Goals);
        Assert.Equal(goal, listed.Id);
        Assert.Null(listed.Forecast);
    }

    // --- read_iterations ---------------------------------------------------------

    [Fact]
    public async Task Read_iterations_without_a_length_reads_the_persons_own_iteration()
    {
        var standUp = new FakeStandUp { Setting = IterationLength.TwoWeeks };

        var payload = await Tools(standUp).ReadIterationsAsync(cancellationToken: Cancellation);

        Assert.Equal(new IterationWindowPayload("two-weeks", new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 25)), payload.Last);
        Assert.Equal(new IterationWindowPayload("two-weeks", new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 8)), payload.Next);
    }

    [Theory]
    [InlineData("day", "day")]
    [InlineData("Week", "week")]
    [InlineData("two-weeks", "two-weeks")]
    [InlineData(" MONTH ", "month")]
    public async Task Read_iterations_with_a_length_reads_that_length_as_of_today(string length, string token)
    {
        var standUp = new FakeStandUp { Setting = IterationLength.Week, HostToday = new DateOnly(2026, 11, 11) };

        var payload = await Tools(standUp).ReadIterationsAsync(length, Cancellation);

        Assert.Equal(new IterationWindowPayload(token, new DateOnly(2026, 11, 11), new DateOnly(2026, 11, 24)), payload.Next);
    }

    [Theory]
    [InlineData("sprint")]
    [InlineData("two_weeks")]
    [InlineData("TwoWeeks")]
    public async Task An_unknown_length_is_refused_and_nothing_is_read(string length)
    {
        var standUp = new FakeStandUp();

        var failure = await Assert.ThrowsAsync<McpException>(() => Tools(standUp).ReadIterationsAsync(length, Cancellation));

        Assert.StartsWith("work.iteration_length_unknown", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, standUp.Reads);
    }

    [Fact]
    public async Task Read_iterations_answers_each_goal_with_its_standing_its_landing_and_what_it_did_in_the_window()
    {
        var payload = await Tools(new FakeStandUp { Answer = Reading }).ReadIterationsAsync(cancellationToken: Cancellation);

        Assert.Equal(
            [
                new IterationGoalPayload(LaunchGoal, "Launch", new DateOnly(2026, 11, 20), false, "at-risk", new DateOnly(2026, 11, 27),
                    new IterationGoalProgressPayload(Done: 2, Total: 5, Doing: 1, Blocked: 1, ToDo: 1, DoneInWindow: 2)),
                new IterationGoalPayload(SyncGoal, "Sync", new DateOnly(2026, 11, 8), true, "on-track", null,
                    new IterationGoalProgressPayload(Done: 0, Total: 1, Doing: 0, Blocked: 0, ToDo: 1, DoneInWindow: 0))
            ],
            payload.Goals);
        Assert.Equal((8, 13, 2), (payload.PlannedEffort, payload.Capacity, payload.ResolvedInLast));
    }

    [Fact]
    public async Task Read_iterations_answers_what_was_finished_and_what_is_planned_grouped_by_goal()
    {
        var payload = await Tools(new FakeStandUp { Answer = Reading }).ReadIterationsAsync(cancellationToken: Cancellation);

        var finished = Assert.Single(payload.Finished);
        Assert.Equal((LaunchGoal, "Launch"), (finished.GoalId, finished.GoalTitle));
        Assert.Equal(
            [
                new IterationItemPayload("task", FinishedTask, "Ship the installer", "backlog", null, 3, null, new DateOnly(2026, 10, 21)),
                new IterationItemPayload("pull-request", null, "JSdotNet/Backlog#1477", "JSdotNet/Backlog", 1477, null, null, new DateOnly(2026, 10, 23))
            ],
            finished.Items);

        Assert.Equal([(LaunchGoal, "Launch"), (null, null)], payload.Planned.Select(group => (group.GoalId, group.GoalTitle)));
        Assert.Equal(
            new IterationItemPayload("task", PlannedTask, "Write the release notes", "backlog", null, 5, new DateOnly(2026, 11, 6), null),
            Assert.Single(payload.Planned[1].Items));
    }

    [Fact]
    public async Task Read_iterations_answers_each_open_impediment_with_what_it_holds_back_and_whether_it_reads_ready_to_resolve()
    {
        var payload = await Tools(new FakeStandUp { Answer = Reading }).ReadIterationsAsync(cancellationToken: Cancellation);

        var impediment = Assert.Single(payload.Impediments);
        Assert.Equal(
            (BankImpediment, "Bank sample files missing", "being-handled", "bank support", 4, new DateOnly(2026, 10, 28), (Guid?)LaunchGoal, "Launch", "Asked twice", true),
            (impediment.Id, impediment.Title, impediment.State, impediment.With, impediment.DaysOpen, impediment.CheckAgain, impediment.GoalId, impediment.GoalTitle, impediment.Note, impediment.ReadyToResolve));
        Assert.Equal(
            [
                new IterationHeldBackPayload("task", FinishedTask, null, null, null, "Ship the installer", true),
                new IterationHeldBackPayload("pull-request", null, "JSdotNet/Backlog", 1477, null, "JSdotNet/Backlog#1477", true),
                new IterationHeldBackPayload("plan", null, null, null, "bank-integration", "+bank-integration", true)
            ],
            impediment.HoldsBack);
    }

    // --- create_goal -------------------------------------------------------------

    [Fact]
    public async Task Create_sets_a_goal_holding_nothing_yet()
    {
        var goals = new FakeGoals();

        var payload = await Tools(goals).CreateAsync("Fundering Financieel", Due, "Funding is signed", cancellationToken: Cancellation);

        Assert.Equal("Fundering Financieel", payload.Title);
        Assert.Equal("Funding is signed", payload.Outcome);
        Assert.Equal(Due, payload.DueDate);
        Assert.Empty(payload.Items);
        Assert.Equal(payload.Id, Assert.Single(goals.Stored).Id);
    }

    [Fact]
    public async Task A_refused_create_reaches_the_client_with_its_code()
    {
        var goals = new FakeGoals();

        var failure = await Assert.ThrowsAsync<McpException>(() => Tools(goals).CreateAsync(" ", Due, null, cancellationToken: Cancellation));

        Assert.StartsWith("work.goal.has-a-title", failure.Message, StringComparison.Ordinal);
        Assert.Empty(goals.Stored);
    }

    [Fact]
    public async Task Create_without_a_due_date_sets_a_goal_without_one()
    {
        var goals = new FakeGoals();

        var payload = await Tools(goals).CreateAsync("Fundering Financieel", cancellationToken: Cancellation);

        Assert.Null(payload.DueDate);
        Assert.Null(Assert.Single(goals.Stored).DueDate);
    }

    // --- update_goal -------------------------------------------------------------

    [Fact]
    public async Task Update_changes_only_the_fields_it_is_given()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", "Runs on one machine", Due);

        var payload = await Tools(goals).UpdateAsync(goal, title: "Local development v2", cancellationToken: Cancellation);

        Assert.Equal("Local development v2", payload.Title);
        Assert.Equal("Runs on one machine", payload.Outcome);
        Assert.Equal(Due, payload.DueDate);
        Assert.Equal(new GoalFields("Local development v2", "Runs on one machine", Due), goals.Edited);
    }

    [Fact]
    public async Task Update_moves_the_due_date_alone()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", "Runs on one machine", Due);
        var later = new DateOnly(2026, 12, 1);

        var payload = await Tools(goals).UpdateAsync(goal, dueDate: later, cancellationToken: Cancellation);

        Assert.Equal(("Local development", "Runs on one machine", later), (payload.Title, payload.Outcome, payload.DueDate));
    }

    [Fact]
    public async Task An_empty_outcome_clears_it()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", "Runs on one machine", Due);

        var payload = await Tools(goals).UpdateAsync(goal, outcome: "", cancellationToken: Cancellation);

        Assert.Null(payload.Outcome);
        Assert.Equal("Local development", payload.Title);
    }

    [Theory]
    [InlineData(" ", null, "work.goal.has-a-title")]
    [InlineData(null, "two\nlines", "work.goal.outcome-is-one-line")]
    public async Task A_refused_update_reaches_the_client_with_its_code(string? title, string? outcome, string code)
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due);

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(goals).UpdateAsync(goal, title, outcome, cancellationToken: Cancellation));

        Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Updating_an_unknown_goal_is_not_found()
    {
        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(new FakeGoals()).UpdateAsync(Guid.NewGuid(), title: "Anything", cancellationToken: Cancellation));

        Assert.StartsWith("work.goal_not_found", failure.Message, StringComparison.Ordinal);
    }

    // --- attach_to_goal ----------------------------------------------------------

    [Fact]
    public async Task Attach_by_plan_tag_attaches_the_plan()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due);

        var payload = await Tools(goals).AttachAsync(goal, planTag: "+goals", cancellationToken: Cancellation);

        Assert.Equal(GoalItemDto.ForPlan("+goals"), goals.Attached!.Value.Item);
        Assert.Equal("plan", Assert.Single(payload.Items).Kind);
    }

    [Fact]
    public async Task Attach_by_task_id_attaches_the_task()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due);
        var task = Guid.NewGuid();

        await Tools(goals).AttachAsync(goal, taskId: task, cancellationToken: Cancellation);

        Assert.Equal(GoalItemDto.ForTask(task), goals.Attached!.Value.Item);
    }

    [Fact]
    public async Task Attach_by_repository_and_number_attaches_the_pull_request_under_the_registered_identity()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due);

        await Tools(goals, "JSdotNet/Backlog").AttachAsync(goal, repository: "jsdotnet/backlog", number: 1477, cancellationToken: Cancellation);

        Assert.Equal(GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1477), goals.Attached!.Value.Item);
    }

    [Fact]
    public async Task Attaching_a_pull_request_in_an_unknown_repository_is_refused_before_the_port_is_asked()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due);

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(goals, "JSdotNet/Backlog").AttachAsync(goal, repository: "someone/else", number: 3, cancellationToken: Cancellation));

        Assert.StartsWith("repository.not_found", failure.Message, StringComparison.Ordinal);
        Assert.Null(goals.Attached);
    }

    public static TheoryData<string?, Guid?, string?, int?, string> Selectors => new()
    {
        { null, null, null, null, "selector.required" },
        { "+goals", Guid.NewGuid(), null, null, "selector.required" },
        { "+goals", null, "JSdotNet/Backlog", 1477, "selector.required" },
        { null, Guid.NewGuid(), "JSdotNet/Backlog", 1477, "selector.required" },
        { " ", null, null, null, "selector.required" },
        { null, null, "JSdotNet/Backlog", null, "selector.incomplete" },
        { null, null, null, 1477, "selector.incomplete" },
    };

    [Theory]
    [MemberData(nameof(Selectors))]
    public async Task Attach_takes_exactly_one_selector(string? planTag, Guid? taskId, string? repository, int? number, string code)
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due);

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(goals, "JSdotNet/Backlog").AttachAsync(goal, planTag, taskId, repository, number, cancellationToken: Cancellation));

        Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
        Assert.Null(goals.Attached);
    }

    [Fact]
    public async Task An_item_another_goal_holds_is_refused_without_the_move_flag()
    {
        var goals = new FakeGoals();
        var task = Guid.NewGuid();
        var other = goals.Seed("Schuldregeling aansluiten", null, Due, GoalItemDto.ForTask(task));
        var goal = goals.Seed("Local development", null, Due);

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(goals).AttachAsync(goal, taskId: task, cancellationToken: Cancellation));

        Assert.StartsWith("work.goal.item-belongs-to-one-goal", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Schuldregeling aansluiten", failure.Message, StringComparison.Ordinal);
        Assert.Single(goals.Find(other).Attachments);
    }

    [Fact]
    public async Task With_the_move_flag_the_item_leaves_the_other_goal_and_joins_this_one()
    {
        var goals = new FakeGoals();
        var task = Guid.NewGuid();
        var other = goals.Seed("Schuldregeling aansluiten", null, Due, GoalItemDto.ForTask(task));
        var goal = goals.Seed("Local development", null, Due);

        var payload = await Tools(goals).AttachAsync(goal, taskId: task, moveFromOtherGoal: true, cancellationToken: Cancellation);

        Assert.Equal(task, Assert.Single(payload.Items).TaskId);
        Assert.Empty(goals.Find(other).Attachments);
    }

    // --- detach_from_goal --------------------------------------------------------

    [Fact]
    public async Task Detach_by_pull_request_detaches_it()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due,
            GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1477), GoalItemDto.ForPlan("+goals"));

        var payload = await Tools(goals, "JSdotNet/Backlog").DetachAsync(goal, repository: "jsdotnet/backlog", number: 1477, cancellationToken: Cancellation);

        Assert.Equal("plan", Assert.Single(payload.Items).Kind);
    }

    [Fact]
    public async Task Detach_reaches_a_pull_request_whose_repository_is_no_longer_registered()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due, GoalItemDto.ForPullRequest("Old/Repo", 3));

        var payload = await Tools(goals).DetachAsync(goal, repository: "Old/Repo", number: 3, cancellationToken: Cancellation);

        Assert.Empty(payload.Items);
    }

    /// <summary>A detach of what the goal does not hold reaches the session as the rule's own
    /// refusal, not as the goal a real detach answers.</summary>
    [Fact]
    public async Task Detaching_what_the_goal_does_not_hold_answers_the_rule()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due, GoalItemDto.ForPlan("+goals"));

        var detached = await Assert.ThrowsAsync<McpException>(() => Tools(goals).DetachAsync(goal, taskId: Guid.NewGuid(), cancellationToken: Cancellation));

        Assert.StartsWith("work.goal.detach-of-nothing-changes-nothing", detached.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Selectors))]
    public async Task Detach_takes_exactly_one_selector(string? planTag, Guid? taskId, string? repository, int? number, string code)
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due, GoalItemDto.ForPlan("+goals"));

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(goals, "JSdotNet/Backlog").DetachAsync(goal, planTag, taskId, repository, number, cancellationToken: Cancellation));

        Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
        Assert.Single(goals.Find(goal).Attachments);
    }

    // --- delete_goal -------------------------------------------------------------

    [Fact]
    public async Task Delete_removes_the_goal()
    {
        var goals = new FakeGoals();
        var goal = goals.Seed("Local development", null, Due, GoalItemDto.ForPlan("+goals"));

        var payload = await Tools(goals).DeleteAsync(goal, cancellationToken: Cancellation);

        Assert.Equal(goal, payload.Id);
        Assert.Empty(goals.Stored);
    }

    [Fact]
    public async Task Deleting_an_unknown_goal_is_not_found()
    {
        var failure = await Assert.ThrowsAsync<McpException>(() => Tools(new FakeGoals()).DeleteAsync(Guid.NewGuid(), cancellationToken: Cancellation));

        Assert.StartsWith("work.goal_not_found", failure.Message, StringComparison.Ordinal);
    }
}

/// <summary>
/// Work's published goal use cases over a list, holding the rules the tools rely on them for: a
/// title, a one-line outcome, an item in at most one goal unless moved, and detaching what is not
/// held changing nothing. It records the last edit and attach it was asked for, and answers the
/// goals' read port from the same list.
/// </summary>
internal sealed class FakeGoals :
    IGoalReads,
    IQueryHandler<GetGoal.Query, Result<GoalDto>>,
    ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>>,
    ICommandHandler<EditGoal.Command, Result<EditGoal.Response>>,
    ICommandHandler<DeleteGoal.Command, Result>,
    ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>>,
    ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>>
{
    public static readonly DateOnly Today = new(2026, 10, 26);

    private readonly List<GoalDto> _goals = [];

    public FakeGoals() => Summaries = new FixedSummaries(this);

    public IReadOnlyList<GoalDto> Stored => _goals;

    public Dictionary<Guid, GoalProgressDto> ProgressOf { get; } = [];

    /// <summary>Each goal's progress as <see cref="ProgressOf"/> sets it, else none of its items done.</summary>
    public GoalSummaries Summaries { get; }

    public GoalFields? Edited { get; private set; }

    public (Guid GoalId, GoalItemDto Item, bool Move)? Attached { get; private set; }

    public Guid Seed(string title, string? outcome, DateOnly due, params GoalItemDto[] items)
    {
        var id = Guid.NewGuid();
        _goals.Add(new GoalDto(id, title, outcome, due, [.. items.Select(item => new GoalAttachmentDto(item, Today))]));
        return id;
    }

    public GoalDto Find(Guid id) => _goals.Single(goal => goal.Id == id);

    public Task<IReadOnlyList<GoalDto>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<GoalDto>>([.. _goals]);

    public Task<GoalDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_goals.FirstOrDefault(goal => goal.Id == id));

    public Task<Result<GoalDto>> Handle(GetGoal.Query query, CancellationToken cancellationToken = default) =>
        Task.FromResult(Lookup(query.GoalId));

    public Task<Result<CreateGoal.Response>> Handle(CreateGoal.Command command, CancellationToken cancellationToken = default)
    {
        if (Refusal(command.Title, command.Outcome) is { } error) return Task.FromResult(Result.Failure<CreateGoal.Response>(error));

        var goal = new GoalDto(Guid.NewGuid(), command.Title.Trim(), Blank(command.Outcome), command.DueDate, []);
        _goals.Add(goal);
        return Task.FromResult(Result.Success(new CreateGoal.Response(goal)));
    }

    public Task<Result<EditGoal.Response>> Handle(EditGoal.Command command, CancellationToken cancellationToken = default)
    {
        if (Lookup(command.GoalId) is not Ok<GoalDto>(var existing)) return Task.FromResult(Result.Failure<EditGoal.Response>(GoalsErrors.GoalNotFound(command.GoalId)));
        if (Refusal(command.Title, command.Outcome) is { } error) return Task.FromResult(Result.Failure<EditGoal.Response>(error));

        Edited = new GoalFields(command.Title, command.Outcome, command.DueDate);
        return Task.FromResult(Result.Success(new EditGoal.Response(Replace(existing with
        {
            Title = command.Title.Trim(),
            Outcome = Blank(command.Outcome),
            DueDate = command.DueDate
        }))));
    }

    public Task<Result> Handle(DeleteGoal.Command command, CancellationToken cancellationToken = default) =>
        Task.FromResult(Lookup(command.GoalId) switch
        {
            Ok<GoalDto>(var goal) => Remove(goal),
            Failure failure => failure,
        });

    private Result Remove(GoalDto goal)
    {
        _goals.Remove(goal);
        return Result.Success();
    }

    public Task<Result<AttachToGoal.Response>> Handle(AttachToGoal.Command command, CancellationToken cancellationToken = default)
    {
        var (goalId, item, moveFromOtherGoal) = (command.GoalId, command.Item, command.MoveFromOtherGoal);
        Attached = (goalId, item, moveFromOtherGoal);

        if (Lookup(goalId) is not Ok<GoalDto>(var target)) return Task.FromResult(Result.Failure<AttachToGoal.Response>(GoalsErrors.GoalNotFound(goalId)));

        if (_goals.FirstOrDefault(goal => goal.Id != goalId && goal.Attachments.Any(a => a.Item == item)) is { } other)
        {
            if (!moveFromOtherGoal) return Task.FromResult(Result.Failure<AttachToGoal.Response>(GoalsErrors.ItemInOtherGoal(other.Title)));
            Replace(other with { Attachments = [.. other.Attachments.Where(a => a.Item != item)] });
        }

        return Task.FromResult(Result.Success(new AttachToGoal.Response(target.Attachments.Any(a => a.Item == item)
            ? target
            : Replace(target with { Attachments = [.. target.Attachments, new GoalAttachmentDto(item, Today)] }))));
    }

    public Task<Result<DetachFromGoal.Response>> Handle(DetachFromGoal.Command command, CancellationToken cancellationToken = default)
    {
        if (Lookup(command.GoalId) is not Ok<GoalDto>(var goal)) return Task.FromResult(Result.Failure<DetachFromGoal.Response>(GoalsErrors.GoalNotFound(command.GoalId)));
        if (!goal.Attachments.Any(a => a.Item == command.Item))
        {
            return Task.FromResult(Result.Failure<DetachFromGoal.Response>(
                Error.Validation("work.goal.detach-of-nothing-changes-nothing", "The goal does not hold that item, so nothing changed.")));
        }

        return Task.FromResult(Result.Success(new DetachFromGoal.Response(Replace(goal with
        {
            Attachments = [.. goal.Attachments.Where(a => a.Item != command.Item)]
        }))));
    }

    private Result<GoalDto> Lookup(Guid goalId) =>
        _goals.FirstOrDefault(goal => goal.Id == goalId) is { } goal ? goal : GoalsErrors.GoalNotFound(goalId);

    private GoalDto Replace(GoalDto goal)
    {
        _goals[_goals.FindIndex(stored => stored.Id == goal.Id)] = goal;
        return goal;
    }

    private static Error? Refusal(string title, string? outcome) =>
        string.IsNullOrWhiteSpace(title) ? GoalsErrors.GoalWithoutTitle()
        : outcome?.Contains('\n', StringComparison.Ordinal) == true ? GoalsErrors.OutcomeNotOneLine()
        : null;

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private sealed class FixedSummaries(FakeGoals goals)
        : GoalSummaries(new GoalTasks(() => null, () => null), new UnreadPullRequests())
    {
        public override Task<IReadOnlyList<ListGoals.Summary>> CountAsync(IReadOnlyList<GoalDto> all, DayWindow? window, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ListGoals.Summary>>(
                [.. all.Select(goal => new ListGoals.Summary(goal, goals.ProgressOf.GetValueOrDefault(goal.Id, new GoalProgressDto(0, goal.Attachments.Count, 0, 0, goal.Attachments.Count, 0))))]);
    }
}

/// <summary>
/// Work's iteration reading, answering <see cref="Answer"/> over two fourteen-day windows
/// either side of the day it reads for, in the length it reads with: the person's
/// <see cref="Setting"/> as of <see cref="HostToday"/> when no day or length is named, else the
/// length the caller gives. <see cref="Fails"/> makes every read throw.
/// </summary>
internal sealed class FakeStandUp()
    : StandUpReader(new GoalTasks(() => null, () => null), new UnreadPullRequests(), new InMemoryIterationSettings(), new StandUpPace(() => null), TimeProvider.System)
{
    public IterationLength Setting { get; init; } = IterationLength.Week;

    public DateOnly HostToday { get; init; } = FakeGoals.Today;

    public StandUpDto Answer { get; init; } = new(
        new IterationWindowDto(IterationLength.Week, FakeGoals.Today, FakeGoals.Today),
        new IterationWindowDto(IterationLength.Week, FakeGoals.Today, FakeGoals.Today),
        [], [], [], PlannedEffort: 0, Capacity: null, [], ResolvedInLast: 0);

    public bool Fails { get; init; }

    public int Reads { get; private set; }

    public override Task<StandUpDto> ReadAsync(
        IReadOnlyList<GoalDto> goals,
        IReadOnlyList<ImpedimentDto> impediments,
        DateOnly? today = null,
        IterationLength? length = null,
        CancellationToken cancellationToken = default)
    {
        Reads++;

        if (Fails) throw new InvalidOperationException("The goals could not be read.");

        var day = today ?? HostToday;
        var by = length ?? Setting;
        return Task.FromResult(Answer with
        {
            Last = new IterationWindowDto(by, day.AddDays(-14), day.AddDays(-1)),
            Next = new IterationWindowDto(by, day, day.AddDays(13)),
        });
    }
}
