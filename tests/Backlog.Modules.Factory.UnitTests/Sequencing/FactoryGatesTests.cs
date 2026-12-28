using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sequencing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// The gates Backlog holds at run time (local ADR 0094 §2 and §26): an <c>inform</c> sent as the
/// run passes it, an <c>ask</c> held on a waiting question, a fact gate held until its fact clears
/// or its timeout parks the run with a question, a parked run resumed by a queued session once
/// its fact clears or the person says continue, and an <c>approval</c> gate held through
/// <c>wait_gate</c> until the person answers the Personal Validation question.
/// </summary>
public sealed class FactoryGatesTests
{
    private const string Alias = "example";
    private const string Repository = "JSdotNet/Example";
    private const string Worktree = @"D:\Repos\Example";

    private static readonly Guid Entry = Guid.Parse("409567ff-ce66-4c51-b6ed-6c022a9423e2");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeConfigurations _configurations = new();
    private readonly InMemoryRunStore _runs = new();
    private readonly FakeWorkspace _workspace = new();
    private readonly FakeGateFacts _facts = new();
    private readonly FakeNotices _notices = new();
    private readonly FakeResumer _resumer = new();
    private readonly FakeRunRecords _records = new();
    private readonly FactorySequencing _sequencing;

    public FactoryGatesTests()
    {
        _configurations.Hold(Alias, SequencerFixtures.EveryField);
        _sequencing = Sequencing(TimeSpan.Zero);
    }

