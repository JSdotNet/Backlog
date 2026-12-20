using System.Text.Json.Nodes;


namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// An archived repository (local ADR 0102): a third, reversible state beside active
/// and removed, that keeps everything the repository is.
/// <para>
/// The flag is shared, in the registry row beside the alias and the hue, so it travels
/// to every paired device inside the registry document (local ADR 0088 §6) with no sync
/// code of its own; <c>GitHubSettingsReplicationTests</c> carries it across.
/// Asserted against the files as well as through <c>Current</c>, for the reason
/// <see cref="RepositoryRegistrySplitTests"/> gives.
/// </para>
/// </summary>
public sealed class RepositoryArchiveTests : IDisposable
{
    private const string NotConfigured = "That repository is no longer configured.";

    private const string LastActive = "One repository must stay active.";

    /// <summary>The refusal is the guard's own error: its code is the rule id and its message
    /// the sentence Settings shows (local ADR 0079 §3).</summary>
    private static void AssertLastActive(Result result)
    {
        var refused = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal("repositories.repository-registry.last-active-repository-stays", refused.Code);
        Assert.Equal(LastActive, refused.Message);
    }

    private const string RegistryUnreadable =
        "The repository registry couldn't be read, so repositories can't be changed right now.";

    private readonly TemporaryDirectory _temp = new("repository-archive-tests");

    private string WorkspaceRoot(string device = "a") => _temp.Combine(device, "workspace");

    private string LocalPath(string device = "a") => _temp.Combine(device, "local", "github.json");

    private GitHubSettingsStore Store(string device = "a") => new(LocalPath(device), () => WorkspaceRoot(device));

    private static GitHubRepositoryRef Repository(string alias, string name) => new(alias, "JSdotNet", name);

