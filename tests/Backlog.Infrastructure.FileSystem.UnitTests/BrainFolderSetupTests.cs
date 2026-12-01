using Backlog.Infrastructure.FileSystem;

namespace Backlog.Infrastructure.FileSystem.UnitTests;

/// <summary>
/// Inspecting a Brain folder and scaffolding its convention (local ADR 0026,
/// <c>.devbook/domain/brain/requirements.md#brain-folder-setup</c>): the sync
/// product said as information, the two convention files looked for, and
/// <b>Create conventions</b> writing what is missing and never overwriting.
/// </summary>
public sealed class BrainFolderSetupTests : IDisposable
{
    private static readonly string[] ParaFolders = ["_inbox", "projects", "areas", "resources", "someday", "archive"];

    private static readonly string[] NoteTemplates = ["_templates/meeting-note.md", "_templates/book.md", "_templates/journal.md"];

    private readonly TemporaryDirectory _temp = new("brain-folder-setup-tests");

    private string _brain => _temp.Combine("Brain");

    public BrainFolderSetupTests() => Directory.CreateDirectory(_brain);

    private static BrainFolderSetup Setup(Func<string, SyncedFolderMatch?>? detect = null) => new(detect ?? (_ => null));

    [Fact]
    public void An_empty_folder_has_neither_convention_file()
    {
        var status = Setup().Inspect(_brain);

        Assert.True(status.Exists);
        Assert.False(status.HasReadme);
        Assert.False(status.HasConventions);
        Assert.True(status.NeedsConventions);
        Assert.Null(status.SyncedBy);
    }

    [Fact]
    public void A_folder_under_onedrive_is_reported_as_synced()
    {
        var status = Setup(_ => new SyncedFolderMatch("OneDrive", @"C:\Users\sam\OneDrive")).Inspect(_brain);

        Assert.Equal("OneDrive", status.SyncedBy?.ProviderName);
    }

    [Fact]
    public void A_sync_probe_that_throws_says_nothing()
    {
        var status = Setup(_ => throw new InvalidOperationException("no answer")).Inspect(_brain);

        Assert.Null(status.SyncedBy);
    }

