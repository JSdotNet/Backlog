using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Brain.UnitTests.FileSystem;

/// <summary>
/// The Events collection against a real Brain folder and its database
/// (<c>.devbook/domain/brain/features.md#events</c>): every session and conference
/// note wherever it is filed, a hidden one marked so, a slide photo read and opened
/// only from inside the Brain, and no file changed by any of it.
/// </summary>
// Beside the other suites that build and open Brain databases: clearing the Sqlite
// pools on dispose is process-wide, so these do not run alongside them.
[Collection(CorpusRegistryCollection.Name)]
public sealed class BrainEventsStoreTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-events-store-tests");
    private readonly List<string> _opened = [];

    private string Brain => _temp.Combine("Brain");

    public BrainEventsStoreTests() => Directory.CreateDirectory(Brain);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrainEventsStore Store() => Store(DatabaseFor);

    private BrainEventsStore Store(Func<string, string?> databaseFor) =>
        new(new BrainFolderSource(() => Brain), databaseFor, path =>
        {
            _opened.Add(path);
            return null;
        });

    private string? DatabaseFor(string root) =>
        DevbookDatabaseLocation.PathFor(_temp.Combine("devbook-cache", DevbookDatabaseLocation.DatabasesFolderName), root);

    private void Build()
    {
        var target = DatabaseFor(Brain)!;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Assert.True(DevbookDatabaseBuilder.Build(Brain, target, BrainCorpusProfile.Instance, Ct));
    }

    private void Write(string relativePath, string text) => WriteBytes(relativePath, System.Text.Encoding.UTF8.GetBytes(text));

    private void WriteBytes(string relativePath, byte[] bytes)
    {
        var path = Path.Combine(Brain, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static string Conference(string title, string? slug = null) =>
        $"# {title}\n\n```meta\ntype: conference\n" + (slug is null ? string.Empty : $"event: {slug}\n") + "```\n";

    private static string Session(string title, string slug, string? body = null) =>
        $"# {title}\n\n```meta\ntype: conference-session\nevent: {slug}\ndate: 2026-10-26\n```\n" + (body ?? string.Empty);

    [Fact]
    public async Task Sessions_and_conference_notes_are_read_wherever_they_are_filed()
    {
        Write("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026"));
        Write("resources/techorama-2026/sessions/aspire.md", Session("Aspire in production", "techorama-2026"));
        Write("projects/portal/keynote.md", Session("Keynote", "techorama-2026"));
        Write("areas/ndc.md", Conference("NDC Oslo 2026", "ndc-oslo-2026"));
        Write("projects/portal/plan.md", "# Plan\n\n```meta\ntype: project\n```\n");
        Write("_templates/conference-session.md", Session("Title", "slug"));
        Build();

        var read = await Store().ReadAsync(Ct);

        Assert.Equal(["projects/portal/keynote.md", "resources/techorama-2026/sessions/aspire.md"], read.Sessions.Select(session => session.Path).Order(StringComparer.Ordinal));
        Assert.Equal(["areas/ndc.md:ndc-oslo-2026", "resources/techorama-2026/techorama-2026.md:techorama-2026"], read.Conferences.Select(conference => $"{conference.Path}:{conference.Slug}").Order(StringComparer.Ordinal));
        Assert.All(read.Sessions, session => Assert.False(session.Hidden));
    }

    /// <summary>A conference note sits beside its sessions or a folder above them,
    /// so it is found with no database at all.</summary>
    [Fact]
    public async Task A_conference_note_beside_its_sessions_is_found_without_the_database()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        Write("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026"));
        Write("archive/processed/aspire.md", Session("Aspire in production", "techorama-2026"));
        Write("archive/processed/techorama.md", Conference("Techorama 2026", "techorama-2026"));

        var read = await Store(_ => null).ReadAsync(Ct);

        var session = Assert.Single(read.Sessions);
        Assert.True(session.Hidden);
        Assert.Equal(["archive/processed/techorama.md:True"], read.Conferences.Select(conference => $"{conference.Path}:{conference.Hidden}"));
    }

    /// <summary>Without the database only the files directly in a session's folder
    /// and the folder above it are read: a conference note deeper in the area, or
    /// beside it in a subfolder of its own, is left to the database.</summary>
    [Fact]
    public async Task Without_the_database_only_the_session_folder_and_its_parent_are_read_for_conference_notes()
    {
        // The Events collection's own folder holds the session, so it is found
        // with no database.
        Write("events/techorama-2026/sessions/aspire.md", Session("Aspire in production", "techorama-2026"));
        Write("events/techorama-2026/techorama-2026.md", Conference("Techorama 2026"));
        Write("events/techorama-2026/outline/day-one.md", Conference("Day one", "day-one"));
        Write("events/ndc/ndc.md", Conference("NDC Oslo 2026", "ndc-oslo-2026"));
        Write("events/top.md", Conference("Top", "top"));

        var read = await Store(_ => null).ReadAsync(Ct);

        Assert.Equal("events/techorama-2026/sessions/aspire.md", Assert.Single(read.Sessions).Path);
        Assert.Equal(["events/techorama-2026/techorama-2026.md"], read.Conferences.Select(conference => conference.Path));
    }

    [Fact]
    public async Task A_photo_under_an_ignored_top_folder_or_a_dot_folder_is_neither_read_nor_opened_and_an_svg_is_never_opened()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47];
        Write("resources/x/aspire.md", Session("Aspire in production", "x"));
        WriteBytes("_templates/slide.png", png);
        WriteBytes("resources/x/.cache/slide.png", png);
        Write("resources/x/diagram.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        var store = Store();

        Assert.Null(await store.ReadPhotoAsync("resources/x/aspire.md", "../../_templates/slide.png", Ct));
        Assert.Null(await store.ReadPhotoAsync("resources/x/aspire.md", ".cache/slide.png", Ct));
        Assert.Equal(BrainEventsStore.NoPhoto, await store.OpenPhotoAsync("resources/x/aspire.md", "../../_templates/slide.png", Ct));
        Assert.Equal(BrainEventsStore.NoPhoto, await store.OpenPhotoAsync("resources/x/aspire.md", ".cache/slide.png", Ct));

        Assert.StartsWith("data:image/svg+xml;base64,", await store.ReadPhotoAsync("resources/x/aspire.md", "diagram.svg", Ct), StringComparison.Ordinal);
        Assert.Equal(BrainEventsStore.NoPhoto, await store.OpenPhotoAsync("resources/x/aspire.md", "diagram.svg", Ct));
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task A_session_under_an_ignored_folder_is_marked_hidden()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        Write("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026"));
        Write("resources/techorama-2026/aspire.md", Session("Aspire in production", "techorama-2026"));
        Write("archive/processed/aspire.md", Session("Aspire in production", "techorama-2026"));
        Build();

        var read = await Store().ReadAsync(Ct);

        Assert.Equal(["archive/processed/aspire.md:True", "resources/techorama-2026/aspire.md:False"], read.Sessions.Select(session => $"{session.Path}:{session.Hidden}").Order(StringComparer.Ordinal));
        Assert.False(Assert.Single(read.Conferences).Hidden);
    }

    [Fact]
    public async Task A_photo_inside_the_brain_reads_and_opens_and_one_leaving_it_does_not()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Write("resources/techorama-2026/aspire.md", Session("Aspire in production", "techorama-2026"));
        WriteBytes("resources/techorama-2026/techorama-2026/slide-01.png", png);
        WriteBytes("resources/techorama-2026/notes.txt", [1, 2, 3]);
        File.WriteAllBytes(_temp.Combine("outside.png"), png);
        var store = Store();

        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(png), await store.ReadPhotoAsync("resources/techorama-2026/aspire.md", "techorama-2026/slide-01.png", Ct));
        Assert.Null(await store.ReadPhotoAsync("resources/techorama-2026/aspire.md", "../../../outside.png", Ct));
        Assert.Null(await store.ReadPhotoAsync("resources/techorama-2026/aspire.md", "techorama-2026/missing.png", Ct));
        Assert.Null(await store.ReadPhotoAsync("resources/techorama-2026/aspire.md", "notes.txt", Ct));

        Assert.Null(await store.OpenPhotoAsync("resources/techorama-2026/aspire.md", "techorama-2026/slide-01.png", Ct));
        Assert.Equal(BrainEventsStore.NoPhoto, await store.OpenPhotoAsync("resources/techorama-2026/aspire.md", "../../../outside.png", Ct));
        Assert.Equal([Path.Combine(Brain, "resources", "techorama-2026", "techorama-2026", "slide-01.png")], _opened.Select(Path.GetFullPath));
    }

    [Fact]
    public async Task Reading_and_opening_change_no_file()
    {
        Write("resources/techorama-2026/techorama-2026.md", Conference("Techorama 2026"));
        Write("resources/techorama-2026/aspire.md", Session("Aspire in production", "techorama-2026", "\n## Slide photos\n\n![Slide 1](slide-01.png)\n"));
        WriteBytes("resources/techorama-2026/slide-01.png", [0x89, 0x50, 0x4E, 0x47]);
        var before = Snapshot();
        var store = Store(_ => null);

        await store.ReadAsync(Ct);
        await store.ReadPhotoAsync("resources/techorama-2026/aspire.md", "slide-01.png", Ct);
        await store.OpenPhotoAsync("resources/techorama-2026/aspire.md", "slide-01.png", Ct);

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task A_brain_that_is_not_set_up_has_no_events()
    {
        var store = new BrainEventsStore(new BrainFolderSource(() => null), _ => null, _ => null);

        Assert.Same(BrainEventsRead.Empty, await store.ReadAsync(Ct));
        Assert.Null(await store.ReadPhotoAsync("a.md", "b.png", Ct));
        Assert.Equal(BrainEventsStore.NoPhoto, await store.OpenPhotoAsync("a.md", "b.png", Ct));
    }

    private IReadOnlyList<string> Snapshot() =>
        [.. Directory.EnumerateFiles(Brain, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => $"{Path.GetRelativePath(Brain, file)}:{new FileInfo(file).Length}:{File.GetLastWriteTimeUtc(file).Ticks}:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))}")];
}
