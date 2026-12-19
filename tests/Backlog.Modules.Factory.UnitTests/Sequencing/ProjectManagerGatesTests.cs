using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Sequencing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// A gate goes to the project manager first (local ADR 0080 §3): while one is checked in for the
/// run's repository, a decision gate is held for one of its ticks — its <c>ask</c> not yet asked,
/// the stand-in not yet asked — and unanswered it routes as before. The project manager decides a
/// gate only inside the person's queue approval, recorded as delegated; a fixer's gate, which no
/// queued work carries, is refused.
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
    private readonly FactorySequencing _sequencing;

    public ProjectManagerGatesTests()
    {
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

    [Fact]
    public async Task With_a_project_manager_checked_in_an_ask_is_held_for_its_tick_then_asked()
    {
        _managers.Ticks[Repository] = Tick;
        await AtAskAsync();

        Assert.True((await WaitAsync("spec-approval"))["pending"]!.GetValue<bool>());
        Assert.Empty(_notices.Asks);

        var held = (await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray();
        Assert.Equal("spec-approval", Assert.Single(held)!["gate"]!.GetValue<string>());

        _time.Advance(Tick);

        Assert.True((await WaitAsync("spec-approval"))["pending"]!.GetValue<bool>());
        Assert.Single(_notices.Asks);
        Assert.Empty((await _sequencing.ListHeldGatesAsync(Repository, Cancellation))["gates"]!.AsArray());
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
        _managers.Approvals["run-1"] = new RunQueueApproval("plan +orchestrator-pm-roles", _time.GetUtcNow().AddHours(-1));
        await WalkToValidationAsync();

        var answer = await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", "Every criterion of the entry holds.", GateDecider.ProjectManager(Repository), Cancellation);

        Assert.Equal(("approve", "project-manager"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.Null(_runs.Find("run-1")!.Decisions["personal-validation"].Provider);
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

        Assert.Equal("project-manager", answer["by"]!.GetValue<string>());
    }

    /// <summary>The project manager is asked first for one tick (local ADR 0080 §3): once the hold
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
    /// decision no wait or list came before is held to the same hold (local ADR 0080 §3).</summary>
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

        Assert.Equal(("approve", "project-manager"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.StartsWith(GateDecider.DelegatedNote, answer["note"]!.GetValue<string>(), StringComparison.Ordinal);
        var recorded = _runs.Find("run-1")!.Decisions["personal-validation"];
        Assert.Equal(("openai", "gpt-6"), (recorded.Provider, recorded.Model));
        Assert.Equal(("openai", "gpt-6"), (answer["provider"]!.GetValue<string>(), answer["model"]!.GetValue<string>()));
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

    /// <summary>An approval gate a lane places mid-lane — after Plan, long before the ready check —
    /// stands before any build or pull request: the merge checks are Personal Validation's, so
    /// they never hold its approval back.</summary>
    [Fact]
    public async Task The_project_managers_approve_on_an_approval_gate_mid_lane_is_not_held_to_the_merge_checks()
    {
        await AtPlanApprovalWithApprovalAsync();

        var answer = await _sequencing.DecideGateAsync("run-1", "plan-approval", "approve", "The plan holds.", GateDecider.ProjectManager(Repository), Cancellation);

        Assert.Equal(("approve", "project-manager"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.Empty(_facts.Facts.Asked);
    }

    /// <summary>Mid-lane, a protected path in the change still sends the approval to the person.</summary>
    [Fact]
    public async Task The_project_managers_approve_on_an_approval_gate_mid_lane_is_refused_on_a_protected_path()
    {
        await AtPlanApprovalWithApprovalAsync();
        _workspace.Changed = [".github/workflows/ci.yml"];

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "plan-approval", "approve", null, GateDecider.ProjectManager(Repository), Cancellation));

        Assert.Equal("sequencer.protected_path", refusal.Code);
        Assert.False(_runs.Find("run-1")!.Decisions.ContainsKey("plan-approval"));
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
    public async Task The_project_managers_approve_is_refused_when_the_change_set_cannot_be_read()
    {
        await AtValidationWithApprovalAsync();
        _workspace.Changed = null;

        await AssertPassedOnAsync("sequencer.unread_fact", "change set");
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

        Assert.Equal(("revise", "project-manager"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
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

    private Task<JsonObject> WaitAsync(string gate) => _sequencing.WaitGateAsync("run-1", gate, Cancellation);

    private async Task WalkToValidationAsync()
    {
        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, "c1", Entry, Cancellation);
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

    /// <summary>Stands a create run, which plans, at an approval gate placed right after Plan, with
    /// the run's own checks unreported and no pull request open, held for a project manager under
    /// the person's queue approval.</summary>
    private async Task AtPlanApprovalWithApprovalAsync()
    {
        var configuration = JsonNode.Parse(SequencerFixtures.DefaultLanes)!.AsObject();
        var steps = configuration["lanes"]!["feature"]!["steps"]!.AsObject();
        steps["plan"]!["next"]!["planned"] = "plan-approval";
        steps["plan-approval"] = new JsonObject
        {
            ["gate"] = new JsonObject { ["kind"] = "approval", ["purpose"] = "approval" },
            ["next"] = new JsonObject { ["approve"] = "implement", ["revise"] = "scope", ["decline"] = "summary" },
        };
        _configurations.Hold(Alias, configuration.ToJsonString());
        _managers.Ticks[Repository] = Tick;
        _managers.Approvals["run-1"] = new RunQueueApproval("entry", _time.GetUtcNow());
        _facts.Facts.Readings[FactGates.PrChecks] = FactReading.Waiting("No open pull request has the head feature/x yet.");

        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, "c1", Entry, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "create", Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "plan", "planned", null, null, Cancellation);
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

        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, "c1", Entry, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        Assert.Equal("spec-approval", answer["gate"]!["id"]!.GetValue<string>());
    }

    /// <summary>Project managers by repository, and the queue approval each run carries.</summary>
    private sealed class FakeProjectManagers : IProjectManagerGates
    {
        public Dictionary<string, TimeSpan> Ticks { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, RunQueueApproval> Approvals { get; } = new(StringComparer.Ordinal);

        public Task<TimeSpan?> TickForAsync(string repository, CancellationToken cancellationToken = default) =>
            Task.FromResult(Ticks.TryGetValue(repository, out var tick) ? tick : (TimeSpan?)null);

        public Task<RunQueueApproval?> ApprovalOfAsync(string repository, string worktree, string runId, Guid? entryId, DateTimeOffset startedAt, CancellationToken cancellationToken = default) =>
            Task.FromResult(Approvals.GetValueOrDefault(runId));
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
