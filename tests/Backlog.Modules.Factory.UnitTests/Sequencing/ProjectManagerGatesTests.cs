using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Gates;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// A gate goes to the project manager first (local ADR 0094 §17): while one is checked in for the
/// run's repository, Personal Validation is held for one of its ticks — the stand-in not yet
/// asked — and unanswered it routes as before. The project manager decides it only inside the
/// person's queue approval, answered as a stand-in's delegated answer (local ADR 0094 §26); a
/// fixer's gate, which no queued work carries, and every other gate are refused.
/// </summary>
public sealed class ProjectManagerGatesTests
{
    private const string Alias = "example";
    private const string Repository = "JSdotNet/Example";
    private const string Worktree = @"D:\Repos\Example";
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(5);

    private static readonly Guid Entry = Guid.Parse("d1f0ad3c-4a8e-4b8f-9d44-2a6b8f1c0e01");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeConfigurations _configurations = new();
    private readonly FakeAutonomy _autonomy = new();
    private readonly InMemoryRunStore _runs = new();
    private readonly FakeWorkspace _workspace = new();
    private readonly FakeRunRecords _records = new();
    private readonly FakeReviewer _reviewer = new();
    private readonly FakeNotices _notices = new();
    private readonly FakeProjectManagers _managers = new();
    private readonly SwitchableGateFacts _facts = new();
    private readonly FakeSpend _spend = new();
    private readonly InMemoryLoopRegister _loops;
    private readonly FactorySequencing _sequencing;

