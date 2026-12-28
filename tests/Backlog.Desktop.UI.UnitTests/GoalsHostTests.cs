using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.UI.Goals;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;
using Backlog.Tests;
using Backlog.UI.Components.Goals;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Goals view's host against the Goals ports
/// (<c>.devbook/domain/work/features.goals.md#the-goals-view</c>): what it reads and when,
/// and each write it makes — the iteration, New goal, attach with the other-goal question,
/// and an impediment's move — with the module's refusals shown where the person acted.
/// The ports are doubles at the module's boundary; the shell's candidates are handed in.
/// </summary>
public sealed class GoalsHostTests : IDisposable
{
    private static DateOnly Oct(int day) => new(2026, 10, day);

    private static readonly Guid PaidId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid SearchId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid Vat = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid BankId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherId = Guid.Parse("20000000-0000-0000-0000-000000000002");

    private readonly BunitContext _context = new();
    private readonly FakeStandUp _standUp = new();
    private readonly FakeGoals _goals = new();
    private readonly FakeImpediments _impediments = new();
    private readonly FakeIterationSettings _settings = new();
    private readonly FakePullRequests _pulls = new();

    private GoalsCandidates _candidates = new(
        [new GoalsTaskCandidate(Vat, "VAT rate per line item", GoalTaskStatus.Doing, [], [], true)],
        ["bank-integration"],
        [new GoalsPullRequestCandidate("JSdotNet/Backlog", 1357, "Payment status webhook", true)]);

