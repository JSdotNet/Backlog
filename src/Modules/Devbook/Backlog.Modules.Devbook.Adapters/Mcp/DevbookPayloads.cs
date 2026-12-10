namespace Backlog.Modules.Devbook.Adapters.Mcp;

/*
    What a tool answers with.

    This project's own records rather than the modules' DTOs, and the difference
    is not ceremony. A DTO is a module's published shape and changes when the
    module's screens need it to; a tool's answer is a contract with a session
    that has no way to be told it moved. Projecting also lets a payload leave out
    the fields a reading session has no use for — an attachment, a recurrence
    rule, a band colour — which is the whole of what keeps a tool answer readable
    in a transcript.

    Enums cross as their published wire tokens (EnumMap) where the module has
    one, and as their member name where it does not. Never as an ordinal: a
    number would silently change meaning the day somebody inserts a member.
*/
/// <summary>One configured devbook folder, and where it resolved to.</summary>
/// <param name="Message">Why it is unavailable, in the words the panels show.
/// Null while it is available.</param>
/// <param name="Pending">The folder is on its way rather than absent — a branch
/// whose first fetch is running. News, not an error.</param>
/// <param name="ReviewFolder">The folder is a review folder (local ADR 0077): a plain
/// folder outside the devbook, read for review, never an area.</param>
public sealed record KnowledgeContextPayload(
    string Key,
    string DisplayName,
    string Path,
    bool Available,
    string? Message,
    string? ScopeLabel,
    string Source,
    bool Pending,
    bool ReviewFolder = false);

/// <summary>The devbook folders configured for one repository.</summary>
public sealed record KnowledgeContextsPayload(string Repository, string RepositoryAlias, IReadOnlyList<KnowledgeContextPayload> Contexts);

/// <summary>One chapter of a devbook folder: its repository-relative path, and how many open
/// notes it carries.</summary>
public sealed record KnowledgeChapterPayload(string Path, int OpenNotes);

/// <summary>One devbook folder and its chapters, in path order; none when the folder cannot be
/// read now.</summary>
public sealed record KnowledgeChapterFolderPayload(KnowledgeContextPayload Context, IReadOnlyList<KnowledgeChapterPayload> Chapters);

/// <summary>Every chapter of one repository's devbook folders.</summary>
public sealed record KnowledgeChaptersPayload(string Repository, string RepositoryAlias, IReadOnlyList<KnowledgeChapterFolderPayload> Contexts, bool Archived);

/// <summary>
/// One private reading note (local ADR 0011), never a devbook <c>annotation</c>
/// fence. Drafts and tombstones never reach this shape. <c>Kind</c> is one of
/// devbook's note kinds — <c>comment</c>, <c>question</c>, <c>suggestion</c> or
/// <c>flag</c> — last on the line so a caller reading the older shape is unmoved.
/// <c>Quote</c> is the passage the reader had selected inside the block when they
/// left the note, or null when nothing was; it trails <c>Kind</c> for the same reason.
/// </summary>
public sealed record ChapterNotePayload(
    Guid Id,
    int BlockIndex,
    string Body,
    string Author,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool Resolved,
    string Kind = "comment",
    string? Quote = null);

/// <summary>
/// One block of a chapter, at the index its notes are anchored to.
/// <para>
/// The index is assigned over the full parse in both modes, so <c>review:false</c>
/// omitting a block never renumbers the one after it. That is the property that
/// stops the two modes disagreeing about what block 7 is.
/// </para>
/// </summary>
/// <param name="Kind">The block's shape — <c>heading</c>, <c>paragraph</c>,
/// <c>code</c>, and so on.</param>
/// <param name="StartLine">The block's first line, zero-based, in <b>the file</b>
/// — not in <c>Markdown</c>. The two differ: outside review mode the private
/// fences have been cut out, and inside it the spliced notes have been added. File
/// coordinates are what an index means everywhere else here, since a note's
/// <c>BlockIndex</c> is an index into the parse of the file — so a session asking
/// to edit block 7 is told where block 7 lives in the thing it would edit.
/// <para>
/// <b>Null when the block names no lines</b>, which today is the footnote block
/// and only it: its definitions are collected from wherever in the body they were
/// written, so it sits at no line range at all. Null rather than a pair of zeroes
/// — the earlier spelling, <c>0</c> to <c>0</c>, was indistinguishable from a real
/// empty block at the top of the file, and a caller slicing the chapter by it
/// would cut the wrong thing and never know.</para></param>
/// <param name="EndLineExclusive">One past the block's last line, on the same
/// coordinates, and null exactly when <paramref name="StartLine"/> is. The two are
/// null together or neither: a half-known span is not something the parse
/// produces.</param>
/// <param name="Language">A code fence's language, and null for everything
/// else.</param>
/// <param name="Notes">The private notes anchored here. Always empty outside
/// review mode.</param>
/// <remarks>
/// The block's own text is deliberately absent. <c>Markdown</c> already carries the
/// chapter, so repeating each block's bytes here would return the whole document
/// twice — a cost paid on every read, by a caller that pays per token.
/// </remarks>
public sealed record ChapterBlockPayload(
    int Index,
    string Kind,
    int? StartLine,
    int? EndLineExclusive,
    string? Language,
    IReadOnlyList<ChapterNotePayload> Notes);

