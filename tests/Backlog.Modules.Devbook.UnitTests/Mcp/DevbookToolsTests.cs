using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using ModelContextProtocol;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.UnitTests.Mcp;

/// <summary>
/// The devbook tools against a real folder on disk: what an ordinary read leaves
/// out, what a review read puts back, and which notes count.
/// </summary>
public sealed class DevbookToolsTests : IDisposable
{
    private const string ChapterPath = ".arc42/adr/0012-mcp.md";

    /// <summary>The same chapter's path within its folder — what the folder
    /// source is asked to prepare.</summary>
    private const string FolderRelativePath = "adr/0012-mcp.md";

    /// <summary>
    /// A chapter with one of everything the two modes have to tell apart: the
    /// record fence, the convention's own note fence, a diagram, prose, a list
    /// and a code listing.
    /// </summary>
    private const string Chapter = """
        # Backlog is an MCP server

        ```meta
        status: active
        date: 2026-09-22
        ```

        A session has nothing to ask Backlog with.

        ```annotation
        author: someone
        body: Does this still hold?
        ```

        ```mermaid
        graph TD; Session-->Backlog;
        ```

        - The server lives in the desktop process
        - Scope is a repository argument

        ```csharp
        var server = new McpServer();
        ```
        """;

    private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private readonly TemporaryDirectory _root = new("backlog-mcp-tests");

