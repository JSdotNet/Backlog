using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The configuration use case of local ADR 0079 §1: seeded from the default lanes on first
/// open, auto-saved, versioned only when valid, an invalid edit kept as a draft while the last
/// valid version stays live, every version stamped with who and when, and revert.
/// </summary>
public sealed class FactoryConfigurationsTests
{
    private const string Repository = "JSdotNet/Backlog";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryFactoryConfigurationStore _store = new();
    private readonly FactoryConfigurations _configurations;

    public FactoryConfigurationsTests()
    {
        _configurations = new FactoryConfigurations(_store, _time);
    }

    /// <summary>The default lanes with the bug lane's Review budget changed: still valid, and
    /// different from the seed.</summary>
    private static string Edited(int budget = 5)
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["steps"]!["review"]!["budget"] = budget;
        return configuration.ToJsonString();
    }

    /// <summary>The default lanes with Personal Validation taken out of the bug lane's path.</summary>
    private static string Invalid()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["steps"]!["implement"]!["next"] = "nowhere";
        return configuration.ToJsonString();
    }

    [Fact]
    public void A_repository_with_nothing_saved_answers_none()
    {
        Assert.Null(_configurations.Get(Repository));
    }

    [Fact]
    public void Opening_a_repository_seeds_the_default_lanes_as_version_one_once()
    {
        var opened = _configurations.Open(Repository, "Jobs");

        var seed = Assert.Single(opened.Versions);
        Assert.Equal(new FactoryConfigurationVersion(1, FactoryContractResources.DefaultLanes, "Jobs", _time.GetUtcNow()), seed);
        Assert.Equal(FactoryConfigurationIds.For(Repository), opened.Id);
        Assert.Null(opened.Draft);

        _time.Advance(TimeSpan.FromMinutes(1));
        var again = _configurations.Open("jsdotnet/backlog", "Someone else");

        Assert.Same(opened, again);
        Assert.Equal(1, _store.Writes);
    }

    [Fact]
    public void A_valid_save_is_the_next_version_with_who_and_when()
    {
        _configurations.Open(Repository, "Jobs");
        _time.Advance(TimeSpan.FromMinutes(5));

        var result = _configurations.Save(Repository, Edited(), "agent via MCP");

        Assert.Equal(FactorySaveOutcome.Versioned, result.Outcome);
        Assert.Empty(result.Refusals);
        Assert.Equal(new FactoryConfigurationVersion(2, Edited(), "agent via MCP", _time.GetUtcNow()), result.Record!.Live);
        Assert.Equal(_time.GetUtcNow(), result.Record.UpdatedAt);
        Assert.Equal([1, 2], result.Record.Versions.Select(v => v.Number));
    }

    [Fact]
    public void An_invalid_save_stays_a_draft_and_the_last_valid_version_stays_live()
    {
        var opened = _configurations.Open(Repository, "Jobs");
        _time.Advance(TimeSpan.FromMinutes(5));

        var result = _configurations.Save(Repository, Invalid(), "Jobs");

        Assert.Equal(FactorySaveOutcome.Draft, result.Outcome);
        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.UnknownStep, "lanes.bug.steps.implement")], result.Refusals);

        var record = result.Record!;
        Assert.Equal(opened.Versions, record.Versions);
        Assert.Equal(FactoryContractResources.DefaultLanes, record.Live.Configuration);
        var draft = Assert.IsType<FactoryConfigurationDraft>(record.Draft);
        Assert.Equal(Invalid(), draft.Configuration);
        Assert.Equal(result.Refusals, draft.Refusals);
        Assert.Equal("Jobs", draft.By);
        Assert.Equal(_time.GetUtcNow(), draft.At);

        // A draft does not replicate, so it leaves the replication stamp where it was.
        Assert.Equal(opened.UpdatedAt, record.UpdatedAt);
    }

    [Fact]
    public void A_valid_save_after_a_draft_clears_it()
    {
        _configurations.Open(Repository, "Jobs");
        _configurations.Save(Repository, Invalid(), "Jobs");
        _time.Advance(TimeSpan.FromSeconds(1));

        var result = _configurations.Save(Repository, Edited(), "Jobs");

        Assert.Equal(FactorySaveOutcome.Versioned, result.Outcome);
        Assert.Null(result.Record!.Draft);
        Assert.Equal(2, result.Record.Live.Number);
    }

    [Fact]
    public void Saving_the_live_version_again_adds_no_version_and_clears_a_draft()
    {
        _configurations.Open(Repository, "Jobs");
        _configurations.Save(Repository, Invalid(), "Jobs");

        var result = _configurations.Save(Repository, FactoryContractResources.DefaultLanes, "Jobs");

        Assert.Equal(FactorySaveOutcome.Unchanged, result.Outcome);
        Assert.Single(result.Record!.Versions);
        Assert.Null(result.Record.Draft);
    }

    [Fact]
    public void A_first_save_that_is_refused_is_a_draft_over_the_seeded_lanes()
    {
        var result = _configurations.Save(Repository, Invalid(), "Jobs");

        Assert.Equal(FactorySaveOutcome.Draft, result.Outcome);
        Assert.Equal(FactoryContractResources.DefaultLanes, Assert.Single(result.Record!.Versions).Configuration);
        Assert.NotNull(result.Record.Draft);
    }

    [Fact]
    public void A_first_save_that_passes_is_version_one()
    {
        var result = _configurations.Save(Repository, Edited(), "Jobs");

        Assert.Equal(FactorySaveOutcome.Versioned, result.Outcome);
        Assert.Equal(1, Assert.Single(result.Record!.Versions).Number);
    }

    [Fact]
    public void A_revert_restores_an_earlier_version_as_the_next_one_and_keeps_history()
    {
        _configurations.Open(Repository, "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));
        _configurations.Save(Repository, Edited(4), "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));
        _configurations.Save(Repository, Invalid(), "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));

        var result = _configurations.Revert(Repository, 1, "Pat");

        Assert.Equal(FactorySaveOutcome.Versioned, result.Outcome);
        var record = result.Record!;
        Assert.Equal([1, 2, 3], record.Versions.Select(v => v.Number));
        Assert.Equal(new FactoryConfigurationVersion(3, FactoryContractResources.DefaultLanes, "Pat", _time.GetUtcNow(), RevertedFrom: 1), record.Live);
        Assert.Equal(Edited(4), record.Versions[1].Configuration);
        Assert.Null(record.Draft);
    }

    [Fact]
    public void A_revert_to_a_version_the_record_does_not_keep_writes_nothing()
    {
        _configurations.Open(Repository, "Jobs");

        var result = _configurations.Revert(Repository, 7, "Jobs");

        Assert.Equal(FactorySaveOutcome.UnknownVersion, result.Outcome);
        Assert.Single(result.Record!.Versions);
        Assert.Equal(1, _store.Writes);
        Assert.Equal(FactorySaveOutcome.UnknownVersion, _configurations.Revert("JSdotNet/Other", 1, "Jobs").Outcome);
    }

    [Fact]
    public void A_configuration_longer_than_a_record_may_carry_is_refused_unwritten()
    {
        var result = _configurations.Save(Repository, new string(' ', FactoryConfigurations.MaxConfigurationLength + 1), "Jobs");

        Assert.Equal(FactorySaveOutcome.TooLarge, result.Outcome);
        Assert.Equal(0, _store.Writes);
    }

    [Fact]
    public void The_oldest_versions_drop_out_past_the_bound()
    {
        _configurations.Open(Repository, "Jobs");
        for (var budget = 1; budget <= FactoryConfigurations.MaxVersions + 2; budget++)
        {
            _configurations.Save(Repository, Edited(budget), "Jobs");
        }

        var record = _configurations.Get(Repository)!;

        Assert.Equal(FactoryConfigurations.MaxVersions, record.Versions.Count);
        Assert.Equal(FactoryConfigurations.MaxVersions + 3, record.Live.Number);
        Assert.Equal(4, record.Versions[0].Number);
    }

    [Fact]
    public void Two_saves_in_one_clock_tick_still_order_for_replication()
    {
        var first = _configurations.Save(Repository, Edited(4), "Jobs").Record!;
        var second = _configurations.Save(Repository, Edited(5), "Jobs").Record!;

        Assert.True(second.UpdatedAt > first.UpdatedAt);
    }

    [Fact]
    public void A_seed_is_stamped_at_the_floor_so_any_saved_version_outranks_it()
    {
        var seeded = _configurations.Open(Repository, "Jobs");

        Assert.Equal(FactoryConfigurations.SeedUpdatedAt, seeded.UpdatedAt);
        Assert.Equal(_time.GetUtcNow(), seeded.Live.At);

        var drafted = _configurations.Save("JSdotNet/Other", Invalid(), "Jobs").Record!;
        Assert.Equal(FactoryConfigurations.SeedUpdatedAt, drafted.UpdatedAt);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(_time.GetUtcNow(), _configurations.Save(Repository, Edited(), "Jobs").Record!.UpdatedAt);
    }

    [Fact]
    public void Reverting_to_the_live_configuration_writes_no_version()
    {
        _configurations.Open(Repository, "Jobs");
        _configurations.Save(Repository, Invalid(), "Jobs");
        var writes = _store.Writes;

        var result = _configurations.Revert(Repository, 1, "Jobs");

        Assert.Equal(FactorySaveOutcome.Unchanged, result.Outcome);
        Assert.Single(result.Record!.Versions);
        Assert.Null(result.Record.Draft);
        Assert.Equal(writes + 1, _store.Writes);
    }

    [Fact]
    public void A_label_or_alias_past_the_wire_bound_is_refused_before_anything_is_written()
    {
        var longBy = new string('x', FactoryConfigurations.MaxByLength + 1);
        var longAlias = "JSdotNet/" + new string('x', FactoryConfigurations.MaxRepositoryAliasLength);

        Assert.Equal(FactorySaveOutcome.TooLarge, _configurations.Save(Repository, Edited(), longBy).Outcome);
        Assert.Equal(FactorySaveOutcome.TooLarge, _configurations.Save(longAlias, Edited(), "Jobs").Outcome);
        Assert.Equal(FactorySaveOutcome.TooLarge, _configurations.Revert(Repository, 1, longBy).Outcome);
        Assert.Equal(0, _store.Writes);
    }

    [Fact]
    public void The_size_bound_counts_the_configuration_as_the_replica_stores_it()
    {
        // Under the bound in characters, over it once every quote is escaped.
        var quotes = "\"x\": \"" + new string('"', FactoryConfigurations.MaxConfigurationLength / 4) + "\"";

        Assert.True(quotes.Length < FactoryConfigurations.MaxConfigurationLength);
        Assert.Equal(FactorySaveOutcome.TooLarge, _configurations.Save(Repository, quotes, "Jobs").Outcome);
    }
}