    /// <summary>The requirement's first scenario, and ADR 0026's Verification 4.</summary>
    [Fact]
    public void Create_conventions_scaffolds_an_empty_folder()
    {
        var result = Setup().CreateConventions(_brain);

        Assert.Null(result.Error);
        Assert.Empty(result.Kept);

        var readme = File.ReadAllText(Path.Combine(_brain, "README.md"));
        Assert.Contains("index: root", readme, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_brain, "CONVENTIONS.md")));

        foreach (var folder in ParaFolders)
        {
            Assert.True(Directory.Exists(Path.Combine(_brain, folder)), folder);
        }

        Assert.Equal(["README.md", "CONVENTIONS.md", .. ParaFolders.Select(folder => folder + "/"), .. NoteTemplates], result.Written);

        var status = Setup().Inspect(_brain);
        Assert.False(status.NeedsConventions);
    }

    /// <summary>The requirement's second scenario: the person's own README is
    /// left exactly as it was.</summary>
    [Fact]
    public void Create_conventions_never_overwrites_a_readme_already_there()
    {
        const string mine = "# My brain\n\nWritten by me.\n";
        File.WriteAllText(Path.Combine(_brain, "README.md"), mine);

        var result = Setup().CreateConventions(_brain);

        Assert.Null(result.Error);
        Assert.Equal(mine, File.ReadAllText(Path.Combine(_brain, "README.md")));
        Assert.Contains("README.md", result.Kept);
        Assert.Contains("CONVENTIONS.md", result.Written);
        Assert.All(ParaFolders, folder => Assert.True(Directory.Exists(Path.Combine(_brain, folder))));
    }

    /// <summary>The area folders follow the folder's own CONVENTIONS.md, not the
    /// shipped one, so a person's convention decides them.</summary>
    [Fact]
    public void Create_conventions_makes_the_folders_an_existing_conventions_declares()
    {
        const string conventions = """
            # Conventions

            ## Areas

            | Area | Folder | Holds |
            |---|---|---|
            | Work | `work` | Work notes. |
            | Home | `home` | Home notes. |
            """;
        File.WriteAllText(Path.Combine(_brain, "CONVENTIONS.md"), conventions);

        var result = Setup().CreateConventions(_brain);

        Assert.Null(result.Error);
        Assert.Equal(conventions, File.ReadAllText(Path.Combine(_brain, "CONVENTIONS.md")));
        Assert.True(Directory.Exists(Path.Combine(_brain, "work")));
        Assert.True(Directory.Exists(Path.Combine(_brain, "home")));
        Assert.False(Directory.Exists(Path.Combine(_brain, "projects")));
        Assert.Equal(["README.md", "work/", "home/"], result.Written);
        Assert.False(Directory.Exists(Path.Combine(_brain, "_templates")), "a convention that does not ignore _templates gets no templates");
    }

    /// <summary>Local ADR 0076: each note template carries a fenced meta block
    /// naming its type and the fields that type holds.</summary>
    [Theory]
    [InlineData("meeting-note.md", "type: meeting-note", new[] { "date:", "customer:", "attendees:" })]
    [InlineData("book.md", "type: book", new[] { "author:", "series:", "series-index:", "status:", "read:", "rating:" })]
    [InlineData("journal.md", "type: journal", new[] { "date:" })]
    public void Create_conventions_writes_each_note_template_with_its_meta_block(string fileName, string type, string[] fields)
    {
        _ = Setup().CreateConventions(_brain);

        var text = File.ReadAllText(Path.Combine(_brain, "_templates", fileName));
        var start = text.IndexOf("```meta\n", StringComparison.Ordinal);
        Assert.True(start > 0, "no meta block");
        var end = text.IndexOf("\n```\n", start, StringComparison.Ordinal);
        var meta = text[start..end];

        Assert.Contains(type, meta, StringComparison.Ordinal);
        Assert.All(fields, field => Assert.Contains("\n" + field, meta, StringComparison.Ordinal));
        Assert.DoesNotContain("---\n", text[..start], StringComparison.Ordinal);
    }

    [Fact]
    public void Create_conventions_never_overwrites_a_note_template_already_there()
    {
        Directory.CreateDirectory(Path.Combine(_brain, "_templates"));
        const string mine = "# My meetings\n";
        File.WriteAllText(Path.Combine(_brain, "_templates", "meeting-note.md"), mine);

        var result = Setup().CreateConventions(_brain);

        Assert.Equal(mine, File.ReadAllText(Path.Combine(_brain, "_templates", "meeting-note.md")));
        Assert.Contains("_templates/meeting-note.md", result.Kept);
        Assert.Contains("_templates/book.md", result.Written);
    }

    [Fact]
    public void Running_it_twice_writes_nothing_the_second_time()
    {
        _ = Setup().CreateConventions(_brain);
        var readme = Path.Combine(_brain, "README.md");
        File.AppendAllText(readme, "\nMy own line.\n");

        var second = Setup().CreateConventions(_brain);

        Assert.Empty(second.Written);
        Assert.Contains("My own line.", File.ReadAllText(readme), StringComparison.Ordinal);
    }

    /// <summary>ADR 0026's Verification 6, for this half: setting a Brain up
    /// writes Markdown and folders, and nothing derived.</summary>
    [Fact]
    public void Create_conventions_writes_no_database_into_the_folder()
    {
        _ = Setup().CreateConventions(_brain);

        var files = Directory.EnumerateFiles(_brain, "*", SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .ToList();

        Assert.Equal(["CONVENTIONS.md", "README.md", "book.md", "journal.md", "meeting-note.md"], files.Order(StringComparer.Ordinal));
    }

    public void Dispose() => _temp.Dispose();
}
