using System.Text.Json.Nodes;

using Backlog.SharedKernel.Replication;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// A repository's review folders (local ADR 0089 §4): repository-relative folders
/// outside its devbook that the Devbook area shows for reading and remarks.
/// <para>
/// Shared, in the registry row beside the pull request label filter, so the list
/// travels to every paired device inside the registry document (local ADR 0088 §6) with
/// no sync code of its own — the requirement "Review folders follow the repository to
/// every device". Asserted against the files as well as through <c>Current</c>, for
/// the reason <see cref="RepositoryRegistrySplitTests"/> gives.
/// </para>
/// </summary>
public sealed class ReviewFolderSettingsTests : IDisposable
{
    private const string NotConfigured = "That repository is no longer configured.";

    private readonly TemporaryDirectory _temp = new("review-folder-settings-tests");

    private string WorkspaceRoot(string device = "a") => _temp.Combine(device, "workspace");

    private string LocalPath(string device = "a") => _temp.Combine(device, "local", "github.json");

    private GitHubSettingsStore Store(string device = "a") => new(LocalPath(device), () => WorkspaceRoot(device));

    private static GitHubRepositoryRef Repository(string alias, string name) => new(alias, "JSdotNet", name);

    private GitHubSettingsStore Configured(string device = "a")
    {
        var store = Store(device);
        Assert.IsType<Ok>(store.SetRepositories([Repository("app-defaults", "app-defaults"), Repository("backlog", "Backlog")]).Value);
        return store;
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_repository_starts_with_no_review_folder() =>
        Assert.Empty(Configured().Current.Find("app-defaults")!.ReviewFolders);

    [Fact]
    public void A_path_typed_the_windows_way_is_saved_with_forward_slashes()
    {
        var store = Configured();

        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", @"defaults\guides\").Value);

        Assert.Equal(["defaults/guides"], store.Current.Find("app-defaults")!.ReviewFolders);
        Assert.Empty(store.Current.Find("backlog")!.ReviewFolders);
    }

    [Fact]
    public void A_path_that_leaves_the_repository_is_refused_and_nothing_is_saved()
    {
        var store = Configured();
        var registry = File.ReadAllText(store.RegistryPath);

        var refusal = store.AddReviewFolder("app-defaults", "../other-repo/docs");

        Assert.Equal("A review folder is a path inside the repository: it cannot have a '.', '..' or empty part.", Assert.IsType<Failure>(refusal.Value).Error.Message);
        Assert.Empty(store.Current.Find("app-defaults")!.ReviewFolders);
        Assert.Equal(registry, File.ReadAllText(store.RegistryPath));
    }

    [Fact]
    public void A_folder_inside_the_devbook_is_refused()
    {
        var store = Configured();

        Assert.Equal("That folder is already part of the devbook.", Assert.IsType<Failure>(store.AddReviewFolder("app-defaults", ".devbook/arc42").Value).Error.Message);
        Assert.Empty(store.Current.Find("app-defaults")!.ReviewFolders);
    }

    [Fact]
    public void The_same_folder_twice_is_refused_in_any_case()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "defaults").Value);

        Assert.Equal("That folder is already listed.", Assert.IsType<Failure>(store.AddReviewFolder("app-defaults", "Defaults").Value).Error.Message);
        Assert.Equal(["defaults"], store.Current.Find("app-defaults")!.ReviewFolders);
    }

    [Fact]
    public void Folders_keep_the_order_they_were_added_in_and_one_can_be_removed()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "defaults").Value);
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "templates").Value);
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "docs/guides").Value);

        Assert.IsType<Ok>(store.RemoveReviewFolder("app-defaults", "Templates/").Value);

        Assert.Equal(["defaults", "docs/guides"], store.Current.Find("app-defaults")!.ReviewFolders);
    }

    [Fact]
    public void An_unknown_repository_is_refused()
    {
        var store = Configured();

        Assert.Equal(NotConfigured, Assert.IsType<Failure>(store.AddReviewFolder("nope", "defaults").Value).Error.Message);
        Assert.Equal(NotConfigured, Assert.IsType<Failure>(store.RemoveReviewFolder("nope", "defaults").Value).Error.Message);
    }

    [Fact]
    public void Adding_a_folder_raises_changed()
    {
        var store = Configured();
        var raised = 0;
        store.Changed += () => raised++;

        store.AddReviewFolder("app-defaults", "defaults");

        Assert.Equal(1, raised);
    }

    [Fact]
    public void The_list_lives_in_the_shared_registry_and_survives_a_restart()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "defaults").Value);

        var row = RegistryRow(store, "JSdotNet/app-defaults");
        Assert.Equal(["defaults"], row["reviewFolders"]!.AsArray().Select(folder => (string?)folder));
        Assert.DoesNotContain("reviewFolders", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);

        Assert.Equal(["defaults"], Store().Current.Find("app-defaults")!.ReviewFolders);
    }

    /// <summary>A workspace nobody listed a folder in writes the registry it always
    /// wrote, so an older build reads it unchanged.</summary>
    [Fact]
    public void An_empty_list_is_absent_from_the_registry()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "defaults").Value);
        Assert.IsType<Ok>(store.RemoveReviewFolder("app-defaults", "defaults").Value);

        Assert.DoesNotContain("reviewFolders", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
        Assert.Empty(store.Current.Find("app-defaults")!.ReviewFolders);
    }

    [Fact]
    public void A_registry_written_before_review_folders_loads_unchanged()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetPullRequestLabels("app-defaults", ["docs"]).Value);
        var registry = File.ReadAllText(store.RegistryPath);

        var reloaded = Store();

        Assert.Empty(reloaded.Current.Find("app-defaults")!.ReviewFolders);
        Assert.Equal(["docs"], reloaded.Current.Find("app-defaults")!.PullRequestLabels);
        Assert.Equal(registry, File.ReadAllText(store.RegistryPath));
    }

    /// <summary>Another device, or a hand edit, may state a folder this build would
    /// refuse. It is dropped on read rather than shown as a tab that reads outside the
    /// repository or inside its devbook.</summary>
    [Fact]
    public void A_folder_the_rules_refuse_is_dropped_when_the_registry_is_read()
    {
        var store = Configured();
        var registry = JsonNode.Parse(File.ReadAllText(store.RegistryPath))!;
        var row = registry["repositories"]!.AsArray().Single(r => (string?)r!["id"] == "JSdotNet/app-defaults")!;
        row["reviewFolders"] = new JsonArray("defaults", "../other", "Defaults/", ".devbook/arc42", @"docs\guides");
        File.WriteAllText(store.RegistryPath, registry.ToJsonString());

        Assert.Equal(["defaults", "docs/guides"], Store().Current.Find("app-defaults")!.ReviewFolders);
    }

    /// <summary>The repositories text box rebuilds every row from text that has no
    /// review folders in it; the list must not be lost to a keystroke there — nor to
    /// the other mutators that rebuild a row, a rename and archiving among them.</summary>
    [Fact]
    public void Every_other_mutator_keeps_the_list()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "defaults").Value);

        Assert.IsType<Ok>(store.SetRepositories([Repository("app-defaults", "app-defaults"), Repository("backlog", "Backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("app-defaults", 2).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("app-defaults", _temp.Combine("clone")).Value);
        Assert.IsType<Ok>(store.SetDevbookSource("app-defaults", "main", useLocalFolder: false).Value);
        Assert.IsType<Ok>(store.SetDevbookFolder("app-defaults", ".arc42", enabled: true, "defaults/arc42").Value);
        Assert.IsType<Ok>(store.SetPullRequestLabels("app-defaults", ["docs"]).Value);
        Assert.IsType<Ok>(store.SetRepositoryArchived("app-defaults", archived: true).Value);
        Assert.IsType<Ok>(store.SetRepositoryArchived("app-defaults", archived: false).Value);
        Assert.IsType<Ok>(store.RenameRepository("app-defaults", "JSdotNet/app-defaults2", out _).Value);

        var renamed = store.Current.Repositories.Single(r => r.FullName == "JSdotNet/app-defaults2");
        Assert.Equal(["defaults"], renamed.ReviewFolders);
        Assert.Equal(["defaults"], Store().Current.Repositories.Single(r => r.FullName == "JSdotNet/app-defaults2").ReviewFolders);
    }

    [Fact]
    public void Archiving_keeps_the_list()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "defaults").Value);

        Assert.IsType<Ok>(store.SetRepositoryArchived("app-defaults", archived: true).Value);

        Assert.True(store.Current.Find("app-defaults")!.Archived);
        Assert.Equal(["defaults"], store.Current.Find("app-defaults")!.ReviewFolders);
    }

    [Fact]
    public void Changing_the_list_gives_the_registry_document_a_new_version()
    {
        var store = Configured();
        var before = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;

        Assert.IsType<Ok>(store.AddReviewFolder("app-defaults", "defaults").Value);

        var after = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;
        Assert.True(after > before);
    }

    /// <summary>The scenario "A device with no clone": the second device has never
    /// cloned the repository and still gets the folder, in the registry document
    /// it syncs.</summary>
    [Fact]
    public void A_device_with_no_clone()
    {
        // Given: the person adds the review folder defaults to app-defaults on one device.
        var a = Configured("a");
        var b = Store("b");
        Assert.IsType<Ok>(a.AddReviewFolder("app-defaults", "defaults").Value);

        // When: a second device with no clone of app-defaults syncs.
        var copy = a.ReadReplica(GitHubSharedDocument.Registry);
        Assert.NotNull(copy);
        var outcome = b.ApplyReplica(GitHubSharedDocument.Registry, copy);

        // Then
        Assert.Equal(ReplicaOutcome.Taken, outcome);
        Assert.Equal(["defaults"], b.Current.Find("app-defaults")!.ReviewFolders);
        Assert.Null(b.Current.Find("app-defaults")!.CloneDirectory);
        Assert.Equal(["defaults"], Store("b").Current.Find("app-defaults")!.ReviewFolders);
    }

    private static JsonNode RegistryRow(GitHubSettingsStore store, string id) =>
        JsonNode.Parse(File.ReadAllText(store.RegistryPath))!["repositories"]!.AsArray().Single(r => (string?)r!["id"] == id)!;
}
