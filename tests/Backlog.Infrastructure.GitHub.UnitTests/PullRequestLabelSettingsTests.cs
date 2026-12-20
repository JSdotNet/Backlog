using System.Text.Json.Nodes;

using Backlog.SharedKernel.Replication;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// A repository's pull request label filter: the labels its pull requests list is
/// narrowed to.
/// <para>
/// Shared, in the registry row beside the alias and the hue, so it travels to every
/// paired device inside the registry document (local ADR 0088 §6) with no sync code of
/// its own. Asserted against the files as well as through <c>Current</c>, for the
/// reason <see cref="RepositoryRegistrySplitTests"/> gives.
/// </para>
/// </summary>
public sealed class PullRequestLabelSettingsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("pull-request-label-settings-tests");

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

    [Fact]
    public void A_repository_starts_with_no_label_filter()
    {
        var store = Configured();

        Assert.Empty(store.Current.Find("backlog")!.PullRequestLabels);
    }

    [Fact]
    public void Labels_are_trimmed_de_duplicated_without_regard_to_case_and_blanks_dropped()
    {
        var store = Configured();

        Assert.IsType<Ok>(store.SetPullRequestLabels("backlog", [" frontend ", "Frontend", "", "  ", "needs review"]).Value);

        Assert.Equal(["frontend", "needs review"], store.Current.Find("backlog")!.PullRequestLabels);
        Assert.Empty(store.Current.Find("almanac")!.PullRequestLabels);
    }

    [Fact]
    public void The_filter_can_be_set_by_id_as_well_as_by_alias()
    {
        var store = Configured();

        Assert.IsType<Ok>(store.SetPullRequestLabels("JSdotNet/Almanac", ["backend"]).Value);

        Assert.Equal(["backend"], store.Current.Find("almanac")!.PullRequestLabels);
    }

    [Fact]
    public void Setting_the_filter_raises_changed()
    {
        var store = Configured();
        var raised = 0;
        store.Changed += () => raised++;

        store.SetPullRequestLabels("backlog", ["frontend"]);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void An_unknown_repository_is_refused()
    {
        var store = Configured();

        Assert.Equal("That repository is no longer configured.", Assert.IsType<Failure>(store.SetPullRequestLabels("nope", ["x"]).Value).Error.Message);
    }

    [Fact]
    public void The_filter_lives_in_the_shared_registry_and_survives_a_restart()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetPullRequestLabels("backlog", ["frontend", "backend"]).Value);

        var registry = JsonNode.Parse(File.ReadAllText(store.RegistryPath))!;
        var row = registry["repositories"]!.AsArray().Single(r => (string?)r!["id"] == "JSdotNet/Backlog")!;
        Assert.Equal(["frontend", "backend"], row["pullRequestLabels"]!.AsArray().Select(label => (string?)label));
        Assert.DoesNotContain("pullRequestLabels", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);

        Assert.Equal(["frontend", "backend"], Store().Current.Find("backlog")!.PullRequestLabels);
    }

    /// <summary>A workspace nobody has filtered writes the registry it always wrote, so
    /// an older build reads it unchanged.</summary>
    [Fact]
    public void An_empty_filter_is_absent_from_the_registry()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetPullRequestLabels("backlog", ["frontend"]).Value);
        Assert.IsType<Ok>(store.SetPullRequestLabels("backlog", []).Value);

        Assert.DoesNotContain("pullRequestLabels", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
        Assert.Empty(store.Current.Find("backlog")!.PullRequestLabels);
    }

    /// <summary>The repositories text box rebuilds every row from text that has no
    /// labels in it; the filter must not be lost to a keystroke there — nor to the
    /// other mutators that rebuild a row.</summary>
    [Fact]
    public void Every_other_mutator_keeps_the_filter()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetPullRequestLabels("backlog", ["frontend"]).Value);

        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("almanac", "Almanac")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 2).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", _temp.Combine("clone")).Value);
        Assert.IsType<Ok>(store.SetDevbookSource("backlog", "main", useLocalFolder: false).Value);
        Assert.IsType<Ok>(store.RenameRepository("backlog", "JSdotNet/Backlog2", out _).Value);

        Assert.Equal(["frontend"], store.Current.Find("backlog")!.PullRequestLabels);
        Assert.Equal(["frontend"], Store().Current.Find("backlog")!.PullRequestLabels);
    }

    [Fact]
    public void Changing_the_filter_gives_the_registry_document_a_new_version()
    {
        var store = Configured();
        var before = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;

        Assert.IsType<Ok>(store.SetPullRequestLabels("backlog", ["frontend"]).Value);

        var after = store.ReadReplica(GitHubSharedDocument.Registry)!.UpdatedAt;
        Assert.True(after > before);
    }

    [Fact]
    public void The_filter_travels_to_a_paired_device_in_the_registry_document()
    {
        var a = Configured("a");
        var b = Store("b");
        Assert.IsType<Ok>(a.SetPullRequestLabels("backlog", ["frontend"]).Value);

        var copy = a.ReadReplica(GitHubSharedDocument.Registry);
        Assert.NotNull(copy);

        var outcome = b.ApplyReplica(GitHubSharedDocument.Registry, copy);

        Assert.Equal(ReplicaOutcome.Taken, outcome);
        Assert.Equal(["frontend"], b.Current.Find("backlog")!.PullRequestLabels);
        Assert.Equal(["frontend"], Store("b").Current.Find("backlog")!.PullRequestLabels);
    }
}
