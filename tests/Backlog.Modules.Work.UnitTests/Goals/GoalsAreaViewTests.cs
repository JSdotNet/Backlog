using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Extensions;
using Backlog.Modules.Work.Goals.Services;
using Backlog.Modules.Work.UI.Goals;
using Backlog.UI.Components.Goals;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// The Goals view (<c>.devbook/domain/work/requirements.goals.md</c>) as the person reads
/// it: <see cref="GoalsHost"/> drawn over the Goals module as a host composes it through
/// <c>AddGoalsModule()</c>, with the goals and impediments in memory and Tasks, GitHub and
/// the pace faked at the module's ports. Today is Monday 19 October 2026 unless a test
/// says otherwise.
/// </summary>
public sealed class GoalsAreaViewTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly InMemoryGoalRepository _goals = new();
    private readonly InMemoryImpedimentRepository _impediments = new();
    private readonly FakeTaskSource _tasks = new();
    private readonly FakePullRequests _pulls = new();
    private readonly ScriptedPace _pace = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 19, 9, 0, 0, TimeSpan.Zero));

    public GoalsAreaViewTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.Utc);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(_time);
        _context.Services.AddSingleton<IGoalRepository>(_goals);
        _context.Services.AddSingleton<IGoalReads>(sp => new AggregateGoalReads(sp.GetRequiredService<IGoalRepository>()));
        _context.Services.AddSingleton<IImpedimentRepository>(_impediments);
        _context.Services.AddSingleton<IImpedimentReads>(sp => new AggregateImpedimentReads(sp.GetRequiredService<IImpedimentRepository>()));
        _context.Services.AddSingleton<GoalTasks>(_tasks);
        _context.Services.AddSingleton<IGoalPullRequestReader>(_pulls);
        _context.Services.AddSingleton<StandUpPace>(_pace);
        _context.Services.AddGoalsModule();
    }

    public void Dispose() => _context.Dispose();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static DateOnly Oct(int day) => new(2026, 10, day);

    private IIterationSettings Settings => _context.Services.GetRequiredService<IIterationSettings>();

    private IRenderedComponent<GoalsHost> Render()
    {
        var view = _context.Render<GoalsHost>();
        view.WaitForAssertion(() => view.Find("[data-testid='goals-board']"));
        return view;
    }

    private async Task<Goal> GoalAsync(string title, params GoalAttachment[] holds)
    {
        var goal = MakeGoal.Named(title, holds);
        await _goals.SaveAsync(goal, goal.Version, Cancellation);
        return goal;
    }

    private GoalsTaskDto Add(GoalsTaskDto task)
    {
        _tasks.Tasks.Add(task);
        return task;
    }

    private static string Window(IRenderedComponent<GoalsHost> view) =>
        view.Find("[data-testid='goals-board-window']").TextContent.Trim();

    // --- The Goals view ------------------------------------------------------------

    /// <summary>Requirements scenario "Nothing done for a month".</summary>
    [Fact]
    public async Task Nothing_done_for_a_month()
    {
        // Given the goal "Phone capture in daily use" had no item done in the four weeks up
        // to 16 October and has 7 open items
        var open = Enumerable.Range(0, 7).Select(i => Add(Make.Task($"Capture step {i}"))).ToList();
        var phone = await GoalAsync("Phone capture in daily use", [.. open.Select(task => MakeGoal.Task(task.Id))]);

        // When the Goals view is read
        var view = Render();

        // Then the goal reads "At risk" and shows no landing date
        view.WaitForAssertion(() =>
        {
            Assert.Equal("At risk", view.Find($"[data-testid='goals-board-goal-{phone.Id}-forecast']").TextContent.Trim());
            Assert.DoesNotContain("lands", view.Find($"[data-testid='goals-board-goal-{phone.Id}-meta']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>Requirements scenario "Opening the view".</summary>
    [Fact]
    public async Task Opening_the_view()
    {
        // Given the goals "Customers get paid faster" and "Devbook search ships" are set, in that order
        var paid = await GoalAsync("Customers get paid faster", MakeGoal.Plan("+bank-integration"));
        var search = await GoalAsync("Devbook search ships");

        // When the Goals view opens
        var view = Render();

        // Then "Customers get paid faster" is open with +bank-integration under Plan, and
        // "Devbook search ships" is folded
        view.WaitForAssertion(() =>
        {
            Assert.Equal("true", view.Find($"[data-testid='goals-board-goal-{paid.Id}']").GetAttribute("data-expanded"));
            Assert.Contains("bank-integration", view.Find($"[data-testid='goals-board-goal-{paid.Id}-plans'] .goal-card__plan-title").TextContent, StringComparison.Ordinal);
            Assert.Equal("false", view.Find($"[data-testid='goals-board-goal-{search.Id}']").GetAttribute("data-expanded"));
        });
    }

    /// <summary>Requirements scenario "Opening another goal".</summary>
    [Fact]
    public async Task Opening_another_goal()
    {
        // Given "Customers get paid faster" is open
        var paid = await GoalAsync("Customers get paid faster", MakeGoal.Plan("+bank-integration"));
        var search = await GoalAsync("Devbook search ships");
        var view = Render();
        view.WaitForAssertion(() => Assert.Equal("true", view.Find($"[data-testid='goals-board-goal-{paid.Id}']").GetAttribute("data-expanded")));

        // When the person opens "Devbook search ships"
        view.Find($"[data-testid='goals-board-goal-{search.Id}-toggle']").Click();

        // Then "Devbook search ships" is open and "Customers get paid faster" is folded
        view.WaitForAssertion(() =>
        {
            Assert.Equal("true", view.Find($"[data-testid='goals-board-goal-{search.Id}']").GetAttribute("data-expanded"));
            Assert.Equal("false", view.Find($"[data-testid='goals-board-goal-{paid.Id}']").GetAttribute("data-expanded"));
        });
    }

    /// <summary>Requirements scenario "A goal at five of nine". The label says the amounts
    /// in figures, which a screen reader speaks as words.</summary>
    [Fact]
    public async Task A_goal_at_five_of_nine()
    {
        // Given the goal has 5 items done, 2 in progress, 1 blocked and 1 not started
        List<GoalsTaskDto> items =
        [
            .. Enumerable.Range(0, 5).Select(i => Add(Make.Task($"Done {i}", GoalsTaskStatus.Done, completedOn: Oct(14)))),
            .. Enumerable.Range(0, 2).Select(i => Add(Make.Task($"Doing {i}", GoalsTaskStatus.InProgress))),
            Add(Make.Task("Statement parser", blocked: true)),
            Add(Make.Task("Recurring invoices")),
        ];
        var paid = await GoalAsync("Customers get paid faster", [.. items.Select(task => MakeGoal.Task(task.Id))]);

        // When a screen reader reads its bar
        var view = Render();
        var bar = () => view.Find($"[data-testid='goals-board-goal-{paid.Id}-bar']");

        // Then it hears five done, two in progress, one blocked and one not started
        view.WaitForAssertion(() =>
        {
            Assert.Equal("img", bar().GetAttribute("role"));
            Assert.Equal("5 done, 2 in progress, 1 blocked, 1 not started", bar().GetAttribute("aria-label"));
        });
    }

    /// <summary>Requirements scenario "A goal whose work is in another repository". The
    /// view reads the header's repository scope from the shell's candidates
    /// (<see cref="GoalsCandidates"/>); a goal is listed whatever that scope holds.</summary>
    [Fact]
    public async Task A_goal_whose_work_is_in_another_repository()
    {
        // Given "Customers get paid faster" holds only work filed in acme/invoicing
        var invoicing = Enumerable.Range(0, 3)
            .Select(i => Add(Make.Task($"Invoice step {i}", plan: "invoicing", repository: "acme/invoicing")))
            .ToList();
        var paid = await GoalAsync("Customers get paid faster", MakeGoal.Plan("+invoicing"));
        var scopedOnBacklog = new GoalsCandidates(
            [.. invoicing.Select(task => new GoalsTaskCandidate(task.Id, task.Title, GoalTaskStatus.ToDo, ["invoicing"], [], InScope: false))],
            ["invoicing"],
            [])
        {
            Repositories = ["backlog"],
        };

        // When the Goals view is read with the header's scope on backlog
        var view = _context.Render<GoalsHost>(parameters => parameters.Add(host => host.Candidates, () => scopedOnBacklog));
        view.WaitForAssertion(() => view.Find("[data-testid='goals-board']"));

        // Then "Customers get paid faster" is listed
        view.WaitForAssertion(() =>
            Assert.Equal("Customers get paid faster", view.Find($"[data-testid='goals-board-goal-{paid.Id}-toggle']").TextContent.Trim()));
    }

    // --- Choosing the iteration ----------------------------------------------------

    /// <summary>Requirements scenario "A Monday stand-up".</summary>
    [Fact]
    public async Task A_Monday_stand_up()
    {
        // Given today is Monday 19 October and the person works Monday to Friday
        await GoalAsync("Customers get paid faster");
        var view = Render();
        view.WaitForAssertion(() => Assert.Equal("12–16 Oct → 19–23 Oct", Window(view)));

        // When the person chooses Day
        view.Find("[data-testid='goals-board-iteration-day']").Click();

        // Then the last window is Friday 16 October and the next is Monday 19 October
        view.WaitForAssertion(() => Assert.Equal("16 Oct → 19 Oct", Window(view)));
    }

    /// <summary>Requirements scenario "Read on a Saturday".</summary>
    [Fact]
    public async Task Read_on_a_Saturday()
    {
        // Given today is Saturday 17 October, the view read by Day
        var saturday = new FakeTimeProvider(new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero));
        saturday.SetLocalTimeZone(TimeZoneInfo.Utc);
        _context.Services.AddSingleton<TimeProvider>(saturday);
        Settings.SetLength(IterationLength.Day, Oct(17));
        await GoalAsync("Customers get paid faster");
        var view = Render();
        view.WaitForAssertion(() => Assert.Equal("true", view.Find("[data-testid='goals-board-iteration-day']").GetAttribute("aria-checked")));

        // When the person chooses Week
        view.Find("[data-testid='goals-board-iteration-week']").Click();

        // Then the header reads "12–16 Oct → 19–23 Oct"
        view.WaitForAssertion(() => Assert.Equal("12–16 Oct → 19–23 Oct", Window(view)));
    }

    /// <summary>Requirements scenario "Read in October".</summary>
    [Fact]
    public async Task Read_in_October()
    {
        // Given today is Monday 19 October
        await GoalAsync("Customers get paid faster");
        var view = Render();
        view.WaitForAssertion(() => Assert.Equal("12–16 Oct → 19–23 Oct", Window(view)));

        // When the person chooses Month
        view.Find("[data-testid='goals-board-iteration-month']").Click();

        // Then the last window is September and the next is October
        view.WaitForAssertion(() => Assert.Equal("1–30 Sep → 1–31 Oct", Window(view)));
    }

    // --- The stand-up --------------------------------------------------------------

    private async Task PlanFourItemsAsync()
    {
        int[] efforts = [5, 8, 3, 5];
        var doing = efforts.Select((effort, i) => Add(Make.Task($"Doing {i}", GoalsTaskStatus.InProgress) with { Effort = effort })).ToList();
        await GoalAsync("Customers get paid faster", [.. doing.Select(task => MakeGoal.Task(task.Id))]);
    }

    private static string PointsTag => "[data-testid='goals-board-stand-up-points']";

    /// <summary>Requirements scenario "No pace yet".</summary>
    [Fact]
    public async Task No_pace_yet()
    {
        // Given the person has no pace and the planned items carry 5, 8, 3 and 5 points
        _pace.PointsPerWeek = null;
        await PlanFourItemsAsync();

        // When the stand-up is read
        var view = Render();

        // Then Planned is tagged "21 pts"
        view.WaitForAssertion(() => Assert.Equal("21 pts", view.Find(PointsTag).TextContent.Trim()));
    }

    /// <summary>Requirements scenario "A week at 18 points, in words".</summary>
    [Fact]
    public async Task A_week_at_18_points_in_words()
    {
        // Given Planned is tagged "21 / 18 pts", read by Week
        _pace.PointsPerWeek = 18m;
        await PlanFourItemsAsync();
        var view = Render();
        view.WaitForAssertion(() => Assert.Equal("21 / 18 pts", view.Find(PointsTag).TextContent.Trim()));

        // When the person points at the tag
        var title = view.Find(PointsTag).GetAttribute("title");

        // Then its title reads "21 points planned, you usually finish 18 a week"
        Assert.Equal("21 points planned, you usually finish 18 a week", title);
    }

    /// <summary>Requirements scenario "Checking again on Tuesday".</summary>
    [Fact]
    public async Task Checking_again_on_Tuesday()
    {
        // Given "Bank sample files missing" is Escalated to the account manager, with check
        // again on Tuesday 20 October, holding back work of "Customers get paid faster"
        var mapping = Add(Make.Task("Bank import mapping", GoalsTaskStatus.InProgress));
        await GoalAsync("Customers get paid faster", MakeGoal.Task(mapping.Id));
        var bank = MakeImpediment.Raised("Bank sample files missing", Oct(14));
        Assert.IsType<Ok>(bank.MoveTo(Moves.To(ImpedimentState.Reported, "Bank support"), Oct(14)).Value);
        Assert.IsType<Ok>(bank.MoveTo(Moves.To(ImpedimentState.Escalated, "Account manager"), Oct(15)).Value);
        bank.HoldBack(Assert.IsType<Ok<HeldBackItem>>(HeldBackItem.ForTask(mapping.Id).Value).Value);
        Assert.IsType<Ok>(bank.SetCheckAgain(Oct(20)).Value);
        await _impediments.SaveAsync(bank, Cancellation);

        // When the stand-up is read on Monday 19 October
        var view = Render();

        // Then its line reads "Account manager · check Tue · Customers get paid faster"
        view.WaitForAssertion(() => Assert.Equal(
            "Account manager · check Tue · Customers get paid faster",
            System.Text.RegularExpressions.Regex.Replace(
                view.Find($"[data-testid='goals-board-stand-up-impediment-{bank.Id}-meta']").TextContent, @"\s+", " ").Trim()));
    }

    /// <summary>Requirements scenario "Pasting into Teams": what Copy puts on the clipboard
    /// is what a Teams message pastes.</summary>
    [Fact]
    public async Task Pasting_into_Teams()
    {
        // Given the stand-up is read on the desktop
        var invoice = Add(Make.Task("Invoice PDF export", GoalsTaskStatus.Done, completedOn: Oct(14)));
        var iban = Add(Make.Task("Customer search by IBAN", GoalsTaskStatus.InProgress) with { Effort = 5 });
        await GoalAsync("Customers get paid faster", MakeGoal.Task(invoice.Id), MakeGoal.Task(iban.Id));
        await _impediments.SaveAsync(MakeImpediment.Raised("Credit note numbering unclear", Oct(15)), Cancellation);
        var copy = _context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true);
        copy.SetResult(true);
        var view = Render();
        view.WaitForAssertion(() => view.Find("[data-testid='goals-board-copy-button']"));

        // When the person chooses Copy for stand-up
        view.Find("[data-testid='goals-board-copy-button']").Click();

        // Then the message holds the four blocks as plain text, with their counts
        view.WaitForAssertion(() =>
        {
            var text = Assert.IsType<string>(Assert.Single(copy.Invocations).Arguments[0]);
            var headings = text.Split("\r\n\r\n").Select(block => block.Split("\r\n")[0]);
            Assert.Equal(["Goals 1", "Finished 1", "Planned 1 · 5 pts", "Impediments 1"], headings);
            Assert.DoesNotContain('<', text);
            Assert.DoesNotContain(_context.JSInterop.Invocations, call => call.Identifier == "backlogClipboard.copyRich");
        });
    }

    // --- Pull request status -------------------------------------------------------

    /// <summary>Requirements scenario "An open pull request on a goal".</summary>
    [Fact]
    public async Task An_open_pull_request_on_a_goal()
    {
        // Given #1341 is attached to the goal, and Repositories reads it with 14 of 14
        // checks passed and one of two approvals
        var paid = await GoalAsync("Customers get paid faster", MakeGoal.PullRequest("JSdotNet/Backlog", 1341));
        _pulls.Known.Add(new GoalPullRequestDto("JSdotNet/Backlog", "1341", LinkedPullRequestState.Open, null,
            new GoalPullRequestChecksDto(14, 0, 0, []), new GoalPullRequestApprovalsDto(1, 2), Title: "Payment status webhook"));

        // When the Goals view draws its row
        var view = Render();
        var row = $"[data-testid='goals-board-goal-{paid.Id}-pull-request-1341']";

        // Then it shows 14/14 and 1/2
        view.WaitForAssertion(() =>
        {
            Assert.Equal("14/14", view.Find($"{row} [data-mark='checks'] .pull-request-status__count").TextContent.Trim());
            Assert.Equal("1/2", view.Find($"{row} [data-mark='approvals'] .pull-request-status__count").TextContent.Trim());
        });
    }

    /// <summary>Requirements scenario "A merged pull request on a goal".</summary>
    [Fact]
    public async Task A_merged_pull_request_on_a_goal()
    {
        // Given #1344 is attached to "Customers get paid faster", and Repositories reads it as merged
        var paid = await GoalAsync("Customers get paid faster", MakeGoal.PullRequest("JSdotNet/Backlog", 1344));
        _pulls.Known.Add(new GoalPullRequestDto("JSdotNet/Backlog", "1344", LinkedPullRequestState.Merged, Oct(15),
            new GoalPullRequestChecksDto(14, 0, 0, []), new GoalPullRequestApprovalsDto(2, 2), Title: "Credit notes"));

        // When the Goals view draws its row
        var view = Render();

        // Then it reads "merged" instead of both marks
        view.WaitForAssertion(() =>
        {
            var pulls = view.Find($"[data-testid='goals-board-goal-{paid.Id}-pull-requests']");
            Assert.Contains("#1344", view.Find($"[data-testid='goals-board-goal-{paid.Id}-merged']").TextContent, StringComparison.Ordinal);
            Assert.Contains("merged", view.Find($"[data-testid='goals-board-goal-{paid.Id}-merged']").TextContent, StringComparison.Ordinal);
            Assert.Empty(pulls.QuerySelectorAll("[data-mark='checks']"));
            Assert.Empty(pulls.QuerySelectorAll("[data-mark='approvals']"));
        });
    }

    private sealed class ScriptedPace : StandUpPace
    {
        public decimal? PointsPerWeek { get; set; }

        public override Task<decimal?> PointsPerWeekAsync(CancellationToken cancellationToken = default) => Task.FromResult(PointsPerWeek);
    }
}
