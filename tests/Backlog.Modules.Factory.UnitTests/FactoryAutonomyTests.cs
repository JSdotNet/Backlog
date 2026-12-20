using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The autonomy record and its level change of local ADR 0094 §22 and §24: the default record,
/// raising one level at a time behind Windows Hello and refused while a precondition is
/// missing, lowering at once, and the settings beside the level.
/// </summary>
public sealed class FactoryAutonomyTests
{
    private const string Repository = "JSdotNet/Backlog";

    private static readonly AutonomyRepositoryFacts AllMet = new(AutonomyLevel.Dark, RequiredPullRequestChecks: true, BranchProtection: true);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private readonly InMemoryAutonomyStore _store = new();
    private readonly FakeFacts _facts = new();
    private readonly FakeConsent _consent = new();
    private readonly FactoryAutonomy _autonomy;

    public FactoryAutonomyTests()
    {
        _autonomy = new FactoryAutonomy(_store, _facts, _consent, _time);
    }

    /// <summary>The record with a daily budget and a protected path: what Factory and Dark need
    /// of the record itself.</summary>
    private void ReadyForFactory()
    {
        HoldPolicy(new AutonomyLimits(DailyBudget: "2M tokens"));
        _autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");
    }

    /// <summary>The record's own policy, as one kept from before the policy moved into the file,
    /// or a replica, holds it — what a repository with no file read goes by.</summary>
    private void HoldPolicy(AutonomyLimits limits, InMemoryAutonomyStore? store = null) =>
        (store ?? _store).Update(Repository, held => (held ?? AutonomyRecord.Default(Repository)) with { Limits = limits });

    [Fact]
    public void A_repository_with_nothing_saved_reads_the_default_record()
    {
        var record = _autonomy.Get(Repository);

        Assert.Equal(AutonomyLevel.Assisted, record.Level);
        Assert.Equal(new AutonomyLimits(null, null, 5, 5, 5, 3), record.Limits);
        Assert.Equal(new AutonomySwitches(true, true, true, 10), record.Switches);
        Assert.Equal(new AutonomyReviewer("other-than-builder", "wait"), record.Reviewer);
        Assert.False(record.AutoMerge);
        Assert.Empty(record.ProtectedPaths);
        Assert.Equal(FactoryConfigurationIds.For(Repository, FactoryConfigurationIds.AutonomyKind), record.Id);
        Assert.NotEqual(FactoryConfigurationIds.For(Repository), record.Id);
        Assert.Equal(0, _store.Writes);
    }

