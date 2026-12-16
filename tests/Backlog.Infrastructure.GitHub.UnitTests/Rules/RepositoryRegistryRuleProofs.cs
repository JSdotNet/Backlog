using JSdotNet.Domain.Testing;

namespace Backlog.Infrastructure.GitHub.UnitTests.Rules;

/// <summary>
/// One proving test per Repository Registry invariant a rule enforces
/// (<c>.devbook/domain/repositories/domain.invariants.md#repository-registry</c>, local ADR 0079):
/// each runs with its rule on and again knocked out, and passes only when the knockout turns it
/// red. The registry has no aggregate class — it is the store's two documents — so the rules sit
/// on <see cref="GitHubSettingsStore"/> and <see cref="GitHubSettings"/>, the types the chapter's
/// <c>Enforced at:</c> lines name.
/// </summary>
public sealed class RepositoryRegistryRuleProofs : IDisposable
{
    private readonly TemporaryDirectory _temp = new("repository-registry-rule-proofs");

    private GitHubSettingsStore Store() =>
        new(_temp.Combine("local", "github.json"), () => _temp.Combine("workspace"));

    private static GitHubRepositoryRef Repository(string alias, string name) => new(alias, "JSdotNet", name);

    private GitHubSettingsStore Configured(params GitHubRepositoryRef[] repositories)
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);
        return store;
    }

    public void Dispose() => _temp.Dispose();

    [ProofFact("repositories.repository-registry.archiving-keeps-identity-and-settings")]
    public void Archiving_sets_the_flag_and_keeps_the_rest_of_the_row()
    {
        var store = Configured(Repository("backlog", "Backlog"), Repository("almanac", "Almanac"));
        Assert.IsType<Ok>(store.SetRepositoryColour("almanac", 4).Value);
        Assert.IsType<Ok>(store.SetPullRequestLabels("almanac", ["frontend"]).Value);

        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        var archived = Store().Current.Find("almanac")!;
        Assert.True(archived.Archived);
        Assert.Equal("JSdotNet/Almanac", archived.FullName);
        Assert.Equal(4, archived.Colour);
        Assert.Equal(["frontend"], archived.PullRequestLabels);
    }

    [ProofFact("repositories.repository-registry.last-active-repository-stays")]
    public void Archiving_the_last_active_repository_is_refused_and_leaves_it_active()
    {
        var store = Configured(Repository("backlog", "Backlog"), Repository("almanac", "Almanac"));
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        var refused = Assert.IsType<Failure>(store.SetRepositoryArchived("backlog", archived: true).Value).Error;
        Assert.Equal("repositories.repository-registry.last-active-repository-stays", refused.Code);
        Assert.Equal("One repository must stay active.", refused.Message);

        Assert.False(Store().Current.Find("backlog")!.Archived);
    }

    [ProofFact("repositories.repository-registry.default-repository-is-first-active")]
    public void An_archived_first_entry_is_skipped_for_the_default()
    {
        var settings = new GitHubSettings
        {
            Repositories = [Repository("backlog", "Backlog") with { Archived = true }, Repository("almanac", "Almanac")]
        };

        Assert.Equal("almanac", settings.DefaultRepository?.Alias);
    }

    [ProofFact("repositories.repository-registry.rename-keeps-archived")]
    public void A_renamed_archived_repository_stays_archived()
    {
        var store = Configured(Repository("backlog", "Backlog"), Repository("almanac", "Almanac"));
        Assert.IsType<Ok>(store.SetRepositoryArchived("almanac", archived: true).Value);

        Assert.IsType<Ok>(store.RenameRepository("almanac", "JSdotNet/Ledger", out _).Value);

        Assert.True(Store().Current.Find("JSdotNet/Ledger")!.Archived);
    }

    [ProofFact("repositories.repository-registry.rename-relabels-only-an-old-name-alias")]
    public void A_rename_keeps_an_alias_somebody_chose()
    {
        var store = Configured(Repository("books", "Almanac"));

        Assert.IsType<Ok>(store.RenameRepository("books", "JSdotNet/Ledger", out _).Value);

        Assert.Equal("books", Store().Current.Find("JSdotNet/Ledger")!.Alias);
        Assert.Empty(store.Current.AliasMoves);
    }
}