/// <summary>
/// A chapter as a session reads it.
/// </summary>
/// <param name="ContextKey">The devbook folder the chapter was found in.</param>
/// <param name="Markdown">
/// The chapter itself. Outside review mode it is the file with the lines of its
/// <c>meta</c> and <c>annotation</c> fences cut out and every other byte
/// untouched; in review mode it is the file unmodified with each private note
/// spliced in after the block it is anchored to, delimited by
/// <c>&lt;!-- backlog:private-note … --&gt;</c> comment markers so a session can
/// tell a note from the author's prose.
/// <para>
/// This is what a session should read and edit against. <see cref="Blocks"/> is
/// the index beside it: which block is number seven, and what is said about it.
/// </para>
/// </param>
/// <param name="BlockCount">Blocks in the full parse, which is what a block index
/// runs over — not the number of blocks emitted.</param>
/// <param name="OrphanedNotes">Notes whose block index has gone out of range,
/// mirroring what the read view does with them: shown at the end rather than
/// dropped, because a lost note is worse than a stray one.</param>
/// <param name="Demos">The click demos the page has, by path — never their HTML.</param>
public sealed record ChapterPayload(
    string Repository,
    string RepositoryAlias,
    string ContextKey,
    string ChapterPath,
    bool Review,
    string Markdown,
    int BlockCount,
    IReadOnlyList<ChapterBlockPayload> Blocks,
    IReadOnlyList<ChapterNotePayload> OrphanedNotes,
    IReadOnlyList<ChapterDemoPayload> Demos);

/// <summary>
/// One click demo a chapter's page has.
/// </summary>
/// <param name="Path">The <c>*.demo.html</c>, repository-relative.</param>
/// <param name="Address">What follows the <c>#</c> of the address a <c>demo</c>
/// field wrote — a screen, <c>screen/anchor?role=…</c>, or
/// <c>walkthrough/&lt;id&gt;</c> — and null for the demo as a whole.</param>
/// <param name="PairedBy"><c>name</c> for a demo beside the page whose name pairs
/// it with the page (<c>features.demo.html</c> with <c>features.md</c>,
/// <c>demo.html</c> with <c>context.md</c>); <c>field</c> for a place a
/// <c>demo</c> field names.</param>
/// <param name="Block">The <c>meta</c> block whose field names it, by the index the
/// blocks run over; null for a pairing by name.</param>
/// <param name="Exists">Whether the demo file is there; null when that cannot be
/// told from here.</param>
public sealed record ChapterDemoPayload(
    string Path,
    string? Address,
    string PairedBy,
    int? Block,
    bool? Exists);

/// <summary>The live, typed-into notes on one chapter.</summary>
/// <param name="Archived">Whether the repository is archived (local ADR 0029
/// §4). Its notes still list, because a remark already kept stays readable, but
/// its devbook is read-only: no <c>annotation</c> fence is written into it and
/// <c>resolve_annotation</c> refuses its notes. False for the Brain.</param>
public sealed record AnnotationsPayload(
    string Repository,
    string RepositoryAlias,
    string ChapterPath,
    int Count,
    IReadOnlyList<ChapterNotePayload> Annotations,
    bool Archived = false);
