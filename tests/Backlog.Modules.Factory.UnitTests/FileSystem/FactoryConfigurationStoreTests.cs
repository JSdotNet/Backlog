using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.FileSystem;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests.FileSystem;

/// <summary>
/// What this device keeps beside a repository's <c>.devbook/factory.json</c> (local ADR 0094 §22), on disk under <c>factory-configurations/state</c> in the storage folder: the draft,
/// the pending pull request, the export and the last file read survive a new store over the same
/// folder. The versioned store Backlog kept before is read, never written, and only for its live
/// version.
/// </summary>
public sealed class FactoryConfigurationStoreTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";

    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("factory-configuration-store-tests");

    private FactoryConfigurationStore Store() => new(_temp.Path);

    private string Folder => Path.Combine(_temp.Path, FactoryConfigurationStore.FolderName);

    public void Dispose() => _temp.Dispose();

    private static FactoryLocalState Everything() =>
        new(
            Repository,
            new FactoryConfigurationDraft("{ }", [new FactoryRefusal(FactoryRefusalCodes.Shape, "")], "Pat", At),
            new FactoryPendingPullRequest("JSdotNet/Backlog", 42, "https://github.com/JSdotNet/Backlog/pull/42", "factory/jsdotnet-backlog", At),
            new FactoryExport(41, "https://github.com/JSdotNet/Backlog/pull/41", At),
            new FactoryFileRead(FactoryConfigurationSource.Clone, "{ \"start\": [] }", "abc123", "main", "{ \"phases\": {} }", Behind: new FactoryCloneDistance(3, "main")));

    [Fact]
    public void The_state_survives_a_new_store_over_the_same_folder()
    {
        Store().Update(Repository, _ => Everything());

        var reread = Store().Read("jsdotnet/backlog");

        Assert.NotNull(reread);
        Assert.Equal(Everything().Draft!.Configuration, reread.Draft!.Configuration);
        Assert.Equal(Everything().Draft!.Refusals, reread.Draft.Refusals);
        Assert.Equal(Everything().Pending, reread.Pending);
        Assert.Equal(Everything().Export, reread.Export);
        Assert.Equal(Everything().LastRead, reread.LastRead);
        Assert.Single(Directory.GetFiles(Path.Combine(Folder, FactoryConfigurationStore.StateFolderName), "*.json"));
    }

    [Fact]
    public void A_state_file_from_before_config_json_was_read_still_loads()
    {
        var states = Path.Combine(Folder, FactoryConfigurationStore.StateFolderName);
        Directory.CreateDirectory(states);
        File.WriteAllText(Path.Combine(states, "jsdotnet_backlog.json"), """
            {
              "repositoryAlias": "JSdotNet/Backlog",
              "draft": null,
              "pending": null,
              "export": null,
              "lastRead": { "source": 1, "text": "{ }", "commit": "abc123", "branch": "main" }
            }
            """);

        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.Clone, "{ }", "abc123", "main"), Store().Read(Repository)!.LastRead);
    }

    [Fact]
    public void A_change_that_answers_null_writes_nothing()
    {
        var store = Store();

        Assert.Null(store.Update(Repository, _ => null));
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void A_damaged_state_file_reads_as_none()
    {
        var states = Path.Combine(Folder, FactoryConfigurationStore.StateFolderName);
        Directory.CreateDirectory(states);
        File.WriteAllText(Path.Combine(states, "jsdotnet_backlog.json"), "{ not json");

        Assert.Null(Store().Read(Repository));
    }

    [Fact]
    public void The_earlier_store_answers_its_live_version_and_is_never_written()
    {
        Directory.CreateDirectory(Folder);
        var legacy = Path.Combine(Folder, "jsdotnet_backlog.json");
        File.WriteAllText(legacy, $$"""
            {
              "id": "{{FactoryConfigurationIds.For(Repository)}}",
              "repositoryAlias": "JSdotNet/Backlog",
              "versions": [
                { "number": 1, "configuration": "{ }", "by": "Jobs", "at": "2026-11-01T09:00:00+00:00" },
                { "number": 2, "configuration": {{System.Text.Json.JsonSerializer.Serialize(FactoryContractResources.DefaultLanes)}}, "by": "Pat", "at": "2026-11-02T09:00:00+00:00", "revertedFrom": 1 }
              ],
              "draft": null,
              "updatedAt": "2026-11-02T09:00:00+00:00"
            }
            """);
        var written = File.GetLastWriteTimeUtc(legacy);
        var store = Store();

        var live = store.ReadStoredLive("jsdotnet/backlog");
        store.Update(Repository, _ => Everything());

        Assert.Equal(new FactoryConfigurationVersion(2, FactoryContractResources.DefaultLanes, "Pat", new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero), 1), live);
        Assert.Equal(written, File.GetLastWriteTimeUtc(legacy));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"repositoryAlias":"JSdotNet/Backlog","versions":[]}""")]
    public void An_earlier_store_file_with_no_version_answers_none(string text)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "jsdotnet_backlog.json"), text);

        Assert.Null(Store().ReadStoredLive(Repository));
        Assert.Null(Store().ReadStoredLive("JSdotNet/Elsewhere"));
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
        store.Update(Repository, _ => Everything());

        root = other.Path;

        Assert.Null(store.Read(Repository));
    }
}
