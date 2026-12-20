using System.Text.Json.Nodes;

using Backlog.SharedKernel.Replication;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// A repository's evidence source: the ref its published evidence is read from and
/// the folder inside that ref it is read under.
/// <para>
/// Shared, in the registry row beside the devbook branch, so it travels to every
/// paired device inside the registry document (local ADR 0088 §6). Unset reads as
/// devbook's default ref; an empty ref is stored as empty, because it is a choice —
/// the evidence source turned off — and not the absence of one.
/// </para>
/// </summary>
public sealed class EvidenceSourceSettingsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("evidence-source-settings-tests");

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

    private static JsonNode Row(GitHubSettingsStore store, string id) =>
        JsonNode.Parse(File.ReadAllText(store.RegistryPath))!["repositories"]!.AsArray().Single(r => (string?)r!["id"] == id)!;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_repository_starts_with_no_evidence_source_chosen()
    {
        var repository = Configured().Current.Find("backlog")!;

        Assert.Null(repository.EvidenceRef);
        Assert.Null(repository.EvidencePrefix);
    }

    [Fact]
    public void The_ref_and_prefix_are_trimmed_and_the_prefix_loses_its_slashes()
    {
        var store = Configured();

        Assert.IsType<Ok>(store.SetEvidenceSource("backlog", " evidence/release ", " /main/ ").Value);

        var repository = store.Current.Find("backlog")!;
        Assert.Equal("evidence/release", repository.EvidenceRef);
        Assert.Equal("main", repository.EvidencePrefix);
        Assert.Null(store.Current.Find("almanac")!.EvidenceRef);
    }

    [Fact]
    public void An_empty_ref_is_kept_as_empty_and_turns_the_source_off()
    {
        var store = Configured();

        Assert.IsType<Ok>(store.SetEvidenceSource("backlog", "  ", null).Value);

        Assert.Equal(string.Empty, store.Current.Find("backlog")!.EvidenceRef);
        Assert.Equal(string.Empty, (string?)Row(store, "JSdotNet/Backlog")["evidenceRef"]);
        Assert.Equal(string.Empty, Store().Current.Find("backlog")!.EvidenceRef);
    }

    [Fact]
    public void A_null_ref_goes_back_to_the_default_and_leaves_the_registry_as_it_was()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetEvidenceSource("backlog", "evidence/release", "main").Value);
        Assert.IsType<Ok>(store.SetEvidenceSource("backlog", null, "").Value);

        Assert.Null(store.Current.Find("backlog")!.EvidenceRef);
        Assert.Null(store.Current.Find("backlog")!.EvidencePrefix);
        Assert.DoesNotContain("evidenceRef", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
        Assert.DoesNotContain("evidencePrefix", File.ReadAllText(store.RegistryPath), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("evidence main", null)]
    [InlineData("-evidence", null)]
    [InlineData("evidence/../main", null)]
    [InlineData("evidence/main", "../outside")]
    public void A_ref_or_prefix_git_would_not_take_is_refused_and_nothing_saved(string evidenceRef, string? prefix)
    {
        var store = Configured();

        Assert.IsType<Failure>(store.SetEvidenceSource("backlog", evidenceRef, prefix).Value);

        Assert.Null(store.Current.Find("backlog")!.EvidenceRef);
        Assert.Null(store.Current.Find("backlog")!.EvidencePrefix);
    }

    [Fact]
    public void An_unknown_repository_is_refused()
    {
        Assert.Equal("That repository is no longer configured.", Assert.IsType<Failure>(Configured().SetEvidenceSource("nope", "evidence/main", null).Value).Error.Message);
    }

    [Fact]
    public void The_source_lives_in_the_shared_registry_and_survives_a_restart()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetEvidenceSource("backlog", "evidence/release", "main").Value);

        var row = Row(store, "JSdotNet/Backlog");
        Assert.Equal("evidence/release", (string?)row["evidenceRef"]);
        Assert.Equal("main", (string?)row["evidencePrefix"]);
        Assert.DoesNotContain("evidenceRef", File.ReadAllText(store.SettingsPath), StringComparison.Ordinal);

        var reread = Store().Current.Find("backlog")!;
        Assert.Equal("evidence/release", reread.EvidenceRef);
        Assert.Equal("main", reread.EvidencePrefix);
    }

    [Fact]
    public void Every_other_mutator_keeps_the_source()
    {
        var store = Configured();
        Assert.IsType<Ok>(store.SetEvidenceSource("backlog", "", "main").Value);

        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", "Backlog"), Repository("almanac", "Almanac")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 2).Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", _temp.Combine("clone")).Value);
        Assert.IsType<Ok>(store.SetDevbookSource("backlog", "main", useLocalFolder: false).Value);
        Assert.IsType<Ok>(store.SetPullRequestLabels("backlog", ["frontend"]).Value);
        Assert.IsType<Ok>(store.RenameRepository("backlog", "JSdotNet/Backlog2", out _).Value);

        foreach (var repository in new[] { store.Current.Find("backlog")!, Store().Current.Find("backlog")! })
        {
            Assert.Equal(string.Empty, repository.EvidenceRef);
            Assert.Equal("main", repository.EvidencePrefix);
        }
    }

    [Fact]
    public void Setting_the_source_raises_changed()
    {
        var store = Configured();
        var raised = 0;
        store.Changed += () => raised++;

        store.SetEvidenceSource("backlog", "evidence/release", null);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void The_source_travels_to_a_paired_device_in_the_registry_document()
    {
        var a = Configured("a");
        var b = Store("b");
        Assert.IsType<Ok>(a.SetEvidenceSource("backlog", "evidence/release", "main").Value);

        var copy = a.ReadReplica(GitHubSharedDocument.Registry);
        Assert.NotNull(copy);
        Assert.Equal(ReplicaOutcome.Taken, b.ApplyReplica(GitHubSharedDocument.Registry, copy));

        Assert.Equal("evidence/release", b.Current.Find("backlog")!.EvidenceRef);
        Assert.Equal("main", Store("b").Current.Find("backlog")!.EvidencePrefix);
    }
}
