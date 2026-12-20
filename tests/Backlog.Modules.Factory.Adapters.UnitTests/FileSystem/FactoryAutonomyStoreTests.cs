using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Autonomy;
using Backlog.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.FileSystem;

/// <summary>
/// The autonomy record on disk (local ADR 0094 §22): one file per repository under
/// <c>factory-autonomy</c> in the storage folder, what survives a new store over the same
/// folder, and a damaged file reading as the default record — never a higher level.
/// </summary>
public sealed class FactoryAutonomyStoreTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";

    private readonly TemporaryDirectory _temp = new("factory-autonomy-store-tests");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private FactoryAutonomy Autonomy() => new(new FactoryAutonomyStore(_temp.Path), new UnknownAutonomyRepositoryFacts(), new UnavailableUserConsent(), _time);

    private string Folder => Path.Combine(_temp.Path, FactoryAutonomyStore.FolderName);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_record_survives_a_new_store_over_the_same_folder()
    {
        var autonomy = Autonomy();
        new FactoryAutonomyStore(_temp.Path).Update(Repository, _ => AutonomyRecord.Default(Repository) with
        {
            Limits = new AutonomyLimits("2M tokens", "300k tokens", 3, 4, 2, 1),
            Switches = new AutonomySwitches(false, true, false, 20),
            AutoMerge = true,
        });
        autonomy.SaveProtectedPaths(Repository, ["infra/**"], "Job");
        autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");
        var saved = autonomy.Get(Repository);

        var read = Autonomy().Get(Repository.ToLowerInvariant());

        Assert.Equal(saved with { ProtectedPaths = [] }, read with { ProtectedPaths = [] });
        Assert.Equal(["infra/**"], read.ProtectedPaths);
        Assert.Equal(AutonomyLevel.Manual, read.Level);
        Assert.Single(Directory.GetFiles(Folder, "*.json"));
        Assert.Contains("\"level\": \"manual\"", File.ReadAllText(Directory.GetFiles(Folder, "*.json")[0]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "repositoryAlias": "JSdotNet/Backlog", "level": "unlimited" }""")]
    [InlineData("""{ "repositoryAlias": "JSdotNet/Backlog", "level": 3 }""")]
    [InlineData("""{ "repositoryAlias": "JSdotNet/Backlog", "level": "dark" }""")]
    public void A_damaged_file_reads_as_the_default_record(string text)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, CachePaths.Safe("jsdotnet/backlog") + ".json"), text);

        var record = Autonomy().Get(Repository);

        Assert.Equal(AutonomyRecord.Default(Repository), record);
    }

    /// <summary>A record saved before the record replicated has no <c>levelSetAt</c> and no
    /// <c>otherDeviceLevel</c>: it reads as a level nobody set and no other device seen — the
    /// added fields' safe defaults, so no migration is owed.</summary>
    [Fact]
    public void A_record_saved_before_replication_reads_its_level_as_set_by_nobody()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, CachePaths.Safe("jsdotnet/backlog") + ".json"), """
            {
              "id": "00000000-0000-0000-0000-000000000001",
              "repositoryAlias": "JSdotNet/Backlog",
              "level": "dark",
              "limits": { "agentsAtOnce": 5, "openPullRequests": 5, "mergesPerDay": 5, "pauseAfterFailures": 3 },
              "switches": { "protectedAreas": true, "devbookChanges": true, "specApproval": true, "spotCheckShare": 10 },
              "reviewer": { "provider": "other-than-builder", "ifUnavailable": "wait" },
              "autoMerge": false,
              "protectedPaths": [ "infra/**" ],
              "by": "Job",
              "updatedAt": "2026-12-04T09:00:00+00:00"
            }
            """);

        var record = Autonomy().Get(Repository);

        Assert.Equal(AutonomyLevel.Dark, record.Level);
        Assert.Equal(DateTimeOffset.MinValue, record.LevelSetAt);
        Assert.Null(record.OtherDeviceLevel);
    }

    [Fact]
    public void An_unknown_other_device_level_reads_as_the_default_record()
    {
        var autonomy = Autonomy();
        autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");
        var path = Directory.GetFiles(Folder, "*.json")[0];
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"otherDeviceLevel\": null", "\"otherDeviceLevel\": \"unlimited\"", StringComparison.Ordinal));

        Assert.Equal(AutonomyRecord.Default(Repository), Autonomy().Get(Repository));
    }
}
