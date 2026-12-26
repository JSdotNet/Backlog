using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Storage;
using Backlog.Modules.Devbook.Contracts.Database;
using Bunit;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Devbook pane's search: over the Brain and the repository at once on the Brain, over
/// the repository alone on a repository
/// (<c>.devbook/domain/devbook/requirements.md#unified-search</c>), against real
/// databases the builder writes for the harness's Brain folder and repository
/// clone — so what is asserted is the pane wired to retrieval, not to a fake.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DevbookPaneUnifiedSearchTests
{
    private const string Word = "retrospective";

    /// <summary>Scenario: Everywhere — the Brain group comes first and the
    /// repository's after it.</summary>
    [Fact]
    public async Task Everywhere()
    {
        // Given: a word that occurs in a Brain note and in a chapter of the repository.
        await using var harness = CreateWithDatabases();

        // When
        var component = OpenSearch(harness, harness.RenderBrain());
        Ask(component, Word);

        // Then
        component.WaitForAssertion(() =>
            Assert.Equal(["brain", harness.RepositoryAlias], Sources(component)));
        Assert.Contains("Everywhere", component.Find("[data-testid='devbook-search'] h3").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The chips are Everywhere, the Brain, and one per repository, in
    /// that order.</summary>
    [Fact]
    public async Task The_chips_are_everywhere_the_brain_and_one_per_repository()
    {
        await using var harness = CreateWithDatabases();

        var component = OpenSearch(harness, harness.RenderBrain());

        Assert.Equal(
            ["Everywhere", "Brain", harness.RepositoryAlias],
            component.FindAll("[data-testid='devbook-search-scopes'] button").Select(chip => chip.TextContent.Trim()));
    }

    /// <summary>Scenario: Brain only — under the Brain chip only the Brain note is
    /// listed.</summary>
    [Fact]
    public async Task Brain_only()
    {
        // Given: a word that occurs in a Brain note and in a chapter of the repository.
        await using var harness = CreateWithDatabases();

        // When
        var component = OpenSearch(harness, harness.RenderBrain());
        component.Find("[data-testid='devbook-search-scope-brain']").Click();
        Ask(component, Word);

        // Then
        component.WaitForAssertion(() => Assert.Equal(["brain"], Sources(component)));
        Assert.Equal("work/retro.md#retro", component.Find(".devbook-search__address").TextContent.Trim());
    }

    [Fact]
    public async Task A_repository_chip_lists_only_that_repository()
    {
        await using var harness = CreateWithDatabases();

        var component = OpenSearch(harness, harness.RenderBrain());
        component.Find($"[data-testid='devbook-search-scope-{harness.RepositoryAlias}']").Click();
        Ask(component, Word);

        component.WaitForAssertion(() => Assert.Equal([harness.RepositoryAlias], Sources(component)));
    }

    /// <summary>requirements.md#requirement-a-search-stays-in-the-repository-on-screen: the
    /// Brain holds the word too, and neither its note nor a chip to ask it is there.</summary>
    [Fact]
    public async Task A_word_the_Brain_holds_too()
    {
        // Given: a word that occurs in a Brain note and in a chapter of the repository.
        await using var harness = CreateWithDatabases();

        // When
        var component = OpenSearch(harness, harness.Render(harness.RepositoryAlias));
        Ask(component, Word);

        // Then
        component.WaitForAssertion(() => Assert.Equal([harness.RepositoryAlias], Sources(component)));
        Assert.Equal(".arc42/02-retro.md#retro", component.Find(".devbook-search__address").TextContent.Trim());
        Assert.Empty(component.FindAll("[data-testid='devbook-search-scopes']"));
    }

    /// <summary>A repository with no database is named alone: a Brain that is not built either
    /// is not this window's to mention.</summary>
    [Fact]
    public async Task A_repository_search_names_no_other_devbook_as_not_searchable()
    {
        await using var harness = CreateWithDatabases(brainDatabase: false, repositoryDatabase: false);

        var component = OpenSearch(harness, harness.Render(harness.RepositoryAlias));

        component.WaitForAssertion(() => Assert.Contains(
            $"{harness.RepositoryAlias} is not searchable yet",
            Assert.Single(component.FindAll("[data-testid='devbook-search-unavailable']")).TextContent,
            StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The pane moved to another repository with the search open asks that one the
    /// question standing.</summary>
    [Fact]
    public async Task The_search_follows_the_repository_on_screen()
    {
        await using var harness = CreateWithDatabases();
        var search = harness.Context.Render<DevbookSearchView>(parameters => parameters.Add(view => view.Repository, "elsewhere"));
        search.Find("[data-testid='devbook-search-input'] input").Input(Word);
        search.WaitForAssertion(() => Assert.NotNull(search.Find("[data-testid='devbook-search-none']")));

        search.Render(parameters => parameters.Add(view => view.Repository, harness.RepositoryAlias));

        Assert.Equal(".arc42/02-retro.md#retro", search.Find(".devbook-search__address").TextContent.Trim());
    }

    /// <summary>.devbook/domain/devbook/requirements.md#requirement-a-search-stays-in-the-repository-on-screen: only the
    /// Brain asks every devbook, so a search with no repository asks none of them.</summary>
    [Fact]
    public async Task A_missing_repository_searches_nothing()
    {
        await using var harness = CreateWithDatabases();

        var search = harness.Context.Render<DevbookSearchView>();
        search.Find("[data-testid='devbook-search-input'] input").Input(Word);

        Assert.NotNull(search.Find("[data-testid='devbook-search-no-repository']"));
        Assert.Empty(search.FindAll("[data-testid='devbook-search-group'], [data-testid='devbook-search-unavailable'], [data-testid='devbook-search-scopes']"));

        search.Render(parameters => parameters.Add(view => view.Repository, BrainScope.Value));

        search.WaitForAssertion(() => Assert.Equal(
            ["brain", harness.RepositoryAlias],
            search.FindAll("[data-testid='devbook-search-group']").Select(group => group.GetAttribute("data-source"))));
    }

    /// <summary>A Brain note found on the Brain opens in place, and the search
    /// closes on it.</summary>
    [Fact]
    public async Task A_brain_result_opens_the_note_on_the_brain()
    {
        await using var harness = CreateWithDatabases();

        var component = OpenSearch(harness, harness.RenderBrain());
        Ask(component, Word);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-source='brain'] .devbook-search__open")));

        component.Find("[data-source='brain'] .devbook-search__open").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='devbook-search']"));
            Assert.Contains("A retrospective of the sprint.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>A repository chapter found while the pane shows the Brain is handed
    /// to the shell, with where it came from, to switch the pane to it.</summary>
    [Fact]
    public async Task A_result_from_another_devbook_is_handed_to_the_shell()
    {
        await using var harness = CreateWithDatabases();
        var handed = new List<DevbookSearchOpen>();

        var component = OpenSearch(harness, harness.Context.Render<DevbookPane>(parameters => parameters
            .Add(pane => pane.RepositoryAlias, string.Empty)
            .Add(pane => pane.OpenSearchResultElsewhere, (DevbookSearchOpen result) => handed.Add(result))));
        Ask(component, Word);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll($"[data-source='{harness.RepositoryAlias}'] .devbook-search__open")));

        await component.Find($"[data-source='{harness.RepositoryAlias}'] .devbook-search__open").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        var result = Assert.Single(handed);
        Assert.Equal(harness.RepositoryAlias, result.Source.Key);
        Assert.Equal(".arc42/02-retro.md#retro", result.Reference);
    }

    /// <summary>A Brain reference handed back by the shell opens the note: the
    /// shell's half of the round trip above, in the other direction.</summary>
    [Fact]
    public async Task A_brain_reference_handed_back_opens_the_note()
    {
        await using var harness = CreateWithDatabases();

        var component = harness.Context.Render<DevbookPane>(parameters => parameters
            .Add(pane => pane.RepositoryAlias, string.Empty)
            .Add(pane => pane.OpenReference, new DevbookOpenRequest("work/retro.md", 1)));

        component.WaitForAssertion(() =>
            Assert.Contains("A retrospective of the sprint.", component.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal));
    }

    /// <summary>A Brain whose database has not been built is named as not
    /// searchable, beside the repository that answered.</summary>
    [Fact]
    public async Task A_brain_with_no_database_is_named_as_not_searchable()
    {
        await using var harness = CreateWithDatabases(brainDatabase: false);

        var component = OpenSearch(harness, harness.RenderBrain());
        Ask(component, Word);

        component.WaitForAssertion(() =>
        {
            var unavailable = component.Find("[data-testid='devbook-search-unavailable']");
            Assert.Contains("Brain is not searchable yet", unavailable.TextContent, StringComparison.Ordinal);
            Assert.Equal([harness.RepositoryAlias], Sources(component));
        });
    }

    /// <summary>requirements.md#requirement-a-source-with-no-database-is-named: a
    /// repository whose database is not built is named, with the reason, after
    /// the Brain group that answered.</summary>
    [Fact]
    public async Task A_repository_with_no_index()
    {
        // Given: a configured repository whose devbook database has not been built.
        await using var harness = CreateWithDatabases(repositoryDatabase: false);

        // When
        var component = OpenSearch(harness, harness.RenderBrain());
        Ask(component, Word);

        // Then
        component.WaitForAssertion(() =>
        {
            var unavailable = component.Find("[data-testid='devbook-search-unavailable']");
            Assert.Contains($"{harness.RepositoryAlias} is not searchable yet", unavailable.TextContent, StringComparison.OrdinalIgnoreCase);
            Assert.False(string.IsNullOrWhiteSpace(unavailable.QuerySelector(".empty-state__description, p")?.TextContent));
            Assert.Equal(
                ["devbook-search-group", "devbook-search-unavailable"],
                component.FindAll("[data-testid='devbook-search-group'], [data-testid='devbook-search-unavailable']").Select(part => part.GetAttribute("data-testid")));
        });
    }

    /// <summary>requirements.md#requirement-a-review-folder-is-not-searched.</summary>
    [Fact]
    public async Task A_word_only_a_review_folder_holds()
    {
        // Given: the review folder defaults holds the only file that mentions retention.
        await using var harness = CreateWithDatabases(reviewFolderNote: "# Data\n\nThe retention of old builds is thirty days.\n");

        // When
        var component = OpenSearch(harness, harness.Render(harness.RepositoryAlias));
        Ask(component, "retention");

        // Then
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='devbook-search-none']")));
        Assert.DoesNotContain(
            component.FindAll(".devbook-search__address"),
            address => address.TextContent.Trim().StartsWith("defaults/", StringComparison.Ordinal));
    }

    private static DevbookPaneBrainHarness CreateWithDatabases(bool brainDatabase = true, bool repositoryDatabase = true, string? reviewFolderNote = null)
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("CONVENTIONS.md", "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/retro.md", $"# Retro\n\nA {Word} of the sprint.\n");

        var clone = Path.Combine(harness.Root, "clone");
        var chapter = Path.Combine(clone, ".arc42", "02-retro.md");
        File.WriteAllText(chapter, $"# Retro\n\nThe {Word} is where the team looks back.\n");

        if (reviewFolderNote is not null)
        {
            Directory.CreateDirectory(Path.Combine(clone, "defaults"));
            File.WriteAllText(Path.Combine(clone, "defaults", "data.md"), reviewFolderNote);
            Assert.IsType<Ok>(harness.Context.Services.GetRequiredService<GitHubSettingsStore>().AddReviewFolder(harness.RepositoryAlias, "defaults").Value);
        }

        var ct = TestContext.Current.CancellationToken;
        if (repositoryDatabase)
        {
            Assert.True(DevbookDatabaseBuilder.Build(clone, DevbookDatabaseLocation.ForRepositoryRoot(clone)!, ct));
        }

        if (brainDatabase)
        {
            Assert.True(DevbookDatabaseBuilder.Build(harness.BrainFolder, BrainDatabaseLocation.ForBrainFolder(harness.BrainFolder)!, BrainCorpusProfile.Instance, ct));
        }

        SqliteConnection.ClearAllPools();
        return harness;
    }

    private static IRenderedComponent<DevbookPane> OpenSearch(DevbookPaneBrainHarness harness, IRenderedComponent<DevbookPane> component)
    {
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='devbook-search-toggle']")));
        component.Find("[data-testid='devbook-search-toggle']").Click();
        component.WaitForAssertion(() => Assert.NotNull(component.Find("[data-testid='devbook-search-input'] input")));
        return component;
    }

    private static void Ask(IRenderedComponent<DevbookPane> component, string query) =>
        component.Find("[data-testid='devbook-search-input'] input").Input(query);

    private static IReadOnlyList<string> Sources(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='devbook-search-group']").Select(group => group.GetAttribute("data-source") ?? string.Empty)];
}
