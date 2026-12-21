using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel;
using Backlog.Tests;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// The published goal use cases as a host composes it through
/// <c>AddGoalsModule()</c>: each feature end to end over an
/// in-memory repository — setting, editing and deleting a goal
/// (<c>.devbook/domain/work/features.goals.md#setting-a-goal</c>), attaching and detaching
/// work (<c>#attaching-work-to-a-goal</c>), and the list with its counts.
/// </summary>
public sealed class GoalsTests : IDisposable
{
    private readonly InMemoryGoalRepository _repository = new();
    private readonly FakeTaskSource _tasks = new();
    private readonly FakePullRequests _pulls = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero));
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public GoalsTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IGoalRepository>(_repository);
        services.AddSingleton<IGoalReads>(sp => new AggregateGoalReads(sp.GetRequiredService<IGoalRepository>()));
        services.AddSingleton<GoalTasks>(_tasks);
        services.AddSingleton<IGoalPullRequestReader>(_pulls);
        services.AddGoalsModule();

        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        _scope = _provider.CreateScope();
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private GoalCalls Goals => new(_scope.ServiceProvider);

    private static GoalFields Paid => new("Customers get paid faster", "Invoices settle in a day", MakeGoal.Due);

    private async Task<GoalDto> CreateAsync(string title = "Customers get paid faster") =>
        Assert.IsType<Ok<GoalDto>>((await Goals.CreateAsync(Paid with { Title = title }, Cancellation)).Value).Value;

    // --- Setting a goal ----------------------------------------------------------

    [Fact]
    public async Task A_new_goal_holds_its_title_outcome_and_due_date_and_nothing_else()
    {
        var goal = await CreateAsync();

        Assert.Equal("Customers get paid faster", goal.Title);
        Assert.Equal("Invoices settle in a day", goal.Outcome);
        Assert.Equal(MakeGoal.Due, goal.DueDate);
        Assert.Empty(goal.Attachments);
        Assert.Equal(1, _repository.Saves);
    }

    /// <summary>Scenario "No due date": saved without one.</summary>
    [Fact]
    public async Task A_goal_without_a_due_date_is_saved_without_one()
    {
        var created = await Goals.CreateAsync(Paid with { DueDate = null }, Cancellation);

        var goal = Assert.IsType<Ok<GoalDto>>(created.Value).Value;
        Assert.Null(goal.DueDate);
        Assert.Null(Assert.IsType<Ok<GoalDto>>((await Goals.GetAsync(goal.Id, Cancellation)).Value).Value.DueDate);
        Assert.Equal(1, _repository.Saves);
    }

    [Fact]
    public async Task A_goal_without_a_title_is_not_saved()
    {
        Assert.Equal("work.goal.has-a-title", Assert.IsType<Failure>((await Goals.CreateAsync(Paid with { Title = " " }, Cancellation)).Value).Error.Code);
        Assert.Equal(0, _repository.Saves);
    }

    [Fact]
    public async Task An_edit_without_a_due_date_clears_it()
    {
        var goal = await CreateAsync();

        var edited = await Goals.EditAsync(goal.Id, Paid with { DueDate = null }, Cancellation);

        Assert.IsType<Ok<GoalDto>>(edited.Value);
        Assert.Null(Assert.IsType<Ok<GoalDto>>((await Goals.GetAsync(goal.Id, Cancellation)).Value).Value.DueDate);
    }

    [Fact]
    public async Task Editing_replaces_the_three_fields_and_keeps_what_the_goal_holds()
    {
        var goal = await CreateAsync();
        var task = Guid.NewGuid();
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(task), cancellationToken: Cancellation);

        var edited = await Goals.EditAsync(goal.Id, new GoalFields("Paid in a day", null, MakeGoal.Due.AddDays(7)), Cancellation);

        var saved = Assert.IsType<Ok<GoalDto>>(edited.Value).Value;
        Assert.Equal("Paid in a day", saved.Title);
        Assert.Null(saved.Outcome);
        Assert.Equal(MakeGoal.Due.AddDays(7), saved.DueDate);
        Assert.Equal(task, Assert.Single(saved.Attachments).Item.TaskId);
    }

    [Fact]
    public async Task A_refused_edit_changes_nothing()
    {
        var goal = await CreateAsync();
        var saves = _repository.Saves;

        var edited = await Goals.EditAsync(goal.Id, new GoalFields("Renamed", "two\nlines", MakeGoal.Due), Cancellation);

        Assert.Equal("work.goal.outcome-is-one-line", Assert.IsType<Failure>(edited.Value).Error.Code);
        Assert.Equal(saves, _repository.Saves);
        Assert.Equal("Customers get paid faster", Assert.IsType<Ok<GoalDto>>((await Goals.GetAsync(goal.Id, Cancellation)).Value).Value.Title);
    }

    [Fact]
    public async Task Editing_or_attaching_to_a_goal_that_is_not_there_is_not_found()
    {
        Assert.Equal("work.goal_not_found", Assert.IsType<Failure>((await Goals.EditAsync(Guid.NewGuid(), Paid, Cancellation)).Value).Error.Code);
        Assert.Equal("work.goal_not_found", Assert.IsType<Failure>((await Goals.AttachAsync(Guid.NewGuid(), GoalItemDto.ForPlan("x"), cancellationToken: Cancellation)).Value).Error.Code);
        Assert.Equal("work.goal_not_found", Assert.IsType<Failure>((await Goals.DeleteAsync(Guid.NewGuid(), Cancellation)).Value).Error.Code);
    }

    /// <summary>Scenario "Deleting a goal with a plan attached": the goal is gone and what
    /// it held belongs to no goal, so an in-progress task shows under No goal; the work
    /// itself is untouched — the port writes no task.</summary>
    [Fact]
    public async Task Deleting_a_goal_with_a_plan_attached()
    {
        // Given the goal holds +bank-integration and the task "Credit notes", in progress
        var goal = await CreateAsync();
        _tasks.Tasks.AddRange(Enumerable.Range(0, 3).Select(i => Make.Task($"Entry {i}", i == 0 ? GoalsTaskStatus.Done : GoalsTaskStatus.Ready, plan: "bank-integration")));
        var credit = Make.Task("Credit notes", GoalsTaskStatus.InProgress, tags: ["invoicing"], pullRequests: [new PullRequestRefDto("JSdotNet/Backlog", "1338")]);
        _tasks.Tasks.Add(credit);
        List<GoalsTaskDto> before = [.. _tasks.Tasks];
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPlan("+bank-integration"), cancellationToken: Cancellation);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(credit.Id), cancellationToken: Cancellation);

        // When the person deletes the goal and confirms
        var deleted = await Goals.DeleteAsync(goal.Id, Cancellation);

        // Then the goal is gone, every task of +bank-integration and "Credit notes" are
        // unchanged, and "Credit notes", in progress, belongs to no goal — No goal lists it
        Assert.IsType<Ok>(deleted.Value);
        Assert.Equal("work.goal_not_found", Assert.IsType<Failure>((await Goals.GetAsync(goal.Id, Cancellation)).Value).Error.Code);
        Assert.Empty(Assert.IsType<Ok<IReadOnlyList<ListGoals.Summary>>>((await Goals.ListAsync(cancellationToken: Cancellation)).Value).Value);
        Assert.Equal(before, _tasks.Tasks);
        Assert.Equal(GoalsTaskStatus.InProgress, _tasks.Tasks.Single(task => task.Id == credit.Id).Status);
        Assert.Null(Assert.IsType<Ok<GoalDto?>>((await Goals.FindGoalOfAsync(GoalItemDto.ForTask(credit.Id), Cancellation)).Value).Value);
        Assert.Null(Assert.IsType<Ok<GoalDto?>>((await Goals.FindGoalOfAsync(GoalItemDto.ForPlan("bank-integration"), Cancellation)).Value).Value);
    }

    // --- Attaching work to a goal ------------------------------------------------

    [Fact]
    public async Task A_plan_a_task_and_a_pull_request_attach_on_the_day_they_are_attached()
    {
        var goal = await CreateAsync();
        var task = Guid.NewGuid();

        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPlan("+bank-integration"), cancellationToken: Cancellation);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(task), cancellationToken: Cancellation);
        var attached = await Goals.AttachAsync(goal.Id, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352), cancellationToken: Cancellation);

        Assert.Equal(
            [GoalItemDto.ForPlan("bank-integration"), GoalItemDto.ForTask(task), GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352)],
            Assert.IsType<Ok<GoalDto>>(attached.Value).Value.Attachments.Select(a => a.Item));
        Assert.All(Assert.IsType<Ok<GoalDto>>(attached.Value).Value.Attachments, a => Assert.Equal(MakeGoal.Today, a.AttachedOn));
    }

    [Fact]
    public async Task An_item_that_does_not_name_itself_is_refused()
    {
        var goal = await CreateAsync();

        Assert.Equal("work.goal.pull-request-names-its-repository",
            Assert.IsType<Failure>((await Goals.AttachAsync(goal.Id, new GoalItemDto(GoalAttachmentKind.PullRequest, Number: 4), cancellationToken: Cancellation)).Value).Error.Code);
        Assert.Equal("work.plan_tag_required",
            Assert.IsType<Failure>((await Goals.AttachAsync(goal.Id, new GoalItemDto(GoalAttachmentKind.Plan), cancellationToken: Cancellation)).Value).Error.Code);
    }

    /// <summary>Scenario "A task another goal holds": refused with "Already in …", and the
    /// task stays in that goal.</summary>
    [Fact]
    public async Task Attaching_what_another_goal_holds_is_refused_naming_it()
    {
        var search = await CreateAsync("Devbook search ships");
        var paid = await CreateAsync();
        var highlight = GoalItemDto.ForTask(Guid.NewGuid());
        await Goals.AttachAsync(search.Id, highlight, cancellationToken: Cancellation);

        var refused = await Goals.AttachAsync(paid.Id, highlight, cancellationToken: Cancellation);

        Assert.Equal("Already in Devbook search ships", Assert.IsType<Failure>(refused.Value).Error.Message);
        Assert.Equal(search.Id, Assert.IsType<Ok<GoalDto?>>((await Goals.FindGoalOfAsync(highlight, Cancellation)).Value).Value!.Id);
    }

    [Fact]
    public async Task Moving_an_item_saves_both_goals_and_leaves_it_in_one()
    {
        var search = await CreateAsync("Devbook search ships");
        var paid = await CreateAsync();
        var highlight = GoalItemDto.ForTask(Guid.NewGuid());
        await Goals.AttachAsync(search.Id, highlight, cancellationToken: Cancellation);

        var moved = await Goals.AttachAsync(paid.Id, highlight, moveFromOtherGoal: true, Cancellation);

        Assert.IsType<Ok<GoalDto>>(moved.Value);
        Assert.Empty(Assert.IsType<Ok<GoalDto>>((await Goals.GetAsync(search.Id, Cancellation)).Value).Value.Attachments);
        Assert.Equal(paid.Id, Assert.IsType<Ok<GoalDto?>>((await Goals.FindGoalOfAsync(highlight, Cancellation)).Value).Value!.Id);
    }

    [Fact]
    public async Task Detaching_changes_nothing_on_the_item_and_frees_it()
    {
        var goal = await CreateAsync();
        var item = GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352);
        await Goals.AttachAsync(goal.Id, item, cancellationToken: Cancellation);

        var detached = await Goals.DetachAsync(goal.Id, item, Cancellation);

        Assert.Empty(Assert.IsType<Ok<GoalDto>>(detached.Value).Value.Attachments);
        Assert.Null(Assert.IsType<Ok<GoalDto?>>((await Goals.FindGoalOfAsync(item, Cancellation)).Value).Value);
    }

    /// <summary>The rule <c>work.goal.detach-of-nothing-changes-nothing</c> reaches the caller:
    /// detaching what the goal does not hold answers the rule, not the success a real detach
    /// answers, and writes nothing.</summary>
    [Fact]
    public async Task Detaching_an_item_the_goal_does_not_hold_answers_that_nothing_changed_and_writes_nothing()
    {
        var goal = await CreateAsync();
        var item = GoalItemDto.ForPlan("bank-integration");
        await Goals.AttachAsync(goal.Id, item, cancellationToken: Cancellation);
        var saves = _repository.Saves;

        var nothing = await Goals.DetachAsync(goal.Id, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352), Cancellation);

        Assert.Equal("work.goal.detach-of-nothing-changes-nothing", Assert.IsType<Failure>(nothing.Value).Error.Code);
        Assert.Equal(saves, _repository.Saves);

        var detached = await Goals.DetachAsync(goal.Id, item, Cancellation);

        Assert.Empty(Assert.IsType<Ok<GoalDto>>(detached.Value).Value.Attachments);
        Assert.Equal(saves + 1, _repository.Saves);
    }

    /// <summary>Scenario "Detaching a task": the task keeps its status, tags and linked
    /// pull requests — the port writes no task.</summary>
    [Fact]
    public async Task Detaching_a_task()
    {
        // Given the goal holds the task "Credit notes", which is in progress
        var goal = await CreateAsync();
        var credit = Make.Task("Credit notes", GoalsTaskStatus.InProgress, tags: ["invoicing"], pullRequests: [new PullRequestRefDto("JSdotNet/Backlog", "1338")]);
        _tasks.Tasks.Add(credit);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(credit.Id), cancellationToken: Cancellation);

        // When the person detaches it
        var detached = await Goals.DetachAsync(goal.Id, GoalItemDto.ForTask(credit.Id), Cancellation);

        // Then "Credit notes" is still in progress with the same tags and linked pull requests
        Assert.IsType<Ok<GoalDto>>(detached.Value);
        var after = Assert.Single(_tasks.Tasks);
        Assert.Equal(GoalsTaskStatus.InProgress, after.Status);
        Assert.Equal(credit.Tags, after.Tags);
        Assert.Equal(credit.PullRequests, after.PullRequests);
    }

    // --- Counting what a goal holds ---------------------------------------------

    private async Task<GoalProgressDto> ProgressAsync(Guid goalId) =>
        Assert.Single(
            Assert.IsType<Ok<IReadOnlyList<ListGoals.Summary>>>((await Goals.ListAsync(cancellationToken: Cancellation)).Value).Value,
            summary => summary.Goal.Id == goalId).Progress;

    private void Plan(string tag, int entries, int done, string repository = "backlog") =>
        _tasks.Tasks.AddRange(Enumerable.Range(0, entries).Select(i => Make.Task(
            $"Entry {i}",
            i < done ? GoalsTaskStatus.Done : GoalsTaskStatus.Ready,
            plan: tag,
            repository: repository,
            completedOn: i < done ? MakeGoal.Today : null)));

    /// <summary>Scenario "A plan of nine entries".</summary>
    [Fact]
    public async Task A_plan_of_nine_entries()
    {
        // Given the goal holds only +bank-integration, which has 9 entries, 5 of them done
        var goal = await CreateAsync();
        Plan("bank-integration", 9, 5);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPlan("+bank-integration"), cancellationToken: Cancellation);

        // When the goal is read
        var progress = await ProgressAsync(goal.Id);

        // Then its progress is 5/9
        Assert.Equal((5, 9), (progress.Done, progress.Total));
    }

    /// <summary>Scenario "An entry filed later".</summary>
    [Fact]
    public async Task An_entry_filed_later()
    {
        // Given the goal holds +bank-integration at 5/9
        var goal = await CreateAsync();
        Plan("bank-integration", 9, 5);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPlan("+bank-integration"), cancellationToken: Cancellation);
        var before = await ProgressAsync(goal.Id);
        Assert.Equal((5, 9), (before.Done, before.Total));

        // When a new task is filed under +bank-integration
        _tasks.Tasks.Add(Make.Task("Statement parser", plan: "bank-integration"));

        // Then the goal's progress reads 5/10
        var progress = await ProgressAsync(goal.Id);
        Assert.Equal((5, 10), (progress.Done, progress.Total));
    }

    /// <summary>Scenario "A task with two pull requests".</summary>
    [Fact]
    public async Task A_task_with_two_pull_requests()
    {
        // Given the goal holds only the task "Invoice PDF export", which links #1338 and #1340
        var goal = await CreateAsync();
        var invoice = Make.Task("Invoice PDF export", GoalsTaskStatus.InProgress, pullRequests: [new PullRequestRefDto("JSdotNet/Backlog", "1338"), new PullRequestRefDto("JSdotNet/Backlog", "1340")]);
        _tasks.Tasks.Add(invoice);
        _pulls.Known.Add(new GoalPullRequestDto("JSdotNet/Backlog", "1338", LinkedPullRequestState.Merged, MakeGoal.Today, Checks: null, Approvals: null));
        _pulls.Known.Add(new GoalPullRequestDto("JSdotNet/Backlog", "1340", LinkedPullRequestState.Open, null, Checks: null, Approvals: null));
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(invoice.Id), cancellationToken: Cancellation);

        // When the goal is read
        var progress = await ProgressAsync(goal.Id);

        // Then its total is 1
        Assert.Equal(1, progress.Total);
    }

    /// <summary>Scenario "A pull request attached beside its task".</summary>
    [Fact]
    public async Task A_pull_request_attached_beside_its_task()
    {
        // Given the goal holds the task "Invoice PDF export", which links #1338, and holds #1338 as well
        var goal = await CreateAsync();
        var invoice = Make.Task("Invoice PDF export", GoalsTaskStatus.InProgress, pullRequests: [new PullRequestRefDto("JSdotNet/Backlog", "1338")]);
        _tasks.Tasks.Add(invoice);
        _pulls.Known.Add(new GoalPullRequestDto("JSdotNet/Backlog", "1338", LinkedPullRequestState.Open, null, Checks: null, Approvals: null));
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(invoice.Id), cancellationToken: Cancellation);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1338), cancellationToken: Cancellation);

        // When the goal is read
        var progress = await ProgressAsync(goal.Id);

        // Then its total is 1
        Assert.Equal(1, progress.Total);
    }

    /// <summary>Scenario "A merged pull request".</summary>
    [Fact]
    public async Task A_merged_pull_request()
    {
        // Given the goal holds only #1352, which is merged
        var goal = await CreateAsync();
        _pulls.Known.Add(new GoalPullRequestDto("JSdotNet/Backlog", "1352", LinkedPullRequestState.Merged, MakeGoal.Today, Checks: null, Approvals: null));
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352), cancellationToken: Cancellation);

        // When the goal is read
        var progress = await ProgressAsync(goal.Id);

        // Then its progress is 1/1
        Assert.Equal((1, 1), (progress.Done, progress.Total));
    }

    /// <summary>Scenario "Attached twice over".</summary>
    [Fact]
    public async Task Attached_twice_over()
    {
        // Given the goal holds +bank-integration, 9 entries, and also its entry "Customer search by IBAN" as a task
        var goal = await CreateAsync();
        Plan("bank-integration", 8, 3);
        var iban = Make.Task("Customer search by IBAN", GoalsTaskStatus.InProgress, plan: "bank-integration");
        _tasks.Tasks.Add(iban);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPlan("+bank-integration"), cancellationToken: Cancellation);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(iban.Id), cancellationToken: Cancellation);

        // When the goal is read
        var progress = await ProgressAsync(goal.Id);

        // Then its total is 9
        Assert.Equal(9, progress.Total);
    }

    // --- The list with its counts ------------------------------------------------

    [Fact]
    public async Task The_list_counts_each_goal_from_its_work_in_the_order_they_were_set()
    {
        var paid = await CreateAsync();
        var search = await CreateAsync("Devbook search ships");
        _tasks.Tasks.AddRange(Enumerable.Range(0, 9).Select(i => Make.Task(
            $"Entry {i}",
            i < 5 ? GoalsTaskStatus.Done : GoalsTaskStatus.Ready,
            plan: "bank-integration",
            repository: i % 2 == 0 ? "backlog" : "docs",
            completedOn: i < 5 ? new DateOnly(2026, 10, 13) : null)));
        var mapping = _tasks.Tasks[8];
        _pulls.Known.Add(new GoalPullRequestDto("JSdotNet/Backlog", "1352", LinkedPullRequestState.Merged, new DateOnly(2026, 10, 14), Checks: null, Approvals: null));

        await Goals.AttachAsync(paid.Id, GoalItemDto.ForPlan("+bank-integration"), cancellationToken: Cancellation);
        await Goals.AttachAsync(search.Id, GoalItemDto.ForTask(mapping.Id), cancellationToken: Cancellation);
        await Goals.AttachAsync(search.Id, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1352), cancellationToken: Cancellation);

        var listed = Assert.IsType<Ok<IReadOnlyList<ListGoals.Summary>>>((await Goals.ListAsync(new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16), Cancellation)).Value).Value;

        Assert.Equal([paid.Id, search.Id], listed.Select(summary => summary.Goal.Id));
        Assert.Equal(new GoalProgressDto(Done: 5, Total: 8, Doing: 0, Blocked: 0, ToDo: 3, DoneInWindow: 5), listed[0].Progress);
        Assert.Equal(new GoalProgressDto(Done: 1, Total: 2, Doing: 0, Blocked: 0, ToDo: 1, DoneInWindow: 1), listed[1].Progress);
        Assert.True(_tasks.LastQuery!.AnyRepository);
    }

    [Fact]
    public async Task Without_a_window_nothing_is_counted_as_done_in_it()
    {
        var goal = await CreateAsync();
        var task = Make.Task("Done", GoalsTaskStatus.Done, completedOn: MakeGoal.Today);
        _tasks.Tasks.Add(task);
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForTask(task.Id), cancellationToken: Cancellation);

        var progress = Assert.Single(Assert.IsType<Ok<IReadOnlyList<ListGoals.Summary>>>((await Goals.ListAsync(cancellationToken: Cancellation)).Value).Value).Progress;

        Assert.Equal((1, 1, 0), (progress.Done, progress.Total, progress.DoneInWindow));
    }

    // --- The person's order -----------------------------------------------------

    /// <summary>Three goals set a minute apart, in that order.</summary>
    private async Task<List<GoalDto>> SetThreeAsync()
    {
        List<GoalDto> set = [];
        foreach (var title in new[] { "First", "Second", "Third" })
        {
            set.Add(await CreateAsync(title));
            _time.Advance(TimeSpan.FromMinutes(1));
        }

        return set;
    }

    private async Task<List<string>> TitlesAsync() =>
        [.. Assert.IsType<Ok<IReadOnlyList<ListGoals.Summary>>>((await Goals.ListAsync(cancellationToken: Cancellation)).Value).Value.Select(summary => summary.Goal.Title)];

    [Fact]
    public async Task Goals_nobody_moved_are_listed_in_the_order_they_were_set_and_a_new_one_lands_last()
    {
        var set = await SetThreeAsync();
        Assert.IsType<Ok>((await Goals.MoveAsync(set[2].Id, 0, Cancellation)).Value);

        await CreateAsync("Fourth");

        Assert.Equal(["Third", "First", "Second", "Fourth"], await TitlesAsync());
    }

    /// <summary>A goal moved to the bottom is ranked past the newest goal's key, ahead of the
    /// clock; a goal set straight after still lands below it, and its create is the one
    /// write.</summary>
    [Fact]
    public async Task A_goal_set_after_one_was_moved_to_the_bottom_still_lands_last()
    {
        var set = await SetThreeAsync();
        await Goals.MoveAsync(set[0].Id, 2, Cancellation);
        var saves = _repository.Saves;

        await CreateAsync("Fourth");
        _time.Advance(TimeSpan.FromMinutes(1));
        await CreateAsync("Fifth");

        Assert.Equal(["Second", "Third", "First", "Fourth", "Fifth"], await TitlesAsync());
        Assert.Equal(saves + 2, _repository.Saves);
    }

    [Fact]
    public async Task A_move_puts_the_goal_at_its_place_writes_that_goal_once_and_is_announced_once()
    {
        var set = await SetThreeAsync();
        var saves = _repository.Saves;
        var heard = 0;
        Goals.Changed += () => heard++;

        var moved = await Goals.MoveAsync(set[0].Id, 2, Cancellation);

        Assert.IsType<Ok>(moved.Value);
        Assert.Equal(["Second", "Third", "First"], await TitlesAsync());
        Assert.Equal(saves + 1, _repository.Saves);
        Assert.Equal(1, heard);
    }

    [Fact]
    public async Task A_move_changes_nothing_the_goal_holds()
    {
        var set = await SetThreeAsync();
        await Goals.AttachAsync(set[1].Id, GoalItemDto.ForPlan("bank"), cancellationToken: Cancellation);

        await Goals.MoveAsync(set[1].Id, 0, Cancellation);

        var goal = Assert.IsType<Ok<GoalDto>>((await Goals.GetAsync(set[1].Id, Cancellation)).Value).Value;
        Assert.Equal(set[1] with { Attachments = goal.Attachments }, goal);
        Assert.Equal(GoalItemDto.ForPlan("bank"), Assert.Single(goal.Attachments).Item);
    }

    [Fact]
    public async Task A_goal_moved_to_the_place_it_holds_writes_nothing_and_says_nothing()
    {
        var set = await SetThreeAsync();
        var saves = _repository.Saves;
        var heard = 0;
        Goals.Changed += () => heard++;

        Assert.IsType<Ok>((await Goals.MoveAsync(set[1].Id, 1, Cancellation)).Value);

        Assert.Equal(saves, _repository.Saves);
        Assert.Equal(0, heard);
    }

    [Fact]
    public async Task Moving_a_goal_that_is_not_there_is_refused()
    {
        await SetThreeAsync();

        var moved = await Goals.MoveAsync(Guid.NewGuid(), 0, Cancellation);

        Assert.Equal("work.goal_not_found", Assert.IsType<Failure>(moved.Value).Error.Code);
    }

    // --- The notice --------------------------------------------------------------

    [Fact]
    public async Task Every_stored_change_is_announced_and_a_refused_one_is_not()
    {
        var heard = 0;
        Goals.Changed += () => heard++;

        var goal = await CreateAsync();
        await Goals.AttachAsync(goal.Id, GoalItemDto.ForPlan("x"), cancellationToken: Cancellation);
        await Goals.CreateAsync(Paid with { Title = " " }, Cancellation);
        await Goals.DeleteAsync(goal.Id, Cancellation);

        Assert.Equal(3, heard);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