    public GoalsHostTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton(TimeProvider.System);
        _context.Services.AddSingleton<IQueryHandler<ReadStandUp.Query, StandUpDto>>(_standUp);
        _goals.AddTo(_context.Services);
        _impediments.AddTo(_context.Services);
        _context.Services.AddSingleton<IIterationSettings>(_settings);
        _context.Services.AddSingleton<IGoalPullRequestReader>(_pulls);
    }

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<GoalsHost> Render(List<bool>? reads = null, Func<string, Task<Result<Guid>>>? createTask = null) =>
        _context.Render<GoalsHost>(p =>
        {
            p.Add(c => c.Candidates, () => _candidates)
             .Add(c => c.OnRead, (bool refresh) => reads?.Add(refresh));
            if (createTask is not null) p.Add(c => c.CreateTask, createTask);
        });

    [Fact]
    public void The_view_reads_the_stand_up_and_the_goals_over_the_last_window_and_draws_the_board()
    {
        var reads = new List<bool>();
        var host = Render(reads);

        host.WaitForAssertion(() =>
        {
            Assert.Equal("12–16 Oct → 19–23 Oct", host.Find("[data-testid='goals-board-window']").TextContent);
            Assert.Equal("Customers get paid faster", host.Find($"[data-testid='goals-board-goal-{PaidId}'] h3").TextContent.Trim());
            Assert.NotNull(host.Find("aside[aria-label='Stand-up']"));
        });

        Assert.Equal((Oct(12), Oct(16)), _goals.ListedOver);
        Assert.Equal([false], reads);
    }

    [Fact]
    public void Work_in_progress_no_goal_holds_is_listed_under_no_goal()
    {
        var host = Render();

        host.WaitForAssertion(() =>
        {
            var noGoal = host.Find("[data-testid='goals-board-no-goal']");
            Assert.Contains("VAT rate per line item", noGoal.TextContent);
            Assert.Contains("Payment status webhook", noGoal.TextContent);
        });
    }

    [Fact]
    public void With_no_goals_and_nothing_outside_one_the_view_is_a_real_empty_state()
    {
        _standUp.Reading = _standUp.Reading with { Goals = [] };
        _goals.Summaries = [];
        _candidates = GoalsCandidates.Empty;

        var host = Render();

        host.WaitForAssertion(() =>
        {
            var empty = host.Find("[data-testid='goals-view-empty']");
            Assert.Equal("No goals yet", empty.QuerySelector(".empty-state__title")!.TextContent);
            Assert.Empty(host.FindAll("[data-testid='goals-view-unavailable']"));
        });
    }

    [Fact]
    public void Picking_an_iteration_sets_the_persons_length_from_today_and_reads_again()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-iteration-month']"));
        var before = _standUp.Reads;

        host.Find("[data-testid='goals-board-iteration-month']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal(IterationLength.Month, _settings.Length);
            Assert.Equal(DateOnly.FromDateTime(DateTime.Now), _settings.SetOn);
            Assert.True(_standUp.Reads > before);
        });
    }

    [Fact]
    public void Choosing_2_weeks_the_first_time_asks_for_the_start_offering_this_weeks_monday_and_keeps_it_before_the_length()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-iteration-twoweeks']"));
        var before = _standUp.Reads;

        host.Find("[data-testid='goals-board-iteration-twoweeks']").Click();

        var monday = MondayWeek.MondayOf(DateOnly.FromDateTime(DateTime.Now));
        host.WaitForAssertion(() => Assert.Equal(
            monday.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            host.Find("[data-testid='two-week-start-dialog-start'] input").GetAttribute("value")));
        Assert.Empty(_settings.Writes);
        Assert.Equal(before, _standUp.Reads);

        host.Find("[data-testid='two-week-start-dialog-start'] input").Input("2026-10-05");
        host.Find("[data-testid='two-week-start-dialog-save']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal(["start 2026-10-05", "length TwoWeeks"], _settings.Writes);
            Assert.True(_standUp.Reads > before);
            Assert.Empty(host.FindAll("[data-testid='two-week-start-dialog']"));
        });
    }

    /// <summary>The view can redraw while its window closes, when the window's services can no longer
    /// be asked for anything. The start it offers is still this week's Monday.</summary>
    [Fact]
    public async Task The_offered_start_still_moves_on_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero));
        window.Add<TimeProvider>(_context.Services, clock);
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-iteration-twoweeks']"));

        window.Close();
        clock.Advance(TimeSpan.FromDays(7));
        host.Render();
        await host.Find("[data-testid='goals-board-iteration-twoweeks']").ClickAsync(new());

        host.WaitForAssertion(() => Assert.Equal(
            "2026-10-19",
            host.Find("[data-testid='two-week-start-dialog-start'] input").GetAttribute("value")));
        await ClosingWindow.AssertNoRedrawFailedAsync(_context);
    }

    [Fact]
    public void Cancelling_the_two_week_start_keeps_the_iteration_as_it_was()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-iteration-twoweeks']"));

        host.Find("[data-testid='goals-board-iteration-twoweeks']").Click();
        host.WaitForAssertion(() => host.Find("[data-testid='two-week-start-dialog-cancel']"));
        host.Find("[data-testid='two-week-start-dialog-cancel']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Empty(host.FindAll("[data-testid='two-week-start-dialog']"));
            Assert.Equal("true", host.Find("[data-testid='goals-board-iteration-week']").GetAttribute("aria-checked"));
        });
        Assert.Empty(_settings.Writes);
        Assert.Null(_settings.TwoWeekStart);
    }

    [Fact]
    public void With_a_two_week_start_kept_2_weeks_switches_without_asking()
    {
        _settings.TwoWeekStart = Oct(5);
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-iteration-twoweeks']"));

        host.Find("[data-testid='goals-board-iteration-twoweeks']").Click();

        host.WaitForAssertion(() => Assert.Equal(["length TwoWeeks"], _settings.Writes));
        Assert.Empty(host.FindAll("[data-testid='two-week-start-dialog']"));
    }

    [Fact]
    public void A_planned_items_effort_reaches_the_stand_up_in_points()
    {
        var host = Render();

        host.WaitForAssertion(() =>
            Assert.Equal("3 pts", host.Find("[data-testid='goals-board-stand-up-planned'] [data-testid='goals-board-stand-up-effort']").TextContent));
    }

    [Fact]
    public void Refresh_reads_the_shell_and_the_view_again()
    {
        var reads = new List<bool>();
        var host = Render(reads);
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-refresh']"));
        var before = _standUp.Reads;

        host.Find("[data-testid='goals-board-refresh']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal([false, true], reads);
            Assert.True(_standUp.Reads > before);
        });
    }

    [Fact]
    public void New_goal_creates_it_through_the_module_and_keeps_a_refusal_in_the_dialog()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-new-goal']"));

        host.Find("[data-testid='goals-board-new-goal']").Click();
        host.WaitForAssertion(() => host.Find("[data-testid='goal-create-dialog-title'] input"));
        host.Find("[data-testid='goal-create-dialog-title'] input").Input("Phone capture in daily use");
        _goals.CreateFailure = Error.Validation("work.goal.has-a-title", "A goal needs a title.");
        host.Find("[data-testid='goal-create-dialog-save']").Click();

        host.WaitForAssertion(() =>
            Assert.Equal("A goal needs a title.", host.Find("[data-testid='goal-create-dialog-error']").TextContent.Trim()));

        _goals.CreateFailure = null;
        host.Find("[data-testid='goal-create-dialog-due'] input").Input("2026-11-30");
        host.Find("[data-testid='goal-create-dialog-save']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal(new GoalFields("Phone capture in daily use", null, new DateOnly(2026, 11, 30)), _goals.Created.Last());
            Assert.Empty(host.FindAll("[data-testid='goal-create-dialog-title']"));
        });
    }

    /// <summary>The goal New goal opened is not the only one that opens: an earlier goal
    /// opens on a press on its row, not its title alone, and the new one folds.</summary>
    [Fact]
    public void After_new_goal_opens_the_new_goal_an_earlier_goal_opens_on_its_row_and_the_new_one_folds()
    {
        var phoneId = Guid.Parse("10000000-0000-0000-0000-000000000003");
        _goals.NextId = phoneId;
        _goals.OnCreated = goal =>
        {
            var progress = new GoalProgressDto(0, 0, 0, 0, 0, 0);
            _standUp.Reading = _standUp.Reading with
            {
                Goals = [.. _standUp.Reading.Goals, new StandUpGoalDto(goal.Id, goal.Title, goal.DueDate ?? Oct(30), progress, GoalStanding.OnTrack, null)]
            };
            _goals.Summaries = [.. _goals.Summaries, new ListGoals.Summary(goal, progress)];
        };
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-new-goal']"));

        host.Find("[data-testid='goals-board-new-goal']").Click();
        host.WaitForAssertion(() => host.Find("[data-testid='goal-create-dialog-title'] input"));
        host.Find("[data-testid='goal-create-dialog-title'] input").Input("Phone capture in daily use");
        host.Find("[data-testid='goal-create-dialog-due'] input").Input("2026-11-30");
        host.Find("[data-testid='goal-create-dialog-save']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal("true", host.Find($"[data-testid='goals-board-goal-{phoneId}']").GetAttribute("data-expanded"));
            Assert.Equal("false", host.Find($"[data-testid='goals-board-goal-{PaidId}']").GetAttribute("data-expanded"));
        });

        host.Find($"[data-testid='goals-board-goal-{PaidId}-bar']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal("true", host.Find($"[data-testid='goals-board-goal-{PaidId}']").GetAttribute("data-expanded"));
            Assert.Equal("false", host.Find($"[data-testid='goals-board-goal-{phoneId}']").GetAttribute("data-expanded"));
        });
    }

    [Fact]
    public void Attaching_from_no_goal_attaches_to_the_open_goal()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find($"[data-testid='goals-board-attach-task:{Vat}']"));

        host.Find($"[data-testid='goals-board-attach-task:{Vat}']").Click();

        host.WaitForAssertion(() =>
            Assert.Equal((PaidId, GoalItemDto.ForTask(Vat), false), Assert.Single(_goals.Attached)));
    }

    [Fact]
    public void A_pull_request_no_candidate_holds_attaches_by_its_number_in_the_repository_in_scope()
    {
        _candidates = _candidates with { Repositories = ["JSdotNet/Backlog"] };
        var host = Render();
        var search = $"[data-testid='goals-board-goal-{PaidId}-attach'] input";
        var match = $"[data-testid='goals-board-goal-{PaidId}-match-pr:JSdotNet/Backlog#1477']";
        host.WaitForAssertion(() => host.Find(search));

        host.Find(search).Input("#1477");
        host.WaitForAssertion(() => host.Find(match));
        host.Find(match).Click();

        host.WaitForAssertion(() =>
            Assert.Equal((PaidId, GoalItemDto.ForPullRequest("JSdotNet/Backlog", 1477), false), Assert.Single(_goals.Attached)));
    }

    [Fact]
    public void An_item_another_goal_holds_asks_first_and_moves_on_confirm()
    {
        _goals.HeldBy = "Devbook search ships";
        var host = Render();
        host.WaitForAssertion(() => host.Find($"[data-testid='goals-board-attach-task:{Vat}']"));

        host.Find($"[data-testid='goals-board-attach-task:{Vat}']").Click();

        // The shared GoalPicker asks: it names the goal that holds the task, and the goal it
        // was meant for is the one chosen.
        host.WaitForAssertion(() =>
        {
            Assert.Contains("Attaching moves this task from “Devbook search ships”.", host.Find("[data-testid='goal-picker-move-note']").TextContent);
            var chosen = host.Find("[data-testid='goal-picker-option'][aria-pressed='true']");
            Assert.Equal(PaidId.ToString(), chosen.GetAttribute("data-goal-id"));
        });
        Assert.Single(_goals.Attached);

        host.Find("[data-testid='goal-picker-attach']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal(
                [(PaidId, GoalItemDto.ForTask(Vat), false), (PaidId, GoalItemDto.ForTask(Vat), true)],
                _goals.Attached);
            Assert.Empty(host.FindAll("[data-testid='goal-picker']"));
        });
    }

    [Fact]
    public void With_no_goal_open_attach_opens_the_goal_picker_over_the_open_goals()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find($"[data-testid='goals-board-goal-{PaidId}-toggle']"));

        // Fold the open goal: No goal's Attach… now asks which goal.
        host.Find($"[data-testid='goals-board-goal-{PaidId}-toggle']").Click();
        host.WaitForAssertion(() => Assert.Equal("Attach to a goal", host.Find($"[data-testid='goals-board-attach-task:{Vat}']").GetAttribute("title")));

        host.Find($"[data-testid='goals-board-attach-task:{Vat}']").Click();

        host.WaitForAssertion(() =>
            Assert.Equal(
                ["Devbook search ships", "Customers get paid faster"],
                host.FindAll("[data-testid='goal-picker-option'] .goal-picker__title").Select(title => title.TextContent)));
        Assert.Empty(host.FindAll("[data-testid='goal-picker-move-note']"));

        host.FindAll("[data-testid='goal-picker-option']")[0].Click();
        host.Find("[data-testid='goal-picker-attach']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal((SearchId, GoalItemDto.ForTask(Vat), false), Assert.Single(_goals.Attached));
            Assert.Empty(host.FindAll("[data-testid='goal-picker']"));
        });
    }

    [Fact]
    public void Handled_by_the_account_manager()
    {
        // Given "Bank sample files missing" is Escalated to the account manager
        var host = Render();
        var picker = $"[data-testid='goals-board-stand-up-impediment-{BankId}-state'] select";
        host.WaitForAssertion(() => host.Find(picker));

        // When the person picks Being handled in its state picker
        host.Find(picker).Change(nameof(StandUpImpedimentState.BeingHandled));

        // Then its history ends on Being handled · account manager
        host.WaitForAssertion(() =>
            Assert.Equal((BankId, ImpedimentState.BeingHandled, (string?)"Account manager"), Assert.Single(_impediments.Moves)));
    }

    [Fact]
    public void A_refused_move_shows_why_and_the_picker_goes_back_to_the_stored_state()
    {
        _impediments.Failure = Error.Validation("work.impediment.moves-forward", "Escalated cannot move to New.");
        var host = Render();
        var picker = $"[data-testid='goals-board-stand-up-impediment-{BankId}-state'] select";
        host.WaitForAssertion(() => host.Find(picker));

        host.Find(picker).Change(nameof(StandUpImpedimentState.Resolved));

        host.WaitForAssertion(() =>
        {
            Assert.Equal("Escalated cannot move to New.", host.Find("[data-testid='goals-board-error']").TextContent.Trim());
            Assert.Equal(nameof(StandUpImpedimentState.Escalated), host.Find(picker).GetAttribute("value"));
        });
    }

    [Fact]
    public void A_change_the_module_reports_reads_the_view_again()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board']"));
        var before = _standUp.Reads;

        _goals.RaiseChanged();
        _impediments.RaiseChanged();
        _settings.RaiseChanged();

        host.WaitForAssertion(() => Assert.True(_standUp.Reads >= before + 3));
    }

    [Fact]
    public async Task Disposing_the_view_stops_listening()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board']"));

        await _context.DisposeComponentsAsync();

        Assert.Equal(0, _goals.Listeners);
        Assert.Equal(0, _impediments.Listeners);
        Assert.Equal(0, _settings.Listeners);
    }

    [Fact]
    public void Planned_and_goal_pull_requests_are_read_once_and_drawn_as_status_lines()
    {
        var host = Render();

        host.WaitForAssertion(() =>
            Assert.NotNull(host.Find("[data-testid='goals-board-stand-up-planned'] .pull-request-status [data-mark='checks']")));
        Assert.Equal(["1357"], _pulls.Asked.SelectMany(batch => batch).Select(pull => pull.Number).Distinct());
    }

    [Fact]
    public void Without_the_goals_module_the_view_says_so()
    {
        using var bare = new BunitContext();

        var host = bare.Render<GoalsHost>();

        Assert.Equal("Goals are not set up here", host.Find("[data-testid='goals-view-unavailable'] .empty-state__title").TextContent);
        Assert.Empty(host.FindAll("[data-testid='goals-view-empty']"));
    }

    /// <summary>
    /// The save of a move takes a while — the real module writes a file — and the picker
    /// the person is on stays enabled throughout, so a keyboard user's focus never drops to
    /// the page. The rest of the view waits.
    /// </summary>
    [Fact]
    public void While_a_move_is_saved_the_picker_being_moved_stays_enabled()
    {
        var gate = new TaskCompletionSource();
        _impediments.Gate = gate.Task;
        _standUp.Reading = _standUp.Reading with
        {
            Impediments =
            [
                .. _standUp.Reading.Impediments,
                new StandUpImpedimentDto(OtherId, "Android build runner flaky", ImpedimentState.Reported, "Platform team", 4, null, null, null)
            ]
        };
        var host = Render();
        var picker = $"[data-testid='goals-board-stand-up-impediment-{BankId}-state'] select";
        var other = $"[data-testid='goals-board-stand-up-impediment-{OtherId}-state'] select";
        host.WaitForAssertion(() => host.Find(picker));

        host.Find(picker).Change(nameof(StandUpImpedimentState.BeingHandled));

        host.WaitForAssertion(() =>
        {
            Assert.Single(_impediments.Moves);
            Assert.True(host.Find("[data-testid='goals-board-refresh']").HasAttribute("disabled"));
            Assert.False(host.Find(picker).HasAttribute("disabled"));
            Assert.True(host.Find(other).HasAttribute("disabled"));
        });

        gate.SetResult();

        host.WaitForAssertion(() =>
        {
            Assert.False(host.Find("[data-testid='goals-board-refresh']").HasAttribute("disabled"));
            Assert.False(host.Find(other).HasAttribute("disabled"));
        });
    }

    /// <summary>A write the module answers with Changed is read once, not once for the
    /// write and again for the event.</summary>
    [Fact]
    public void A_write_is_read_once_even_when_the_module_reports_it_changed()
    {
        _impediments.RaiseOnMove = true;
        var host = Render();
        var picker = $"[data-testid='goals-board-stand-up-impediment-{BankId}-state'] select";
        host.WaitForAssertion(() => host.Find(picker));
        var before = _standUp.Reads;

        host.Find(picker).Change(nameof(StandUpImpedimentState.BeingHandled));

        host.WaitForAssertion(() => Assert.Single(_impediments.Moves));
        host.WaitForAssertion(() => Assert.Equal(before + 1, _standUp.Reads));
        Assert.Equal(1, _pulls.Asked.Count - 1);
    }

    /// <summary>The note the phone wrote shows on the desktop's row, and a note written
    /// there is saved through the EditImpedimentNote handler and the view read again.</summary>
    [Fact]
    public void An_impediments_note_shows_on_its_row_and_an_edit_is_saved_through_the_module()
    {
        _standUp.Reading = _standUp.Reading with
        {
            Impediments = [_standUp.Reading.Impediments[0] with { Note = "QA12 phone note" }]
        };
        var host = Render();
        var row = $"goals-board-stand-up-impediment-{BankId}";
        host.WaitForAssertion(() => Assert.Equal("QA12 phone note", host.Find($"[data-testid='{row}-note']").TextContent));
        var before = _standUp.Reads;

        host.Find($"[data-testid='{row}-note-edit']").Click();
        host.Find($"[data-testid='{row}-note-editor'] textarea").Input("  Samples promised for Tuesday  ");
        host.Find(".impediment-row__note-editor").FocusOut();

        host.WaitForAssertion(() => Assert.Equal([(BankId, (string?)"Samples promised for Tuesday")], _impediments.Notes));
        host.WaitForAssertion(() => Assert.Equal(before + 1, _standUp.Reads));
    }

    [Fact]
    public void A_refused_note_shows_above_the_board()
    {
        _impediments.Failure = GoalsErrors.ImpedimentNotFound(BankId);
        var host = Render();
        var row = $"goals-board-stand-up-impediment-{BankId}";
        host.WaitForAssertion(() => host.Find($"[data-testid='{row}-note-edit']"));

        host.Find($"[data-testid='{row}-note-edit']").Click();
        host.Find($"[data-testid='{row}-note-editor'] textarea").Input("Call the bank");
        host.Find(".impediment-row__note-editor").FocusOut();

        host.WaitForAssertion(() => Assert.Contains(GoalsErrors.ImpedimentNotFound(BankId).Message, host.Markup, StringComparison.Ordinal));
        Assert.Empty(host.FindAll($"[data-testid='{row}-note']"));
    }

    // ---- What an impediment holds back, and raising one --------------------------------

    private static readonly HeldBackItemDto Bank = HeldBackItemDto.ForPlan("bank-integration");

    [Fact]
    public void An_impediment_row_shows_what_it_holds_back_and_ready_to_resolve_from_the_reading()
    {
        _standUp.Reading = _standUp.Reading with
        {
            Impediments =
            [
                _standUp.Reading.Impediments[0] with
                {
                    ReadyToResolve = true,
                    HoldsBack =
                    [
                        new StandUpHeldBackItemDto(HeldBackItemDto.ForTask(Vat), "VAT rate per line item", true),
                        new StandUpHeldBackItemDto(HeldBackItemDto.ForPullRequest("JSdotNet/Backlog", 1357), "JSdotNet/Backlog#1357", true),
                        new StandUpHeldBackItemDto(HeldBackItemDto.ForTask(Guid.Parse("00000000-0000-0000-0000-0000000000ff")), null, false),
                        new StandUpHeldBackItemDto(Bank, "+bank-integration", true)
                    ]
                }
            ]
        };
        var host = Render();
        var row = $"goals-board-stand-up-impediment-{BankId}";

        host.WaitForAssertion(() =>
        {
            Assert.Equal("Ready to resolve", host.Find($"[data-testid='{row}-ready']").TextContent.Trim());
            Assert.Equal(
                ["VAT rate per line item", "#1357 Payment status webhook", GoalsMapper.DeletedTask, "+bank-integration"],
                host.FindAll($"[data-testid='{row}-items'] .impediment-row__item-title").Select(title => title.TextContent));
            Assert.Equal(
                ["Task", "PR", "Task", "Plan"],
                host.FindAll($"[data-testid='{row}-items'] .impediment-row__item-kind").Select(kind => kind.TextContent));
        });
    }

    [Fact]
    public void Raise_impediment_raises_it_through_the_module_with_its_first_items_and_reads_again()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-stand-up-raise']"));
        var before = _standUp.Reads;

        host.Find("[data-testid='goals-board-stand-up-raise']").Click();
        host.Find("[data-testid='impediment-raise-dialog-title'] input").Input(" Bank sample files missing ");
        host.Find("[data-testid='impediment-raise-dialog-note'] textarea").Input("Asked the account manager");
        host.Find("[data-testid='impediment-raise-dialog-search-search'] input").Input("webhook");
        host.WaitForAssertion(() => host.Find("[data-testid='impediment-raise-dialog-search-match-pr:JSdotNet/Backlog#1357']"));
        host.Find("[data-testid='impediment-raise-dialog-search-match-pr:JSdotNet/Backlog#1357']").Click();
        host.Find("[data-testid='impediment-raise-dialog-search-search'] input").Input("VAT");
        host.WaitForAssertion(() => host.Find($"[data-testid='impediment-raise-dialog-search-match-task:{Vat}']"));
        host.Find($"[data-testid='impediment-raise-dialog-search-match-task:{Vat}']").Click();
        host.Find("[data-testid='impediment-raise-dialog-raise']").Click();

        host.WaitForAssertion(() =>
        {
            var raised = Assert.Single(_impediments.Raises);
            Assert.Equal("Bank sample files missing", raised.Title);
            Assert.Equal("Asked the account manager", raised.Note);
            Assert.Equal([HeldBackItemDto.ForPullRequest("JSdotNet/Backlog", 1357), HeldBackItemDto.ForTask(Vat)], raised.HoldsBack);
            Assert.Equal(before + 1, _standUp.Reads);
            Assert.Empty(host.FindAll("[data-testid='impediment-raise-dialog-raise']"));
        });
    }

    [Fact]
    public void A_refused_raise_keeps_the_dialog_open_with_the_modules_words_and_reads_nothing()
    {
        _impediments.Failure = Error.Validation("work.impediment_title_required", "An impediment needs a title.");
        var host = Render();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-stand-up-raise']"));
        var before = _standUp.Reads;

        host.Find("[data-testid='goals-board-stand-up-raise']").Click();
        host.Find("[data-testid='impediment-raise-dialog-title'] input").Input("Bank sample files missing");
        host.Find("[data-testid='impediment-raise-dialog-raise']").Click();

        host.WaitForAssertion(() =>
            Assert.Equal("An impediment needs a title.", host.Find("[data-testid='impediment-raise-dialog-error']").TextContent.Trim()));
        Assert.Equal(before, _standUp.Reads);
        Assert.Single(_impediments.Raises);
    }

    [Fact]
    public void Link_holds_back_the_picked_item_through_the_module_and_reads_again()
    {
        var host = Render();
        var row = $"goals-board-stand-up-impediment-{BankId}";
        host.WaitForAssertion(() => host.Find($"[data-testid='{row}-link']"));
        var before = _standUp.Reads;

        host.Find($"[data-testid='{row}-link']").Click();
        host.Find($"[data-testid='{row}-link-search-box'] input").Input("+bank");
        host.WaitForAssertion(() => host.Find($"[data-testid='{row}-link-search-match-plan:bank-integration']"));
        host.Find($"[data-testid='{row}-link-search-match-plan:bank-integration']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal([(BankId, Bank)], _impediments.HoldBacks);
            Assert.Equal(before + 1, _standUp.Reads);
        });
    }

    [Fact]
    public void A_refused_unlink_stays_in_the_row_and_reads_nothing()
    {
        _standUp.Reading = _standUp.Reading with
        {
            Impediments = [_standUp.Reading.Impediments[0] with { HoldsBack = [new StandUpHeldBackItemDto(Bank, "+bank-integration", false)] }]
        };
        _impediments.Failure = GoalsErrors.ImpedimentNotFound(BankId);
        var host = Render();
        var row = $"goals-board-stand-up-impediment-{BankId}";
        host.WaitForAssertion(() => host.Find($"[data-testid='{row}-unlink-plan:bank-integration']"));
        var before = _standUp.Reads;

        host.Find($"[data-testid='{row}-unlink-plan:bank-integration']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal([(BankId, Bank)], _impediments.Releases);
            Assert.Equal(GoalsErrors.ImpedimentNotFound(BankId).Message, host.Find($"[data-testid='{row}-link-error']").TextContent.Trim());
        });
        Assert.Equal(before, _standUp.Reads);
        Assert.Empty(host.FindAll("[data-testid='goals-board-error']"));
    }

    // ---- Doubles at the boundary of Work's goals ------------------------------------

    private static string PaidField(string part) => $"[data-testid='goals-board-goal-{PaidId}-{part}'] input";

    [Fact]
    public void A_field_of_the_open_goal_is_edited_through_the_module_with_the_other_two_as_stored_and_read_again()
    {
        _goals.Summaries =
        [
            new(new GoalDto(PaidId, "Customers get paid faster", "Paid within 14 days", Oct(30), []), new GoalProgressDto(9, 15, 3, 1, 2, 3)),
            new(new GoalDto(SearchId, "Devbook search ships", null, Oct(23), []), new GoalProgressDto(5, 6, 0, 0, 1, 0))
        ];
        var host = Render();
        host.WaitForAssertion(() => Assert.Equal("Paid within 14 days", host.Find(PaidField("outcome")).GetAttribute("value")));
        var before = _standUp.Reads;

        host.Find(PaidField("title")).Change("Customers paid sooner");

        host.WaitForAssertion(() =>
        {
            Assert.Equal((PaidId, new GoalFields("Customers paid sooner", "Paid within 14 days", Oct(30))), Assert.Single(_goals.Edited));
            Assert.Equal(before + 1, _standUp.Reads);
        });
    }

    [Fact]
    public void An_edit_inside_a_wider_change_set_joins_it()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidField("title")));
        var agent = ChangeSet.Start(ChangeActor.Agent, "an agent's run");

        using (ChangeContext.Enter(agent))
        {
            host.Find(PaidField("title")).Change("Customers paid sooner");
        }

        host.WaitForAssertion(() => Assert.Same(agent, Assert.Single(_goals.WrittenUnder)));
    }

    [Fact]
    public void A_refused_edit_shows_the_modules_words_in_the_goal_and_reads_nothing()
    {
        _goals.EditFailure = GoalsErrors.GoalWithoutTitle();
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidField("title")));
        var before = _standUp.Reads;

        host.Find(PaidField("title")).Input(" ");
        host.Find(PaidField("title")).Change(" ");

        host.WaitForAssertion(() =>
        {
            Assert.Equal((PaidId, new GoalFields(string.Empty, null, Oct(30))), Assert.Single(_goals.Edited));
            Assert.Contains("A goal needs a title.", host.Find($"[data-testid='goals-board-goal-{PaidId}-title']").TextContent);
            Assert.Equal("Customers get paid faster", host.Find(PaidField("title")).GetAttribute("value"));
            Assert.Empty(host.FindAll("[data-testid='goals-board-error']"));
        });
        Assert.Equal(before, _standUp.Reads);

        // The refusal belongs to the edit it answered: opening another goal clears it.
        host.Find($"[data-testid='goals-board-goal-{SearchId}-toggle']").Click();
        host.Find($"[data-testid='goals-board-goal-{PaidId}-toggle']").Click();
        host.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("A goal needs a title.", host.Find($"[data-testid='goals-board-goal-{PaidId}-title']").TextContent);
        });
    }

    [Fact]
    public void Delete_goal_deletes_through_the_module_once_confirmed_and_reads_again()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find($"[data-testid='goals-board-goal-{PaidId}-delete']"));
        var before = _standUp.Reads;

        host.Find($"[data-testid='goals-board-goal-{PaidId}-delete']").Click();
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board-delete-confirm']"));
        Assert.Empty(_goals.Deleted);

        host.Find("[data-testid='goals-board-delete-confirm-yes']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal([PaidId], _goals.Deleted);
            Assert.Equal(before + 1, _standUp.Reads);
            Assert.Empty(host.FindAll("[data-testid='goals-board-delete-confirm']"));
        });
    }

    [Fact]
    public void A_refused_delete_shows_above_the_board()
    {
        _goals.WriteFailure = Error.Validation("work.goal_not_found", "That goal is gone.");
        var host = Render();
        host.WaitForAssertion(() => host.Find($"[data-testid='goals-board-goal-{PaidId}-delete']"));

        host.Find($"[data-testid='goals-board-goal-{PaidId}-delete']").Click();
        host.Find("[data-testid='goals-board-delete-confirm-yes']").Click();

        host.WaitForAssertion(() => Assert.Contains("That goal is gone.", host.Find("[data-testid='goals-board-error']").TextContent));
    }

    [Fact]
    public void A_rows_detach_detaches_the_item_through_the_module_and_reads_again()
    {
        _goals.Summaries =
        [
            new(new GoalDto(PaidId, "Customers get paid faster", null, Oct(30),
                [new GoalAttachmentDto(GoalItemDto.ForTask(Vat), Oct(12)), new GoalAttachmentDto(GoalItemDto.ForPlan("bank-integration"), Oct(12))]),
                new GoalProgressDto(9, 15, 3, 1, 2, 3)),
            new(new GoalDto(SearchId, "Devbook search ships", null, Oct(23), []), new GoalProgressDto(5, 6, 0, 0, 1, 0))
        ];
        var host = Render();
        host.WaitForAssertion(() => host.Find($"[data-testid='goals-board-goal-{PaidId}-detach-task:{Vat}']"));
        var before = _standUp.Reads;

        host.Find($"[data-testid='goals-board-goal-{PaidId}-detach-task:{Vat}']").Click();
        host.WaitForAssertion(() => Assert.Equal(before + 1, _standUp.Reads));
        host.Find($"[data-testid='goals-board-goal-{PaidId}-detach-plan:bank-integration']").Click();

        host.WaitForAssertion(() =>
            Assert.Equal([(PaidId, GoalItemDto.ForTask(Vat)), (PaidId, GoalItemDto.ForPlan("bank-integration"))], _goals.Detached));
        Assert.Empty(host.FindAll("dialog"));
    }

    [Fact]
    public void Moving_a_goal_puts_it_at_its_place_through_the_module_and_reads_again()
    {
        var host = Render();
        var down = $"[data-testid='goals-board-goal-{PaidId}-move-down']";
        host.WaitForAssertion(() => host.Find(down));
        var before = _standUp.Reads;

        host.Find(down).Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal((PaidId, 1), Assert.Single(_goals.Moved));
            Assert.Equal(before + 1, _standUp.Reads);
        });
    }

    /// <summary>A refused move shows why above the board, and the reading after it puts the
    /// stored order back in place of the one the board drew at once.</summary>
    [Fact]
    public void A_refused_move_shows_why_and_the_stored_order_comes_back()
    {
        _goals.MoveFailure = Error.NotFound("work.goal_not_found", "That goal is gone.");
        var host = Render();
        var down = $"[data-testid='goals-board-goal-{PaidId}-move-down']";
        host.WaitForAssertion(() => host.Find(down));

        host.Find(down).Click();

        host.WaitForAssertion(() =>
        {
            Assert.Contains("That goal is gone.", host.Find("[data-testid='goals-board-error']").TextContent);
            var titles = host.FindAll(".goal-card__toggle").Select(title => title.TextContent.Trim()).ToList();
            Assert.Equal(["Customers get paid faster", "Devbook search ships"], titles);
        });
    }

    private static readonly Guid BankExport =Guid.Parse("00000000-0000-0000-0000-000000000009");

    private string PaidSearch => $"[data-testid='goals-board-goal-{PaidId}-attach'] input";

    private string PaidQuickAdd => $"[data-testid='goals-board-goal-{PaidId}-quick-add']";

    /// <summary>The shell's create, as the desktop hands it in: the task joins the shell's
    /// list before it answers, and the next reading has the goal holding it.</summary>
    private Task<Result<Guid>> CreateBankExport(string title, List<string> created)
    {
        created.Add(title);
        _candidates = _candidates with
        {
            Tasks = [.. _candidates.Tasks, new GoalsTaskCandidate(BankExport, title, GoalTaskStatus.ToDo, [], [], true)]
        };
        _goals.Summaries =
        [
            new(new GoalDto(PaidId, "Customers get paid faster", null, Oct(30), [new GoalAttachmentDto(GoalItemDto.ForTask(BankExport), Oct(19))]),
                new GoalProgressDto(9, 15, 3, 1, 2, 3)),
            new(new GoalDto(SearchId, "Devbook search ships", null, Oct(23), []), new GoalProgressDto(5, 6, 0, 0, 1, 0))
        ];
        return Task.FromResult(Result.Success(BankExport));
    }

    [Fact]
    public void A_new_task_typed_in_a_goal_is_created_by_the_shell_attached_through_the_module_and_read_again()
    {
        var created = new List<string>();
        var host = Render(createTask: title => CreateBankExport(title, created));
        host.WaitForAssertion(() => host.Find(PaidSearch));
        var before = _standUp.Reads;

        host.Find(PaidSearch).Input("  Bank export  ");
        host.WaitForAssertion(() => host.Find(PaidQuickAdd));
        host.Find(PaidQuickAdd).Click();

        host.WaitForAssertion(() =>
        {
            Assert.Equal(["Bank export"], created);
            Assert.Equal((PaidId, GoalItemDto.ForTask(BankExport), false), Assert.Single(_goals.Attached));
            Assert.Equal(before + 1, _standUp.Reads);
            Assert.Contains("Bank export", host.Find($"[data-testid='goals-board-goal-{PaidId}-tasks']").TextContent);
            Assert.Equal(string.Empty, host.Find(PaidSearch).GetAttribute("value") ?? string.Empty);
            Assert.Empty(host.FindAll(PaidQuickAdd));
        });
    }

    [Fact]
    public void A_new_task_and_its_attach_are_one_person_change_set()
    {
        var createdUnder = new List<ChangeSet?>();
        var host = Render(createTask: title =>
        {
            createdUnder.Add(ChangeContext.Current);
            return CreateBankExport(title, []);
        });
        host.WaitForAssertion(() => host.Find(PaidSearch));

        host.Find(PaidSearch).Input("Bank export");
        host.WaitForAssertion(() => host.Find(PaidQuickAdd));
        host.Find(PaidQuickAdd).Click();

        host.WaitForAssertion(() =>
        {
            var created = Assert.Single(createdUnder);
            Assert.NotNull(created);
            Assert.Equal(ChangeActor.Person, created.Actor);
            Assert.Same(created, Assert.Single(_goals.WrittenUnder));
        });
    }

    [Fact]
    public void A_new_task_the_shell_refuses_shows_its_words_attaches_nothing_and_keeps_the_text()
    {
        var host = Render(createTask: _ =>
            Task.FromResult(Result.Failure<Guid>(Error.Validation("entry.plan_belongs_to_import", "A plan comes in through import."))));
        host.WaitForAssertion(() => host.Find(PaidSearch));
        var before = _standUp.Reads;

        host.Find(PaidSearch).Input("Bank export");
        host.WaitForAssertion(() => host.Find(PaidQuickAdd));
        host.Find(PaidQuickAdd).Click();

        host.WaitForAssertion(() =>
        {
            Assert.Contains("A plan comes in through import.", host.Find("[data-testid='goals-board-error']").TextContent);
            Assert.Equal("Bank export", host.Find(PaidSearch).GetAttribute("value"));
        });
        Assert.Empty(_goals.Attached);
        Assert.Equal(before, _standUp.Reads);
    }

    /// <summary>A second pick while the first is still being written creates nothing: the
    /// create is not idempotent, and the row's Busy reaches the screen a render late.</summary>
    [Fact]
    public async Task A_second_new_task_picked_while_the_first_is_written_creates_nothing()
    {
        var release = new TaskCompletionSource<Result<Guid>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var created = new List<string>();
        var host = Render(createTask: title =>
        {
            created.Add(title);
            return release.Task;
        });
        host.WaitForAssertion(() => host.Find("[data-testid='goals-board']"));
        var board = host.FindComponent<GoalsBoard>();
        var request = new GoalQuickAddRequest(PaidId.ToString(), "Bank export");

        var first = host.InvokeAsync(() => board.Instance.OnQuickAddTask.InvokeAsync(request));
        await host.InvokeAsync(() => board.Instance.OnQuickAddTask.InvokeAsync(request));
        release.SetResult(Result.Success(BankExport));
        await first;

        Assert.Equal(["Bank export"], created);
        Assert.Single(_goals.Attached);
    }

    /// <summary>Creating a task writes no goal into it (ADR 0097 §2): an attach refused after
    /// the create leaves the task in the backlog, and the error says so.</summary>
    [Fact]
    public void A_new_task_the_goal_refuses_stays_in_the_backlog_and_the_error_says_so()
    {
        var created = new List<string>();
        var host = Render(createTask: title =>
        {
            // The shell's create puts the task in its list, as the desktop's does.
            created.Add(title);
            _candidates = _candidates with
            {
                Tasks = [.. _candidates.Tasks, new GoalsTaskCandidate(BankExport, title, GoalTaskStatus.ToDo, [], [], true)]
            };
            return Task.FromResult(Result.Success(BankExport));
        });
        host.WaitForAssertion(() => host.Find(PaidSearch));
        var before = _standUp.Reads;
        _goals.AttachFailure = Error.NotFound("work.goal_not_found", "That goal is gone.");

        host.Find(PaidSearch).Input("Bank export");
        host.WaitForAssertion(() => host.Find(PaidQuickAdd));
        host.Find(PaidQuickAdd).Click();

        host.WaitForAssertion(() =>
        {
            var error = host.Find("[data-testid='goals-board-error']").TextContent;
            Assert.Contains("Bank export", error);
            Assert.Contains("not to this goal", error);
            Assert.Contains("That goal is gone.", error);
            Assert.Equal(before + 1, _standUp.Reads);

            // The task exists now: the row that would create it again is gone with the text.
            Assert.Equal(string.Empty, host.Find(PaidSearch).GetAttribute("value") ?? string.Empty);
            Assert.Empty(host.FindAll(PaidQuickAdd));
        });
        Assert.Equal(["Bank export"], created);
    }

    [Fact]
    public void Without_a_shell_create_the_goal_offers_no_new_task_row()
    {
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidSearch));

        host.Find(PaidSearch).Input("Bank export");

        Assert.Empty(host.FindAll(PaidQuickAdd));
    }

    // ---- What the attach and Link… searches offer --------------------------------------
    //
    // The shell hands in its entries as candidates, done and archived alike reading Done
    // (GoalsCandidateSource), and the plan tags it knows.

    private static readonly Guid MappingId = Guid.Parse("00000000-0000-0000-0000-000000000011");

    private static GoalsCandidates BankEntries(params (string Title, GoalTaskStatus Status)[] entries) =>
        new(
            [.. entries.Select((entry, i) => new GoalsTaskCandidate(
                i == 0 ? MappingId : Guid.NewGuid(), entry.Title, entry.Status, ["+bank-integration"], [], true))],
            ["bank-integration"],
            []);

    private static string PaidAttachSearch => $"[data-testid='goals-board-goal-{PaidId}-attach'] input";

    private static string PaidMatch(string key) => $"[data-testid='goals-board-goal-{PaidId}-match-{key}']";

    private const string BankPlan = "plan:bank-integration";

    /// <summary>Requirements scenario "A plan with every entry over, in the attach search".</summary>
    [Fact]
    public void A_plan_with_every_entry_over_in_the_attach_search()
    {
        // Given every entry +bank-integration gathers is done or archived
        _candidates = BankEntries(("Bank import mapping", GoalTaskStatus.Done), ("Bank sandbox setup", GoalTaskStatus.Done));
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidAttachSearch));

        // When the person types "bank" in the attach search of "Customers get paid faster"
        host.Find(PaidAttachSearch).Input("bank");

        // Then +bank-integration is not offered
        host.WaitForAssertion(() =>
        {
            Assert.Equal("bank", host.Find(PaidAttachSearch).GetAttribute("value"));
            Assert.Empty(host.FindAll(PaidMatch(BankPlan)));
        });
    }

    /// <summary>Requirements scenario "A plan with every entry over, in Link…".</summary>
    [Fact]
    public void A_plan_with_every_entry_over_in_Link()
    {
        // Given every entry +bank-integration gathers is done or archived
        _candidates = BankEntries(("Bank import mapping", GoalTaskStatus.Done), ("Bank sandbox setup", GoalTaskStatus.Done));
        var host = Render();
        var row = $"goals-board-stand-up-impediment-{BankId}";
        host.WaitForAssertion(() => host.Find($"[data-testid='{row}-link']"));
        host.Find($"[data-testid='{row}-link']").Click();

        // When the person types "bank" in an impediment's Link… search
        host.Find($"[data-testid='{row}-link-search-box'] input").Input("bank");

        // Then +bank-integration is not offered
        host.WaitForAssertion(() =>
        {
            Assert.Equal("bank", host.Find($"[data-testid='{row}-link-search-box'] input").GetAttribute("value"));
            Assert.Empty(host.FindAll($"[data-testid='{row}-link-search-match-{BankPlan}']"));
        });
    }

    /// <summary>Requirements scenario "A plan with an open entry".</summary>
    [Fact]
    public void A_plan_with_an_open_entry()
    {
        // Given +bank-integration gathers one done entry and "Bank import mapping", which is in progress
        _candidates = BankEntries(("Bank import mapping", GoalTaskStatus.Doing), ("Bank sandbox setup", GoalTaskStatus.Done));
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidAttachSearch));

        // When the person types "bank" in the attach search of "Customers get paid faster"
        host.Find(PaidAttachSearch).Input("bank");

        // Then +bank-integration is offered
        host.WaitForAssertion(() => Assert.Single(host.FindAll(PaidMatch(BankPlan))));
    }

    /// <summary>Requirements scenario "A plan with no entries".</summary>
    [Fact]
    public void A_plan_with_no_entries()
    {
        // Given +bank-integration gathers no entry
        _candidates = BankEntries() with
        {
            Tasks = [new GoalsTaskCandidate(Guid.NewGuid(), "Bank holiday calendar", GoalTaskStatus.Done, ["+holidays"], [], true)]
        };
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidAttachSearch));

        // When the person types "bank" in the attach search of "Customers get paid faster"
        host.Find(PaidAttachSearch).Input("bank");

        // Then +bank-integration is offered
        host.WaitForAssertion(() => Assert.Single(host.FindAll(PaidMatch(BankPlan))));
    }

    /// <summary>Requirements scenario "A done task".</summary>
    [Fact]
    public void A_done_task()
    {
        // Given the task "Bank import mapping" is done
        _candidates = new GoalsCandidates([new GoalsTaskCandidate(MappingId, "Bank import mapping", GoalTaskStatus.Done, [], [], true)], [], []);
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidAttachSearch));

        // When the person types "bank import" in the attach search of "Customers get paid faster"
        host.Find(PaidAttachSearch).Input("bank import");

        // Then "Bank import mapping" is not offered
        host.WaitForAssertion(() =>
        {
            Assert.Equal("bank import", host.Find(PaidAttachSearch).GetAttribute("value"));
            Assert.Empty(host.FindAll(PaidMatch($"task:{MappingId}")));
        });
    }

    /// <summary>Requirements scenario "Reopening an entry": the shell's task list moved, so
    /// it raises its revision and the last reading is mapped again over its candidates.</summary>
    [Fact]
    public void Reopening_an_entry()
    {
        // Given every entry +bank-integration gathers is done or archived, and +bank-integration is not offered
        _candidates = BankEntries(("Bank import mapping", GoalTaskStatus.Done), ("Bank sandbox setup", GoalTaskStatus.Done));
        var host = Render();
        host.WaitForAssertion(() => host.Find(PaidAttachSearch));
        host.Find(PaidAttachSearch).Input("bank");
        host.WaitForAssertion(() => Assert.Empty(host.FindAll(PaidMatch(BankPlan))));
        host.Find(PaidAttachSearch).Input("");

        // When the person reopens its entry "Bank import mapping" and types "bank" in the attach search
        _candidates = BankEntries(("Bank import mapping", GoalTaskStatus.ToDo), ("Bank sandbox setup", GoalTaskStatus.Done));
        host.Render(parameters => parameters.Add(view => view.Revision, 1));
        host.Find(PaidAttachSearch).Input("bank");

        // Then +bank-integration is offered
        host.WaitForAssertion(() => Assert.Single(host.FindAll(PaidMatch(BankPlan))));
    }

    // ---- What a write draws before the reading after it lands --------------------------

    /// <summary>The module answers each attach and detach after a yield, and the reading
    /// after it waits until the returned gate opens.</summary>
    private TaskCompletionSource HoldTheReading()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _goals.AnswersLater = true;
        _standUp.Gate = gate.Task;
        return gate;
    }

    private string PaidTasks => $"[data-testid='goals-board-goal-{PaidId}-tasks']";

    private static string NoGoalRow(Guid task) => $"[data-testid='goals-board-no-goal-row-task:{task}']";

    private static ListGoals.Summary Paid(params GoalItemDto[] holds) =>
        new(new GoalDto(PaidId, "Customers get paid faster", null, Oct(30), [.. holds.Select(item => new GoalAttachmentDto(item, Oct(12)))]),
            new GoalProgressDto(9, 15, 3, 1, 2, 3));

    private static ListGoals.Summary Search(params GoalItemDto[] holds) =>
        new(new GoalDto(SearchId, "Devbook search ships", null, Oct(23), [.. holds.Select(item => new GoalAttachmentDto(item, Oct(12)))]),
            new GoalProgressDto(5, 6, 0, 0, 1, 0));

    /// <summary>The goal the module answers with is drawn at once: the row is on its goal
    /// and gone from No goal while the stand-up, goals and pull requests are read again.</summary>
    [Fact]
    public void An_attached_item_shows_on_its_goal_before_the_reading_after_it_lands()
    {
        var host = Render();
        var attach = $"[data-testid='goals-board-attach-task:{Vat}']";
        host.WaitForAssertion(() => host.Find(attach));
        var before = _standUp.Reads;
        var reading = HoldTheReading();

        host.Find(attach).Click();

        host.WaitForAssertion(() =>
        {
            Assert.Contains("VAT rate per line item", host.Find(PaidTasks).TextContent);
            Assert.Empty(host.FindAll(NoGoalRow(Vat)));
        });
        Assert.Equal(before + 1, _standUp.Reads);

        _goals.Summaries = [Paid(GoalItemDto.ForTask(Vat)), Search()];
        reading.SetResult();

        host.WaitForAssertion(() =>
        {
            Assert.Contains("VAT rate per line item", host.Find(PaidTasks).TextContent);
            Assert.Empty(host.FindAll(NoGoalRow(Vat)));
            Assert.False(host.Find("[data-testid='goals-board-refresh']").HasAttribute("disabled"));
        });
        Assert.Equal(before + 1, _standUp.Reads);
    }

    /// <summary>A move confirmed in the picker draws the item on the goal it moved to and
    /// off the goal that held it, before the reading lands.</summary>
    [Fact]
    public void A_moved_item_shows_on_its_new_goal_and_leaves_the_old_one_before_the_reading_lands()
    {
        _goals.Summaries = [Paid(), Search(GoalItemDto.ForTask(Vat))];
        _goals.HeldBy = "Devbook search ships";
        var host = Render();
        var match = $"[data-testid='goals-board-goal-{PaidId}-match-task:{Vat}']";
        host.WaitForAssertion(() => host.Find(PaidSearch));
        host.Find(PaidSearch).Input("VAT");
        host.WaitForAssertion(() => host.Find(match));
        host.Find(match).Click();
        host.WaitForAssertion(() => host.Find("[data-testid='goal-picker-move-note']"));
        var reading = HoldTheReading();

        host.Find("[data-testid='goal-picker-attach']").Click();

        host.WaitForAssertion(() =>
        {
            Assert.Empty(host.FindAll("[data-testid='goal-picker']"));
            Assert.Contains("VAT rate per line item", host.Find(PaidTasks).TextContent);
            var holder = host.FindComponent<GoalsBoard>().Instance.Model.Goals.Single(goal => goal.Id == SearchId.ToString());
            Assert.Empty(holder.Tasks);
        });
        Assert.Equal((PaidId, GoalItemDto.ForTask(Vat), true), _goals.Attached.Last());

        _goals.Summaries = [Paid(GoalItemDto.ForTask(Vat)), Search()];
        reading.SetResult();

        host.WaitForAssertion(() =>
        {
            Assert.Contains("VAT rate per line item", host.Find(PaidTasks).TextContent);
            var holder = host.FindComponent<GoalsBoard>().Instance.Model.Goals.Single(goal => goal.Id == SearchId.ToString());
            Assert.Empty(holder.Tasks);
            Assert.False(host.Find("[data-testid='goals-board-refresh']").HasAttribute("disabled"));
        });
    }

    /// <summary>A move into a goal the picker's New goal… creates: the board has no such
    /// goal until the reading lands, so nothing is drawn and the item never shows under
    /// No goal in between.</summary>
    [Fact]
    public void An_item_moved_into_a_new_goal_from_the_picker_never_shows_under_no_goal_before_the_reading_lands()
    {
        var phoneId = Guid.Parse("10000000-0000-0000-0000-000000000003");
        _goals.NextId = phoneId;
        _goals.Summaries = [Paid(), Search(GoalItemDto.ForTask(Vat))];
        _goals.HeldBy = "Devbook search ships";
        var host = Render();
        var match = $"[data-testid='goals-board-goal-{PaidId}-match-task:{Vat}']";
        host.WaitForAssertion(() => host.Find(PaidSearch));
        host.Find(PaidSearch).Input("VAT");
        host.WaitForAssertion(() => host.Find(match));
        host.Find(match).Click();
        host.WaitForAssertion(() => host.Find("[data-testid='goal-picker-move-note']"));
        host.Find("[data-testid='goal-picker-new']").Click();
        host.WaitForAssertion(() => host.Find("[data-testid='goal-picker-new-title'] input"));
        host.Find("[data-testid='goal-picker-new-title'] input").Input("Phone capture in daily use");
        host.Find("[data-testid='goal-picker-new-due'] input").Input("2026-11-30");
        var reading = HoldTheReading();

        host.Find("[data-testid='goal-picker-attach']").Click();

        host.WaitForAssertion(() => Assert.Empty(host.FindAll("[data-testid='goal-picker']")));
        Assert.Equal((phoneId, GoalItemDto.ForTask(Vat), true), _goals.Attached.Last());
        Assert.Empty(host.FindAll(NoGoalRow(Vat)));
        var holder = host.FindComponent<GoalsBoard>().Instance.Model.Goals.Single(goal => goal.Id == SearchId.ToString());
        Assert.NotEmpty(holder.Tasks);

        var phone = new GoalDto(phoneId, "Phone capture in daily use", null, new DateOnly(2026, 11, 30), [new GoalAttachmentDto(GoalItemDto.ForTask(Vat), Oct(19))]);
        _goals.Summaries = [Paid(), Search(), new ListGoals.Summary(phone, new GoalProgressDto(0, 1, 0, 0, 0, 0))];
        reading.SetResult();

        host.WaitForAssertion(() =>
        {
            Assert.Empty(host.FindAll(NoGoalRow(Vat)));
            var search = host.FindComponent<GoalsBoard>().Instance.Model.Goals.Single(goal => goal.Id == SearchId.ToString());
            Assert.Empty(search.Tasks);
            Assert.False(host.Find("[data-testid='goals-board-refresh']").HasAttribute("disabled"));
        });
    }

    /// <summary>A detach draws the row off its goal at once, back under No goal while the
    /// shell's candidates hold it.</summary>
    [Fact]
    public void A_detached_item_leaves_its_goal_before_the_reading_lands()
    {
        _goals.Summaries = [Paid(GoalItemDto.ForTask(Vat)), Search()];
        var host = Render();
        var detach = $"[data-testid='goals-board-goal-{PaidId}-detach-task:{Vat}']";
        host.WaitForAssertion(() => host.Find(detach));
        var reading = HoldTheReading();

        host.Find(detach).Click();

        host.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("VAT rate per line item", host.Find(PaidTasks).TextContent);
            Assert.NotNull(host.Find(NoGoalRow(Vat)));
        });
        Assert.Equal([(PaidId, GoalItemDto.ForTask(Vat))], _goals.Detached);

        _goals.Summaries = [Paid(), Search()];
        reading.SetResult();

        host.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("VAT rate per line item", host.Find(PaidTasks).TextContent);
            Assert.NotNull(host.Find(NoGoalRow(Vat)));
            Assert.False(host.Find("[data-testid='goals-board-refresh']").HasAttribute("disabled"));
        });
    }

    /// <summary>A goal's "New task" row: once the module has attached the task the shell
    /// created, its row shows on the goal before the reading lands.</summary>
    [Fact]
    public void A_new_task_shows_on_its_goal_once_attached_before_the_reading_lands()
    {
        var host = Render(createTask: title =>
        {
            // The shell's list holds the task once it answers; the goals reading does not yet.
            _candidates = _candidates with
            {
                Tasks = [.. _candidates.Tasks, new GoalsTaskCandidate(BankExport, title, GoalTaskStatus.ToDo, [], [], true)]
            };
            return Task.FromResult(Result.Success(BankExport));
        });
        host.WaitForAssertion(() => host.Find(PaidSearch));
        var reading = HoldTheReading();

        host.Find(PaidSearch).Input("Bank export");
        host.WaitForAssertion(() => host.Find(PaidQuickAdd));
        host.Find(PaidQuickAdd).Click();

        host.WaitForAssertion(() => Assert.Contains("Bank export", host.Find(PaidTasks).TextContent));
        Assert.Equal((PaidId, GoalItemDto.ForTask(BankExport), false), Assert.Single(_goals.Attached));

        _goals.Summaries = [Paid(GoalItemDto.ForTask(BankExport)), Search()];
        reading.SetResult();

        host.WaitForAssertion(() =>
        {
            Assert.Contains("Bank export", host.Find(PaidTasks).TextContent);
            Assert.False(host.Find("[data-testid='goals-board-refresh']").HasAttribute("disabled"));
        });
    }

    internal sealed class FakeStandUp : IQueryHandler<ReadStandUp.Query, StandUpDto>
    {
        public StandUpDto Reading { get; set; } = new(
            new IterationWindowDto(IterationLength.Week, Oct(12), Oct(16)),
            new IterationWindowDto(IterationLength.Week, Oct(19), Oct(23)),
            [
                new StandUpGoalDto(PaidId, "Customers get paid faster", Oct(30), new GoalProgressDto(9, 15, 3, 1, 2, 3), GoalStanding.AtRisk, null),
                new StandUpGoalDto(SearchId, "Devbook search ships", Oct(23), new GoalProgressDto(5, 6, 0, 0, 1, 0), GoalStanding.OnTrack, null)
            ],
            [],
            [new StandUpGroupDto(PaidId, "Customers get paid faster",
                [new StandUpItemDto(GoalAttachmentKind.PullRequest, null, "Payment status webhook", "JSdotNet/Backlog", 1357, 3, null, null)])],
            3,
            18,
            [new StandUpImpedimentDto(BankId, "Bank sample files missing", ImpedimentState.Escalated, "Account manager", 3, null, PaidId, "Customers get paid faster")],
            0);

        public int Reads { get; private set; }

        /// <summary>A reading that lands only when the test says so.</summary>
        public Task? Gate { get; set; }

        public async Task<StandUpDto> Handle(ReadStandUp.Query query, CancellationToken cancellationToken = default)
        {
            Reads++;
            if (Gate is { } gate) await gate;
            return Reading;
        }
    }

    /// <summary>The goal handlers the view sends to, and the notice it listens on, as one
    /// double: each records what it was sent and answers what the test set.</summary>
    internal sealed class FakeGoals :
        IGoalChangeNotice,
        IQueryHandler<ListGoals.Query, IReadOnlyList<ListGoals.Summary>>,
        IQueryHandler<FindGoalOf.Query, Result<GoalDto?>>,
        ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>>,
        ICommandHandler<EditGoal.Command, Result<EditGoal.Response>>,
        ICommandHandler<DeleteGoal.Command, Result>,
        ICommandHandler<MoveGoal.Command, Result>,
        ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>>,
        ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>>
    {
        private Action? _changed;

        public event Action? Changed
        {
            add { _changed += value; Listeners++; }
            remove { _changed -= value; Listeners--; }
        }

        public int Listeners { get; private set; }

        public IReadOnlyList<ListGoals.Summary> Summaries { get; set; } =
        [
            new(new GoalDto(PaidId, "Customers get paid faster", null, Oct(30), []), new GoalProgressDto(9, 15, 3, 1, 2, 3)),
            new(new GoalDto(SearchId, "Devbook search ships", null, Oct(23), []), new GoalProgressDto(5, 6, 0, 0, 1, 0))
        ];

        public (DateOnly?, DateOnly?) ListedOver { get; private set; }

        public List<GoalFields> Created { get; } = [];

        public Error? CreateFailure { get; set; }

        public List<(Guid, GoalItemDto, bool)> Attached { get; } = [];

        /// <summary>The goal that holds whatever is attached without moving it.</summary>
        public string? HeldBy { get; set; }

        /// <summary>Why every attach is refused, when set.</summary>
        public Error? AttachFailure { get; set; }

        public void RaiseChanged() => _changed?.Invoke();

        public Task<IReadOnlyList<ListGoals.Summary>> Handle(ListGoals.Query query, CancellationToken cancellationToken = default)
        {
            ListedOver = (query.WindowStart, query.WindowEnd);
            return Task.FromResult(Summaries);
        }

        /// <summary>The id the next created goal takes; a new one when unset.</summary>
        public Guid? NextId { get; set; }

        /// <summary>Told of each goal created, so a test can have the next reading hold it.</summary>
        public Action<GoalDto>? OnCreated { get; set; }

        public Task<Result<CreateGoal.Response>> Handle(CreateGoal.Command command, CancellationToken cancellationToken = default)
        {
            Created.Add(new GoalFields(command.Title, command.Outcome, command.DueDate));
            if (CreateFailure is { } error) return Task.FromResult<Result<CreateGoal.Response>>(Result.Failure<CreateGoal.Response>(error));

            var goal = new GoalDto(NextId ?? Guid.NewGuid(), command.Title, command.Outcome, command.DueDate, []);
            OnCreated?.Invoke(goal);
            return Task.FromResult<Result<CreateGoal.Response>>(new CreateGoal.Response(goal));
        }

        /// <summary>Each attach and detach is answered after a yield, as the module's file
        /// write is, so what the view draws between the answer and the reading after it shows.</summary>
        public bool AnswersLater { get; set; }

        public async Task<Result<AttachToGoal.Response>> Handle(AttachToGoal.Command command, CancellationToken cancellationToken = default)
        {
            Attached.Add((command.GoalId, command.Item, command.MoveFromOtherGoal));
            WrittenUnder.Add(ChangeContext.Current);
            if (AnswersLater) await Task.Yield();
            if (AttachFailure is { } refused) return Result.Failure<AttachToGoal.Response>(refused);

            return HeldBy is { } other && !command.MoveFromOtherGoal
                ? Result.Failure<AttachToGoal.Response>(GoalsErrors.ItemInOtherGoal(other))
                : new AttachToGoal.Response(new GoalDto(command.GoalId, "Customers get paid faster", null, Oct(30), [new GoalAttachmentDto(command.Item, Oct(19))]));
        }

        /// <summary>The goal titled <see cref="HeldBy"/>, the one a refused attach names.</summary>
        public Task<Result<GoalDto?>> Handle(FindGoalOf.Query query, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success<GoalDto?>(Summaries.FirstOrDefault(summary => summary.Goal.Title == HeldBy)?.Goal));

        public List<(Guid, GoalFields)> Edited { get; } = [];

        /// <summary>The change set current at each edit and attach (local ADR 0086 §8).</summary>
        public List<ChangeSet?> WrittenUnder { get; } = [];

        public Error? EditFailure { get; set; }

        public List<Guid> Deleted { get; } = [];

        public List<(Guid, GoalItemDto)> Detached { get; } = [];

        public Error? WriteFailure { get; set; }

        public Task<Result<EditGoal.Response>> Handle(EditGoal.Command command, CancellationToken cancellationToken = default)
        {
            Edited.Add((command.GoalId, new GoalFields(command.Title, command.Outcome, command.DueDate)));
            WrittenUnder.Add(ChangeContext.Current);
            return Task.FromResult<Result<EditGoal.Response>>(EditFailure is { } error
                ? Result.Failure<EditGoal.Response>(error)
                : new EditGoal.Response(new GoalDto(command.GoalId, command.Title, command.Outcome, command.DueDate, [])));
        }

        public List<(Guid, int)> Moved { get; } = [];

        public Error? MoveFailure { get; set; }

        public Task<Result> Handle(MoveGoal.Command command, CancellationToken cancellationToken = default)
        {
            Moved.Add((command.GoalId, command.ToIndex));
            return Task.FromResult(MoveFailure is { } error ? Result.Failure(error) : Result.Success());
        }

        public Task<Result> Handle(DeleteGoal.Command command, CancellationToken cancellationToken = default)
        {
            Deleted.Add(command.GoalId);
            return Task.FromResult(WriteFailure is { } error ? Result.Failure(error) : Result.Success());
        }

        public async Task<Result<DetachFromGoal.Response>> Handle(DetachFromGoal.Command command, CancellationToken cancellationToken = default)
        {
            Detached.Add((command.GoalId, command.Item));
            if (AnswersLater) await Task.Yield();
            return WriteFailure is { } error
                ? Result.Failure<DetachFromGoal.Response>(error)
                : new DetachFromGoal.Response(new GoalDto(command.GoalId, "Customers get paid faster", null, Oct(30), []));
        }

        /// <summary>Registers this double under every interface it answers.</summary>
        public void AddTo(IServiceCollection services)
        {
            services.AddSingleton<IGoalChangeNotice>(this);
            services.AddSingleton<IQueryHandler<ListGoals.Query, IReadOnlyList<ListGoals.Summary>>>(this);
            services.AddSingleton<IQueryHandler<FindGoalOf.Query, Result<GoalDto?>>>(this);
            services.AddSingleton<ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>>>(this);
            services.AddSingleton<ICommandHandler<EditGoal.Command, Result<EditGoal.Response>>>(this);
            services.AddSingleton<ICommandHandler<DeleteGoal.Command, Result>>(this);
            services.AddSingleton<ICommandHandler<MoveGoal.Command, Result>>(this);
            services.AddSingleton<ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>>>(this);
            services.AddSingleton<ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>>>(this);
        }
    }

    /// <summary>The impediment handlers the view sends to, and the notice it listens on.</summary>
    internal sealed class FakeImpediments :
        IImpedimentChangeNotice,
        ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>>,
        ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>>,
        ICommandHandler<EditImpedimentNote.Command, Result<EditImpedimentNote.Response>>,
        ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>>,
        ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>>
    {
        private Action? _changed;

        public event Action? Changed
        {
            add { _changed += value; Listeners++; }
            remove { _changed -= value; Listeners--; }
        }

        public int Listeners { get; private set; }

        public List<(Guid, ImpedimentState, string?)> Moves { get; } = [];

        /// <summary>The change set current at each move (local ADR 0086 §8).</summary>
        public List<ChangeSet?> WrittenUnder { get; } = [];

        public Error? Failure { get; set; }

        /// <summary>A save that completes only when the test says so.</summary>
        public Task? Gate { get; set; }

        /// <summary>Raise Changed from inside the save, as the module does.</summary>
        public bool RaiseOnMove { get; set; }

        public void RaiseChanged() => _changed?.Invoke();

        public async Task<Result<MoveImpediment.Response>> Handle(MoveImpediment.Command command, CancellationToken cancellationToken = default)
        {
            Moves.Add((command.ImpedimentId, command.State, command.With));
            WrittenUnder.Add(ChangeContext.Current);
            if (Gate is { } gate) await gate;
            if (Failure is { } error) return Result.Failure<MoveImpediment.Response>(error);

            if (RaiseOnMove) _changed?.Invoke();
            return new MoveImpediment.Response(new ImpedimentDto(
                command.ImpedimentId, "Bank sample files missing", command.State, command.With, null, null, null,
                [new ImpedimentStateChangeDto(command.State, Oct(19), command.With)], []));
        }

        public List<ImpedimentFields> Raises { get; } = [];

        public Task<Result<RaiseImpediment.Response>> Handle(RaiseImpediment.Command command, CancellationToken cancellationToken = default)
        {
            Raises.Add(new ImpedimentFields(command.Title, command.HoldsBack, command.Note));
            return Task.FromResult<Result<RaiseImpediment.Response>>(Failure is { } error
                ? Result.Failure<RaiseImpediment.Response>(error)
                : new RaiseImpediment.Response(new ImpedimentDto(
                    OtherId, command.Title ?? string.Empty, ImpedimentState.New, null, null, null, command.Note,
                    [new ImpedimentStateChangeDto(ImpedimentState.New, Oct(19), null)], command.HoldsBack ?? [])));
        }

        public List<(Guid, string?)> Notes { get; } = [];

        public Task<Result<EditImpedimentNote.Response>> Handle(EditImpedimentNote.Command command, CancellationToken cancellationToken = default)
        {
            Notes.Add((command.ImpedimentId, command.Note));
            return Task.FromResult<Result<EditImpedimentNote.Response>>(Failure is { } error
                ? Result.Failure<EditImpedimentNote.Response>(error)
                : new EditImpedimentNote.Response(new ImpedimentDto(
                    command.ImpedimentId, "Bank sample files missing", ImpedimentState.Escalated, "Account manager", null, null, command.Note,
                    [new ImpedimentStateChangeDto(ImpedimentState.Escalated, Oct(15), "Account manager")], [])));
        }

        public List<(Guid, HeldBackItemDto)> HoldBacks { get; } = [];

        public List<(Guid, HeldBackItemDto)> Releases { get; } = [];

        public Task<Result<HoldBackItem.Response>> Handle(HoldBackItem.Command command, CancellationToken cancellationToken = default)
        {
            HoldBacks.Add((command.ImpedimentId, command.Item));
            return Task.FromResult<Result<HoldBackItem.Response>>(Linked(command.ImpedimentId, [command.Item]) switch
            {
                Ok<ImpedimentDto>(var linked) => new HoldBackItem.Response(linked),
                Failure failure => failure,
            });
        }

        public Task<Result<ReleaseItem.Response>> Handle(ReleaseItem.Command command, CancellationToken cancellationToken = default)
        {
            Releases.Add((command.ImpedimentId, command.Item));
            return Task.FromResult<Result<ReleaseItem.Response>>(Linked(command.ImpedimentId, []) switch
            {
                Ok<ImpedimentDto>(var released) => new ReleaseItem.Response(released),
                Failure failure => failure,
            });
        }

        private Result<ImpedimentDto> Linked(Guid impedimentId, IReadOnlyList<HeldBackItemDto> items) =>
            Failure is { } error
                ? Result.Failure<ImpedimentDto>(error)
                : new ImpedimentDto(
                    impedimentId, "Bank sample files missing", ImpedimentState.Escalated, "Account manager", null, null, null,
                    [new ImpedimentStateChangeDto(ImpedimentState.Escalated, Oct(15), "Account manager")], items);

        /// <summary>Registers this double under every interface it answers.</summary>
        public void AddTo(IServiceCollection services)
        {
            services.AddSingleton<IImpedimentChangeNotice>(this);
            services.AddSingleton<ICommandHandler<RaiseImpediment.Command, Result<RaiseImpediment.Response>>>(this);
            services.AddSingleton<ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>>>(this);
            services.AddSingleton<ICommandHandler<EditImpedimentNote.Command, Result<EditImpedimentNote.Response>>>(this);
            services.AddSingleton<ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>>>(this);
            services.AddSingleton<ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>>>(this);
        }
    }

    internal sealed class FakeIterationSettings : IIterationSettings
    {
        private Action? _changed;

        public event Action? Changed
        {
            add { _changed += value; Listeners++; }
            remove { _changed -= value; Listeners--; }
        }

        public int Listeners { get; private set; }

        public IterationLength Length { get; private set; } = IterationLength.Week;

        public DateOnly? TwoWeekStart { get; set; }

        public DateOnly? SetOn { get; private set; }

        /// <summary>Each write, in the order it was made.</summary>
        public List<string> Writes { get; } = [];

        public void RaiseChanged() => _changed?.Invoke();

        public void SetLength(IterationLength length, DateOnly today)
        {
            Length = length;
            SetOn = today;
            Writes.Add($"length {length}");
        }

        public void SetTwoWeekStart(DateOnly start)
        {
            TwoWeekStart = start;
            Writes.Add($"start {start:yyyy-MM-dd}");
        }
    }

    internal sealed class FakePullRequests : IGoalPullRequestReader
    {
        public List<IReadOnlyList<PullRequestRefDto>> Asked { get; } = [];

        public Task<IReadOnlyList<GoalPullRequestDto>> ReadAsync(IReadOnlyList<PullRequestRefDto> pullRequests, CancellationToken cancellationToken = default)
        {
            Asked.Add(pullRequests);
            IReadOnlyList<GoalPullRequestDto> read =
            [
                .. pullRequests.Select(pull => new GoalPullRequestDto(
                    pull.Repository, pull.Number, LinkedPullRequestState.Open, null,
                    new GoalPullRequestChecksDto(9, 0, 5, []), new GoalPullRequestApprovalsDto(1, 2)))
            ];
            return Task.FromResult(read);
        }
    }
}
