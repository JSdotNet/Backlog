namespace Backlog.Modules.Brain.UnitTests.FileSystem;

/// <summary>
/// What the Brain setup popover reads (<c>.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane</c>,
/// <c>.devbook/domain/brain/requirements.md#requirement-setup-lists-the-brains-note-templates</c>):
/// the note templates in <c>_templates/</c> — each by the name its file gives, the
/// collection that creates notes from it and its file name — whether
/// <c>CONVENTIONS.md</c> is there, the collections and the hidden folders; and
/// <b>Create conventions</b>, the one write it offers.
/// </summary>
public sealed class BrainSetupReaderTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-setup-reader-tests");

    private string Brain => _temp.Combine("Brain");

    public BrainSetupReaderTests() => Directory.CreateDirectory(Brain);

    public void Dispose() => _temp.Dispose();

    private BrainSetupReader Reader(string? root = null) =>
        new(new BrainFolderSource(() => root ?? Brain), new BrainFolderSetup(_ => null));

    private void Write(string relativePath, string content)
    {
        var path = Path.Combine(Brain, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>The requirement's first scenario: the shipped templates, each named
    /// by its heading and used by the collection whose type its meta block names.</summary>
    [Fact]
    public async Task The_shipped_templates_are_listed_by_name_with_the_collection_that_uses_them()
    {
        Assert.Null(await Reader().CreateConventionsAsync(TestContext.Current.CancellationToken));

        var summary = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new BrainNoteTemplate("Book title", "book.md", "_templates/book.md", "Books"),
                new BrainNoteTemplate(Heading("journal.md"), "journal.md", "_templates/journal.md", "Journal"),
                new BrainNoteTemplate("Meeting title", "meeting-note.md", "_templates/meeting-note.md", "Meetings"),
            ],
            summary.Templates);
    }

    [Fact]
    public async Task Yaml_front_matter_names_the_type_and_a_file_without_a_heading_is_named_by_its_file()
    {
        Write("_templates/person.md", "---\ntitle: x\ntype: person\n---\n\nNo heading here.\n");
        Write("_templates/recipe.md", "# Recipe\n\n```meta\ntype: recipe\n```\n");
        Write("_templates/notes.txt", "Not a template.\n");
        Write("_templates/nested/deep.md", "# Deep\n");

        var summary = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new BrainNoteTemplate("person", "person.md", "_templates/person.md", "People"),
                new BrainNoteTemplate("Recipe", "recipe.md", "_templates/recipe.md", null),
            ],
            summary.Templates);
    }

    [Fact]
    public async Task A_brain_without_conventions_says_so_and_has_the_default_collections()
    {
        var summary = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.False(summary.HasConventions);
        Assert.True(summary.DefaultCollections);
        Assert.Equal(BrainConventions.DefaultCollections, summary.Collections);
        Assert.Equal(["_templates", "archive/processed"], summary.HiddenFolders);
        Assert.Empty(summary.Templates);
    }

    [Fact]
    public async Task Declared_collections_and_ignored_folders_are_read_from_conventions()
    {
        Write(BrainConventions.FileName,
            "# Conventions\n\n## Collections\n\n| Collection | Type | Dated |\n|---|---|---|\n| Recipes | recipe | no |\n\n## Ignore\n\n- `_templates`\n- `scratch`\n");
        Write("_templates/recipe.md", "# Recipe\n\n```meta\ntype: [recipe, food]\n```\n");

        var summary = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.True(summary.HasConventions);
        Assert.False(summary.DefaultCollections);
        Assert.Equal([new BrainCollection("Recipes", "recipe", false)], summary.Collections);
        Assert.Equal(["_templates", "scratch"], summary.HiddenFolders);
        Assert.Equal("Recipes", Assert.Single(summary.Templates).UsedBy);
    }

    /// <summary>As the tabs have it (<see cref="BrainConventions.ReadLayout"/>): a
    /// Brain declaring its own areas and no <c>Collections</c> section has none,
    /// and they are not the defaults.</summary>
    [Fact]
    public async Task Declared_areas_without_a_collections_section_have_no_collections_and_not_the_defaults()
    {
        Write(BrainConventions.FileName, "# Conventions\n\n## Areas\n\n- Projects — `projects`\n");

        var summary = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Empty(summary.Collections);
        Assert.False(summary.DefaultCollections);
        Assert.Equal(
            BrainConventions.ReadLayout(Brain).Collections.Select(tab => tab.Collection),
            summary.Collections);
    }

    /// <summary>A leading <c>---</c> that never closes is no front matter, for the
    /// type and the heading alike, and a <c>~~~</c> fence hides a heading as a
    /// backtick fence does.</summary>
    [Fact]
    public async Task Unclosed_front_matter_is_no_front_matter_and_a_tilde_fence_hides_its_heading()
    {
        Write("_templates/person.md", "---\ntype: person\n\n# Person\n");
        Write("_templates/sample.md", "~~~\n# Not the title\n~~~\n\n# Sample\n");

        var summary = await Reader().ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new BrainNoteTemplate("Person", "person.md", "_templates/person.md", null),
                new BrainNoteTemplate("Sample", "sample.md", "_templates/sample.md", null),
            ],
            summary.Templates);
    }

    /// <summary>The second requirement's first scenario, through the one write the
    /// popover offers: the shipped convention, never overwriting.</summary>
    [Fact]
    public async Task Create_conventions_writes_the_convention_and_the_next_read_sees_it()
    {
        var error = await Reader().CreateConventionsAsync(TestContext.Current.CancellationToken);

        Assert.Null(error);
        Assert.True(File.Exists(Path.Combine(Brain, BrainConventions.FileName)));
        var summary = await Reader().ReadAsync(TestContext.Current.CancellationToken);
        Assert.True(summary.HasConventions);
        Assert.Equal(3, summary.Templates.Count);
    }

    [Fact]
    public async Task With_no_folder_set_nothing_is_listed_and_create_conventions_refuses()
    {
        var reader = new BrainSetupReader(new BrainFolderSource(() => null), new BrainFolderSetup(_ => null));

        var summary = await reader.ReadAsync(TestContext.Current.CancellationToken);
        var error = await reader.CreateConventionsAsync(TestContext.Current.CancellationToken);

        Assert.Same(BrainSetupSummary.None, summary);
        Assert.NotNull(error);
    }

    /// <summary>The shipped template's own heading, so the test follows the
    /// template rather than a copy of its first line.</summary>
    private string Heading(string fileName) =>
        File.ReadAllLines(Path.Combine(Brain, "_templates", fileName)).First(line => line.StartsWith("# ", StringComparison.Ordinal))[2..].Trim();
}
