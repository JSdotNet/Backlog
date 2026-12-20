using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Devbook.Abstractions;

using Microsoft.Data.Sqlite;
using Backlog.Modules.Devbook.Contracts.Database;

namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The Brain's tabs as the pane reads them (<c>.devbook/domain/brain/requirements.md#tabs-lens-folders-and-collections</c>): the area
/// tabs, then — after a divider — one tab per collection, listing every note of
/// its <c>type</c> the Brain's database knows, wherever it is filed, beside the
/// folder named after it.
/// </summary>
// Beside the other suites that build and open Brain databases: clearing the Sqlite
// pools on dispose is process-wide, so these do not run alongside them.
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainCollectionTabsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-brain-collection-tabs");

    private string Brain => _temp.Combine("Brain");

    private string Target => DevbookDatabaseLocation.PathFor(_temp.Combine("devbook-cache", DevbookDatabaseLocation.DatabasesFolderName), Brain)!;

    public BrainCollectionTabsTests()
    {
        Write("CONVENTIONS.md", """
            # Conventions

            ## Lens

            | Folder | Life |
            |---|---|
            | Work | work |

            ## Ignore

            - `_templates`
            - `archive/processed`
            """);
        Write("resources/books/dune.md", "# Dune\n\n```meta\ntype: book\nauthor: Frank Herbert\nstatus: read\n```\n\nSand.\n");
        Write("Work/resources/clean-code.md", "# Clean Code\n\n```meta\ntype: book\nstatus: wishlist\n```\n");
        Write("archive/processed/old-book.md", "# Old\n\n```meta\ntype: book\n```\n");
        Write("people/ada.md", "# Ada\n\n```meta\ntype: person\n```\n");
        Write("projects/launch.md", "# Launch\n\n```meta\ntype: project\n```\n");
        Write("areas/front-matter-book.md", "---\ntype: book\n---\n\n# Not a book to the app\n");
        Write("areas/cookbook.md", "# Cookbook\n\n```meta\ntype: [book, recipe]\n```\n");
    }

    /// <summary>Collections (<c>.devbook/domain/brain/features.md#collections</c>): every book shows in Books wherever
    /// it is filed, a list-valued type among them, and a note with only front
    /// matter has no type. A processed original is listed for the menu to hide
    /// behind the tab's ignored paths, which Show hidden lifts.</summary>
    [Fact]
    public void A_collection_lists_every_note_of_its_type_wherever_it_is_filed()
    {
        Build();

        var tabs = BrainFolderSource.ToTabs(BrainConventions.ReadLayout(Brain), BrainFolderSource.NoteTypesAt(Target));

        var books = tabs.Single(tab => tab.Label == "Books");
        Assert.Equal(
            ["archive/processed/old-book.md", "areas/cookbook.md", "resources/books/dune.md", "Work/resources/clean-code.md"],
            books.Chapters!.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(["archive/processed"], books.Excluded);
        Assert.False(books.NewestFirst);
        Assert.Equal("book", books.NoteType);
    }

    [Fact]
    public void The_collections_follow_the_areas_after_a_divider()
    {
        Build();

        var tabs = BrainFolderSource.ToTabs(BrainConventions.ReadLayout(Brain), BrainFolderSource.NoteTypesAt(Target));

        Assert.Equal(
            ["Inbox", "Projects", "Areas", "Resources", "Someday", "Archive", "Journal", "People", "Meetings", "Books", "Events"],
            tabs.Select(tab => tab.Label));
        Assert.Equal(["Journal"], tabs.Where(tab => tab.StartsGroup).Select(tab => tab.Label));
        Assert.All(tabs.Take(6), tab => Assert.Null(tab.Chapters));
        Assert.True(tabs.Single(tab => tab.Label == "Meetings").NewestFirst);
    }

    /// <summary>The <c>people</c> folder is the People collection's: its notes
    /// list under the collection's folder, and none twice.</summary>
    [Fact]
    public void A_folder_named_after_a_collection_is_its_folder_and_its_notes_are_not_listed_again()
    {
        Build();

        var tabs = BrainFolderSource.ToTabs(BrainConventions.ReadLayout(Brain), BrainFolderSource.NoteTypesAt(Target));

        var people = tabs.Single(tab => tab.Label == "People");
        Assert.Equal("people", people.Folder);
        Assert.Empty(people.Chapters!);
    }

    [Fact]
    public void A_lens_folder_merges_into_the_area_it_names()
    {
        var tabs = BrainFolderSource.ToTabs(BrainConventions.ReadLayout(Brain), []);

        Assert.DoesNotContain(tabs, tab => tab.Folder == "Work");
        var resources = tabs.Single(tab => tab.Folder == "resources");
        Assert.Equal([new DevbookTabGroup("Work", "Work/resources", [])], resources.MergedFolders.Select(group => group with { Excluded = [] }));
        Assert.Equal(["archive/processed"], resources.Excluded);
    }

    [Fact]
    public void No_database_yet_lists_no_typed_notes()
    {
        var tabs = BrainFolderSource.ToTabs(BrainConventions.ReadLayout(Brain), BrainFolderSource.NoteTypesAt(Target));

        Assert.Empty(tabs.Single(tab => tab.Label == "Books").Chapters!);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private void Build() =>
        Assert.True(DevbookDatabaseBuilder.Build(Brain, Target, BrainCorpusProfile.Instance, TestContext.Current.CancellationToken));

    private void Write(string relativePath, string text)
    {
        var path = Path.Combine(Brain, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