    /// <summary>A sequencer over this suite's fakes whose <c>wait_gate</c> holds a call at most
    /// <paramref name="maxWait"/>, looking again every second of the fake clock.</summary>
    private FactorySequencing Sequencing(TimeSpan maxWait) => new(
        _configurations, new FakeAutonomy(), _runs, _workspace, _records, new FakeEntries(), new FakeReviewer(), _time,
        new SequencerWaitOptions(maxWait, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)),
        _facts, _notices, _resumer);

    /// <summary>Starts a defect run and stands it at the bug lane's <c>dependencies</c> gate.</summary>
    private async Task AtDependenciesAsync()
    {
        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, null, Entry, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "defect", Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "reproduce", "reproduced", null, null, Cancellation);
        Assert.Equal("dependencies", answer["gate"]!["id"]!.GetValue<string>());
    }

    private Task<JsonObject> WaitAsync(string gate = "dependencies") => _sequencing.WaitGateAsync("run-1", gate, Cancellation);

    private async Task ParkAsync()
    {
        await AtDependenciesAsync();
        _time.Advance(TimeSpan.FromDays(3));
        Assert.True((await WaitAsync())["parked"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_fact_gate_holds_while_its_fact_holds_and_clears_once_it_clears()
    {
        await AtDependenciesAsync();

        Assert.True((await WaitAsync())["pending"]!.GetValue<bool>());
        var request = Assert.Single(_facts.Asked);
        Assert.Equal(new FactGateRequest("dependencies", "run-1", Repository, Worktree, Entry, false), request);

        _time.Advance(TimeSpan.FromDays(1));
        _facts.Readings["dependencies"] = FactReading.Clear("Every entry it depends on is done (2).");

        var answer = await WaitAsync();
        Assert.True(answer["cleared"]!.GetValue<bool>());
        Assert.Equal("Every entry it depends on is done (2).", answer["note"]!.GetValue<string>());
        Assert.Empty(_notices.ContinueAsks);

        var next = await _sequencing.CompleteStepAsync("run-1", "dependencies", "cleared", null, null, Cancellation);
        Assert.Equal("implement", next["step"]!.GetValue<string>());
    }

    [Fact]
    public async Task At_its_timeout_a_fact_gate_parks_the_run_and_asks_the_person_once()
    {
        await AtDependenciesAsync();

        _time.Advance(TimeSpan.FromDays(3) - TimeSpan.FromSeconds(1));
        Assert.True((await WaitAsync())["pending"]!.GetValue<bool>());

        _time.Advance(TimeSpan.FromSeconds(1));
        var parked = await WaitAsync();

        Assert.True(parked["parked"]!.GetValue<bool>());
        Assert.Contains("dependencies holds.", parked["note"]!.GetValue<string>(), StringComparison.Ordinal);
        var asked = Assert.Single(_notices.ContinueAsks);
        Assert.Equal(("run-1", "dependencies", "dependencies", Entry), (asked.RunId, asked.Step, asked.Kind, asked.EntryId));

        // A second look while the fact still holds answers parked again and asks nothing more.
        Assert.True((await WaitAsync())["parked"]!.GetValue<bool>());
        Assert.Single(_notices.ContinueAsks);
        Assert.Equal("continue-1", _runs.Find("run-1")!.GateQuestions["dependencies"]);
    }

    [Fact]
    public async Task A_parked_run_whose_fact_cleared_is_resumed_by_one_queued_session()
    {
        await ParkAsync();

        Assert.Equal(0, await _sequencing.ResumeClearedAsync(Cancellation));
        Assert.Empty(_resumer.Queued);

        _facts.Readings["dependencies"] = FactReading.Clear("Every entry it depends on is done (1).");

        Assert.Equal(1, await _sequencing.ResumeClearedAsync(Cancellation));
        Assert.Equal([(Repository, Entry)], _resumer.Queued);
        Assert.Equal([("continue-1", "The fact cleared.")], _notices.Closed);

        var run = _runs.Find("run-1")!;
        Assert.Equal(_time.GetUtcNow(), run.ResumeQueuedAt);
        Assert.Equal(SequencerSteps.Cleared, run.Decisions["dependencies"].Decision);

        // Once queued, a later sweep queues nothing more, and the resumed session finds it cleared.
        Assert.Equal(0, await _sequencing.ResumeClearedAsync(Cancellation));
        Assert.True((await WaitAsync())["cleared"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_parked_run_the_person_says_to_continue_is_cleared_by_the_person_and_resumed()
    {
        await ParkAsync();

        _notices.Continues["continue-1"] = false;
        Assert.Equal(0, await _sequencing.ResumeClearedAsync(Cancellation));

        _notices.Continues["continue-1"] = true;
        Assert.Equal(1, await _sequencing.ResumeClearedAsync(Cancellation));

        var decision = _runs.Find("run-1")!.Decisions["dependencies"];
        Assert.Equal((SequencerSteps.Cleared, SequencerSteps.ByPerson), (decision.Decision, decision.By));
        Assert.Empty(_notices.Closed);
    }

    [Fact]
    public async Task A_resume_the_queue_refuses_is_noted_and_never_marked_queued()
    {
        await ParkAsync();
        _resumer.Outcome = ResumeOutcome.Refused("No session request started this run, so only the person's click can resume it.");
        _facts.Readings["dependencies"] = FactReading.Clear("Done.");

        Assert.Equal(0, await _sequencing.ResumeClearedAsync(Cancellation));

        var run = _runs.Find("run-1")!;
        Assert.Null(run.ResumeQueuedAt);
        Assert.False(run.ResumeDue);
        Assert.Equal(_resumer.Outcome.Note, run.ResumeNote);
        Assert.Equal(SequencerSteps.Cleared, run.Decisions["dependencies"].Decision);

        // Refused for good, it is not asked again.
        Assert.Equal(0, await _sequencing.ResumeClearedAsync(Cancellation));
        Assert.Equal(1, _resumer.Asked);
    }

    [Fact]
    public async Task A_resume_that_could_not_be_queued_is_asked_again_at_the_next_look()
    {
        await ParkAsync();
        _resumer.Throws = true;
        _facts.Readings["dependencies"] = FactReading.Clear("Done.");

        Assert.Equal(0, await _sequencing.ResumeClearedAsync(Cancellation));

        var run = _runs.Find("run-1")!;
        Assert.True(run.ResumeDue);
        Assert.Null(run.ResumeQueuedAt);
        Assert.Contains("unreachable", run.ResumeNote, StringComparison.Ordinal);

        _resumer.Throws = false;
        Assert.Equal(1, await _sequencing.ResumeClearedAsync(Cancellation));
        Assert.Equal([(Repository, Entry)], _resumer.Queued);
        Assert.False(_runs.Find("run-1")!.ResumeDue);
    }

    [Fact]
    public async Task A_parked_gate_a_session_cleared_itself_owes_no_resume()
    {
        await ParkAsync();
        _facts.Readings["dependencies"] = FactReading.Clear("Done.");

        // The session still waiting at the gate sees it clear first, at its next read: it is the resume.
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await WaitAsync())["cleared"]!.GetValue<bool>());

        Assert.Equal(0, await _sequencing.ResumeClearedAsync(Cancellation));
        Assert.Equal(0, _resumer.Asked);
    }

    [Fact]
    public async Task A_fact_gate_without_a_timeout_holds_and_never_parks()
    {
        // The checker refuses such a file, so no run starts on one; a run pinned on its text before
        // the rule held still walks it, and the gate holds rather than parks.
        await AtDependenciesAsync();
        var configuration = JsonNode.Parse(SequencerFixtures.EveryField)!.AsObject();
        configuration["lanes"]!["bug"]!["steps"]!["dependencies"]!["gate"]!.AsObject().Remove("timeout");
        var pinned = JsonSerializer.SerializeToNode(_runs.Find("run-1"))!.AsObject();
        pinned["Configuration"] = configuration.ToJsonString();
        _runs.Save(pinned.Deserialize<SequencerRun>()!);

        _time.Advance(TimeSpan.FromDays(365));

        Assert.True((await WaitAsync())["pending"]!.GetValue<bool>());
        Assert.Empty(_notices.ContinueAsks);
    }

    [Theory]
    [InlineData("P3D", 72.0)]
    [InlineData("PT90M", 1.5)]
    [InlineData("P1DT12H", 36.0)]
    public void A_timeout_reads_as_an_iso_8601_duration(string timeout, double hours) =>
        Assert.Equal(TimeSpan.FromHours(hours), FactorySequencing.Timeout(new JsonObject { ["timeout"] = timeout }));

    [Theory]
    [InlineData("three days")]
    [InlineData("")]
    public void A_timeout_that_does_not_read_is_no_timeout(string timeout) =>
        Assert.Null(FactorySequencing.Timeout(new JsonObject { ["timeout"] = timeout }));

    [Fact]
    public async Task An_inform_is_sent_once_as_the_run_passes_it_with_its_text()
    {
        await AtDependenciesAsync();
        _facts.Readings["dependencies"] = FactReading.Clear("Done.");
        await WaitAsync();
        await _sequencing.CompleteStepAsync("run-1", "dependencies", "cleared", null, null, Cancellation);

        foreach (var (step, outcome) in new[]
        {
            ("implement", "built"), ("review", "clean"), ("build-test", "green"), ("verify", "passed"),
            ("spec-check", "aligned"), ("ready", "ready"),
        })
        {
            await _sequencing.CompleteStepAsync("run-1", step, outcome, null, null, Cancellation);
        }

        Assert.Empty(_notices.Informed);

        // Personal Validation applies only on the default branch, so the run stands at create-pr;
        // pr-checks applies only to main and release/*, so the run passes it and the inform.
        var next = await _sequencing.CompleteStepAsync("run-1", "create-pr", "opened", null, null, Cancellation);

        Assert.Equal("report-back", next["step"]!.GetValue<string>());
        var informed = Assert.Single(_notices.Informed);
        Assert.Equal(("pr-ready", "notification inform", "Pull request ready for review"), (informed.Step, informed.Kind, informed.Text));
    }

    [Fact]
    public async Task An_ask_asks_once_and_the_persons_reply_answers_it()
    {
        await AtAskAsync();

        Assert.True((await WaitAsync("spec-approval"))["pending"]!.GetValue<bool>());
        Assert.True((await WaitAsync("spec-approval"))["pending"]!.GetValue<bool>());
        var asked = Assert.Single(_notices.Asks);
        Assert.Equal(("spec-approval", "notification ask", "Ship the spec as drafted?"), (asked.Step, asked.Kind, asked.Text));

        _notices.Replies["ask-1"] = new GateReply(SequencerSteps.Decline, "Not yet.");

        var answer = await WaitAsync("spec-approval");
        Assert.Equal(("decline", "Not yet.", "person"), (answer["decision"]!.GetValue<string>(), answer["note"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));

        var next = await _sequencing.CompleteStepAsync("run-1", "spec-approval", "decline", null, null, Cancellation);
        Assert.Equal("summary", next["step"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_ask_decided_in_chat_is_the_sessions_answer_and_withdraws_its_question()
    {
        await AtAskAsync();
        await WaitAsync("spec-approval");

        var answer = await _sequencing.DecideGateAsync("run-1", "spec-approval", "approve", "Go.", Cancellation);

        Assert.Equal(("approve", "session"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.Equal([("ask-1", "Answered in the session.")], _notices.Closed);

        // A reply that arrives later loses to the first answer.
        _notices.Replies["ask-1"] = new GateReply(SequencerSteps.Decline, null);
        Assert.Equal("approve", (await WaitAsync("spec-approval"))["decision"]!.GetValue<string>());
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

        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, null, Entry, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        Assert.Equal("spec-approval", answer["gate"]!["id"]!.GetValue<string>());
    }
    // ------------------------------------------------------------------ approval through wait_gate

    /// <summary>Starts a feature run into the default branch and stands it at the feature lane's
    /// <c>spec-approval</c> gate, an <c>approval</c> that applies there.</summary>
    private async Task AtSpecApprovalAsync()
    {
        _workspace.Branches = new RunBranches("main", "main");
        await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, null, Entry, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        _time.Advance(TimeSpan.FromMinutes(1));
        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        Assert.Equal("spec-approval", answer["gate"]!["id"]!.GetValue<string>());
        Assert.Equal("approval", answer["gate"]!["kind"]!.GetValue<string>());
    }

    /// <summary>The person's answer to the Personal Validation question, decided
    /// <paramref name="ago"/> before now, as the run's record keeps it.</summary>
    private void PersonAnswers(string decision, string choice, string? note, TimeSpan ago = default) =>
        _records.Record = _records.Record! with { Approval = new RunApproval(decision, note, _time.GetUtcNow() - ago, choice, null) };

    [Fact]
    public async Task An_approval_gate_is_pending_until_the_person_approves_and_wait_gate_answers_it_by_person()
    {
        await AtSpecApprovalAsync();

        var pending = await _sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation);
        Assert.True(pending["pending"]!.GetValue<bool>());

        _time.Advance(TimeSpan.FromMinutes(5));
        PersonAnswers("approved", "approve", "Looks right.");
        var answer = await _sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation);

        Assert.Equal("approve", answer["decision"]!.GetValue<string>());
        Assert.Equal("person", answer["by"]!.GetValue<string>());
        Assert.Equal("approve", answer["choice"]!.GetValue<string>());
        Assert.Equal("Looks right.", answer["note"]!.GetValue<string>());

        var next = await _sequencing.CompleteStepAsync("run-1", "spec-approval", "approve", null, null, Cancellation);
        Assert.Equal("implement", next["together"]![0]!["step"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_revise_at_an_approval_gate_answers_revise_with_the_persons_words_and_goes_back_to_scope()
    {
        await AtSpecApprovalAsync();
        _time.Advance(TimeSpan.FromMinutes(5));

        PersonAnswers("rejected", "revise", "Split the spec in two.");
        var answer = await _sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation);

        Assert.Equal("revise", answer["decision"]!.GetValue<string>());
        Assert.Equal("person", answer["by"]!.GetValue<string>());
        Assert.Equal("Split the spec in two.", answer["note"]!.GetValue<string>());

        var next = await _sequencing.CompleteStepAsync("run-1", "spec-approval", "revise", null, null, Cancellation);
        Assert.Equal("scope", next["step"]!.GetValue<string>());
    }

    /// <summary>Only an answer given after the run reached the gate counts: one from before — an
    /// earlier round's — leaves it pending.</summary>
    [Fact]
    public async Task An_answer_given_before_the_run_reached_the_approval_gate_does_not_count()
    {
        await AtSpecApprovalAsync();
        PersonAnswers("approved", "approve", "An earlier round.", ago: TimeSpan.FromSeconds(30));

        var answer = await _sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation);

        Assert.True(answer["pending"]!.GetValue<bool>());
        Assert.False(_runs.Find("run-1")!.Decisions.ContainsKey("spec-approval"));
    }

    /// <summary><c>wait_gate</c> long-polls: one call holds on the fake clock and answers once the
    /// person does, and with nobody answering it gives up at its limit with
    /// <c>{ pending: true }</c> — no real seconds pass.</summary>
    [Fact]
    public async Task Wait_gate_holds_one_call_until_the_person_answers_or_its_limit_runs_out()
    {
        var sequencing = Sequencing(TimeSpan.FromSeconds(50));
        await AtSpecApprovalAsync();

        var (unanswered, waited) = await AdvanceUntilAsync(sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation));
        Assert.True(unanswered["pending"]!.GetValue<bool>());
        Assert.True(waited >= TimeSpan.FromSeconds(50), $"wait_gate gave up after {waited}, before its 50 seconds.");

        var answering = sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation);
        _time.Advance(TimeSpan.FromSeconds(1));
        PersonAnswers("approved", "approve-follow-up", "Ship it; file the rest.");
        var (answered, took) = await AdvanceUntilAsync(answering);

        Assert.Equal("approve", answered["decision"]!.GetValue<string>());
        Assert.Equal("approve-follow-up", answered["choice"]!.GetValue<string>());
        Assert.Equal("person", answered["by"]!.GetValue<string>());
        Assert.True(took < TimeSpan.FromSeconds(50));
    }

    [Fact]
    public async Task One_wait_at_a_decision_gate_opens_one_watch_however_often_it_looks()
    {
        var sequencing = Sequencing(TimeSpan.FromSeconds(50));
        await AtSpecApprovalAsync();
        var readsBefore = _records.Reads;

        var (answer, _) = await AdvanceUntilAsync(sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation));

        Assert.True(answer["pending"]!.GetValue<bool>());
        Assert.Equal(1, _records.Watches);
        Assert.Equal(readsBefore, _records.Reads);
        Assert.True(_records.WatchReads > 1, $"The wait read its watch {_records.WatchReads} time(s).");
    }

    [Fact]
    public async Task A_wait_at_a_fact_gate_opens_no_watch()
    {
        await AtDependenciesAsync();

        Assert.True((await WaitAsync())["pending"]!.GetValue<bool>());

        Assert.Equal(0, _records.Watches);
    }

    [Fact]
    public async Task A_wait_at_an_ask_opens_no_watch()
    {
        await AtAskAsync();

        Assert.True((await WaitAsync("spec-approval"))["pending"]!.GetValue<bool>());

        Assert.Equal(0, _records.Watches);
    }

    [Fact]
    public async Task Another_runs_step_finishes_while_a_wait_is_reading_its_own_record()
    {
        await AtSpecApprovalAsync();
        await _sequencing.StartAsync(Worktree, "run-2", Repository, Alias, null, FactoryConfigurationFile.Path, null, null, null, Cancellation);
        var waiting = await HeldWaitAsync();

        var next = await FinishedAsync(_sequencing.CompleteStepAsync("run-2", "update-base", "updated", null, null, Cancellation));

        Assert.Equal("scope", next["step"]!.GetValue<string>());
        Assert.False(waiting.IsCompleted);
        _records.Release();
        Assert.True((await waiting)["pending"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_decision_recorded_while_a_wait_reads_the_record_is_the_answer()
    {
        await AtSpecApprovalAsync();
        _time.Advance(TimeSpan.FromMinutes(5));
        PersonAnswers("rejected", "reject", "Too late.");
        var waiting = await HeldWaitAsync();

        await FinishedAsync(_sequencing.DecideGateAsync("run-1", "spec-approval", "approve", "Go.", Cancellation));
        _records.Release();
        var answer = await waiting;

        Assert.Equal(("approve", "session"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.Equal(SequencerSteps.BySession, _runs.Find("run-1")!.Decisions["spec-approval"].By);
    }

    [Fact]
    public async Task An_answer_read_before_the_run_came_back_to_the_gate_is_not_recorded_on_the_new_visit()
    {
        await AtSpecApprovalAsync();
        _time.Advance(TimeSpan.FromMinutes(5));
        PersonAnswers("approved", "approve", "The earlier visit's.");
        var waiting = await HeldWaitAsync();

        _time.Advance(TimeSpan.FromMinutes(5));
        var back = _runs.Find("run-1")!;
        back.GateReachedAt = _time.GetUtcNow();
        _runs.Save(back);
        _records.Release();

        Assert.Contains("pending", await waiting);
        Assert.False(_runs.Find("run-1")!.Decisions.ContainsKey("spec-approval"));
    }

    [Fact]
    public async Task An_answer_read_before_the_run_left_the_gate_is_not_recorded()
    {
        await AtSpecApprovalAsync();
        _time.Advance(TimeSpan.FromMinutes(5));
        PersonAnswers("rejected", "reject", "Too late.");
        var waiting = await HeldWaitAsync();

        await FinishedAsync(_sequencing.DecideGateAsync("run-1", "spec-approval", "approve", "Go.", Cancellation));
        await FinishedAsync(_sequencing.CompleteStepAsync("run-1", "spec-approval", "approve", null, null, Cancellation));
        _records.Release();

        Assert.Contains("pending", await waiting);
        Assert.NotEqual(SequencerSteps.ByPerson, _runs.Find("run-1")!.Decisions.GetValueOrDefault("spec-approval")?.By);
    }

    [Fact]
    public async Task A_persons_answer_the_watch_missed_wins_over_the_stand_ins()
    {
        var reviewer = new FakeReviewer { Answer = new StandInReview(true, "openai", "gpt-6", null, ChecksGreen: true) };
        var sequencing = await AtFactoryValidationAsync(TimeSpan.Zero, reviewer);
        _time.Advance(TimeSpan.FromMinutes(1));
        _records.FullRecord = _records.Record! with { Approval = new RunApproval("rejected", "No.", _time.GetUtcNow(), null, null) };
        var readsBefore = _records.Reads;

        var answer = await sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation);

        Assert.Equal(("decline", "person"), (answer["decision"]!.GetValue<string>(), answer["by"]!.GetValue<string>()));
        Assert.Equal(SequencerSteps.ByPerson, _runs.Find("run-1")!.Decisions["personal-validation"].By);
        Assert.Equal(1, reviewer.Asked);
        Assert.Equal(readsBefore + 1, _records.Reads);
    }

    [Fact]
    public async Task A_wait_whose_stand_in_has_no_answer_reads_the_record_only_through_its_watch()
    {
        var reviewer = new FakeReviewer();
        var sequencing = await AtFactoryValidationAsync(TimeSpan.FromSeconds(50), reviewer);
        var readsBefore = _records.Reads;

        var (answer, _) = await AdvanceUntilAsync(sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation));

        Assert.True(answer["pending"]!.GetValue<bool>());
        Assert.True(reviewer.Asked > 0, "The stand-in was never asked.");
        Assert.True(_records.WatchReads > 1, $"The wait read its watch {_records.WatchReads} time(s).");
        Assert.Equal(readsBefore, _records.Reads);
    }

    /// <summary>Stands a feature run of the default lanes at Personal Validation, at Factory,
    /// where <paramref name="reviewer"/> stands in for the person.</summary>
    private async Task<FactorySequencing> AtFactoryValidationAsync(TimeSpan maxWait, FakeReviewer reviewer)
    {
        _configurations.Hold(Alias, SequencerFixtures.DefaultLanes);
        _workspace.StackConfig = """{ "policy": { "autonomy.ceiling": "dark" } }""";
        var autonomy = new FakeAutonomy { Record = AutonomyRecord.Default(Alias) with { Level = AutonomyLevel.Factory, Switches = new AutonomySwitches() } };
        var sequencing = new FactorySequencing(
            _configurations, autonomy, _runs, _workspace, _records, new FakeEntries(), reviewer, _time,
            new SequencerWaitOptions(maxWait, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)),
            _facts, _notices, _resumer, openPullRequests: new FakeOpenPullRequests { Count = 0 });

        await sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, null, Entry, null, Cancellation);
        await sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        foreach (var (step, outcome) in new[]
        {
            ("implement", "built"), ("review", "clean"), ("build-test", "green"), ("verify", "passed"),
            ("spec-check", "aligned"), ("ready", "ready"),
        })
        {
            await sequencing.CompleteStepAsync("run-1", step, outcome, null, null, Cancellation);
        }

        Assert.Equal("personal-validation", _runs.Find("run-1")!.Current);
        return sequencing;
    }

    /// <summary>One <c>wait_gate</c> call at <c>spec-approval</c>, stopped inside its read of
    /// <c>run-1</c>'s record until the test releases it.</summary>
    private async Task<Task<JsonObject>> HeldWaitAsync()
    {
        _records.Hold("run-1");
        var waiting = _sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation);
        await Polling.WaitUntilAsync(() => Task.FromResult(_records.HeldReads == 1), () => "The wait never read the run's record.");
        return waiting;
    }

    /// <summary>The call's answer, failing the test when a held read keeps it from finishing.</summary>
    private static async Task<JsonObject> FinishedAsync(Task<JsonObject> call)
    {
        await Polling.WaitUntilAsync(() => Task.FromResult(call.IsCompleted), () => "The call did not finish while another call was reading a record.");
        return await call;
    }

    /// <summary>Moves the fake clock a second at a time until <paramref name="wait"/> answers,
    /// and answers its answer and how far the clock moved; a few real milliseconds between steps
    /// let the poll register its next look.</summary>
    private async Task<(JsonObject Answer, TimeSpan Waited)> AdvanceUntilAsync(Task<JsonObject> wait)
    {
        var start = _time.GetUtcNow();

        for (var step = 0; step < 120 && !wait.IsCompleted; step++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), Cancellation);
            if (!wait.IsCompleted) _time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.True(wait.IsCompleted, "wait_gate did not answer within 120 seconds of the fake clock.");
        return (await wait, _time.GetUtcNow() - start);
    }
}
