using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Adapters.Sync;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Sync;

/// <summary>
/// The autonomy record in the factory configuration exchange (local ADR 0081 §1 and §3): kind
/// <c>autonomy</c> under its own id, one version whose text is the record as JSON. Two desktops
/// over their own folders hand each other what the push lists and the pull offers, so each
/// invariant holds across real stores: a pulled higher level is kept and shown, never applied;
/// a pulled lower one applies when a person set it later; a device that never raised cannot
/// lower one that did by saving a switch; and a push carries this desktop's own level only.
/// </summary>
public sealed class FactoryAutonomyReplicationTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly Desktop _desk;
    private readonly Desktop _laptop;

    public FactoryAutonomyReplicationTests()
    {
        _desk = new Desktop("desk", _time);
        _laptop = new Desktop("laptop", _time);
    }

    public void Dispose()
    {
        _desk.Dispose();
        _laptop.Dispose();
    }

    private static readonly AutonomyRepositoryFacts AllMet = new(AutonomyLevel.Dark, RequiredPullRequestChecks: true, BranchProtection: true);

    /// <summary>The person raises <paramref name="desktop"/> to <paramref name="level"/> one
    /// click at a time, Windows Hello confirming each.</summary>
    private async Task RaiseAsync(Desktop desktop, AutonomyLevel level)
    {
        desktop.Autonomy.SaveSettings(Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), new AutonomyReviewer(), false, ["infra/**"], desktop.Name);
        while (desktop.Autonomy.Get(Repository).Level < level)
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(AutonomyChangeOutcome.Raised, (await desktop.Autonomy.RaiseAsync(Repository, desktop.Name, TestContext.Current.CancellationToken)).Outcome);
        }
    }

    /// <summary>Everything <paramref name="from"/> changed since the start, offered to
    /// <paramref name="to"/>, as one push and the other's pull would.</summary>
    private static int Exchange(Desktop from, Desktop to) =>
        from.Replication.ListChangedSince(DateTimeOffset.MinValue).Count(to.Replication.Offer);

    private static JsonObject Text(FactoryConfigurationChange change) =>
        JsonNode.Parse(Assert.Single(change.Configuration.Versions).Configuration)!.AsObject();

    [Fact]
    public async Task A_higher_level_pulled_in_is_kept_as_the_other_devices_and_never_applied()
    {
        await RaiseAsync(_desk, AutonomyLevel.Dark);

        Assert.Equal(1, Exchange(_desk, _laptop));

        var laptop = _laptop.Autonomy.Get(Repository);
        Assert.Equal(AutonomyLevel.Assisted, laptop.Level);
        Assert.Equal(AutonomyLevel.Dark, laptop.OtherDeviceLevel);
        Assert.Equal("2M tokens", laptop.Limits.DailyBudget);
        Assert.Equal(AutonomyLevel.Dark, new FactoryAutonomyStore(_laptop.Folder).Read(Repository)!.OtherDeviceLevel);
    }

    [Fact]
    public async Task A_lower_level_set_later_on_another_device_applies()
    {
        await RaiseAsync(_desk, AutonomyLevel.Dark);
        Exchange(_desk, _laptop);
        _time.Advance(TimeSpan.FromMinutes(1));
        _laptop.Autonomy.Lower(Repository, AutonomyLevel.Manual, "laptop");

        Exchange(_laptop, _desk);

        Assert.Equal(AutonomyLevel.Manual, _desk.Autonomy.Get(Repository).Level);
    }

    /// <summary>The laptop never raised and still reads Assisted. Saving a switch there makes its
    /// record the later one; the desk takes the switch and keeps Dark.</summary>
    [Fact]
    public async Task A_device_that_never_raised_cannot_lower_one_that_did_by_saving_a_setting()
    {
        await RaiseAsync(_desk, AutonomyLevel.Dark);
        _time.Advance(TimeSpan.FromMinutes(1));
        _laptop.Autonomy.SaveSettings(Repository, new AutonomyLimits(DailyBudget: "1M tokens"), new AutonomySwitches(SpecApproval: false), new AutonomyReviewer(), true, ["infra/**"], "laptop");

        Assert.Equal(1, Exchange(_laptop, _desk));

        var desk = _desk.Autonomy.Get(Repository);
        Assert.Equal(AutonomyLevel.Dark, desk.Level);
        Assert.False(desk.Switches.SpecApproval);
        Assert.True(desk.AutoMerge);
        Assert.Equal("1M tokens", desk.Limits.DailyBudget);
    }

    [Fact]
    public async Task A_push_carries_this_desktops_own_level_never_the_other_devices()
    {
        await RaiseAsync(_desk, AutonomyLevel.Dark);
        Exchange(_desk, _laptop);

        var pushed = Assert.Single(_laptop.Replication.ListChangedSince(DateTimeOffset.MinValue));

        Assert.Equal(FactoryConfigurationIds.For(Repository, FactoryConfigurationIds.AutonomyKind), pushed.Id);
        Assert.Equal(FactoryConfigurationRecordLimits.AutonomyKind, pushed.Configuration.Kind);
        Assert.Null(FactoryConfigurationRecordLimits.WhyRefused(pushed));
        var text = Text(pushed);
        Assert.Equal("assisted", text["level"]!.GetValue<string>());
        Assert.Equal(DateTimeOffset.MinValue, text["levelSetAt"]!.GetValue<DateTimeOffset>());
        Assert.DoesNotContain("dark", text.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        Assert.False(text.ContainsKey("otherDeviceLevel"));
    }

    [Fact]
    public async Task A_record_maps_to_the_wire_and_back()
    {
        await RaiseAsync(_desk, AutonomyLevel.Factory);
        var record = _desk.Autonomy.Get(Repository) with { OtherDeviceLevel = AutonomyLevel.Dark };

        var change = FactoryConfigurationReplicaDocuments.ToChange(record);
        var back = FactoryConfigurationReplicaDocuments.ToAutonomyRecord(change);

        Assert.Equal(record.UpdatedAt, change.UpdatedAt);
        Assert.Equal("desk", Assert.Single(change.Configuration.Versions).By);
        Assert.NotNull(back);
        Assert.Equal(record with { OtherDeviceLevel = null, ProtectedPaths = [] }, back with { ProtectedPaths = [] });
        Assert.Equal(record.ProtectedPaths, back.ProtectedPaths);
    }

    [Theory]
    [InlineData("filed under the lanes' id")]
    [InlineData("not json")]
    [InlineData("an unknown level")]
    [InlineData("a level as a number")]
    [InlineData("no limits")]
    [InlineData("a setting the contract refuses")]
    [InlineData("a level set after the record changed")]
    [InlineData("two versions")]
    public async Task A_record_this_device_cannot_file_is_skipped(string fault)
    {
        await RaiseAsync(_desk, AutonomyLevel.Factory);
        var good = FactoryConfigurationReplicaDocuments.ToChange(_desk.Autonomy.Get(Repository));
        var version = good.Configuration.Versions[0];
        FactoryConfigurationChange WithText(Action<JsonObject> edit)
        {
            var text = Text(good);
            edit(text);
            return good with { Configuration = good.Configuration with { Versions = [version with { Configuration = text.ToJsonString() }] } };
        }

        var change = fault switch
        {
            "filed under the lanes' id" => good with { Id = FactoryConfigurationIds.For(Repository) },
            "not json" => good with { Configuration = good.Configuration with { Versions = [version with { Configuration = "level: dark" }] } },
            "an unknown level" => WithText(text => text["level"] = "unlimited"),
            "a level as a number" => WithText(text => text["level"] = 0),
            "no limits" => WithText(text => text.Remove("limits")),
            "a setting the contract refuses" => WithText(text => text["limits"]!["agentsAtOnce"] = 0),
            "a level set after the record changed" => WithText(text => text["levelSetAt"] = good.UpdatedAt.AddMinutes(1)),
            "two versions" => good with { Configuration = good.Configuration with { Versions = [version, version with { Version = 2 }] } },
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, null),
        };

        Assert.False(_laptop.Replication.Offer(change));
        Assert.Null(new FactoryAutonomyStore(_laptop.Folder).Read(Repository));
    }

    [Fact]
    public async Task The_push_lists_the_lanes_and_the_autonomy_record_oldest_first()
    {
        _desk.Configurations.Open("JSdotNet/Devbook", "desk");
        _desk.Configurations.Open(Repository, "desk");
        await RaiseAsync(_desk, AutonomyLevel.Factory);
        _time.Advance(TimeSpan.FromMinutes(1));
        _desk.Configurations.Save(Repository, FactoryContractResources.DefaultLanes.Replace("\"budget\": 2", "\"budget\": 3", StringComparison.Ordinal), "desk");

        var pushed = _desk.Replication.ListChangedSince(DateTimeOffset.MinValue);

        Assert.Equal(
            [FactoryConfigurationIds.ConfigurationKind, FactoryConfigurationIds.AutonomyKind, FactoryConfigurationIds.ConfigurationKind],
            pushed.Select(change => change.Configuration.Kind).ToArray());
        Assert.True(pushed.Zip(pushed.Skip(1)).All(pair => pair.First.UpdatedAt <= pair.Second.UpdatedAt));
    }

    /// <summary>One desktop: its own folder, its configurations and autonomy record over it, a
    /// Windows Hello that always confirms and a repository that meets every precondition.</summary>
    private sealed class Desktop : IDisposable
    {
        private readonly TemporaryDirectory _temp;

        public Desktop(string name, TimeProvider time)
        {
            Name = name;
            _temp = new TemporaryDirectory($"factory-autonomy-replication-{name}");
            var configurations = new FactoryConfigurationStore(_temp.Path);
            var autonomy = new FactoryAutonomyStore(_temp.Path);
            Configurations = new FactoryConfigurations(configurations, time);
            Autonomy = new FactoryAutonomy(autonomy, new MetFacts(), new ConfirmingConsent(), time);
            Replication = new FactoryConfigurationReplication(configurations, autonomy);
        }

        public string Name { get; }

        public string Folder => _temp.Path;

        public FactoryConfigurations Configurations { get; }

        public FactoryAutonomy Autonomy { get; }

        public FactoryConfigurationReplication Replication { get; }

        public void Dispose() => _temp.Dispose();
    }

    private sealed class MetFacts : IAutonomyRepositoryFactsSource
    {
        public Task<AutonomyRepositoryFacts> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult(AllMet);
    }

    private sealed class ConfirmingConsent : IUserConsent
    {
        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default) =>
            Task.FromResult(UserConsentOutcome.Verified);

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default) =>
            Task.FromResult(UserConsentOutcome.Verified);
    }
}
