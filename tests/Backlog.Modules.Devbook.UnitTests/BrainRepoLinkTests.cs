namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>A Brain note's <c>repo:</c> links read as links (local ADR 0092 §10,
/// <c>.devbook/domain/brain/domain.md#repo-link</c>).</summary>
public class BrainRepoLinkTests
{
    [Theory]
    [InlineData("repo:backlog/.devbook/architecture/05-building-block-view.md#devbook", "backlog", ".devbook/architecture/05-building-block-view.md", "devbook")]
    [InlineData("repo:backlog/.devbook/architecture/05-building-block-view.md", "backlog", ".devbook/architecture/05-building-block-view.md", null)]
    [InlineData("repo:backlog/.devbook/arc42/x.md#devbook", "backlog", ".devbook/arc42/x.md", "devbook")]
    [InlineData("\"repo:other/./.domain/x.md#\"", "other", ".domain/x.md", null)]
    public void A_repo_link_reads_as_alias_path_and_slug(string text, string alias, string path, string? slug)
    {
        var link = BrainRepoLink.Parse(text);

        Assert.NotNull(link);
        Assert.Equal(alias, link.Alias);
        Assert.Equal(path, link.Path);
        Assert.Equal(slug, link.Slug);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".devbook/architecture/05-building-block-view.md")]
    [InlineData("repo:")]
    [InlineData("repo:backlog")]
    [InlineData("repo:/.devbook/arc42/x.md")]
    [InlineData("repo:backlog/")]
    public void Anything_else_is_no_repo_link(string? text) => Assert.Null(BrainRepoLink.Parse(text));
}
