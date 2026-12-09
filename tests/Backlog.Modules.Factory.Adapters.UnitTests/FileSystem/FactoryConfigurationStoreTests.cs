using System.Text.Json.Nodes;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.FileSystem;

/// <summary>
/// The Factory's own store, on disk (local ADR 0081 §1): one file per repository under
/// <c>factory-configurations</c> in the storage folder, what survives a new store over the same
/// folder — versions, who and when, and the draft — what a push selects, and replication's
/// precedence: strictly later wins whole, a tie is refused, and this device's draft stays.
/// </summary>
public sealed class FactoryConfigurationStoreTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";

    private readonly TemporaryDirectory _temp = new("factory-configuration-store-tests");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private FactoryConfigurationStore Store() => new(_temp.Path);

    private string Folder => Path.Combine(_temp.Path, FactoryConfigurationStore.FolderName);

    public void Dispose() => _temp.Dispose();

    private static string Edited(int budget)
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["steps"]!["review"]!["budget"] = budget;
        return configuration.ToJsonString();
    }

    private static string Invalid()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["start"] = new JsonArray("scope");
        return configuration.ToJsonString();
    }

    [Fact]
    public void Versions_and_the_draft_survive_a_new_store_over_the_same_folder()
    {
        var configurations = new FactoryConfigurations(Store(), _time);
        configurations.Open(Repository, "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));
        configurations.Save(Repository, Edited(4), "Pat");
        _time.Advance(TimeSpan.FromMinutes(1));
        var saved = configurations.Save(Repository, Invalid(), "Pat").Record!;

        var reread = Store().Read("jsdotnet/backlog");

        Assert.NotNull(reread);
        Assert.Equal(saved.Id, reread.Id);
        Assert.Equal(saved.UpdatedAt, reread.UpdatedAt);
        Assert.Equal(saved.Versions, reread.Versions);
        Assert.Equal("Pat", reread.Live.By);
        Assert.Equal(Invalid(), reread.Draft!.Configuration);
        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.SharedStart, "start")], reread.Draft.Refusals);
        Assert.Single(Directory.GetFiles(Folder, "*.json"));
    }

    [Fact]
    public void A_damaged_file_reads_as_no_configuration()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "jsdotnet_backlog.json"), "{ not json");
        File.WriteAllText(Path.Combine(Folder, "empty.json"), """{"repositoryAlias":"a/b","versions":[]}""");

        var store = Store();

        Assert.Null(store.Read(Repository));
        Assert.Null(store.Read("a/b"));
        Assert.Empty(store.ListChangedSince(DateTimeOffset.MinValue));
    }

    [Fact]
    public void A_push_lists_what_changed_after_the_watermark_oldest_first()
    {
        var configurations = new FactoryConfigurations(Store(), _time);
        configurations.Save("JSdotNet/Second", Edited(4), "Jobs");
        var watermark = _time.GetUtcNow();
        _time.Advance(TimeSpan.FromMinutes(1));
        configurations.Save("JSdotNet/Third", Edited(4), "Jobs");
        _time.Advance(TimeSpan.FromMinutes(1));
        configurations.Save(Repository, Edited(4), "Jobs");

        var changed = Store().ListChangedSince(watermark);

        Assert.Equal(["JSdotNet/Third", Repository], changed.Select(r => r.RepositoryAlias));
    }

    [Fact]
    public void A_later_record_from_another_device_wins_whole_and_this_device_keeps_its_draft()
    {
        var store = Store();
        var configurations = new FactoryConfigurations(store, _time);
        var held = configurations.Open(Repository, "Jobs");
        configurations.Save(Repository, Invalid(), "Jobs");

        var arriving = held with
        {
            Versions = [.. held.Versions, new FactoryConfigurationVersion(2, Edited(6), "Other desk", held.UpdatedAt.AddMinutes(2))],
            UpdatedAt = held.UpdatedAt.AddMinutes(2),
        };

        Assert.True(store.Apply(arriving));

        var now = Store().Read(Repository)!;
        Assert.Equal(arriving.Versions, now.Versions);
        Assert.Equal(arriving.UpdatedAt, now.UpdatedAt);
        Assert.Equal(Invalid(), now.Draft!.Configuration);
    }

    [Fact]
    public void A_tie_or_an_older_record_is_refused()
    {
        var store = Store();
        var held = new FactoryConfigurations(store, _time).Open(Repository, "Jobs");
        var other = held with { Versions = [new FactoryConfigurationVersion(1, Edited(9), "Other desk", held.UpdatedAt)] };

        Assert.False(store.Apply(other));
        Assert.False(store.Apply(other with { UpdatedAt = held.UpdatedAt.AddTicks(-1) }));
        Assert.Equal(FactoryContractResources.DefaultLanes, store.Read(Repository)!.Live.Configuration);
    }

    [Fact]
    public void The_folder_moves_with_the_backlog()
    {
        Assert.Contains(FactoryConfigurationStore.FolderName, WorkspaceSettingsStore.OwnedRootFolders);
    }

    [Fact]
    public void A_moved_root_is_read_again_from_the_new_place()
    {
        using var other = new TemporaryDirectory("factory-configuration-store-moved");
        var root = _temp.Path;
        var store = new FactoryConfigurationStore(() => root);
        new FactoryConfigurations(store, _time).Open(Repository, "Jobs");

        root = other.Path;

        Assert.Null(store.Read(Repository));
    }
}
