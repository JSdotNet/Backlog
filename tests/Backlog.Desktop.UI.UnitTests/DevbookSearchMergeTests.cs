namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// How one search across the Brain and every repository's devbook puts its answer
/// together (<c>.devbook/domain/devbook/features.md#unified-search</c>): the
/// sources' lists grouped with the Brain's first.
/// </summary>
public sealed class DevbookSearchMergeTests
{
    private static readonly DevbookSearchSource Backlog = DevbookSearchSource.Repository("backlog");
    private static readonly DevbookSearchSource ClientApp = DevbookSearchSource.Repository("client-app");

    [Fact]
    public void The_brain_group_comes_first_whatever_order_the_sources_answered_in()
    {
        var groups = DevbookSearchMerge.Group(
        [
            DevbookSearchGroup.For(Backlog, [Hit("backlog.md")]),
            DevbookSearchGroup.For(ClientApp, [Hit("client.md")]),
            DevbookSearchGroup.For(DevbookSearchSource.Brain, [Hit("projects/note.md")])
        ]);

        Assert.Equal(["Brain", "backlog", "client-app"], groups.Select(group => group.Source.Label));
    }

    /// <summary>After the Brain, the repositories keep the order they were asked
    /// in, which is the order they are configured in.</summary>
    [Fact]
    public void Repositories_keep_their_configured_order_after_the_brain()
    {
        var groups = DevbookSearchMerge.Group(
        [
            DevbookSearchGroup.For(ClientApp, [Hit("client.md")]),
            DevbookSearchGroup.For(Backlog, [Hit("backlog.md")])
        ]);

        Assert.Equal(["client-app", "backlog"], groups.Select(group => group.Source.Label));
    }

    /// <summary>A source that answered and found nothing has no group: an empty
    /// heading in a list of results is noise.</summary>
    [Fact]
    public void A_source_that_found_nothing_has_no_group()
    {
        var groups = DevbookSearchMerge.Group(
        [
            DevbookSearchGroup.For(DevbookSearchSource.Brain, []),
            DevbookSearchGroup.For(Backlog, [Hit("backlog.md")])
        ]);

        Assert.Equal(["backlog"], groups.Select(group => group.Source.Label));
    }

    /// <summary>A source with no database is named as not searchable rather than
    /// left out — leaving it out would claim it had nothing to say.</summary>
    [Fact]
    public void A_source_with_no_database_keeps_its_group_as_not_searchable()
    {
        var groups = DevbookSearchMerge.Group(
        [
            DevbookSearchGroup.For(Backlog, [Hit("backlog.md")]),
            DevbookSearchGroup.NotSearchable(ClientApp, "No index yet.")
        ]);

        Assert.Equal(["backlog", "client-app"], groups.Select(group => group.Source.Label));
        Assert.True(groups[1].IsUnavailable);
        Assert.Equal("No index yet.", groups[1].UnavailableMessage);
    }

    /// <summary>Within the Brain's place at the top, a Brain that cannot be searched
    /// still comes first: where the Brain is does not depend on whether it answered.</summary>
    [Fact]
    public void A_brain_that_is_not_searchable_still_comes_first()
    {
        var groups = DevbookSearchMerge.Group(
        [
            DevbookSearchGroup.For(Backlog, [Hit("backlog.md")]),
            DevbookSearchGroup.NotSearchable(DevbookSearchSource.Brain, "Pick a folder.")
        ]);

        Assert.Equal(["Brain", "backlog"], groups.Select(group => group.Source.Label));
    }

    private static DevbookSearchHit Hit(string reference, double score = 1, string excerpt = "words")
    {
        var hash = reference.IndexOf('#');
        var path = hash < 0 ? reference : reference[..hash];
        var slug = hash < 0 ? string.Empty : reference[(hash + 1)..];
        return new DevbookSearchHit(new DevbookChapterAddress(path, slug, null, null), excerpt, score);
    }
}
