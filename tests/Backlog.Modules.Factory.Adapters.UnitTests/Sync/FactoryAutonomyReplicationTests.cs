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
/// The autonomy record in the factory configuration exchange (local ADR 0094 §22 and §24): kind
/// <c>autonomy</c> under its own id, one version whose text is the record as JSON. Two desktops
/// over their own folders hand each other what the push lists and the pull offers, so each
/// invariant holds across real stores: a pulled higher level is kept and shown, never applied;
/// a pulled lower one applies when a person set it later; a device that never raised cannot
/// lower one that did by saving a switch; and a push carries this desktop's own level only.
/// </summary>
public sealed class FactoryAutonomyReplicationTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";
    private const string OtherRepository = "JSdotNet/Devbook";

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
        SaveSettings(desktop, Repository, new AutonomyLimits(DailyBudget: "2M tokens"), new AutonomySwitches(), false, ["infra/**"]);
        while (desktop.Autonomy.Get(Repository).Level < level)
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(AutonomyChangeOutcome.Raised, (await desktop.Autonomy.RaiseAsync(Repository, desktop.Name, TestContext.Current.CancellationToken)).Outcome);
        }
    }

    /// <summary>
    /// The record's settings as a desktop saved them before the policy moved into
    /// <c>.devbook/factory.json</c> — the record still carries them, and the exchange still
    /// replicates them — stamped now, as that save stamped them. Nothing saves them this way any
    /// more: a policy edit is proposed in the file, and only the protected paths are saved here.
    /// </summary>
    private void SaveSettings(Desktop desktop, string alias, AutonomyLimits limits, AutonomySwitches switches, bool autoMerge, IReadOnlyList<string> protectedPaths) =>
        desktop.Store.Update(alias, held =>
        {
            var current = held ?? AutonomyRecord.Default(alias);
            if (held is not null
                && held.Limits == limits && held.Switches == switches && held.AutoMerge == autoMerge
                && held.ProtectedPaths.SequenceEqual(protectedPaths, StringComparer.Ordinal))
            {
                return null;
            }

            var now = _time.GetUtcNow();
            return current with
            {
                Limits = limits,
                Switches = switches,
                AutoMerge = autoMerge,
                ProtectedPaths = protectedPaths,
                By = desktop.Name,
                UpdatedAt = now <= current.UpdatedAt ? current.UpdatedAt.AddTicks(1) : now,
            };
        });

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

    /// <summary>
    /// A pulled lower must reach a third desktop. The desk and the tablet are at Dark; the
    /// laptop lowers at t2. The desk saves a setting, then takes a configuration from a device
    /// whose clock runs an hour ahead, and pushes both — its watermark now stands an hour ahead.
    /// Only then does the laptop's lower reach it. The desk's record, stamped past everything it
    /// holds, is listed past that watermark, the replica takes it over the desk's own earlier
    /// copy, and the tablet ends lower too.
    /// </summary>
    [Fact]
    public async Task A_lower_taken_late_still_travels_past_the_push_watermark_to_a_third_desktop()
    {
        using var tablet = new Desktop("tablet", _time);
        var replica = new Dictionary<Guid, FactoryConfigurationChange>();
        var watermark = DateTimeOffset.MinValue;

        await RaiseAsync(_desk, AutonomyLevel.Dark);
        await RaiseAsync(tablet, AutonomyLevel.Dark);
        _time.Advance(TimeSpan.FromMinutes(1));
        _laptop.Autonomy.Lower(Repository, AutonomyLevel.Manual, "laptop");
        var lower = Assert.Single(_laptop.Replication.ListChangedSince(DateTimeOffset.MinValue));

        _time.Advance(TimeSpan.FromMinutes(3));
        SaveSettings(_desk, Repository, new AutonomyLimits(DailyBudget: "3M tokens"), new AutonomySwitches(), false, ["infra/**"]);
        // Another repository's record from a desktop whose clock runs fast moves the push
        // watermark past every stamp this repository's record carries.
        SaveSettings(_desk, OtherRepository, new AutonomyLimits(DailyBudget: "1M tokens"), new AutonomySwitches(), false, []);
        var ahead = _time.GetUtcNow().AddHours(1);
        var fastClock = Assert.Single(_desk.Replication.ListChangedSince(DateTimeOffset.MinValue), change => change.Configuration.RepositoryAlias == OtherRepository);
        Assert.True(_desk.Replication.Offer(fastClock with { UpdatedAt = ahead }));
        Push();
        Assert.Equal(ahead, watermark);

        Assert.True(_desk.Replication.Offer(lower));
        Assert.Equal(AutonomyLevel.Manual, _desk.Autonomy.Get(Repository).Level);
        Push();

        foreach (var change in replica.Values) tablet.Replication.Offer(change);

        Assert.Equal(AutonomyLevel.Manual, tablet.Autonomy.Get(Repository).Level);

        // The desk's push, as the exchange makes it: everything past its watermark, into a
        // replica where a strictly later stamp wins.
        void Push()
        {
            foreach (var change in _desk.Replication.ListChangedSince(watermark))
            {
                if (!replica.TryGetValue(change.Id, out var stored) || change.UpdatedAt > stored.UpdatedAt) replica[change.Id] = change;
                if (change.UpdatedAt > watermark) watermark = change.UpdatedAt;
            }
        }
    }

    /// <summary>Lowering here clears the higher level shown as another device's: the lower is set
    /// after it, so it travels there and applies.</summary>
    [Fact]
    public async Task Lowering_here_clears_the_higher_level_shown_as_another_devices()
    {
        await RaiseAsync(_desk, AutonomyLevel.Dark);
        Assert.Equal(1, Exchange(_desk, _laptop));
        Assert.Equal(AutonomyLevel.Dark, AutonomyRecord.HigherElsewhere(_laptop.Autonomy.Get(Repository)));

        _time.Advance(TimeSpan.FromMinutes(1));
        _laptop.Autonomy.Lower(Repository, AutonomyLevel.Manual, "laptop");

        Assert.Null(AutonomyRecord.HigherElsewhere(_laptop.Autonomy.Get(Repository)));
        Exchange(_laptop, _desk);
        Assert.Equal(AutonomyLevel.Manual, _desk.Autonomy.Get(Repository).Level);
    }

    /// <summary>A lower made on one desktop still reaches another whose later setting reached the
    /// service first: the lowering desktop takes that setting and stamps the combined record past
    /// it, so the service, where only a strictly later stamp wins, takes the lower.</summary>
    [Fact]
    public async Task A_lower_still_travels_when_another_desktops_later_setting_reached_the_service_first()
    {
        await RaiseAsync(_desk, AutonomyLevel.Dark);
        await RaiseAsync(_laptop, AutonomyLevel.Dark);
        var replica = new Dictionary<Guid, FactoryConfigurationChange>();

        _time.Advance(TimeSpan.FromMinutes(1));
        _laptop.Autonomy.Lower(Repository, AutonomyLevel.Factory, "laptop");
        _time.Advance(TimeSpan.FromMinutes(1));
        SaveSettings(_desk, Repository, new AutonomyLimits(DailyBudget: "3M tokens"), new AutonomySwitches(), false, ["infra/**"]);

        Push(_desk);
        Assert.Equal(0, Push(_laptop));

        foreach (var change in replica.Values) _laptop.Replication.Offer(change);
        var laptop = _laptop.Autonomy.Get(Repository);
        Assert.Equal(AutonomyLevel.Factory, laptop.Level);
        Assert.Equal("3M tokens", laptop.Limits.DailyBudget);

        Assert.Equal(1, Push(_laptop));
        foreach (var change in replica.Values) _desk.Replication.Offer(change);

        Assert.Equal(AutonomyLevel.Factory, _desk.Autonomy.Get(Repository).Level);
        Assert.Equal("laptop", _laptop.Autonomy.Get(Repository).By);

        // The exchange settles: neither desktop stamps the record on again.
        Assert.Equal(0, Push(_desk));
        var settled = _laptop.Autonomy.Get(Repository);
        foreach (var change in replica.Values) Assert.False(_laptop.Replication.Offer(change));
        Assert.Equal(settled, _laptop.Autonomy.Get(Repository));
        Assert.Equal(0, Push(_laptop));

        // A push into a replica where a strictly later stamp wins: how many it took.
        int Push(Desktop from)
        {
            var taken = 0;
            foreach (var change in from.Replication.ListChangedSince(DateTimeOffset.MinValue))
            {
                if (replica.TryGetValue(change.Id, out var stored) && change.UpdatedAt <= stored.UpdatedAt) continue;
                replica[change.Id] = change;
                taken++;
            }

            return taken;
        }
    }

    /// <summary>The newest level a person set on another device is what the panel shows, from
    /// any record pulled in — here one whose settings are older than this desktop's.</summary>
    [Fact]
    public async Task Another_devices_newest_level_is_shown_from_a_record_whose_settings_are_older()
    {
        await RaiseAsync(_laptop, AutonomyLevel.Factory);
        var factory = Assert.Single(_laptop.Replication.ListChangedSince(DateTimeOffset.MinValue));
        _time.Advance(TimeSpan.FromMinutes(1));
        SaveSettings(_desk, Repository, new AutonomyLimits(DailyBudget: "3M tokens"), new AutonomySwitches(), false, ["infra/**"]);

        Assert.True(_desk.Replication.Offer(factory));

        var desk = _desk.Autonomy.Get(Repository);
        Assert.Equal(AutonomyLevel.Assisted, desk.Level);
        Assert.Equal(AutonomyLevel.Factory, AutonomyRecord.HigherElsewhere(desk));
        Assert.Equal("3M tokens", desk.Limits.DailyBudget);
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
        SaveSettings(_laptop, Repository, new AutonomyLimits(DailyBudget: "1M tokens"), new AutonomySwitches(SpecApproval: false), true, ["infra/**"]);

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
    public async Task The_push_lists_the_autonomy_records_oldest_first_and_never_the_lanes()
    {
        await RaiseAsync(_desk, AutonomyLevel.Factory);
        _time.Advance(TimeSpan.FromMinutes(1));
        SaveSettings(_desk, OtherRepository, new AutonomyLimits(DailyBudget: "1M tokens"), new AutonomySwitches(), false, []);
        _time.Advance(TimeSpan.FromMinutes(1));
        await _desk.Configurations.SaveAsync(Repository, FactoryContractResources.DefaultLanes.Replace("\"budget\": 2", "\"budget\": 3", StringComparison.Ordinal), "desk", TestContext.Current.CancellationToken);

        var pushed = _desk.Replication.ListChangedSince(DateTimeOffset.MinValue);

        Assert.Equal([Repository, OtherRepository], pushed.Select(change => change.Configuration.RepositoryAlias).ToArray());
        Assert.All(pushed, change => Assert.Equal(FactoryConfigurationIds.AutonomyKind, change.Configuration.Kind));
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
            var autonomy = new FactoryAutonomyStore(_temp.Path);
            Store = autonomy;
            Configurations = new FactoryConfigurations(new FactoryConfigurationStore(_temp.Path), new UnreadableFactoryConfigurationFiles(), time);
            Autonomy = new FactoryAutonomy(autonomy, new MetFacts(), new ConfirmingConsent(), time);
            Replication = new FactoryConfigurationReplication(autonomy, time);
        }

        public string Name { get; }

        public string Folder => _temp.Path;

        public FactoryAutonomyStore Store { get; }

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
