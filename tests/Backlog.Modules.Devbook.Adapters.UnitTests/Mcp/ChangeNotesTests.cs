using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.Mcp;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel.Devbook;
using JSdotNet.Domain.Results;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.Mcp;

/// <summary>
/// A note on a changed line, saved as one of Backlog's private notes so the session reads it with
/// <c>list_annotations</c>: keyed by the file's path and the line, the line quoted above the
/// person's words, on the branch the repository's remarks are kept under.
/// </summary>
public sealed class ChangeNotesTests : IDisposable
{
    private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _root = new("backlog-change-notes");

    public void Dispose() => _root.Dispose();

    private (FakeDevbookAnnotationStore Store, FakeDevbookFolderSource Folders, FakeRepositoryDirectory Repositories) Setup(
        string? branch = null,
        params TasksRepositoryRef[] repositories) =>
        (new FakeDevbookAnnotationStore { WritesAt = At },
         new FakeDevbookFolderSource(_root.Path) { Branch = branch },
         new FakeRepositoryDirectory(repositories.Length == 0 ? [Backlog] : repositories));

    // The case the union holds: Assert.IsType sees the union itself, not Ok or Error.
    private static object? Posted(FakeDevbookAnnotationStore store, FakeDevbookFolderSource folders, FakeRepositoryDirectory repositories, ChangeNoteRequest request) =>
        ChangeNotes.Post(store, folders, repositories, request).Value;

    private static ChangeNoteRequest Request(
        string path = "plugins/backlog-herdr/dispatcher.mjs",
        int line = 42,
        string body = "Read the cap from Backlog's check-in, not a constant.",
        string? side = null,
        string? excerpt = "  if (budgetLeft <= 0) return 0;") =>
        new("JSdotNet/Backlog", path, line, body, side, excerpt);

    [Fact]
    public void A_note_is_kept_at_the_files_path_and_line_and_list_annotations_finds_it()
    {
        var (store, folders, repositories) = Setup();

        var saved = Assert.IsType<Ok<ChangeNotePayload>>(Posted(store, folders, repositories, Request())).Value;

        Assert.Equal("JSdotNet/Backlog", saved.Repository);
        Assert.Equal("plugins/backlog-herdr/dispatcher.mjs", saved.ChapterPath);
        Assert.Equal(42, saved.Line);
        Assert.Equal("new", saved.Side);

        var listed = new DevbookTools(folders, store, repositories).ListAnnotationsOn("JSdotNet/Backlog", saved.ChapterPath);
        var note = Assert.Single(listed.Annotations);
        Assert.Equal(saved.Note.Id, note.Id);
        Assert.Equal(42, note.BlockIndex);
        Assert.Equal("comment", note.Kind);
        Assert.Equal("> `  if (budgetLeft <= 0) return 0;`\n\nRead the cap from Backlog's check-in, not a constant.", note.Body);
    }

    [Fact]
    public void A_note_is_left_on_the_branch_the_repositorys_remarks_are_kept_under()
    {
        var (store, folders, repositories) = Setup(branch: "plan/herdr-ide");

        ChangeNotes.Post(store, folders, repositories, Request());

        Assert.Equal("plan/herdr-ide", Assert.Single(store.All).Branch);
    }

    [Fact]
    public void A_note_on_a_removed_line_says_so()
    {
        var (store, folders, repositories) = Setup();

        var saved = Assert.IsType<Ok<ChangeNotePayload>>(
            Posted(store, folders, repositories, Request(side: "old", excerpt: "  const cap = 4;"))).Value;

        Assert.Equal("old", saved.Side);
        Assert.StartsWith("On a removed line:\n> `  const cap = 4;`", saved.Note.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_an_excerpt_the_note_is_the_persons_words()
    {
        var (store, folders, repositories) = Setup();

        var saved = Assert.IsType<Ok<ChangeNotePayload>>(Posted(store, folders, repositories, Request(excerpt: null))).Value;

        Assert.Equal("Read the cap from Backlog's check-in, not a constant.", saved.Note.Body);
    }

    [Fact]
    public void A_path_is_normalized_to_forward_slashes()
    {
        var (store, folders, repositories) = Setup();

        var saved = Assert.IsType<Ok<ChangeNotePayload>>(
            Posted(store, folders, repositories, Request(path: ".\\src\\App\\Program.cs"))).Value;

        Assert.Equal("src/App/Program.cs", saved.ChapterPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../outside.cs")]
    [InlineData("src/../../outside.cs")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("src//double.cs")]
    public void A_path_outside_the_repository_is_refused_and_nothing_is_kept(string path)
    {
        var (store, folders, repositories) = Setup();

        var error = Assert.IsType<Failure>(Posted(store, folders, repositories, Request(path: path))).Error;

        Assert.Equal("note.path", error.Code);
        Assert.Empty(store.All);
    }

    [Theory]
    [InlineData(0, "body", null, "note.line")]
    [InlineData(1, "   ", null, "note.body_required")]
    [InlineData(1, "body", "middle", "note.side")]
    public void A_note_without_a_line_a_body_or_a_known_side_is_refused(int line, string body, string? side, string code)
    {
        var (store, folders, repositories) = Setup();

        var error = Assert.IsType<Failure>(Posted(store, folders, repositories, Request(line: line, body: body, side: side))).Error;

        Assert.Equal(code, error.Code);
        Assert.Empty(store.All);
    }

    [Fact]
    public void A_note_longer_than_a_note_is_refused()
    {
        var (store, folders, repositories) = Setup();

        var error = Assert.IsType<Failure>(Posted(
            store, folders, repositories, Request(body: new string('x', ChangeNotes.MaxBodyLength + 1)))).Error;

        Assert.Equal("note.body_too_long", error.Code);
    }

    [Fact]
    public void An_unknown_repository_is_not_found()
    {
        var (store, folders, repositories) = Setup();

        var error = Assert.IsType<Failure>(Posted(
            store, folders, repositories, Request() with { Repository = "someone/elsewhere" })).Error;

        Assert.Equal(ErrorType.NotFound, error.Type);
        Assert.Equal(RepositoryScope.NotFoundCode, error.Code);
    }

    [Fact]
    public void An_archived_repository_keeps_no_note()
    {
        var (store, folders, repositories) = Setup(null, Backlog with { IsArchived = true });

        var error = Assert.IsType<Failure>(Posted(store, folders, repositories, Request())).Error;

        Assert.Equal(ErrorType.Conflict, error.Type);
        Assert.Equal(ChangeNotes.ArchivedCode, error.Code);
        Assert.Empty(store.All);
    }

    [Fact]
    public void A_long_excerpt_is_cut_and_its_backticks_do_not_break_the_quote()
    {
        var composed = ChangeNotes.Compose("Why?", "var s = `" + new string('a', 500) + "`;", removed: false);

        var quote = composed.Split('\n')[0];
        Assert.StartsWith("> `var s = '", quote, StringComparison.Ordinal);
        Assert.EndsWith("…`", quote, StringComparison.Ordinal);
        Assert.Equal(2, quote.Count(c => c == '`'));
    }
}
