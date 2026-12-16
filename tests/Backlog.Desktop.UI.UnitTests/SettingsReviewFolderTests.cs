using AngleSharp.Dom;

using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The repository card's Review folders block (local ADR 0077 §1, the feature
/// <c>.devbook/domain/repositories/features.md#repository-devbook-folder-settings</c>):
/// after the devbook sections, one row and status line per folder, with add and
/// remove. Asserted against the store, which is what the Devbook menu reads.
/// </summary>
public sealed class SettingsReviewFolderTests
{
    private const string Field = "[data-testid='review-folder-input']";
    private const string AddButton = "[data-testid='review-folder-add']";

    [Fact]
    public void The_block_follows_the_devbook_sections()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        var blocks = settings.Component.FindAll("[data-testid='devbook-folder-settings'], [data-testid='review-folder-settings']")
            .Select(block => block.GetAttribute("data-testid"));

        Assert.Equal(["devbook-folder-settings", "review-folder-settings"], blocks);
        Assert.Empty(Rows(settings.Component));
    }

    /// <summary>The scenario "A path typed the Windows way".</summary>
    [Fact]
    public void A_path_typed_the_Windows_way()
    {
        // Given: the repository with no review folder.
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        // When
        Type(settings.Component, @"defaults\guides\");
        settings.Component.Find(AddButton).Click();

        // Then
        settings.Component.WaitForAssertion(() =>
        {
            Assert.Equal(["defaults/guides"], settings.GitHub.Current.Find("backlog")!.ReviewFolders);
            Assert.Equal(["defaults/guides"], Rows(settings.Component).Select(row => row.GetAttribute("data-review-folder")));
            Assert.Equal(string.Empty, settings.Component.Find(Field).GetAttribute("value") ?? string.Empty);
        });
    }

    /// <summary>The scenario "A path that leaves the repository": the reason is the
    /// requirement's, shown under the field, and what was typed stays to be
    /// corrected.</summary>
    [Fact]
    public void A_path_that_leaves_the_repository()
    {
        // Given
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        // When
        Type(settings.Component, "../other-repo/docs");
        settings.Component.Find(AddButton).Click();

        // Then
        settings.Component.WaitForAssertion(() =>
        {
            Assert.Contains(
                "A review folder is a path inside the repository: it cannot have a '.', '..' or empty part.",
                settings.Component.Find("[data-testid='review-folder-settings']").TextContent,
                StringComparison.Ordinal);
            Assert.Equal("../other-repo/docs", settings.Component.Find(Field).GetAttribute("value"));
        });
        Assert.Empty(settings.GitHub.Current.Find("backlog")!.ReviewFolders);
        Assert.Empty(Rows(settings.Component));
    }

    [Fact]
    public void A_folder_inside_the_devbook()
    {
        // Given
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        // When
        Type(settings.Component, ".devbook/arc42");
        settings.Component.Find(AddButton).Click();

        // Then
        settings.Component.WaitForAssertion(() => Assert.Contains(
            "That folder is already part of the devbook.",
            settings.Component.Find("[data-testid='review-folder-settings']").TextContent,
            StringComparison.Ordinal));
        Assert.Empty(settings.GitHub.Current.Find("backlog")!.ReviewFolders);
        Assert.Empty(Rows(settings.Component));
    }

    [Fact]
    public void The_same_folder_twice()
    {
        // Given: the repository lists the review folder defaults.
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        Assert.IsType<Ok>(settings.GitHub.AddReviewFolder("backlog", "defaults").Value);
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        // When
        Type(settings.Component, "Defaults");
        settings.Component.Find(AddButton).Click();

        // Then
        settings.Component.WaitForAssertion(() => Assert.Contains(
            "That folder is already listed.",
            settings.Component.Find("[data-testid='review-folder-settings']").TextContent,
            StringComparison.Ordinal));
        Assert.Equal(["defaults"], settings.GitHub.Current.Find("backlog")!.ReviewFolders);
    }

    /// <summary>Enter adds, once. The field has no change handler — Enter raises
    /// change as well, and a second save of the folder would come back refused as
    /// already listed.</summary>
    [Fact]
    public void Enter_adds_the_folder_once()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        Type(settings.Component, "defaults");
        settings.Component.Find(Field).KeyDown("Enter");

        settings.Component.WaitForAssertion(() =>
        {
            Assert.Equal(["defaults"], settings.GitHub.Current.Find("backlog")!.ReviewFolders);
            Assert.DoesNotContain("already listed", settings.Component.Find("[data-testid='review-folder-settings']").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_folder_can_be_removed()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        Assert.IsType<Ok>(settings.GitHub.AddReviewFolder("backlog", "defaults").Value);
        Assert.IsType<Ok>(settings.GitHub.AddReviewFolder("backlog", "templates").Value);
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        Row(settings.Component, "defaults").QuerySelector("[data-testid='review-folder-remove']")!.Click();

        settings.Component.WaitForAssertion(() =>
        {
            Assert.Equal(["templates"], settings.GitHub.Current.Find("backlog")!.ReviewFolders);
            Assert.Equal(["templates"], Rows(settings.Component).Select(row => row.GetAttribute("data-review-folder")));
        });
    }

    /// <summary>Each row's status is what a reader of that tab would get, asked of
    /// the folder source as a section's is: found in the clone, or why not.</summary>
    [Fact]
    public void Each_row_says_whether_its_folder_is_there()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        var clone = Path.Combine(settings.Root, "clone");
        Directory.CreateDirectory(Path.Combine(clone, "defaults"));
        Assert.IsType<Ok>(settings.GitHub.SetCloneDirectory("backlog", clone).Value);
        Assert.IsType<Ok>(settings.GitHub.AddReviewFolder("backlog", "defaults").Value);
        Assert.IsType<Ok>(settings.GitHub.AddReviewFolder("backlog", "missing").Value);
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        settings.Component.WaitForAssertion(() =>
        {
            Assert.Equal("found", Status(settings.Component, "defaults").GetAttribute("data-folder-state"));
            Assert.Equal("Read from JSdotNet/Backlog.", Status(settings.Component, "defaults").TextContent.Trim());

            var missing = Status(settings.Component, "missing");
            Assert.Equal("missing", missing.GetAttribute("data-folder-state"));
            Assert.Contains(Path.Combine(clone, "missing"), missing.TextContent, StringComparison.Ordinal);
            Assert.NotNull(missing.QuerySelector(".devbook-folder__status--error"));
        });
    }

    private static void Type(IRenderedComponent<Settings> component, string value) =>
        component.Find(Field).Input(value);

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<Settings> component) =>
        component.FindAll("[data-testid='review-folder-row']");

    private static IElement Row(IRenderedComponent<Settings> component, string folder) =>
        Rows(component).Single(row => row.GetAttribute("data-review-folder") == folder);

    private static IElement Status(IRenderedComponent<Settings> component, string folder) =>
        Row(component, folder).QuerySelector("[data-testid='review-folder-status']")!;
}
