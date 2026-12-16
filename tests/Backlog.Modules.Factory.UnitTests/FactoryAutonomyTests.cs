using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The autonomy record and its level change of local ADR 0081 §1 and §3: the default record,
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

    /// <summary>The record saved with a daily budget and a protected path: what Factory and Dark
    /// need of the record itself.</summary>
    private void ReadyForFactory() =>
        _autonomy.SaveSettings(Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), false, ["infra/**"], "Job");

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
        _autonomy.SaveSettings(
            Repository,
            new AutonomyLimits(DailyBudget: missing == AutonomyPrecondition.DailyBudget ? null : "2M tokens"),
            new AutonomySwitches(),
            new AutonomyReviewer(),
            false,
            missing == AutonomyPrecondition.ProtectedPaths ? [] : ["src/payments/**"],
            "Job");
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
    public async Task Clearing_the_budget_while_windows_hello_asks_keeps_the_raise_from_landing()
    {
        ReadyForFactory();
        _facts.Answer = AllMet;
        _consent.WhileAsking = () => _autonomy.SaveSettings(
            Repository, new AutonomyLimits(), new AutonomySwitches(), new AutonomyReviewer(), false, ["infra/**"], "Job");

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
    public void Settings_save_beside_the_level_without_changing_it()
    {
        var result = _autonomy.SaveSettings(
            Repository,
            new AutonomyLimits(" 2M tokens ", "300k tokens", 3, 2, 1, 4),
            new AutonomySwitches(false, true, false, 25),
            new AutonomyReviewer(),
            true,
            ["infra/**", " infra/** ", "", "src/payments/**"],
            "Job");

        Assert.True(result.Saved);
        Assert.Equal(AutonomyLevel.Assisted, result.Record.Level);
        Assert.Equal("2M tokens", result.Record.Limits.DailyBudget);
        Assert.Equal(["infra/**", "src/payments/**"], result.Record.ProtectedPaths);
        Assert.True(result.Record.AutoMerge);
        Assert.Equal(result.Record, _autonomy.Get(Repository));
    }

    [Fact]
    public void Saving_the_same_settings_again_writes_nothing()
    {
        ReadyForFactory();
        var writes = _store.Writes;

        ReadyForFactory();

        Assert.Equal(writes, _store.Writes);
    }

    [Fact]
    public void Settings_outside_the_contract_keep_the_record_and_say_why()
    {
        ReadyForFactory();
        var before = _autonomy.Get(Repository);

        var result = _autonomy.SaveSettings(
            Repository,
            new AutonomyLimits(AgentsAtOnce: 0, OpenPullRequests: 0, MergesPerDay: -1, PauseAfterFailures: 0),
            new AutonomySwitches(SpotCheckShare: 101),
            new AutonomyReviewer("same-as-builder", "proceed"),
            false,
            [],
            "Job");

        Assert.False(result.Saved);
        Assert.Equal(7, result.Problems.Count);
        Assert.Equal(before, result.Record);
        Assert.Equal(before, _autonomy.Get(Repository));
    }

    [Fact]
    public void A_settings_save_never_changes_the_level()
    {
        _autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");

        ReadyForFactory();

        Assert.Equal(AutonomyLevel.Manual, _autonomy.Get(Repository).Level);
    }

    /// <summary>When a person last set the level is what a replica's lower is weighed against
    /// (local ADR 0081 §1): the person's raise and lower stamp it, a settings save does not.</summary>
    [Fact]
    public async Task A_level_change_stamps_when_the_person_set_it_and_a_settings_save_does_not()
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
        autonomy.SaveSettings(Repository, new AutonomyLimits(DailyBudget: "9M"), new AutonomySwitches(), new AutonomyReviewer(), false, ["infra/**"], "Job");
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
        autonomy.SaveSettings(Repository, new AutonomyLimits(DailyBudget: "9M"), new AutonomySwitches(), new AutonomyReviewer(), false, [], "Job");
        files.Update(Repository, _ => new FactoryLocalState(Repository, null, null, null, new FactoryFileRead(source, text, "abc", "main")));

        Assert.Equal("9M", autonomy.Get(Repository).Limits.DailyBudget);
    }

    [Fact]
    public async Task A_raise_checks_the_daily_budget_the_file_commits()
    {
        var files = new InMemoryFactoryLocalStore();
        var autonomy = new FactoryAutonomy(_store, _facts, _consent, _time, files);
        autonomy.SaveSettings(Repository, new AutonomyLimits(DailyBudget: "9M"), new AutonomySwitches(), new AutonomyReviewer(), false, ["infra/**"], "Job");
        files.Update(Repository, _ => new FactoryLocalState(Repository, null, null, null, new FactoryFileRead(
            FactoryConfigurationSource.DefaultBranch, """{ "start": [], "lanes": {} }""", "abc", "main")));
        _facts.Answer = AllMet;

        var result = await autonomy.RaiseAsync(Repository, "Job", Cancellation);

        Assert.Equal(AutonomyChangeOutcome.PreconditionMissing, result.Outcome);
        Assert.Equal([AutonomyPrecondition.DailyBudget], result.Preconditions!.Missing);
        Assert.Empty(_consent.Asked);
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