    public DevbookToolsTests()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root.Path, ".arc42", "adr"));

        File.WriteAllText(Path.Combine(folder.FullName, "0012-mcp.md"), Chapter);
    }

    public void Dispose() => _root.Dispose();

    /// <summary>Only the enabled folders are listed, each with the availability
    /// the resolution decided — a folder that is not on this machine says so in
    /// the words the panels use rather than being left out.</summary>
    [Fact]
    public void Knowledge_contexts_are_the_enabled_folders_each_resolved()
    {
        var tools = Tools(out _, out _);

        var answer = tools.ListContextsFor("JSdotNet/Backlog");

        Assert.Equal("JSdotNet/Backlog", answer.Repository);
        Assert.Equal([".arc42", ".domain"], answer.Contexts.Select(context => context.Key));

        var architecture = answer.Contexts[0];
        Assert.True(architecture.Available);
        Assert.Null(architecture.Message);

        // Configured but not on disk: available is false and the message is the
        // reason, which is what a caller shows instead of an empty chapter list.
        var domain = answer.Contexts[1];
        Assert.False(domain.Available);
        Assert.NotNull(domain.Message);
    }

    /// <summary>The chapter tree a herdr mod draws: every Markdown chapter of each enabled
    /// folder by its repository-relative path, non-chapters left out, each with its open notes
    /// counted — resolved ones not — and a folder not on this machine listed empty with its
    /// reason.</summary>
    [Fact]
    public async Task Knowledge_chapters_list_each_folder_with_open_note_counts()
    {
        File.WriteAllText(Path.Combine(_root.Path, ".arc42", "01-introduction.md"), "# Introduction\n");
        File.WriteAllText(Path.Combine(_root.Path, ".arc42", "notes.txt"), "not a chapter\n");
        var tools = Tools(
            out _,
            out _,
            Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1),
            Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 2),
            Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 3, resolved: true));

        var answer = await tools.ListChaptersAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal("JSdotNet/Backlog", answer.Repository);
        Assert.Equal([".arc42", ".domain"], answer.Contexts.Select(folder => folder.Context.Key));
        Assert.Equal(
            [(".arc42/01-introduction.md", 0), (ChapterPath, 2)],
            answer.Contexts[0].Chapters.Select(chapter => (chapter.Path, chapter.OpenNotes)));
        Assert.False(answer.Contexts[1].Context.Available);
        Assert.Empty(answer.Contexts[1].Chapters);
        Assert.False(answer.Archived);
    }

    /// <summary>A record's history is read with the record, so its file is no chapter of the
    /// list, wherever the folder is configured; the folder's README is one.</summary>
    [Theory]
    [InlineData(".arc42")]
    [InlineData(".devbook/arc42")]
    [InlineData(".devbook/architecture")]
    [InlineData("docs/arch")]
    public async Task Knowledge_chapters_leave_out_the_history_files(string folder)
    {
        WriteAt(folder, "adr/0001-tokens.md", "# Tokens\n");
        WriteAt(folder, "adr/history/0001-tokens.md", HistoryFile);
        WriteAt(folder, "adr/history/guidelines/0001-naming.md", HistoryFile);
        WriteAt(folder, "adr/history/README.md", "# Histories\n");
        File.Delete(Path.Combine(_root.Path, ChapterPath));

        var answer = await ArchitectureAt(folder).ListChaptersAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal(
            [$"{folder}/adr/0001-tokens.md", $"{folder}/adr/history/README.md"],
            Assert.Single(answer.Contexts).Chapters.Select(chapter => chapter.Path));
    }

    /// <summary>A chapter is read by either folder name, whichever the repository has; the
    /// answer carries the path on disk, and the notes stored under the other name.</summary>
    [Theory]
    [InlineData(".devbook/arc42", ".devbook/architecture")]
    [InlineData(".devbook/architecture", ".devbook/arc42")]
    public async Task A_chapter_asked_for_by_the_other_name(string held, string asked)
    {
        WriteAt(held, "05-building-block-view.md", "# Building block view\n\nThe whole.\n");
        var tools = new DevbookToolsUnderTest(
            new FakeDevbookFolderSource(_root.Path, Arc42 with { Path = null, DefaultRelativePath = ".devbook/arc42", LegacyRelativePath = ".arc42", ResolvedPath = held }),
            new FakeDevbookAnnotationStore(Notes.Note(Backlog.Alias, ".arc42/05-building-block-view.md", blockIndex: 1)),
            new FakeRepositoryDirectory([Backlog]));

        var answer = await tools.ReadChapterAsync(
            "JSdotNet/Backlog", $"{asked}/05-building-block-view.md", review: true, TestContext.Current.CancellationToken);

        Assert.Equal($"{held}/05-building-block-view.md", answer.ChapterPath);
        Assert.Contains("The whole.", answer.Markdown, StringComparison.Ordinal);
        Assert.Single(answer.Blocks.SelectMany(block => block.Notes));
    }

    /// <summary>The Instructions folder is the whole clone, not a devbook folder: it is left out
    /// rather than walked.</summary>
    [Fact]
    public async Task Knowledge_chapters_leave_out_the_instructions_folder()
    {
        File.WriteAllText(Path.Combine(_root.Path, "CLAUDE.md"), "# Claude\n");
        var tools = new DevbookToolsUnderTest(
            new FakeDevbookFolderSource(_root.Path, Arc42, new DevbookFolderSetting("instructions", "Instructions", string.Empty)),
            new FakeDevbookAnnotationStore(),
            new FakeRepositoryDirectory([Backlog]));

        var answer = await tools.ListChaptersAsync("JSdotNet/Backlog", TestContext.Current.CancellationToken);

        Assert.Equal([".arc42"], answer.Contexts.Select(folder => folder.Context.Key));
    }

    /// <summary>The Brain is not a repository's devbook, so it is refused in words.</summary>
    [Fact]
    public async Task Knowledge_chapters_refuse_the_brain()
    {
        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools(out _, out _).ListChaptersAsync("#brain", TestContext.Current.CancellationToken));

        Assert.Contains("chapter.brain_not_listed", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Each review folder is listed after the sections and marked as one
    /// (local ADR 0089 §4), resolved by its own key; a section is never marked.</summary>
    [Fact]
    public void Knowledge_contexts_list_each_review_folder_marked_as_one()
    {
        Directory.CreateDirectory(Path.Combine(_root.Path, "defaults"));
        var folders = new FakeDevbookFolderSource(
            _root.Path,
            new DevbookFolderSetting(".arc42", "Architecture", ".arc42"))
        {
            ReviewFolderPaths = ["defaults", "docs/guides"]
        };
        var tools = new DevbookToolsUnderTest(folders, new FakeDevbookAnnotationStore(), new FakeRepositoryDirectory([new TasksRepositoryRef("backlog", "JSdotNet", "Backlog")]));

        var answer = tools.ListContextsFor("JSdotNet/Backlog");

        Assert.Equal([".arc42", "review/defaults", "review/docs/guides"], answer.Contexts.Select(context => context.Key));
        Assert.Equal([false, true, true], answer.Contexts.Select(context => context.ReviewFolder));
        Assert.Equal("defaults", answer.Contexts[1].Path);
        Assert.True(answer.Contexts[1].Available);
        Assert.False(answer.Contexts[2].Available);
    }

    /// <summary>An ordinary read is the chapter an author wrote: the record fence
    /// and the convention's note fence are out, the diagram and the code listing
    /// are in, and no private note travels.</summary>
    [Fact]
    public async Task An_ordinary_read_leaves_out_only_the_meta_and_annotation_fences()
    {
        var tools = Tools(out _, out _);

        var answer = await tools.ReadChapterAsync(
            "JSdotNet/Backlog",
            ChapterPath,
            review: false,
            TestContext.Current.CancellationToken);

        Assert.False(answer.Review);
        Assert.Equal(".arc42", answer.ContextKey);
        Assert.DoesNotContain(answer.Blocks, block => block.Language is "meta" or "annotation");
        Assert.Contains(answer.Blocks, block => block.Language == "mermaid");
        Assert.Contains(answer.Blocks, block => block.Language == "csharp");
        Assert.All(answer.Blocks, block => Assert.Empty(block.Notes));
        Assert.Empty(answer.OrphanedNotes);
    }

    /// <summary>
    /// The property the whole design rests on: an index is assigned over the full
    /// parse in both modes, so the blocks an ordinary read omits do not renumber
    /// the ones after them. Without it a note anchored to block 7 would mean two
    /// different blocks to two readers of the same chapter.
    /// </summary>
    [Fact]
    public async Task Block_indices_are_the_same_in_both_modes()
    {
        var tools = Tools(out _, out _);

        var plain = await tools.ReadChapterAsync(
            "JSdotNet/Backlog", ChapterPath, review: false, TestContext.Current.CancellationToken);

        var review = await tools.ReadChapterAsync(
            "JSdotNet/Backlog", ChapterPath, review: true, TestContext.Current.CancellationToken);

        Assert.Equal(review.BlockCount, plain.BlockCount);
        Assert.Equal(review.BlockCount, review.Blocks.Count);
        Assert.True(plain.Blocks.Count < review.Blocks.Count, "The ordinary read should omit the two private fences.");

        // Every block an ordinary read did emit is at the index the review read
        // put it at, and names the same lines of the file.
        foreach (var block in plain.Blocks)
        {
            var same = review.Blocks.Single(candidate => candidate.Index == block.Index);

            Assert.Equal(block.Kind, same.Kind);
            Assert.Equal(block.StartLine, same.StartLine);
            Assert.Equal(block.EndLineExclusive, same.EndLineExclusive);
        }

        // And the indices really are the parse's, not a renumbering that happens
        // to agree: the omitted fences leave gaps.
        Assert.Equal([0, 2, 4, 5, 6], plain.Blocks.Select(block => block.Index));
    }

    /// <summary>A review read puts the fences back and hangs each note off the
    /// block its index names.</summary>
    [Fact]
    public async Task A_review_read_interleaves_the_notes_at_their_blocks()
    {
        var anchored = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 2, body: "Still true?");

        var tools = Tools(out _, out _, anchored);

        var answer = await tools.ReadChapterAsync(
            "JSdotNet/Backlog", ChapterPath, review: true, TestContext.Current.CancellationToken);

        Assert.True(answer.Review);
        Assert.Contains(answer.Blocks, block => block.Language == "meta");
        Assert.Contains(answer.Blocks, block => block.Language == "annotation");

        var note = Assert.Single(answer.Blocks.Single(block => block.Index == 2).Notes);
        Assert.Equal("Still true?", note.Body);
        Assert.Equal(anchored.Id, note.Id);

        Assert.All(
            answer.Blocks.Where(block => block.Index != 2),
            block => Assert.Empty(block.Notes));
    }

    /// <summary>A note whose block has gone still lands somewhere. Dropping it
    /// would lose what somebody said; showing it at the end says it is
    /// adrift.</summary>
    [Fact]
    public async Task A_note_anchored_out_of_range_still_travels()
    {
        var adrift = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 99, body: "Anchored to a block that went away.");

        var tools = Tools(out _, out _, adrift);

        var answer = await tools.ReadChapterAsync(
            "JSdotNet/Backlog", ChapterPath, review: true, TestContext.Current.CancellationToken);

        var orphan = Assert.Single(answer.OrphanedNotes);
        Assert.Equal(adrift.Id, orphan.Id);
        Assert.All(answer.Blocks, block => Assert.Empty(block.Notes));
    }

    /// <summary>The notes are asked for once, with the chapter's own
    /// repository-relative path: the store canonicalizes the question, so a
    /// second spelling would only ask the same thing twice.</summary>
    [Fact]
    public void Annotations_are_asked_for_once_with_the_chapter_path()
    {
        var note = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Filed by the panel.");

        var tools = Tools(out _, out var store, note);

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        Assert.Equal(note.Id, Assert.Single(answer.Annotations).Id);
        Assert.Equal((Backlog.Alias, ChapterPath), Assert.Single(store.Listed));
    }

    /// <summary>A note carries the passage the reader selected when they left it, so an
    /// agent answering it can see what it was about.</summary>
    [Fact]
    public void Listing_annotations_answers_the_passage_each_note_was_left_on()
    {
        var quoted = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Which hash?") with { Quote = "the hash says whether" };
        var plain = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 2, body: "Fine.");

        var answer = Tools(out _, out _, quoted, plain).ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        Assert.Equal(
            [("Which hash?", "the hash says whether"), ("Fine.", (string?)null)],
            answer.Annotations.Select(note => (note.Body, note.Quote)));
    }

    /// <summary>An orphaned note is the one whose passage changed, which is when the quote
    /// is all that says what it was about.</summary>
    [Fact]
    public async Task An_orphaned_note_keeps_the_passage_it_was_left_on()
    {
        var adrift = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 99, body: "Still true?") with { Quote = "a passage since rewritten" };

        var answer = await Tools(out _, out _, adrift).ReadChapterAsync(
            "JSdotNet/Backlog", ChapterPath, review: true, TestContext.Current.CancellationToken);

        Assert.Equal("a passage since rewritten", Assert.Single(answer.OrphanedNotes).Quote);
    }

    /// <summary>The review read asks the same one question.</summary>
    [Fact]
    public async Task A_review_read_asks_for_the_notes_once_with_the_chapter_path()
    {
        var note = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 2, body: "Still true?");

        var tools = Tools(out _, out var store, note);

        var answer = await tools.ReadChapterAsync(
            "JSdotNet/Backlog", ChapterPath, review: true, TestContext.Current.CancellationToken);

        Assert.Equal(note.Id, Assert.Single(answer.Blocks.Single(block => block.Index == 2).Notes).Id);
        Assert.Equal((Backlog.Alias, ChapterPath), Assert.Single(store.Listed));
    }

    /// <summary>
    /// A note filed under one configured spelling of a chapter is found by any
    /// other, with one question. The store canonicalizes both the key and the
    /// question, so which spelling the panel held when it filed the note and
    /// which one the session asks with no longer matter.
    /// </summary>
    [Theory]
    [InlineData(".devbook/arc42/adr/0012-mcp.md", ".arc42/adr/0012-mcp.md")]
    [InlineData(".arc42/adr/0012-mcp.md", ".devbook/arc42/adr/0012-mcp.md")]
    [InlineData("docs/arch/adr/0012-mcp.md", ".arc42/adr/0012-mcp.md")]
    [InlineData(".arc42/adr/0012-mcp.md", "docs/arch/adr/0012-mcp.md")]
    [InlineData("docs/arch/adr/0012-mcp.md", ".devbook/arc42/adr/0012-mcp.md")]
    public void A_note_filed_under_another_spelling_of_the_chapter_is_found(string filedUnder, string askedWith)
    {
        var note = Notes.Note(Backlog.Alias, filedUnder, blockIndex: 1, body: "Filed on the other machine.");

        var relocated = Arc42 with { Path = "docs/arch" };
        var folders = new FakeDevbookFolderSource(_root.Path, relocated, Domain);
        var store = new FakeDevbookAnnotationStore(note) { Folders = folders.Folders(Backlog.Alias) };
        var tools = new DevbookToolsUnderTest(folders, store, new FakeRepositoryDirectory([Backlog]));

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", askedWith);

        Assert.Equal(note.Id, Assert.Single(answer.Annotations).Id);
        Assert.Single(store.Listed);
    }

    /// <summary>
    /// Live and not draft, which is what neither existing filter gives on its
    /// own: <c>List</c> keeps drafts and drops tombstones, and a draft is a
    /// remark nobody has typed into yet.
    /// </summary>
    [Fact]
    public void Annotations_leave_out_drafts_and_tombstones()
    {
        var said = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Something said.");
        var draft = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 2, body: "   ");
        var deleted = Notes.Note(
            Backlog.Alias,
            ChapterPath,
            blockIndex: 3,
            body: "Taken back.",
            deletedAt: new DateTimeOffset(2026, 9, 22, 10, 0, 0, TimeSpan.Zero));

        var tools = Tools(out _, out _, said, draft, deleted);

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        var note = Assert.Single(answer.Annotations);
        Assert.Equal(said.Id, note.Id);
    }

    /// <summary>
    /// The notes of an archived repository still list — remarks already kept
    /// stay readable (local ADR 0102 §2) — and the answer says the repository is
    /// archived, which is the one fact the handle-remarks skill refuses on.
    /// </summary>
    [Fact]
    public void Annotations_of_an_archived_repository_still_list_and_say_it_is_archived()
    {
        var note = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Still true?");
        var store = new FakeDevbookAnnotationStore(note);
        var tools = new DevbookToolsUnderTest(
            new FakeDevbookFolderSource(_root.Path, Arc42, Domain),
            store,
            new FakeRepositoryDirectory([Backlog with { IsArchived = true }]));

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        Assert.True(answer.Archived);
        Assert.Equal(note.Id, Assert.Single(answer.Annotations).Id);
    }

    /// <summary>A note says what it is — devbook's kind, as the fence spells it —
    /// and a repository read from its default branch lists that branch's notes and
    /// none left on another.</summary>
    [Fact]
    public void An_annotation_travels_with_its_kind_and_only_the_default_branchs_are_listed()
    {
        var question = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Who owns this?") with { Kind = DevbookAnnotationKind.Question };
        var onBranch = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Branch only.") with { Branch = "feature/x" };
        var tools = new DevbookToolsUnderTest(
            new FakeDevbookFolderSource(_root.Path, Arc42, Domain),
            new FakeDevbookAnnotationStore(question, onBranch),
            new FakeRepositoryDirectory([Backlog]));

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        var listed = Assert.Single(answer.Annotations);
        Assert.Equal(question.Id, listed.Id);
        Assert.Equal("question", listed.Kind);
    }

    /// <summary>A repository read from a named branch's snapshot keeps its remarks
    /// under that branch, so the tool lists those — the notes the panel shows and
    /// <c>devbook_read_chapter</c> returns — and not the default branch's. The
    /// branch is the registry's answer, so nothing here resolves a folder.</summary>
    [Fact]
    public void A_repository_read_from_a_named_branch_lists_that_branchs_notes()
    {
        var onDefault = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Default only.");
        var onBranch = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Left on the branch.") with { Branch = "feature/x" };
        var folders = new FakeDevbookFolderSource(_root.Path, Arc42, Domain) { Branch = "feature/x" };
        var tools = new DevbookToolsUnderTest(
            folders,
            new FakeDevbookAnnotationStore(onDefault, onBranch),
            new FakeRepositoryDirectory([Backlog]));

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        Assert.Equal(onBranch.Id, Assert.Single(answer.Annotations).Id);
        Assert.Empty(folders.Prepared);
    }

    [Fact]
    public void Annotations_of_an_active_repository_say_it_is_not_archived()
    {
        var tools = Tools(out _, out _);

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        Assert.False(answer.Archived);
    }

    /// <summary>A resolved note is still a note: it stays visible and quiet
    /// rather than disappearing, because the reason a paragraph reads the way it
    /// does is usually in the remark that got it there.</summary>
    [Fact]
    public void A_resolved_annotation_still_travels_and_says_so()
    {
        var resolved = Notes.Note(Backlog.Alias, ChapterPath, blockIndex: 1, body: "Dealt with.", resolved: true);

        var tools = Tools(out _, out _, resolved);

        var answer = tools.ListAnnotationsOn("JSdotNet/Backlog", ChapterPath);

        Assert.True(Assert.Single(answer.Annotations).Resolved);
    }

    /// <summary>A chapter read names its files rather than the whole area: for
    /// a branch snapshot, asking for the area would download a folder to read a
    /// page of it. A decision record's are the record and its history file.</summary>
    [Theory]
    [InlineData("adr/0012-mcp.md", "adr/0012-mcp.md,adr/history/0012-mcp.md")]
    [InlineData("01-introduction.md", "01-introduction.md")]
    [InlineData("adr/history/0012-mcp.md", "adr/history/0012-mcp.md")]
    public async Task A_chapter_read_prepares_only_that_chapters_files(string chapter, string prepared)
    {
        WriteAt(".arc42", "01-introduction.md", "# Introduction\n");
        WriteAt(".arc42", "adr/history/0012-mcp.md", HistoryFile);
        var tools = Tools(out var folders, out _);

        await tools.ReadChapterAsync(
            "JSdotNet/Backlog", $".arc42/{chapter}", review: false, TestContext.Current.CancellationToken);

        Assert.Equal(prepared.Split(',').Select(path => (".arc42", (string?)path)), folders.Prepared);
    }

    [Theory]
    [InlineData(".arc42", "adr/0001-tokens.md", "adr/history/0001-tokens.md")]
    [InlineData(".devbook/arc42", "adr/guidelines/0001-naming.md", "adr/history/guidelines/0001-naming.md")]
    [InlineData("docs/arch", "adr/0001-tokens.md", "adr/history/0001-tokens.md")]
    public async Task A_record_read_answers_the_rows_and_path_of_its_history_file(string folder, string record, string history)
    {
        const string text = "# Tokens\n\nThe choice.\n\n## History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-01-01 | The record's own row. | Why. |\n";
        WriteAt(folder, record, text);
        WriteAt(folder, history, HistoryFile);

        var answer = await ArchitectureAt(folder).ReadChapterAsync(
            "JSdotNet/Backlog", $"{folder}/{record}", review: false, TestContext.Current.CancellationToken);

        Assert.NotNull(answer.History);
        Assert.Equal($"{folder}/{history}", answer.History.Path);
        Assert.Equal(
            [new("2026-12-20", "The second choice.", "It moved."), new ChapterHistoryRowPayload("2026-09-01", "The first choice.", "It came first.")],
            answer.History.Rows);
        Assert.Null(answer.History.Message);
        Assert.Equal(text, answer.Markdown);
    }

    [Theory]
    [InlineData("adr/0012-mcp.md")]
    [InlineData("adr/history/0001-tokens.md")]
    [InlineData("01-introduction.md")]
    public async Task A_chapter_without_a_history_file_answers_no_history(string chapter)
    {
        WriteAt(".arc42", "01-introduction.md", "# Introduction\n");
        WriteAt(".arc42", "adr/history/0001-tokens.md", HistoryFile);

        var answer = await Tools(out _, out _).ReadChapterAsync(
            "JSdotNet/Backlog", $".arc42/{chapter}", review: false, TestContext.Current.CancellationToken);

        Assert.Null(answer.History);
        Assert.NotEmpty(answer.Markdown);
    }

    /// <summary>On a branch the listing says whether a record has a history file, since the disk
    /// holds only what was fetched: one listed and not fetched is said, not read as absent.</summary>
    [Theory]
    [InlineData(true, true, 2, false)]
    [InlineData(true, false, 0, true)]
    [InlineData(false, false, null, false)]
    public async Task A_record_read_from_a_branch_takes_its_history_from_the_branch(bool listed, bool fetched, int? rows, bool explained)
    {
        if (fetched) WriteAt(".arc42", "adr/history/0012-mcp.md", HistoryFile);
        List<DevbookSnapshotEntry> entries = [new(ChapterPath, "blob", false)];
        if (listed) entries.Add(new DevbookSnapshotEntry(".arc42/adr/history/0012-mcp.md", "blob", false));
        var folders = new FakeDevbookFolderSource(_root.Path, Arc42)
        {
            Source = DevbookSourceKind.Branch,
            Branch = "feature/x",
            Listing = new DevbookSnapshotFileTree(_root.Path, entries)
        };
        var tools = new DevbookToolsUnderTest(folders, new FakeDevbookAnnotationStore(), new FakeRepositoryDirectory([Backlog]));

        var answer = await tools.ReadChapterAsync("JSdotNet/Backlog", ChapterPath, review: false, TestContext.Current.CancellationToken);

        Assert.Equal(rows, answer.History?.Rows.Count);
        Assert.Equal(explained, answer.History?.Message is not null);
        Assert.Equal([(".arc42", FolderRelativePath), (".arc42", "adr/history/0012-mcp.md")], folders.Prepared);
    }

    /// <summary>A path that climbs out of the folder is not a chapter. The
    /// argument arrives from a client, so containment is checked on the resolved
    /// path rather than on what was asked for.</summary>
    [Fact]
    public async Task A_path_that_escapes_the_folder_is_refused()
    {
        var tools = Tools(out _, out _);

        var failure = await Assert.ThrowsAsync<McpException>(() => tools.ReadChapterAsync(
            "JSdotNet/Backlog",
            ".arc42/../../elsewhere/secrets.md",
            review: false,
            TestContext.Current.CancellationToken));

        Assert.Contains("chapter", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A chapter under a switched-off area is refused as switched off. Without
    /// the check it would fall through to the folder whose root is the repository
    /// itself, find the file, and answer for an area somebody turned off.
    /// </summary>
    [Fact]
    public async Task A_chapter_under_a_switched_off_area_is_refused()
    {
        var tools = Tools(out _, out _);

        var failure = await Assert.ThrowsAsync<McpException>(() => tools.ReadChapterAsync(
            "JSdotNet/Backlog",
            ".tech/graph.md",
            review: false,
            TestContext.Current.CancellationToken));

        Assert.Contains("chapter.context_disabled", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>An unknown repository refuses here too, and registers
    /// nothing.</summary>
    [Fact]
    public async Task An_unknown_repository_never_reaches_a_folder()
    {
        var directory = new FakeRepositoryDirectory([Backlog]);
        var folders = new FakeDevbookFolderSource(_root.Path, Arc42, Domain);
        var tools = new DevbookToolsUnderTest(folders, new FakeDevbookAnnotationStore(), directory);

        await Assert.ThrowsAsync<McpException>(() => tools.ReadChapterAsync(
            "JSdotNet/Nowhere", ChapterPath, review: false, TestContext.Current.CancellationToken));

        Assert.Empty(directory.Registered);
        Assert.Empty(folders.Prepared);
    }

    private const string HistoryFile = """
        # Tokens History

        | Date | Change | Why |
        | --- | --- | --- |
        | 2026-12-20 | The second choice. | It moved. |
        | 2026-09-01 | The first choice. | It came first. |
        """;

    private void WriteAt(string folder, string relative, string text)
    {
        var path = Path.Combine(_root.Path, folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private DevbookToolsUnderTest ArchitectureAt(string folder) =>
        new(new FakeDevbookFolderSource(_root.Path, Arc42 with { Path = folder }), new FakeDevbookAnnotationStore(), new FakeRepositoryDirectory([Backlog]));

    private static DevbookFolderSetting Arc42 => new(".arc42", "Architecture", ".arc42");

    private static DevbookFolderSetting Domain => new(".domain", "Domain", ".domain");

    private DevbookToolsUnderTest Tools(
        out FakeDevbookFolderSource folders,
        out FakeDevbookAnnotationStore store,
        params DevbookAnnotation[] annotations)
    {
        folders = new FakeDevbookFolderSource(
            _root.Path,
            Arc42,
            Domain,
            new DevbookFolderSetting(".tech", "Technology", ".tech") { Enabled = false });

        store = new FakeDevbookAnnotationStore(annotations);

        return new DevbookToolsUnderTest(folders, store, new FakeRepositoryDirectory([Backlog]));
    }
}
