using Bunit;
using Bunit.Extensions.WaitForHelpers;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Brain.Extensions;
using Backlog.Modules.Brain.FileSystem;
using Backlog.Modules.Devbook.Storage;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A Brain note's links into repository devbooks (local ADR 0092
/// §10, <c>.devbook/domain/brain/features.md#repo-links-and-backlinks</c>): a
/// <c>repo:</c> link this machine can follow is a gold chip that opens that
/// repository's devbook at the chapter; one it cannot is a dashed chip reading
/// "not on this machine", never an error; and a repository chapter lists none of the notes
/// linking to it.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DevbookPaneBrainLinkTests
{
    private const string Introduction = ".arc42/01-introduction-and-goals.md";

    [Fact]
    public void A_configured_alias_with_its_section_resolves()
    {
        var resolver = new BrainRepoLinkResolver(new FixedFolders("backlog"));

        var resolution = resolver.Resolve("repo:backlog/.devbook/architecture/05-building-block-view.md#devbook");

        Assert.NotNull(resolution);
        Assert.True(resolution.Resolved);
        Assert.Null(resolution.Problem);
        Assert.Equal(".devbook/architecture/05-building-block-view.md#devbook", resolution.Link.Reference);
    }

    [Fact]
    public void An_alias_this_machine_has_not_got_is_unresolved_and_says_so()
    {
        var resolver = new BrainRepoLinkResolver(new FixedFolders("backlog"));

        var resolution = resolver.Resolve("repo:specmanager/.devbook/domain/specs/domain.md");

        Assert.NotNull(resolution);
        Assert.False(resolution.Resolved);
        Assert.Equal("not on this machine", resolution.Problem);
    }

    [Fact]
    public void A_path_in_no_devbook_section_is_unresolved_too()
    {
        var resolver = new BrainRepoLinkResolver(new FixedFolders("backlog"));

        var resolution = resolver.Resolve("repo:backlog/docs/handbook.md");

        Assert.NotNull(resolution);
        Assert.False(resolution.Resolved);
        Assert.Equal(BrainRepoLinkResolver.NotADevbookChapter, resolution.Problem);
        Assert.Null(resolver.Resolve("https://example.com"));
    }

    [Fact]
    public async Task A_note_draws_its_repo_links_as_chips_gold_when_resolved_and_dashed_when_not()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/plan.md", $$"""
            # Plan

            ```meta
            related: [repo:{{harness.RepositoryAlias}}/{{Introduction}}]
            ```

            See [the goals](repo:{{harness.RepositoryAlias}}/{{Introduction}}#goals) and [their spec](repo:specmanager/.devbook/domain/specs/domain.md).
            """);

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll("[data-testid='brain-repo-link']").Count));

        var chips = component.FindAll("[data-testid='brain-repo-link']");

        // The note's own `related`, above the body, under the chapter's short label.
        var related = chips[0];
        Assert.Contains("repo-link-chip--resolved", related.ClassList);
        Assert.Equal(harness.RepositoryAlias, related.QuerySelector(".repo-link-chip__alias")!.TextContent.Trim());
        Assert.NotNull(component.Find("[data-testid='brain-note-repo-links']").QuerySelector("[data-testid='brain-repo-link']"));

        // In prose, under the author's own words.
        var goals = chips[1];
        Assert.Contains("repo-link-chip--resolved", goals.ClassList);
        Assert.Equal("the goals", goals.QuerySelector(".repo-link-chip__label")!.TextContent.Trim());
        Assert.NotNull(goals.QuerySelector("button.repo-link-chip__open"));

        // Another machine's repository: dashed, in words, and nothing to press.
        var spec = chips[2];
        Assert.Contains("repo-link-chip--unresolved", spec.ClassList);
        Assert.Equal("not on this machine", spec.QuerySelector(".repo-link-chip__problem")!.TextContent.Trim());
        Assert.Null(spec.QuerySelector("button"));
        Assert.Empty(component.FindAll(".alert--error"));
    }

    [Fact]
    public async Task Following_a_gold_chip_asks_for_the_repository_chapter()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/plan.md", $"# Plan\n\nSee [the goals](repo:{harness.RepositoryAlias}/{Introduction}#goals).\n");

        var asked = new List<DevbookRepositoryChapter>();
        var component = harness.Context.Render<DevbookPane>(parameters => parameters
            .Add(pane => pane.RepositoryAlias, string.Empty)
            .Add(pane => pane.OnOpenRepositoryChapter, (DevbookRepositoryChapter link) => asked.Add(link)));
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='brain-repo-link'] button")));

        component.Find("[data-testid='brain-repo-link'] button").Click();

        component.WaitForAssertion(() => Assert.Single(asked));
        var link = asked[0];
        Assert.Equal(harness.RepositoryAlias, link.Alias);
        Assert.Equal($"{Introduction}#goals", link.Reference);
    }

    /// <summary>Neither a chapter nor a page of the Domain view names a Brain note that links
    /// to it, and following the link from the Brain is the only way between them.</summary>
    [Theory]
    [InlineData(Introduction, "[data-testid='arc42-chapter-file']")]
    [InlineData(".domain/orders/context.md", "[data-testid='domain-view'][data-page='context']")]
    public async Task A_linked_chapter(string chapter, string page)
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.Context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));

        // The Brain as the app composes it, so whatever of it could list the notes is there.
        var settings = new BrainSettingsStore(Path.Combine(harness.Root, BrainSettingsStore.FileName));
        Assert.Null(settings.TrySetBrainFolder(harness.BrainFolder));
        harness.Context.Services.AddBrainAdapters(_ => settings);
        var features = Path.Combine(harness.Root, "clone", ".domain", "orders", "features.md");
        Directory.CreateDirectory(Path.GetDirectoryName(features)!);
        File.WriteAllText(features, "# Features\n\n```meta\ntype: features\n```\n\n## Place an order\n\n```meta\ntype: feature\n```\n\nOrder goods.\n");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(features)!, "context.md"), "# Orders\n\n```meta\ntype: bounded-context\n```\n\nTakes orders.\n");
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/plan.md", $"# Sprint plan\n\nSee [the chapter](repo:{harness.RepositoryAlias}/{chapter}).\n");
        harness.WriteNote("work/retro.md", $"# Sprint retro\n\nBack to [the chapter](repo:{harness.RepositoryAlias}/{chapter}).\n");
        Assert.True(DevbookDatabaseBuilder.Build(harness.BrainFolder, BrainDatabaseLocation.ForBrainFolder(harness.BrainFolder)!, BrainCorpusProfile.Instance, TestContext.Current.CancellationToken));
        var before = WorkingTree(harness);

        var component = harness.Context.Render<DevbookPane>(parameters => parameters
            .Add(pane => pane.RepositoryAlias, harness.RepositoryAlias)
            .Add(pane => pane.OpenReference, new DevbookOpenRequest(chapter, 1)));

        component.WaitForAssertion(() => Assert.Single(component.FindAll(page)));

        // A page draws first and what it reads beside the chapter lands later, so the notes get a moment to.
        Assert.Throws<WaitForFailedException>(() => component.WaitForState(
            () => component.Markup.Contains("Sprint", StringComparison.Ordinal),
            TimeSpan.FromSeconds(1)));
        Assert.Equal(before, WorkingTree(harness));
    }

    private static (string Path, string Text)[] WorkingTree(DevbookPaneBrainHarness harness) =>
        [.. Directory.GetFiles(Path.Combine(harness.Root, "clone"), "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => (path, File.ReadAllText(path)))];

    /// <summary>The Inbox's queue health opens the Brain at its inbox area: an area
    /// folder with its trailing slash is that area's tab, with its first note open.</summary>
    [Fact]
    public async Task An_area_folder_asked_for_opens_that_areas_tab()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n- Inbox — `_inbox`\n");
        harness.WriteNote("work/plan.md", "# Plan\n\nThe plan's own words.\n");
        harness.WriteNote("_inbox/idea.md", "# Idea\n\nStill to file.\n");

        var component = harness.RenderBrain();
        component.WaitForAssertion(() =>
            Assert.Contains("The plan's own words.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal));

        component.Render(parameters => parameters
            .Add(pane => pane.RepositoryAlias, string.Empty)
            .Add(pane => pane.OpenReference, new DevbookOpenRequest("_inbox/", 1)));

        component.WaitForAssertion(() =>
            Assert.Contains("Still to file.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal));
    }

    /// <summary>Every alias in <paramref name="aliases"/> is a repository with the
    /// default devbook folders; any other has none.</summary>
    // Differs from StubFolderSource: answers the default folders for the configured aliases only.
    private sealed class FixedFolders(params string[] aliases) : IDevbookFolderSource
    {
        public event Action? Changed { add { } remove { } }

        public void NotifyContentChanged()
        {
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) =>
            aliases.Contains(repositoryAlias, StringComparer.OrdinalIgnoreCase) ? DevbookFolderSetting.Defaults() : [];

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) =>
            DevbookFolderLocation.Unavailable(key, "Not used here.");
    }
}
