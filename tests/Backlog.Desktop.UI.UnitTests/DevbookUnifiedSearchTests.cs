namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// One question asked of the Brain and every configured repository's devbook
/// (<c>.devbook/domain/devbook/requirements.md#unified-search</c>): which sources
/// are asked under which chip, by words alone (local ADR 0089 §6).
/// </summary>
public sealed class DevbookUnifiedSearchTests
{
    private static readonly DevbookSearchSource Backlog = DevbookSearchSource.Repository("backlog");

    /// <summary>Scenario: Everywhere — the Brain group first and the
    /// <c>backlog</c> group after it.</summary>
    [Fact]
    public void Everywhere_asks_every_source_and_puts_the_brain_first()
    {
        var search = Create(
            brainWords: Answers(("projects/standup.md", "standup")),
            repositoryWords: Answers(("backlog", ".devbook/domain/inbox/domain.md", "standup")));

        var groups = search.Search("standup", only: null, limit: 30);

        Assert.Equal(["Brain", "backlog"], groups.Select(group => group.Source.Label));
        Assert.Equal("projects/standup.md", Assert.Single(groups[0].Hits).Chapter.Reference);
        Assert.Equal(".devbook/domain/inbox/domain.md", Assert.Single(groups[1].Hits).Chapter.Reference);
    }

    /// <summary>Scenario: Brain only — under the Brain chip only the Brain note is
    /// listed, and the repository is not even asked.</summary>
    [Fact]
    public void The_brain_chip_asks_only_the_brain()
    {
        var repository = Answers(("backlog", ".devbook/domain/inbox/domain.md", "standup"));
        var search = Create(brainWords: Answers(("projects/standup.md", "standup")), repositoryWords: repository);

        var groups = search.Search("standup", DevbookSearchSource.Brain, limit: 30);

        Assert.Equal("Brain", Assert.Single(groups).Source.Label);
        Assert.Empty(repository.Asked);
    }

    [Fact]
    public void A_repository_chip_asks_only_that_repository()
    {
        var brain = Answers(("projects/standup.md", "standup"));
        var search = Create(brainWords: brain, repositoryWords: Answers(("backlog", ".devbook/domain/inbox/domain.md", "standup")));

        var groups = search.Search("standup", Backlog, limit: 30);

        Assert.Equal("backlog", Assert.Single(groups).Source.Label);
        Assert.Empty(brain.Asked);
    }

    /// <summary>The sources are the Brain, then the repositories in the order the
    /// host lists them.</summary>
    [Fact]
    public void The_sources_are_the_brain_then_the_repositories()
    {
        var search = Create(repositories: ["backlog", "client-app"]);

        Assert.Equal(["Brain", "backlog", "client-app"], search.Sources().Select(source => source.Label));
    }

    /// <summary>A host that composes no Brain searches its repositories alone.</summary>
    [Fact]
    public void Without_a_brain_there_is_no_brain_source()
    {
        var search = Create(noBrain: true);

        Assert.Equal(["backlog"], search.Sources().Select(source => source.Label));
    }

    /// <summary>A repository with no database is named, with the sentence its
    /// search gave, rather than dropped.</summary>
    [Fact]
    public void A_repository_with_no_database_is_named_as_not_searchable()
    {
        var search = Create(brainWords: Answers(("projects/standup.md", "standup")), repositoryWords: new UnavailableSearch("No index for backlog."));

        var groups = search.Search("standup", only: null, limit: 30);

        Assert.Equal(["Brain", "backlog"], groups.Select(group => group.Source.Label));
        Assert.Equal("No index for backlog.", groups[1].UnavailableMessage);
    }

    /// <summary>The Brain's own words for its missing index: the repository
    /// sentence talks about "this repository", which the Brain is not.</summary>
    [Fact]
    public void A_brain_with_no_database_is_named_in_the_brains_words()
    {
        var search = Create(brainWords: new UnavailableSearch("this repository's devbook index"));

        var groups = search.Search(null, DevbookSearchSource.Brain, limit: 30);

        var message = Assert.Single(groups).UnavailableMessage;
        Assert.NotNull(message);
        Assert.Contains("Brain", message, StringComparison.Ordinal);
        Assert.DoesNotContain("repository", message, StringComparison.Ordinal);
    }

    /// <summary>The Brain's life lens (<c>.devbook/domain/brain/features.md#life-lens</c>): on Work, the Brain
    /// group holds only the work notes, and a repository's group is untouched.</summary>
    [Fact]
    public void The_brain_filter_narrows_the_brain_group_only()
    {
        var search = Create(
            brainWords: Answers(("work/standup.md", "standup"), ("personal/standup.md", "standup"), ("projects/standup.md", "standup")),
            repositoryWords: Answers(("backlog", ".devbook/personal/standup.md", "standup")));

        var groups = search.Search("standup", only: null, limit: 30, WorkOnly);

        Assert.Equal("work/standup.md", Assert.Single(groups[0].Hits).Chapter.Reference);
        Assert.Equal(".devbook/personal/standup.md", Assert.Single(groups[1].Hits).Chapter.Reference);
    }

    private static bool WorkOnly(string path) => path.StartsWith("work/", StringComparison.Ordinal);

    private static DevbookUnifiedSearch Create(
        IDevbookSearch? repositoryWords = null,
        IDevbookSearch? brainWords = null,
        IReadOnlyList<string>? repositories = null,
        bool noBrain = false)
    {
        var brain = noBrain ? null : brainWords ?? new ScriptedSearch([]);
        IReadOnlyList<string> aliases = repositories ?? ["backlog"];

        return new DevbookUnifiedSearch(
            () => [.. (brain is null ? [] : new[] { DevbookSearchSource.Brain }), .. aliases.Select(DevbookSearchSource.Repository)],
            repositoryWords ?? new ScriptedSearch([]),
            brain);
    }

    private static ScriptedSearch Answers(params (string Path, string Word)[] brainHits) =>
        new([.. brainHits.Select(hit => (Alias: (string?)null, hit.Path, hit.Word))]);

    private static ScriptedSearch Answers(params (string Alias, string Path, string Word)[] hits) =>
        new([.. hits.Select(hit => (Alias: (string?)hit.Alias, hit.Path, hit.Word))]);

    private static DevbookSearchHit Hit(string path, string excerpt) =>
        new(new DevbookChapterAddress(path, string.Empty, null, null), excerpt, 1);

    /// <summary>Answers each alias with the hits scripted for it whose word is in
    /// the query, and records which aliases it was asked about.</summary>
    private sealed class ScriptedSearch(IReadOnlyList<(string? Alias, string Path, string Word)> hits) : IDevbookSearch
    {
        public List<string?> Asked { get; } = [];

        public DevbookSearchAnswer Search(string? query, string? repositoryAlias = null, string? scope = null, int limit = 30)
        {
            Asked.Add(repositoryAlias);
            if (string.IsNullOrWhiteSpace(query)) return DevbookSearchAnswer.None;

            return DevbookSearchAnswer.For(
            [
                .. hits
                    .Where(hit => hit.Alias is null || string.Equals(hit.Alias, repositoryAlias, StringComparison.Ordinal))
                    .Where(hit => query.Contains(hit.Word, StringComparison.OrdinalIgnoreCase))
                    .Select(hit => Hit(hit.Path, hit.Word))
            ]);
        }
    }

    private sealed class UnavailableSearch(string message) : IDevbookSearch
    {
        public DevbookSearchAnswer Search(string? query, string? repositoryAlias = null, string? scope = null, int limit = 30) =>
            DevbookSearchAnswer.Unavailable(message);
    }
}
