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
    private readonly FactorySequencing _sequencing;

    public ProjectManagerGatesTests()
    {
        _configurations.Hold(Alias, SequencerFixtures.DefaultLanes);
        _sequencing = new FactorySequencing(
            _configurations, _autonomy, _runs, _workspace, _records, new FakeEntries(), _reviewer, _time,
            new SequencerWaitOptions(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)),
            notices: _notices,
            openPullRequests: new FakeOpenPullRequests { Count = 0 },
            projectManagers: _managers);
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
}