    private GitHubSettingsStore Configured(string device = "a")
    {
        var store = Store(device);
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("almanac", "Almanac")]).Value);
        return store;
    }

    public void Dispose() => _temp.Dispose();

    private static JsonNode RegistryRow(GitHubSettingsStore store, string id) =>
        JsonNode.Parse(File.ReadAllText(store.RegistryPath))!["repositories"]!.AsArray()
            .Single(r => (string?)r!["id"] == id)!;

    // --- The flag and its document ---------------------------------------------

    [Fact]
    public void A_repository_starts_active()
    {
        var store = Configured();

        Assert.False(store.Current.Find("backlog")!.Archived);
        Assert.False(store.Current.Find("almanac")!.Archived);
    }

    [Fact]
    public void An_archived_repository_writes_archived_true_to_the_registry_and_survives_a_reload()
    {
        var store = Configured();

        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        Assert.True(store.Current.Find("almanac")!.Archived);
        Assert.True((bool)RegistryRow(store, "JSdotNet/Almanac")["archived"]!);
        Assert.DoesNotContain("archived", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);

        Assert.True(Store().Current.Find("almanac")!.Archived);
        Assert.False(Store().Current.Find("backlog")!.Archived);
    }

    /// <summary>A workspace nobody archived anything in writes the registry rows it
    /// always wrote, so an older build reads them unchanged.</summary>
    [Fact]
    public void An_active_row_omits_the_key_and_its_rows_are_byte_identical_to_never_archived()
    {
        var untouched = Configured("untouched");
        var toggled = Configured("toggled");

        Assert.IsType<Ok>(toggled.SetRepositoryArchived("almanac", archived: true).Value);
        Assert.IsType<Ok>(toggled.SetRepositoryArchived("almanac", archived: false).Value);

        Assert.DoesNotContain("archived", File.ReadAllText(toggled.RegistryPath), StringComparison.Ordinal);
        Assert.Equal(
            JsonNode.Parse(File.ReadAllText(untouched.RegistryPath))!["repositories"]!.ToJsonString(),
            JsonNode.Parse(File.ReadAllText(toggled.RegistryPath))!["repositories"]!.ToJsonString());
    }

    [Fact]
    public void Archiving_can_be_asked_by_id_as_well_as_by_alias_and_raises_changed()
    {
        var store = Configured();
        var raised = 0;
        store.Changed += () => raised++;

        Assert.IsType<Ok>(store.SetRepositoryArchived("JSdotNet/Almanac", archived: true).Value);

        Assert.True(store.Current.Find("almanac")!.Archived);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Archiving_gives_the_registry_document_a_new_version()
    {
        var store = Configured();
        var before = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;

        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        var after = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;
        Assert.True(after > before);
    }

    // --- Archiving keeps identity and settings (I1) -------------------------------

    [Fact]
    public void Archiving_and_unarchiving_change_nothing_but_the_flag()
    {
        var store = Configured();
        var clone = _temp.Combine("clone");
        Assert.IsType<Ok>(store.SetRepositoryColour("almanac", 4).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("almanac", "ghp_secret").Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("almanac", clone).Value);
        Assert.IsType<Ok>(store.SetPullRequestLabels("almanac", ["frontend"]).Value);
        Assert.IsType<Ok>(store.SetDevbookSource("almanac", "release", useLocalFolder: false).Value);

        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);
        AssertSettingsKept(Store().Current.Find("almanac")!);

        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: false).Value);
        var restored = Store().Current.Find("almanac")!;
        Assert.False(restored.Archived);
        AssertSettingsKept(restored);

        void AssertSettingsKept(GitHubRepositoryRef repository)
        {
            Assert.Equal("JSdotNet/Almanac", repository.FullName);
            Assert.Equal("almanac", repository.Alias);
            Assert.Equal(4, repository.Colour);
            Assert.Equal("ghp_secret", repository.Token);
            Assert.Equal(clone, repository.CloneDirectory);
            Assert.Equal(["frontend"], repository.PullRequestLabels);
            Assert.Equal("release", repository.DevbookBranch);
            Assert.False(repository.UseLocalDevbookFolder);
        }
    }

    [Fact]
    public void An_archived_repository_is_still_configured_and_found_by_alias_and_by_id()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        Assert.Equal(2, store.Current.Repositories.Count);
        Assert.Equal("JSdotNet/Almanac", store.Current.Find("almanac")!.FullName);
        Assert.Equal("almanac", store.Current.Find("JSdotNet/Almanac")!.Alias);
    }

    // --- Refusals (I2) ---------------------------------------------------------------

    [Fact]
    public void The_last_active_repository_cannot_be_archived()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        AssertLastActive(store.SetRepositoryArchived("backlog", archived: true));

        Assert.False(store.Current.Find("backlog")!.Archived);
        Assert.False(Store().Current.Find("backlog")!.Archived);
    }

    [Fact]
    public void A_single_repository_cannot_be_archived()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);

        AssertLastActive(store.SetRepositoryArchived("backlog", archived: true));
        Assert.False(store.Current.Find("backlog")!.Archived);
    }

    /// <summary>The registry keeps an active repository however the last one would go:
    /// removed from its card, dropped from the re-typed list, or merged into an archived
    /// one. Each is refused with the archive sentence and changes nothing.</summary>
    [Fact]
    public void The_last_active_repository_cannot_be_removed_dropped_or_merged_away_while_others_are_archived()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        AssertLastActive(store.RemoveRepository("backlog"));
        AssertLastActive(store.SetRepositories([Repository("almanac", "Almanac")]));
        AssertLastActive(store.RenameRepository("backlog", "JSdotNet/Almanac", out var rename));

        Assert.Null(rename);
        Assert.Equal(["backlog", "almanac"], Store().Current.Repositories.Select(r => r.Alias));
        Assert.Equal("backlog", Store().Current.DefaultRepository!.Alias);
        Assert.Empty(Store().Current.Renames);
        Assert.Empty(Store().Current.Removals);
    }

    [Fact]
    public void Removing_every_repository_is_not_refused()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog")]).Value);

        Assert.IsType<Ok>(store.RemoveRepository("backlog").Value);
        Assert.Empty(store.Current.Repositories);
    }

    [Fact]
    public void Archiving_an_archived_repository_again_is_not_refused_as_the_last_active_one()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);
        Assert.True(store.Current.Find("almanac")!.Archived);
    }

    [Fact]
    public void An_unknown_repository_is_refused()
    {
        var store = Configured();

        Assert.Equal(NotConfigured, Assert.IsType<Failure>(store.SetRepositoryArchived("nope", archived: true).Value).Error.Message);
    }

    [Fact]
    public void Archiving_is_refused_while_the_registry_is_unreadable()
    {
        var store = Configured();
        File.WriteAllText(store.RegistryPath, "{ this is not json");
        var reopened = Store();

        Assert.Equal(
            Error.Unexpected("repositories.registry_unreadable", RegistryUnreadable),
            Assert.IsType<Failure>(reopened.SetRepositoryArchived("backlog", archived: true).Value).Error);
        Assert.Equal("{ this is not json", File.ReadAllText(reopened.RegistryPath));
    }

    // --- The default repository is the first active one (I3) ---------------------

    [Fact]
    public void The_default_repository_skips_an_archived_first_entry()
    {
        var store = Configured();
        Assert.Equal("backlog", store.Current.DefaultRepository!.Alias);

        Assert.IsType<Ok>(store.SetRepositoryArchived("backlog", archived: true).Value);

        Assert.Equal("almanac", store.Current.DefaultRepository!.Alias);
        Assert.Equal(["almanac"], store.Current.ActiveRepositories.Select(r => r.Alias));
    }

    [Fact]
    public void A_settings_value_with_no_repositories_has_no_default()
    {
        var settings = new GitHubSettings();

        Assert.Null(settings.DefaultRepository);
        Assert.Empty(settings.ActiveRepositories);
    }

    // --- Every other mutator keeps the flag (I4 and the re-typed text box) ----------

    /// <summary>The repositories text box rebuilds every row from text that has no flag
    /// in it; a keystroke there must not unarchive every repository.</summary>
    [Fact]
    public void A_re_typed_repositories_list_keeps_the_flag()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("almanac", "Almanac")]).Value);

        Assert.True(store.Current.Find("almanac")!.Archived);
        Assert.True(Store().Current.Find("almanac")!.Archived);
    }

    [Fact]
    public void Every_other_mutator_keeps_the_flag()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        Assert.IsType<Ok>(store.SetRepositoryColour("almanac", 2).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("almanac", _temp.Combine("clone")).Value);
        Assert.IsType<Ok>(store.SetPullRequestLabels("almanac", ["frontend"]).Value);
        Assert.IsType<Ok>(store.SetDevbookSource("almanac", "main", useLocalFolder: false).Value);
        Assert.IsType<Ok>(store.SetRepositoryToken("almanac", "ghp_secret").Value);

        Assert.True(Store().Current.Find("almanac")!.Archived);
    }

    [Fact]
    public void A_rename_keeps_an_archived_repository_archived()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        Assert.IsType<Ok>(store.RenameRepository("almanac", "JSdotNet/Almanac2", out _).Value);

        Assert.True(store.Current.Find("JSdotNet/Almanac2")!.Archived);
        Assert.True(Store().Current.Find("JSdotNet/Almanac")!.Archived);
    }

    [Fact]
    public void A_merge_keeps_the_repository_it_keeps_archived_as_it_was()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories(
        [
            Repository("backlog", "Backlog"),
            Repository("almanac", "Almanac"),
            Repository("placeholder", "Placeholder")
        ]).Value);
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        // An active row merged into an archived one leaves it archived.
        Assert.IsType<Ok>(store.RenameRepository("placeholder", "JSdotNet/Almanac", out _).Value);
        Assert.True(Store().Current.Find("almanac")!.Archived);
    }

    [Fact]
    public void A_merge_of_an_archived_row_into_an_active_one_leaves_it_active()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories(
        [
            Repository("backlog", "Backlog"),
            Repository("almanac", "Almanac"),
            Repository("placeholder", "Placeholder")
        ]).Value);
        Assert.IsType<Ok>(store.SetRepositoryArchived("placeholder", archived: true).Value);

        Assert.IsType<Ok>(store.RenameRepository("placeholder", "JSdotNet/Almanac", out _).Value);

        Assert.False(Store().Current.Find("almanac")!.Archived);
        Assert.Equal(2, Store().Current.Repositories.Count);
    }
}