    [Fact]
    public async Task Raising_goes_one_level_after_windows_hello()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        _time.Advance(TimeSpan.FromMinutes(1));

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.Raised, result.Outcome);
        Assert.Equal(AutonomyLevel.Factory, result.Record.Level);
        Assert.Equal(AutonomyLevel.Factory, _autonomy.Get(Repository).Level);
        Assert.Equal("Job", result.Record.By);
        Assert.Equal(_time.GetUtcNow(), result.Record.UpdatedAt);
        var asked = Assert.Single(_consent.Asked);
        Assert.Contains("assisted to factory", asked, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Raising_asks_windows_hello_every_time_never_a_remembered_confirmation()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;

        await _autonomy.RaiseAsync(Repository, "Job", Cancellation);
        await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(2, _consent.Asked.Count);
        Assert.Equal(0, _consent.RememberedAsks);
        Assert.Equal(AutonomyLevel.Dark, _autonomy.Get(Repository).Level);
    }

    [Fact]
    public async Task Raising_from_manual_to_assisted_needs_only_the_ceiling()
    {
        _autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");
        _facts.Answer = AutonomyRepositoryFacts.Unknown;

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.Raised, result.Outcome);
        Assert.Equal(AutonomyLevel.Assisted, result.Record.Level);
        Assert.Equal([AutonomyPrecondition.Ceiling], result.Preconditions!.Checks.Select(check => check.Precondition));
    }

    [Theory]
    [InlineData(AutonomyPrecondition.DailyBudget)]
    [InlineData(AutonomyPrecondition.RequiredPullRequestChecks)]
    [InlineData(AutonomyPrecondition.BranchProtection)]
    [InlineData(AutonomyPrecondition.ProtectedPaths)]
    [InlineData(AutonomyPrecondition.Ceiling)]
    public async Task Raising_to_factory_is_refused_without_asking_while_a_precondition_is_missing(AutonomyPrecondition missing)
    {
        HoldPolicy(new AutonomyLimits(DailyBudget: missing == AutonomyPrecondition.DailyBudget ? null : "2M tokens"));
        _autonomy.SaveProtectedPaths(Repository, missing == AutonomyPrecondition.ProtectedPaths ? [] : ["src/payments/**"], "Job");
        _facts.Answer = new AutonomyRepositoryFacts(
            missing == AutonomyPrecondition.Ceiling ? AutonomyLevel.Assisted : AutonomyLevel.Dark,
            missing != AutonomyPrecondition.RequiredPullRequestChecks,
            missing != AutonomyPrecondition.BranchProtection);

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.PreconditionMissing, result.Outcome);
        Assert.Equal([missing], result.Preconditions!.Missing);
        Assert.Equal(AutonomyLevel.Assisted, _autonomy.Get(Repository).Level);
        Assert.Empty(_consent.Asked);
    }

    [Fact]
    public async Task A_fact_that_could_not_be_read_counts_as_missing()
    {
        ReadyForFactory();
        _facts.Answer = AutonomyRepositoryFacts.Unknown;

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.PreconditionMissing, result.Outcome);
        Assert.Equal(
            [AutonomyPrecondition.Ceiling, AutonomyPrecondition.RequiredPullRequestChecks, AutonomyPrecondition.BranchProtection],
            result.Preconditions!.Missing);
        Assert.Null(result.Preconditions.Ceiling);
    }

    [Fact]
    public async Task The_ceiling_caps_dark_once_factory_is_reached()
    {
        ReadyForFactory();
        _facts.Answer = AllMet with { Ceiling = AutonomyLevel.Factory };

        Assert.Equal(AutonomyChangeOutcome.Raised, (await _autonomy.RaiseAsync(Repository, "Job", Cancellation)).Outcome);
        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.PreconditionMissing, result.Outcome);
        Assert.Equal([AutonomyPrecondition.Ceiling], result.Preconditions!.Missing);
        Assert.Equal(AutonomyLevel.Factory, _autonomy.Get(Repository).Level);
    }

    [Fact]
    public async Task Nothing_is_above_dark()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        await _autonomy.RaiseAsync(Repository, "Job", Cancellation);
        await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.AtTop, result.Outcome);
        Assert.Equal(2, _consent.Asked.Count);
    }

    [Theory]
    [InlineData(UserConsentOutcome.Declined, AutonomyChangeOutcome.ConsentDeclined)]
    [InlineData(UserConsentOutcome.NotAvailable, AutonomyChangeOutcome.ConsentUnavailable)]
    public async Task A_raise_windows_hello_did_not_confirm_writes_nothing(UserConsentOutcome answer, AutonomyChangeOutcome expected)
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        _consent.Answer = answer;
        var writes = _store.Writes;

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal(AutonomyLevel.Assisted, result.Record.Level);
        Assert.Equal(writes, _store.Writes);
    }

    [Fact]
    public async Task A_lower_while_windows_hello_asks_keeps_the_raise_from_landing()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        _consent.WhileAsking = () => _autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.ChangedMeanwhile, result.Outcome);
        Assert.Equal(AutonomyLevel.Manual, _autonomy.Get(Repository).Level);
    }

    [Fact]
    public async Task Clearing_the_protected_paths_while_windows_hello_asks_keeps_the_raise_from_landing()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        _consent.WhileAsking = () => _autonomy.SaveProtectedPaths(Repository, [], "Job");

        var result = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.ChangedMeanwhile, result.Outcome);
        Assert.Equal(AutonomyLevel.Assisted, _autonomy.Get(Repository).Level);
    }

    [Fact]
    public void Lowering_needs_no_confirmation_and_may_skip_levels()
    {
        _autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");

        Assert.Empty(_consent.Asked);
        Assert.Equal(AutonomyLevel.Manual, _autonomy.Get(Repository).Level);
    }

    [Theory]
    [InlineData(AutonomyLevel.Assisted)]
    [InlineData(AutonomyLevel.Factory)]
    [InlineData(AutonomyLevel.Dark)]
    public void Lower_never_raises(AutonomyLevel target)
    {
        var result = _autonomy.Lower(Repository, target, "Job");

        Assert.Equal(AutonomyChangeOutcome.NotLower, result.Outcome);
        Assert.Equal(AutonomyLevel.Assisted, _autonomy.Get(Repository).Level);
        Assert.Equal(0, _store.Writes);
    }

    [Fact]
    public async Task Check_reports_every_precondition_of_the_target()
    {
        _facts.Answer = new AutonomyRepositoryFacts(AutonomyLevel.Dark, true, false);

        var report = await _autonomy.CheckAsync(Repository, AutonomyLevel.Dark, Cancellation);

        Assert.Equal(AutonomyLevel.Dark, report.Target);
        Assert.Equal(
            [
                new AutonomyPreconditionCheck(AutonomyPrecondition.Ceiling, true),
                new AutonomyPreconditionCheck(AutonomyPrecondition.DailyBudget, false),
                new AutonomyPreconditionCheck(AutonomyPrecondition.RequiredPullRequestChecks, true),
                new AutonomyPreconditionCheck(AutonomyPrecondition.BranchProtection, false),
                new AutonomyPreconditionCheck(AutonomyPrecondition.ProtectedPaths, false),
            ],
            report.Checks);
    }

    [Fact]
    public void Protected_paths_save_in_the_record_beside_the_level_without_changing_it()
    {
        var result = _autonomy.SaveProtectedPaths(Repository, ["infra/**", " infra/** ", "", "src/payments/**"], "Job");

        Assert.True(result.Saved);
        Assert.Null(result.Proposal);
        Assert.Equal(AutonomyLevel.Assisted, result.Record.Level);
        Assert.Equal(["infra/**", "src/payments/**"], result.Record.ProtectedPaths);
        Assert.Equal(result.Record, _autonomy.Get(Repository));
        Assert.Equal(["infra/**", "src/payments/**"], _store.Read(Repository)!.ProtectedPaths);
    }

    [Fact]
    public void Saving_the_same_protected_paths_again_writes_nothing()
    {
        _autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");
        var writes = _store.Writes;

        _autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");

        Assert.Equal(writes, _store.Writes);
    }

    [Fact]
    public void Protected_paths_past_what_the_record_keeps_leave_it_and_say_why()
    {
        ReadyForFactory();
        var before = _autonomy.Get(Repository);

        var result = _autonomy.SaveProtectedPaths(
            Repository,
            [.. Enumerable.Range(0, FactoryAutonomy.MaxProtectedPaths + 1).Select(i => $"p{i}/**"), new string('x', FactoryAutonomy.MaxProtectedPathLength + 1)],
            "Job");

        Assert.False(result.Saved);
        Assert.Equal(2, result.Problems.Count);
        Assert.Equal(before, _autonomy.Get(Repository));
    }

    [Fact]
    public void A_protected_paths_save_never_changes_the_level()
    {
        _autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");

        ReadyForFactory();

        Assert.Equal(AutonomyLevel.Manual, _autonomy.Get(Repository).Level);
    }

    /// <summary>When a person last set the level is what a replica's lower is weighed against
    /// (local ADR 0094 §22): the person's raise and lower stamp it, a protected paths save does
    /// not.</summary>
    [Fact]
    public async Task A_level_change_stamps_when_the_person_set_it_and_a_protected_paths_save_does_not()
    {
        Assert.Equal(DateTimeOffset.MinValue, _autonomy.Get(Repository).LevelSetAt);

        _time.Advance(TimeSpan.FromMinutes(1));
        _autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");
        var lowered = _time.GetUtcNow();
        Assert.Equal(lowered, _autonomy.Get(Repository).LevelSetAt);

        _time.Advance(TimeSpan.FromMinutes(1));
        ReadyForFactory();
        Assert.Equal(lowered, _autonomy.Get(Repository).LevelSetAt);

        _time.Advance(TimeSpan.FromMinutes(1));
        _facts.Answer = AllMet;
        var raised = await _autonomy.RaiseAsync(Repository, "Job", Cancellation);
        Assert.Equal(_time.GetUtcNow(), raised.Record.LevelSetAt);
        Assert.Equal(raised.Record.UpdatedAt, raised.Record.LevelSetAt);
    }

    /// <summary>A repository's committed <c>.devbook/factory.json</c> carries the policy (devbook
    /// ADR 0099 as amended): once one was read, every record this answers takes its limits,
    /// switches, reviewer and auto-merge, and keeps its own level and protected paths.</summary>
    [Fact]
    public void Once_a_file_was_read_the_record_carries_its_policy_and_keeps_its_level_and_paths()
    {
        var files = new InMemoryFactoryLocalStore();
        var autonomy = new FactoryAutonomy(_store, _facts, _consent, _time, files);
        autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");
        HoldPolicy(new AutonomyLimits(DailyBudget: "9M"));
        autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");
        files.Update(Repository, _ => new FactoryLocalState(Repository, null, null, null, new FactoryFileRead(
            FactoryConfigurationSource.Clone,
            """{ "start": [], "lanes": {}, "autonomy": { "limits": { "dailyBudget": "2M tokens", "agentsAtOnce": 2 }, "switches": { "spotCheck": "50%" }, "autoMerge": true } }""",
            "abc",
            "main")));

        var record = autonomy.Get(Repository);

        Assert.Equal(new AutonomyLimits(DailyBudget: "2M tokens", AgentsAtOnce: 2), record.Limits);
        Assert.Equal(new AutonomySwitches(SpotCheckShare: 50), record.Switches);
        Assert.True(record.AutoMerge);
        Assert.Equal(AutonomyLevel.Manual, record.Level);
        Assert.Equal(["infra/**"], record.ProtectedPaths);
        Assert.Equal("9M", _store.Read(Repository)!.Limits.DailyBudget);
    }

    [Theory]
    [InlineData(FactoryConfigurationSource.None, null)]
    [InlineData(FactoryConfigurationSource.Clone, "not json")]
    public void A_repository_with_no_file_or_one_that_is_not_json_keeps_the_records_policy(FactoryConfigurationSource source, string? text)
    {
        var files = new InMemoryFactoryLocalStore();
        var autonomy = new FactoryAutonomy(_store, _facts, _consent, _time, files);
        HoldPolicy(new AutonomyLimits(DailyBudget: "9M"));
        files.Update(Repository, _ => new FactoryLocalState(Repository, null, null, null, new FactoryFileRead(source, text, "abc", "main")));

        Assert.Equal("9M", autonomy.Get(Repository).Limits.DailyBudget);
    }

    [Fact]
    public async Task A_raise_checks_the_daily_budget_the_file_commits()
    {
        var files = new InMemoryFactoryLocalStore();
        var autonomy = new FactoryAutonomy(_store, _facts, _consent, _time, files);
        HoldPolicy(new AutonomyLimits(DailyBudget: "9M"));
        autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");
        files.Update(Repository, _ => new FactoryLocalState(Repository, null, null, null, new FactoryFileRead(
            FactoryConfigurationSource.DefaultBranch, """{ "start": [], "lanes": {} }""", "abc", "main")));
        _facts.Answer = AllMet;

        var result = await autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.PreconditionMissing, result.Outcome);
        Assert.Equal([AutonomyPrecondition.DailyBudget], result.Preconditions!.Missing);
        Assert.Empty(_consent.Asked);
    }

    // ------------------------------------------------ the policy, through the pull request path

    /// <summary>An autonomy over a configuration use case that proposes through
    /// <paramref name="proposals"/>, the repository committing <paramref name="file"/>.</summary>
    private (FactoryAutonomy Autonomy, FakeProposals Proposals, InMemoryFactoryLocalStore Local, FactoryConfigurations Configurations) Proposing(string? file = null)
    {
        var local = new InMemoryFactoryLocalStore();
        var files = new FakeConfigurationFiles();
        if (file is not null) files.Commit(Repository, file);
        var proposals = new FakeProposals();
        var configurations = new FactoryConfigurations(local, files, _time, proposals);
        return (new FactoryAutonomy(_store, _facts, _consent, _time, local, configurations), proposals, local, configurations);
    }

    private static JsonObject AutonomyOf(string configuration) => (JsonObject)JsonNode.Parse(configuration)!["autonomy"]!;

    [Fact]
    public async Task A_policy_edit_is_proposed_in_the_file_and_never_written_to_the_record()
    {
        var (autonomy, proposals, _, _) = Proposing(FactoryContractResources.DefaultLanes);
        autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");
        var writes = _store.Writes;
        var before = _store.Read(Repository);

        var result = await autonomy.SavePolicyAsync(
            Repository, new AutonomyLimits(" 2M tokens ", null, 3, 2, 1, 4), new AutonomySwitches(false, true, false, 25), new AutonomyReviewer(), true, "Job", Cancellation);

        Assert.True(result.Saved);
        Assert.Equal(FactorySaveOutcome.Proposed, result.Proposal!.Outcome);
        var opened = Assert.Single(proposals.Opened);
        Assert.StartsWith("factory/jsdotnet-backlog-20261204-090000-", opened.Branch, StringComparison.Ordinal);
        var committed = AutonomyOf(opened.Configuration);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""
                { "limits": { "dailyBudget": "2M tokens", "agentsAtOnce": 3, "openPullRequests": 2, "mergesPerDay": 1, "pauseAfterFailures": 4 },
                  "switches": { "protectedAreas": false, "devbookChanges": true, "specApproval": false, "spotCheck": "25%" },
                  "reviewer": { "provider": "other-than-builder", "ifUnavailable": "wait" },
                  "autoMerge": true }
                """),
            committed));
        Assert.Empty(FactoryChecker.Check(opened.Configuration));

        // The record is as it was, and the raise still goes by what the repository commits.
        Assert.Equal(writes, _store.Writes);
        Assert.Equal(before, _store.Read(Repository));
        Assert.Null(autonomy.Get(Repository).Limits.DailyBudget);

        // The panel shows the policy as proposed, beside the record's level and paths.
        Assert.Equal("2M tokens", result.Record.Limits.DailyBudget);
        Assert.True(result.Record.AutoMerge);
        Assert.Equal(["infra/**"], result.Record.ProtectedPaths);
        Assert.Equal(result.Record, autonomy.GetEdited(Repository));
    }

    [Fact]
    public async Task A_second_policy_edit_is_committed_onto_the_pending_pull_request()
    {
        var (autonomy, proposals, _, _) = Proposing(FactoryContractResources.DefaultLanes);
        await autonomy.SavePolicyAsync(Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), false, "Job", Cancellation);

        var result = await autonomy.SavePolicyAsync(Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), true, "Job", Cancellation);

        Assert.Equal(FactorySaveOutcome.Committed, result.Proposal!.Outcome);
        Assert.Single(proposals.Opened);
        var commit = Assert.Single(proposals.Commits);
        Assert.Equal(41, commit.Pending.Number);
        Assert.True(AutonomyOf(commit.Configuration)["autoMerge"]!.GetValue<bool>());
        Assert.Equal("2M tokens", AutonomyOf(commit.Configuration)["limits"]!["dailyBudget"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_policy_edit_goes_into_the_maps_edit_and_never_undoes_it()
    {
        var (autonomy, proposals, _, configurations) = Proposing(FactoryContractResources.DefaultLanes);
        var mapEdit = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        mapEdit["lanes"]!["bug"]!["steps"]!["review"]!["budget"] = 5;
        await configurations.SaveAsync(Repository, mapEdit.ToJsonString(), "Job", Cancellation);

        await autonomy.SavePolicyAsync(Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), false, "Job", Cancellation);

        var commit = JsonNode.Parse(Assert.Single(proposals.Commits).Configuration)!;
        Assert.Equal(5, commit["lanes"]!["bug"]!["steps"]!["review"]!["budget"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_policy_edit_onto_a_map_draft_with_problems_stays_a_draft_and_reaches_no_pull_request()
    {
        var (autonomy, proposals, local, configurations) = Proposing(FactoryContractResources.DefaultLanes);
        var broken = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        broken["lanes"]!["bug"]!["steps"]!["implement"]!["next"] = "nowhere";
        await configurations.SaveAsync(Repository, broken.ToJsonString(), "Job", Cancellation);

        var result = await autonomy.SavePolicyAsync(Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), false, "Job", Cancellation);

        Assert.Equal(FactorySaveOutcome.Draft, result.Proposal!.Outcome);
        Assert.Empty(proposals.Opened);
        Assert.Empty(proposals.Commits);
        Assert.Equal("2M tokens", AutonomyOf(local.Read(Repository)!.Draft!.Configuration)["limits"]!["dailyBudget"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_policy_outside_the_contract_proposes_nothing_and_says_why()
    {
        var (autonomy, proposals, _, _) = Proposing(FactoryContractResources.DefaultLanes);

        var result = await autonomy.SavePolicyAsync(
            Repository,
            new AutonomyLimits(AgentsAtOnce: 0, OpenPullRequests: 0, MergesPerDay: -1, PauseAfterFailures: 0),
            new AutonomySwitches(SpotCheckShare: 101),
            new AutonomyReviewer("same-as-builder", "proceed"),
            false,
            "Job",
            Cancellation);

        Assert.False(result.Saved);
        Assert.Equal(7, result.Problems.Count);
        Assert.Null(result.Proposal);
        Assert.Empty(proposals.Opened);
    }

    [Fact]
    public async Task A_policy_the_file_already_commits_proposes_nothing()
    {
        var (autonomy, proposals, _, _) = Proposing(FactoryContractResources.DefaultLanes);

        var result = await autonomy.SavePolicyAsync(Repository, new AutonomyLimits(), new AutonomySwitches(), new AutonomyReviewer(), false, "Job", Cancellation);

        Assert.True(result.Saved);
        Assert.Null(result.Proposal);
        Assert.Empty(proposals.Opened);
    }

    [Fact]
    public async Task Without_a_configuration_path_the_policy_is_not_proposed()
    {
        var result = await _autonomy.SavePolicyAsync(Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), false, "Job", Cancellation);

        Assert.False(result.Saved);
        Assert.Single(result.Problems);
        Assert.Equal(0, _store.Writes);
    }

    /// <summary>Raising stays the person's click with Windows Hello (local ADR 0094 §24): it writes
    /// the record's level, and nothing of it reaches the file or a pull request.</summary>
    [Fact]
    public async Task Raising_the_level_never_touches_the_file()
    {
        var file = JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();
        file["autonomy"] = new AutonomyPolicy(new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), false).ToJson();
        var (autonomy, proposals, local, configurations) = Proposing(file.ToJsonString());
        await configurations.ReadAsync(Repository, Cancellation);
        autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");
        _facts.Answer = AllMet;

        var raised = await autonomy.RaiseAsync(Repository, "Job", Cancellation);
        autonomy.Lower(Repository, AutonomyLevel.Assisted, "Job");

        Assert.Equal(AutonomyChangeOutcome.Raised, raised.Outcome);
        Assert.Single(_consent.Asked);
        Assert.Empty(proposals.Opened);
        Assert.Empty(proposals.Commits);
        Assert.Null(local.Read(Repository)!.Draft);
        Assert.Null(local.Read(Repository)!.Pending);
    }

    private sealed class InMemoryAutonomyStore : IFactoryAutonomyStore
    {
        private readonly Dictionary<string, AutonomyRecord> _records = new(StringComparer.Ordinal);

        public int Writes { get; private set; }

        public AutonomyRecord? Read(string repositoryAlias) =>
            _records.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));

        public AutonomyRecord? Update(string repositoryAlias, Func<AutonomyRecord?, AutonomyRecord?> change)
        {
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _records.GetValueOrDefault(key);
            if (change(held) is not { } next) return held;

            _records[key] = next;
            Writes++;
            return next;
        }

        public IReadOnlyList<AutonomyRecord> ListChangedSince(DateTimeOffset watermark) =>
            [.. _records.Values.Where(record => record.UpdatedAt > watermark).OrderBy(record => record.UpdatedAt)];
    }

    private sealed class FakeFacts : IAutonomyRepositoryFactsSource
    {
        public AutonomyRepositoryFacts Answer { get; set; } = AutonomyRepositoryFacts.Unknown;

        public Task<AutonomyRepositoryFacts> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answer);
    }

    private sealed class FakeConsent : IUserConsent
    {
        public UserConsentOutcome Answer { get; set; } = UserConsentOutcome.Verified;

        public Action? WhileAsking { get; set; }

        public List<string> Asked { get; } = [];

        public int RememberedAsks { get; private set; }

        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default)
        {
            RememberedAsks++;
            return Task.FromResult(Answer);
        }

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default)
        {
            Asked.Add(message);
            WhileAsking?.Invoke();
            return Task.FromResult(Answer);
        }
    }
}