    public ProjectManagerGatesTests()
    {
        _loops = new InMemoryLoopRegister(_time);
        _configurations.Hold(Alias, SequencerFixtures.DefaultLanes);
        _sequencing = new FactorySequencing(
            _configurations, _autonomy, _runs, _workspace, _records, new FakeEntries(), _reviewer, _time,
            new SequencerWaitOptions(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)),
            notices: _notices,
            gateFacts: _facts,
            openPullRequests: new FakeOpenPullRequests { Count = 0 },
            projectManagers: _managers,
            spend: _spend);
        _facts.Facts.Readings[FactGates.PrChecks] = FactReading.Clear("Pull request #12's checks pass.");
    }

    /// <summary>An ask is a gate the lane added to ask the person: it is never held.</summary>
    [Fact]
    public async Task With_a_project_manager_checked_in_an_ask_is_asked_at_once_and_never_held()
    {
        _managers.Ticks[Repository] = Tick;
        await AtAskAsync();

        Assert.True((await WaitAsync("spec-approval"))["pending"]!.GetValue<bool>());

        Assert.Single(_notices.Asks);
        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
    }

    [Fact]
    public async Task With_a_project_manager_checked_in_personal_validation_is_held_for_its_tick()
    {
        _managers.Ticks[Repository] = Tick;
        await WalkToValidationAsync();
        await WaitAsync("personal-validation");

        var held = (await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray();
        Assert.Equal("personal-validation", Assert.Single(held)!["gate"]!.GetValue<string>());

        _time.Advance(Tick);

        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
    }

    /// <summary>The stage report that would ask the person reads the hold first: until the
    /// project manager's tick from the run's arrival, then nothing.</summary>
    [Fact]
    public async Task Personal_validations_hold_reads_until_the_project_managers_tick_from_the_runs_arrival()
    {
        _managers.Ticks[Repository] = Tick;
        await WalkToValidationAsync();
        var reached = _runs.Find("run-1")!.GateReachedAt!.Value;

        Assert.Equal(reached + Tick, await _sequencing.PersonalValidationHoldAsync("run-1", Cancellation));

        _time.Advance(Tick);

        Assert.Null(await _sequencing.PersonalValidationHoldAsync("run-1", Cancellation));
    }

    [Fact]
    public async Task A_run_with_no_project_manager_checked_in_or_not_at_personal_validation_reads_no_hold()
    {
        await WalkToValidationAsync();

        Assert.Null(await _sequencing.PersonalValidationHoldAsync("run-1", Cancellation));
        Assert.Null(await _sequencing.PersonalValidationHoldAsync("run-unknown", Cancellation));
    }

    /// <summary>The person's "Approve or revise" question held back for the project
    /// manager is asked once its hold ends with the gate undecided, and only once.</summary>
    [Fact]
    public async Task Personal_validation_whose_hold_ended_undecided_is_asked_of_the_person_once()
    {
        _managers.Ticks[Repository] = Tick;
        await WalkToValidationAsync();
        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());
        Assert.Empty(_records.AskedHeld);

        _time.Advance(Tick);
        await WaitAsync("personal-validation");
        await WaitAsync("personal-validation");

        Assert.Equal(("D:\\Repos\\Example", "run-1"), Assert.Single(_records.AskedHeld));
    }

    /// <summary>A gate the project manager decided inside its hold is never asked of the person.</summary>
    [Theory]
    [InlineData("approve")]
    [InlineData("revise")]
    [InlineData("decline")]
    public async Task Personal_validation_the_project_manager_decided_is_never_asked_of_the_person(string decision)
    {
        await AtValidationWithApprovalAsync();
        await _sequencing.DecideGateAsync("run-1", "personal-validation", decision, "Every criterion holds.", GateDecider.ProjectManager(Repository), Cancellation);

        _time.Advance(Tick);
        await WaitAsync("personal-validation");
        await _sequencing.ReleaseHeldValidationsAsync(Cancellation);

        Assert.Empty(_records.AskedHeld);
    }

    /// <summary>With no hold the question was never held back, so nothing is asked again.</summary>
    [Fact]
    public async Task Personal_validation_with_no_project_manager_checked_in_has_nothing_held_to_ask()
    {
        await WalkToValidationAsync();

        await WaitAsync("personal-validation");
        await _sequencing.ReleaseHeldValidationsAsync(Cancellation);

        Assert.Empty(_records.AskedHeld);
    }

    /// <summary>A session that stopped waiting on the gate still reaches the person: the watch
    /// asks once for a hold that ended undecided.</summary>
    [Fact]
    public async Task The_watch_asks_the_person_once_for_a_hold_that_ended_while_nothing_waited()
    {
        _managers.Ticks[Repository] = Tick;
        await WalkToValidationAsync();
        await _sequencing.PersonalValidationHoldAsync("run-1", Cancellation);
        await _sequencing.ReleaseHeldValidationsAsync(Cancellation);
        Assert.Empty(_records.AskedHeld);

        _time.Advance(Tick);

        Assert.Equal(1, await _sequencing.ReleaseHeldValidationsAsync(Cancellation));
        Assert.Equal(0, await _sequencing.ReleaseHeldValidationsAsync(Cancellation));
        await WaitAsync("personal-validation");
        Assert.Single(_records.AskedHeld);
    }

    /// <summary>An ask the run's record could not settle — its publish failed — is asked again at
    /// the next look, and no more once it settled.</summary>
    [Fact]
    public async Task A_held_question_whose_ask_did_not_settle_is_asked_again_at_the_next_look()
    {
        _managers.Ticks[Repository] = Tick;
        _records.UnsettledAsks = 1;
        await WalkToValidationAsync();
        await _sequencing.PersonalValidationHoldAsync("run-1", Cancellation);
        _time.Advance(Tick);

        Assert.Equal(0, await _sequencing.ReleaseHeldValidationsAsync(Cancellation));
        Assert.Equal(1, await _sequencing.ReleaseHeldValidationsAsync(Cancellation));
        await WaitAsync("personal-validation");

        Assert.Equal(2, _records.AskedHeld.Count);
    }

    /// <summary>The gate's report reads no hold, so it asks the person itself.</summary>
    [Fact]
    public async Task A_project_manager_that_decides_no_gates()
    {
        await ProjectManagerChecksInAsync(decidesGates: false);
        await WalkToValidationAsync();

        Assert.Null(await _sequencing.PersonalValidationHoldAsync("run-1", Cancellation));
        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
    }

    [Fact]
    public async Task A_project_manager_that_stops_deciding_gates()
    {
        await AtHeldValidationAsync();

        await ProjectManagerChecksInAsync(decidesGates: false);

        Assert.Equal((Worktree, "run-1"), Assert.Single(_records.AskedHeld));
        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
    }

    /// <summary>A second no, the run's own wait, the watch and the tick it was held for ask nothing more.</summary>
    [Fact]
    public async Task A_released_gate_is_asked_of_the_person_once()
    {
        await AtHeldValidationAsync();
        await ProjectManagerChecksInAsync(decidesGates: false);

        await ProjectManagerChecksInAsync(decidesGates: false);
        await WaitAsync("personal-validation");
        _time.Advance(Tick);
        await _sequencing.ReleaseHeldValidationsAsync(Cancellation);

        Assert.Single(_records.AskedHeld);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_decision_by_a_project_manager_that_decides_no_gates_is_refused(bool heldBefore)
    {
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        if (heldBefore) await AtHeldValidationAsync();
        await ProjectManagerChecksInAsync(decidesGates: false);
        if (!heldBefore) await WalkToValidationAsync();

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.hold_ended", refusal.Code);
        Assert.Contains(
            heldBefore ? "hold on the 'personal-validation' gate ended at 2026-12-15T09:00:00" : "no project manager that decides gates was checked in when the run reached it",
            refusal.Message, StringComparison.Ordinal);
        Assert.Empty(_records.Recorded);
    }

    [Fact]
    public async Task Another_repositorys_gate_stays_held_when_a_project_manager_stops_deciding_gates()
    {
        await AtHeldValidationAsync();

        await ProjectManagerChecksInAsync(decidesGates: false, session: "pm-other", repository: "JSdotNet/Other");

        Assert.Single((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
        Assert.Empty(_records.AskedHeld);
    }

    [Fact]
    public async Task A_project_manager_that_answers_no_questions_still_gets_the_gates()
    {
        await AtHeldValidationAsync();

        await ProjectManagerChecksInAsync(answersQuestions: false);

        Assert.Single((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
        Assert.Empty(_records.AskedHeld);
    }

    /// <summary>An ask that did not settle — a publish that failed, or a report still on its way
    /// when the hold was released — is made again by the next look, whichever comes first.</summary>
    [Theory]
    [InlineData("check-in")]
    [InlineData("wait")]
    [InlineData("watch")]
    public async Task A_released_gate_whose_ask_did_not_settle_is_asked_again_by_the_next_look(string look)
    {
        _records.UnsettledAsks = 1;
        await AtHeldValidationAsync();
        await ProjectManagerChecksInAsync(decidesGates: false);

        await (look switch
        {
            "check-in" => ProjectManagerChecksInAsync(decidesGates: false),
            "wait" => WaitAsync("personal-validation"),
            _ => _sequencing.ReleaseHeldValidationsAsync(Cancellation),
        });
        await _sequencing.ReleaseHeldValidationsAsync(Cancellation);

        Assert.Equal(2, _records.AskedHeld.Count);
    }

    [Fact]
    public async Task A_gate_already_decided_asks_nothing_when_the_project_manager_stops_deciding_gates()
    {
        await AtHeldValidationAsync();
        await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, Cancellation);

        await ProjectManagerChecksInAsync(decidesGates: false);

        Assert.Empty(_records.AskedHeld);
    }

    [Fact]
    public async Task With_the_factory_flag_off_a_check_in_releases_no_gate()
    {
        await AtHeldValidationAsync();

        await ProjectManagerChecksInAsync(decidesGates: false, factory: false);

        Assert.Empty(_records.AskedHeld);
    }

    [Fact]
    public async Task With_no_project_manager_checked_in_an_ask_is_asked_at_once()
    {
        await AtAskAsync();

        await WaitAsync("spec-approval");

        Assert.Single(_notices.Asks);
        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
    }

    [Fact]
    public async Task At_factory_the_stand_in_waits_out_the_hold_and_answers_after_it()
    {
        _managers.Ticks[Repository] = Tick;
        _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = AutonomyLevel.Factory };
        _workspace.StackConfig = """{ "policy": { "autonomy.ceiling": "dark" } }""";
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", "Approved.", ChecksGreen: true);
        await WalkToValidationAsync();

        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());
        Assert.Equal(0, _reviewer.Asked);

        _time.Advance(Tick);

        Assert.Equal("stand-in", (await WaitAsync("personal-validation"))["by"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_project_manager_decides_a_gate_of_queued_work_as_delegated()
    {
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("plan +orchestrator-pm-roles", new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.FromHours(2)));
        await WalkToValidationAsync();

        var answer = await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", "Every criterion of the entry holds.", GateDecider.ProjectManager(Repository), Cancellation);

        AssertDelegated(answer, "approve", "plan +orchestrator-pm-roles", "2026-12-15T10:00:00.0000000+02:00", "anthropic", "claude-opus-5-5");
        Assert.Equal(SequencerSteps.ByProjectManager, _runs.Find("run-1")!.Decisions["personal-validation"].By);
        Assert.Equal(
            "project manager, under your queue approval (plan +orchestrator-pm-roles): Every criterion of the entry holds.",
            answer["note"]!.GetValue<string>());
        var (approval, note) = Assert.Single(_records.Recorded);
        Assert.Equal("approved", approval);
        Assert.StartsWith("by: project-manager — project manager, under your queue approval", note, StringComparison.Ordinal);

        // Recorded on the run's record, it is never read back as the person's own answer.
        var reached = _runs.Find("run-1")!.GateReachedAt;
        Assert.Null(FactorySequencing.PersonAnswer(new RunApproval("approved", note, _time.GetUtcNow(), null, null), reached));
    }

    [Fact]
    public async Task The_project_managers_decision_on_a_fixers_gate_is_refused_and_the_gate_stays_the_persons()
    {
        _managers.Ticks[Repository] = Tick;
        await WalkToValidationAsync();

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.not_queued_work", refusal.Code);
        Assert.Empty(_records.Recorded);
        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());
        Assert.Equal("session", (await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, Cancellation))["by"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_project_manager_decides_only_its_own_repositorys_gates()
    {
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await WalkToValidationAsync();

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager("JSdotNet/Other"), Cancellation));

        Assert.Equal("sequencer.not_its_repository", refusal.Code);
    }

    [Fact]
    public async Task Inside_its_hold_the_project_manager_decides_the_gate_it_was_given()
    {
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await WalkToValidationAsync();
        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());

        _time.Advance(Tick - TimeSpan.FromSeconds(1));
        var answer = await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager(Repository), Cancellation);

        AssertDelegated(answer, "approve", "entry");
    }

    /// <summary>The project manager is asked first for one tick (local ADR 0094 §17): once the hold
    /// has ended the gate is the person's, so a late decision is refused, saying to pass it on, and
    /// the gate still takes the person's answer.</summary>
    [Fact]
    public async Task Once_its_hold_has_ended_the_project_managers_decision_is_refused_and_the_gate_stays_the_persons()
    {
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await WalkToValidationAsync();
        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());

        _time.Advance(Tick);
        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.hold_ended", refusal.Code);
        Assert.Contains("pass it on to the person", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(_records.Recorded);
        Assert.Equal("session", (await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, Cancellation))["by"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_gate_reached_with_no_project_manager_checked_in_is_never_the_project_managers()
    {
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await WalkToValidationAsync();
        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());

        // A project manager that checks in after the gate went to the person takes nothing back.
        _managers.Ticks[Repository] = Tick;
        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.hold_ended", refusal.Code);
    }

    /// <summary>The hold runs from the run's arrival at the gate, not from the first look at it: a
    /// decision no wait or list came before is held to the same hold (local ADR 0094 §17).</summary>
    [Fact]
    public async Task A_decision_after_the_hold_is_refused_though_nothing_had_looked_at_the_gate()
    {
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await WalkToValidationAsync();

        _time.Advance(Tick);
        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.hold_ended", refusal.Code);
        Assert.Empty(_records.Recorded);
    }

    /// <summary>A gate no project manager was checked in for is the person's, looked at or not.</summary>
    [Fact]
    public async Task A_decision_with_no_project_manager_checked_in_is_refused_though_nothing_had_looked_at_the_gate()
    {
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await WalkToValidationAsync();

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.hold_ended", refusal.Code);
    }

    /// <summary>With every check the app can know passing — the run's own checks, the pull
    /// request's, no protected path or decision record, the spend inside budget and cap — the
    /// approval is recorded as delegated, with the provider and model that judged it.</summary>
    [Fact]
    public async Task With_every_check_passing_the_project_managers_approve_is_recorded_delegated_with_its_judge()
    {
        await AtValidationWithApprovalAsync();

        var answer = await ApproveAsync(GateDecider.ProjectManager(Repository, "openai", "gpt-6"));

        AssertDelegated(answer, "approve", "entry", provider: "openai", model: "gpt-6");
        Assert.StartsWith(GateDecider.DelegatedNote, answer["note"]!.GetValue<string>(), StringComparison.Ordinal);
        var recorded = _runs.Find("run-1")!.Decisions["personal-validation"];
        Assert.Equal(("openai", "gpt-6"), (recorded.Provider, recorded.Model));
        Assert.Equal(FactGates.PrChecks, Assert.Single(_facts.Facts.Asked).Kind);
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_while_the_runs_own_checks_fail()
    {
        await AtValidationWithApprovalAsync();
        var run = _runs.Find("run-1")!;
        run.PhaseOutcomes["phase-build-test"] = "red";
        _runs.Save(run);

        await AssertPassedOnAsync("sequencer.checks_not_green", "Build & Test reported red");
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_while_the_pull_requests_checks_are_not_green()
    {
        await AtValidationWithApprovalAsync();
        _facts.Facts.Readings[FactGates.PrChecks] = FactReading.Holds("Pull request #12 has a failing check.");

        await AssertPassedOnAsync("sequencer.checks_not_green", "Pull request #12 has a failing check.");
    }

    /// <summary>Checks still running, or no pull request open yet, are not a red check: the refusal
    /// says so, so the project manager can try again within its hold.</summary>
    [Theory]
    [InlineData("Pull request #12's checks are still running.")]
    [InlineData("No open pull request has the head feature/x yet.")]
    public async Task The_project_managers_approve_is_refused_as_pending_while_the_pull_requests_checks_have_not_answered(string reason)
    {
        await AtValidationWithApprovalAsync();
        _facts.Facts.Readings[FactGates.PrChecks] = FactReading.Waiting(reason);

        await AssertPassedOnAsync("sequencer.checks_pending", reason);
        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => ApproveAsync(GateDecider.ProjectManager(Repository)));
        Assert.Contains("Try again within the hold", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>An approval gate is one the lane added to ask the person: the engine takes no
    /// delegated answer there, so every decision of a project manager's is refused.</summary>
    [Theory]
    [InlineData("approve")]
    [InlineData("revise")]
    [InlineData("decline")]
    public async Task The_project_managers_decision_on_an_approval_gate_is_refused_and_the_gate_stays_the_persons(string decision)
    {
        await AtPlanApprovalWithApprovalAsync();

        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
        await AssertThePersonsAsync("plan-approval", decision);
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_the_pull_requests_checks_cannot_be_read()
    {
        await AtValidationWithApprovalAsync();
        _facts.Throws = true;

        await AssertPassedOnAsync("sequencer.unread_fact", "pull request's checks");
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_the_change_touches_an_always_protected_path()
    {
        await AtValidationWithApprovalAsync();
        _workspace.Changed = ["src/App.cs", ".github/workflows/ci.yml"];

        await AssertPassedOnAsync("sequencer.protected_path", ".github/workflows/ci.yml");
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_the_change_touches_a_path_the_record_protects()
    {
        _autonomy.Record = AutonomyRecord.Default(Alias) with { ProtectedPaths = ["src/Secrets/**"] };
        await AtValidationWithApprovalAsync();
        _workspace.Changed = ["src/Secrets/Keys.cs"];

        await AssertPassedOnAsync("sequencer.protected_path", "src/Secrets/Keys.cs");
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_the_change_touches_a_decision_record()
    {
        await AtValidationWithApprovalAsync();
        _workspace.Changed = ["src/App.cs", ".devbook/arc42/adr/0099-a-decision.md"];

        await AssertPassedOnAsync("sequencer.decision_record", ".devbook/arc42/adr/0099-a-decision.md");
    }

    [Fact]
    public async Task The_project_managers_approve_is_taken_when_the_change_touches_only_specs_of_the_devbook()
    {
        await AtValidationWithApprovalAsync();
        _workspace.Changed = ["src/App.cs", ".devbook/domain/work/requirements.md", ".devbook/domain/work/domain.plan.invariants.md"];

        var answer = await ApproveAsync(GateDecider.ProjectManager(Repository));

        Assert.Equal("approve", answer["decision"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_for_a_spec_lane_run_that_touches_specs_alone()
    {
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, "flow-spec", FactoryConfigurationFile.Path, "c1", Entry, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "domain", Cancellation);
        foreach (var (step, outcome) in new[] { ("drafting", "drafted"), ("check-review", "passed"), ("ready", "ready") })
        {
            await _sequencing.CompleteStepAsync("run-1", step, outcome, null, null, Cancellation);
        }

        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());
        _workspace.Changed = [".devbook/domain/work/requirements.md"];

        await AssertPassedOnAsync("sequencer.decision_record", "spec lane");
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_the_change_set_cannot_be_read()
    {
        await AtValidationWithApprovalAsync();
        _workspace.Changed = null;

        await AssertPassedOnAsync("sequencer.unread_fact", "change set");
    }

    [Fact]
    public async Task A_run_started_with_no_target_branch_reads_it_again_when_its_approve_comes()
    {
        // A worktree cut with no upstream and, before its starter wrote one, no gh-merge-base.
        _workspace.Branches = new RunBranches(null, "main");
        await AtValidationWithApprovalAsync();

        _workspace.Branches = new RunBranches("main", "main");
        var answer = await ApproveAsync(GateDecider.ProjectManager(Repository));

        Assert.Equal("approve", answer["decision"]!.GetValue<string>());
        Assert.Equal("main", _runs.Find("run-1")!.TargetBranch);
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_while_the_run_has_no_readable_target_branch()
    {
        _workspace.Branches = new RunBranches(null, "main");
        await AtValidationWithApprovalAsync();

        await AssertPassedOnAsync("sequencer.unread_fact", "change set");
        Assert.Null(_runs.Find("run-1")!.TargetBranch);
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_once_the_days_budget_is_spent()
    {
        await AtValidationWithApprovalAsync();
        _spend.Reading = new AgentSpendReading(BudgetReached: true, CapReached: false);

        await AssertPassedOnAsync("sequencer.limit_reached", "daily token budget");
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_once_the_entry_has_spent_its_cap()
    {
        await AtValidationWithApprovalAsync();
        _spend.Reading = new AgentSpendReading(BudgetReached: false, CapReached: true);

        await AssertPassedOnAsync("sequencer.limit_reached", "per-item cap");
        Assert.Equal(Entry, _spend.AskedFor);
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_the_spend_cannot_be_read()
    {
        await AtValidationWithApprovalAsync();
        _spend.Reading = null;

        await AssertPassedOnAsync("sequencer.unread_fact", "spend");
    }

    /// <summary>The checks hold back an approval only: sending the change back, or declining it,
    /// is never refused for them.</summary>
    [Fact]
    public async Task The_project_managers_revise_is_not_held_back_by_a_failing_check()
    {
        await AtValidationWithApprovalAsync();
        _workspace.Changed = [".github/workflows/ci.yml"];
        _spend.Reading = null;

        var answer = await _sequencing.DecideGateAsync("run-1", "personal-validation", "revise", "The workflow change is the person's.", GateDecider.ProjectManager(Repository), Cancellation);

        AssertDelegated(answer, "revise", "entry");
    }

    /// <summary>The queueing is kept on the run's record, so a later wait answers the same.</summary>
    [Fact]
    public async Task A_later_wait_answers_the_delegated_decision_again()
    {
        await AtValidationWithApprovalAsync();
        var decided = await ApproveAsync(GateDecider.ProjectManager(Repository));

        // The queue forgets the request; the recorded decision does not.
        _managers.Approvals.Clear();
        var waited = await WaitAsync("personal-validation");

        Assert.Equal(decided.ToJsonString(), waited.ToJsonString());
        AssertDelegated(waited, "approve", "entry");
    }

    /// <summary>A decision a run kept before the queueing was recorded still reads, and claims no
    /// delegation it cannot show.</summary>
    [Fact]
    public async Task A_decision_kept_without_its_queueing_still_reads_and_is_not_delegated()
    {
        await AtValidationWithApprovalAsync();
        var run = _runs.Find("run-1")!;
        run.Decisions["personal-validation"] = new GateDecision("approve", "Ok", null, null, SequencerSteps.ByProjectManager, "openai", "gpt-6", _time.GetUtcNow());
        _runs.Save(run);

        var answer = await WaitAsync("personal-validation");

        Assert.Equal(("approve", "project-manager"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.False(answer.ContainsKey("delegated"));
    }

    [Fact]
    public async Task The_persons_the_sessions_and_the_factory_stand_ins_answers_never_carry_delegated()
    {
        await AtValidationWithApprovalAsync();
        var session = await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, Cancellation);
        var run = _runs.Find("run-1")!;

        foreach (var by in new[] { SequencerSteps.ByPerson, SequencerSteps.ByStandIn })
        {
            run.Decisions["personal-validation"] = new GateDecision("approve", "Ok", null, null, by, "openai", "gpt-6", _time.GetUtcNow());
            _runs.Save(run);
            var answer = await WaitAsync("personal-validation");

            Assert.Equal(by, answer["by"]!.GetValue<string>());
            Assert.False(answer.ContainsKey("delegated"));
        }

        Assert.Equal("session", session["by"]!.GetValue<string>());
        Assert.False(session.ContainsKey("delegated"));
    }

    /// <summary>The runner echoes a delegated answer onto the run's record; it is no person's.</summary>
    [Theory]
    [InlineData("approved")]
    [InlineData("rejected")]
    public async Task The_runners_echo_of_a_delegated_answer_is_never_the_persons(string decision)
    {
        await AtValidationWithApprovalAsync();
        _records.Record = _records.Record! with
        {
            Approval = new RunApproval(
                decision, "by: stand-in, delegated — project-manager, anthropic claude-opus-5-5, queued entry at 2026-12-15T09:00:00Z", _time.GetUtcNow(), null, null),
        };

        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());
    }

    /// <summary>What it names wins, its session's fills the rest, and a provider other than its
    /// session's never borrows the session's model.</summary>
    [Theory]
    [InlineData(null, null, "anthropic", "claude-opus-5-5", "anthropic", "claude-opus-5-5")]
    [InlineData(null, "claude-sonnet-5-5", "anthropic", "claude-opus-5-5", "anthropic", "claude-sonnet-5-5")]
    [InlineData("anthropic", null, "anthropic", "claude-opus-5-5", "anthropic", "claude-opus-5-5")]
    [InlineData("openai", "gpt-6", null, null, "openai", "gpt-6")]
    [InlineData("openai", null, "anthropic", "claude-opus-5-5", null, null)]
    [InlineData(null, null, "anthropic", null, null, null)]
    [InlineData(null, "gpt-6", null, null, null, null)]
    public void The_judge_is_what_the_project_manager_names_else_its_sessions(
        string? provider, string? model, string? ownProvider, string? ownModel, string? judgedProvider, string? judgedModel)
    {
        var judge = FactorySequencing.JudgeOf(GateDecider.ProjectManager(Repository, provider, model), new ProjectManagerSession(ownProvider, ownModel, false));

        Assert.Equal((judgedProvider, judgedModel), (judge?.Provider, judge?.Model));
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("revise")]
    public async Task A_decision_whose_judge_is_unknown_is_refused(string decision)
    {
        await AtValidationWithApprovalAsync();
        _managers.Session = new ProjectManagerSession(null, null, WorkedOnRun: false);

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", decision, null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.judge_unknown", refusal.Code);
        Assert.False(_runs.Find("run-1")!.Decisions.ContainsKey("personal-validation"));
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_its_own_session_worked_on_the_run()
    {
        await AtValidationWithApprovalAsync();
        _managers.Session = new ProjectManagerSession("anthropic", "claude-opus-5-5", WorkedOnRun: true);

        await AssertPassedOnAsync("sequencer.judge_not_independent", "worked on this run");
    }

    [Fact]
    public async Task The_project_managers_approve_is_refused_when_its_independence_cannot_be_read()
    {
        await AtValidationWithApprovalAsync();
        _managers.Session = new ProjectManagerSession("anthropic", "claude-opus-5-5", WorkedOnRun: null);

        await AssertPassedOnAsync("sequencer.unread_fact", "independent of the build");
    }

    /// <summary>The engine takes no delegated answer at Manual, so recording one would leave the
    /// gate decided and the run parked: it is the person's at once.</summary>
    [Fact]
    public async Task At_manual_personal_validation_is_never_held_and_the_project_managers_decision_is_refused()
    {
        _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = AutonomyLevel.Manual };
        await AtValidationWithApprovalAsync();

        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
        await AssertPassedOnAsync("sequencer.gate_is_the_persons", "Manual");
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("revise")]
    [InlineData("decline")]
    public async Task The_project_managers_decision_on_an_ask_is_refused_and_the_gate_stays_the_persons(string decision)
    {
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await AtAskAsync();

        await AssertThePersonsAsync("spec-approval", decision);
    }

    /// <summary>The person's answer reaches the run's record before anything waits on the gate
    /// again; the project manager's decision never replaces it.</summary>
    [Fact]
    public async Task A_person_who_answered_first_keeps_the_gate_from_the_project_manager()
    {
        await AtValidationWithApprovalAsync();
        _managers.OnSession = () => _records.Record = _records.Record! with
        {
            Approval = new RunApproval("rejected", "Split the migration.", _time.GetUtcNow(), "revise", null),
        };

        var answer = await ApproveAsync(GateDecider.ProjectManager(Repository));

        Assert.Equal(("revise", "person"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.Null(answer["delegated"]);
        Assert.Empty(_records.Recorded);
    }

    [Fact]
    public async Task A_level_lowered_to_manual_while_the_gate_is_judged_leaves_it_the_persons()
    {
        await AtValidationWithApprovalAsync();
        _managers.OnSession = () => _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = AutonomyLevel.Manual };

        await AssertPassedOnAsync("sequencer.gate_is_the_persons", "Manual");
    }

    [Fact]
    public async Task A_decision_judged_on_an_earlier_visit_of_the_gate_is_refused()
    {
        await AtValidationWithApprovalAsync();
        _managers.OnSession = () =>
        {
            var run = _runs.Find("run-1")!;
            run.GateReachedAt = _time.GetUtcNow() + TimeSpan.FromMinutes(1);
            _runs.Save(run);
        };

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => ApproveAsync(GateDecider.ProjectManager(Repository)));

        Assert.Equal("sequencer.not_at_gate", refusal.Code);
        Assert.Empty(_records.Recorded);
    }

    private async Task AtValidationWithApprovalAsync()
    {
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        await WalkToValidationAsync();
        Assert.True((await WaitAsync("personal-validation"))["pending"]!.GetValue<bool>());
        _facts.Facts.Asked.Clear();
    }

    private Task<JsonObject> ApproveAsync(GateDecider decider) =>
        _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", "Every criterion holds.", decider, Cancellation);

    /// <summary>The approve is refused with <paramref name="code"/>, naming <paramref name="why"/>
    /// and saying to pass the gate on; nothing is recorded, and the gate still takes the
    /// person's answer.</summary>
    private async Task AssertPassedOnAsync(string code, string why)
    {
        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => ApproveAsync(GateDecider.ProjectManager(Repository)));

        Assert.Equal(code, refusal.Code);
        Assert.Contains(why, refusal.Message, StringComparison.Ordinal);
        Assert.Contains("pass it on to the person", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(_records.Recorded);
        Assert.False(_runs.Find("run-1")!.Decisions.ContainsKey("personal-validation"));
    }

    private async Task AssertThePersonsAsync(string gate, string decision)
    {
        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", gate, decision, null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.gate_is_the_persons", refusal.Code);
        Assert.Contains("Pass it on to the person", refusal.Message, StringComparison.Ordinal);
        Assert.Equal("session", (await _sequencing.DecideGateAsync("run-1", gate, decision, null, Cancellation))["by"]!.GetValue<string>());
    }

    /// <summary>Stands the run at Personal Validation, its hold for a checked-in project manager read.</summary>
    private async Task AtHeldValidationAsync()
    {
        await ProjectManagerChecksInAsync();
        await WalkToValidationAsync();
        Assert.NotNull(await _sequencing.PersonalValidationHoldAsync("run-1", Cancellation));
    }

    /// <summary>What <c>check_in</c> does for a project manager: records it, then releases what is
    /// held of the gates it says no to.</summary>
    private async Task ProjectManagerChecksInAsync(
        bool answersQuestions = true, bool decidesGates = true, string session = "pm-1", string repository = Repository, bool factory = true)
    {
        _managers.CheckedIn ??= new SessionProjectManagerGates(() => new LoopRegisterProjectManagerPresence(_loops, _time), () => null, surface: null);
        var checkIn = new LoopCheckIn(session, LoopKind.ProjectManager, LoopActivity.Listening, (int)Tick.TotalMinutes, LoopHeldWork.None, _time.GetUtcNow())
        {
            Repository = repository,
            AnswersQuestions = answersQuestions,
            DecidesGates = decidesGates,
        };
        await _loops.CheckInAsync(checkIn, Cancellation);

        var features = new FakeAppFeatureSettings(FactoryFeatures.Factory);
        features.SetEnabled(FactoryFeatures.Factory, factory);
        IProjectManagerHolds holds = new FactoryGateHolds(_sequencing, features);
        if (!checkIn.Takes(holds.Duty)) await holds.ReleaseAsync(repository, Cancellation);
    }

    /// <summary>The engine's shape of a delegated answer, complete.</summary>
    private static void AssertDelegated(
        JsonObject answer, string decision, string queued, string? at = null, string provider = "anthropic", string model = "claude-opus-5-5")
    {
        Assert.Equal((decision, "stand-in"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.Equal((provider, model), (answer["provider"]!.GetValue<string>(), answer["model"]!.GetValue<string>()));
        var delegated = answer["delegated"]!.AsObject();
        Assert.Equal(["to", "queued", "at"], delegated.Select(field => field.Key));
        Assert.Equal(("project-manager", queued), (delegated["to"]!.GetValue<string>(), delegated["queued"]!.GetValue<string>()));
        Assert.Equal(at ?? "2026-12-15T09:00:00.0000000+00:00", delegated["at"]!.GetValue<string>());
    }

    private Task<JsonObject> WaitAsync(string gate) => _sequencing.WaitGateAsync("run-1", gate, Cancellation);

    private async Task WalkToValidationAsync()
    {
        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, "c1", Entry, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        foreach (var (step, outcome) in new[]
        {
            ("implement", "built"), ("review", "clean"), ("build-test", "green"), ("verify", "passed"),
            ("spec-check", "aligned"), ("ready", "ready"),
        })
        {
            await _sequencing.CompleteStepAsync("run-1", step, outcome, null, null, Cancellation);
        }
    }

    /// <summary>Stands a create run, which runs Structure, at an approval gate placed right after it, with
    /// the run's own checks unreported and no pull request open, held for a project manager under
    /// the person's queue approval.</summary>
    private async Task AtPlanApprovalWithApprovalAsync()
    {
        var configuration = JsonNode.Parse(SequencerFixtures.DefaultLanes)!.AsObject();
        var steps = configuration["lanes"]!["feature"]!["steps"]!.AsObject();
        steps["structure"]!["next"]!["structured"] = "plan-approval";
        steps["plan-approval"] = new JsonObject
        {
            ["gate"] = new JsonObject { ["kind"] = "approval", ["purpose"] = "approval" },
            ["next"] = new JsonObject { ["approve"] = "implement", ["revise"] = "scope", ["decline"] = "summary" },
        };
        _configurations.Hold(Alias, configuration.ToJsonString());
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        _facts.Facts.Readings[FactGates.PrChecks] = FactReading.Waiting("No open pull request has the head feature/x yet.");

        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, "c1", Entry, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "create", Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "structure", "structured", null, null, Cancellation);
        Assert.Equal("plan-approval", answer["gate"]!["id"]!.GetValue<string>());
        Assert.True((await WaitAsync("plan-approval"))["pending"]!.GetValue<bool>());
        _facts.Facts.Asked.Clear();
    }

    /// <summary>Stands a feature run at its first gate, made an <c>ask</c>.</summary>
    private async Task AtAskAsync()
    {
        var configuration = JsonNode.Parse(SequencerFixtures.EveryField)!.AsObject();
        configuration["lanes"]!["feature"]!["steps"]!["spec-approval"]!["gate"] = new JsonObject
        {
            ["kind"] = "notification",
            ["mode"] = "ask",
            ["text"] = "Ship the spec as drafted?",
        };
        _configurations.Hold(Alias, configuration.ToJsonString());

        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, "c1", Entry, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        Assert.Equal("spec-approval", answer["gate"]!["id"]!.GetValue<string>());
    }

    /// <summary>Project managers by repository, and the queue approval each run carries.</summary>
    private sealed class FakeProjectManagers : IProjectManagerGates
    {
        public Dictionary<string, TimeSpan> Ticks { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Reads the tick from the check-ins instead of <see cref="Ticks"/>, once set.</summary>
        public IProjectManagerGates? CheckedIn { get; set; }

        public Dictionary<string, RunQueueApproval> Approvals { get; } = new(StringComparer.Ordinal);

        public Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default) =>
            CheckedIn?.TickForAsync(repository, cancellationToken) ?? Task.FromResult(Ticks.TryGetValue(repository, out var tick) ? tick : (TimeSpan?)null);

        public Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, DateTimeOffset startedAt, CancellationToken cancellationToken = default) =>
            Task.FromResult(Approvals.GetValueOrDefault(runId));

        public ProjectManagerSession? Session { get; set; } = new("anthropic", "claude-opus-5-5", WorkedOnRun: false);

        /// <summary>Runs while the decision reads outside the lock.</summary>
        public Action? OnSession { get; set; }

        public Task<ProjectManagerSession?> SessionForAsync(string repository, string worktree, string runId, CancellationToken cancellationToken = default)
        {
            OnSession?.Invoke();
            return Task.FromResult(Session);
        }
    }

    /// <summary>The shared fact source, or one whose read fails, as a host that cannot reach
    /// GitHub does.</summary>
    private sealed class SwitchableGateFacts : IGateFacts
    {
        public FakeGateFacts Facts { get; } = new();

        public bool Throws { get; set; }

        public Task<FactReading> ReadAsync(FactGateRequest request, CancellationToken cancellationToken = default) =>
            Throws ? throw new HttpRequestException("GitHub could not be reached.") : Facts.ReadAsync(request, cancellationToken);
    }

    /// <summary>The spend as the test sets it — inside budget and cap unless it says otherwise —
    /// and the entry it was last read for.</summary>
    private sealed class FakeSpend : IAgentSpendLimits
    {
        public AgentSpendReading? Reading { get; set; } = new(BudgetReached: false, CapReached: false);

        public Guid? AskedFor { get; private set; }

        public Task<AgentSpendReading?> ReadAsync(Guid? entryId, CancellationToken cancellationToken = default)
        {
            AskedFor = entryId;
            return Task.FromResult(Reading);
        }
    }
}
