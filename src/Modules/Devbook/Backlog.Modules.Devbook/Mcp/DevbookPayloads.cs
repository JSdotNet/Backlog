namespace Backlog.Modules.Devbook.Mcp;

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
/// <param name="ReviewFolder">The folder is a review folder (local ADR 0089 §4): a plain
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
/// One private reading note (local ADR 0087 §8), never a devbook <c>annotation</c>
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
/// One block of a chapter, at the index its notes are anchored to: assigned over
/// the full parse in both modes, so <c>review:false</c> never renumbers a block.
/// Its text is absent, since <c>Markdown</c> already carries the chapter.
/// </summary>
/// <param name="Kind">The block's shape — <c>heading</c>, <c>paragraph</c>,
/// <c>code</c>, and so on.</param>
/// <param name="StartLine">The block's first line, zero-based, in <b>the file</b>
/// — not in <c>Markdown</c>, which has fences cut or notes spliced. Null when the
/// block names no lines (the footnote block), not <c>0</c>, which a real block has.</param>
/// <param name="EndLineExclusive">One past the block's last line, on the same
/// coordinates; null exactly when <paramref name="StartLine"/> is.</param>
/// <param name="Language">A code fence's language; null for everything else.</param>
/// <param name="Notes">The private notes anchored here; empty outside review mode.</param>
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
/// The chapter itself, to read and edit against: outside review mode the file with
/// its <c>meta</c> and <c>annotation</c> fences cut out; in review mode the file with
/// each private note spliced in after its block between
/// <c>&lt;!-- backlog:private-note … --&gt;</c> markers.
/// </param>
/// <param name="BlockCount">Blocks in the full parse, which is what a block index
/// runs over — not the number of blocks emitted.</param>
/// <param name="OrphanedNotes">Notes whose block index has gone out of range,
/// shown at the end rather than dropped.</param>
/// <param name="Demos">The click demos the page has, by path — never their HTML.</param>
/// <param name="History">What a decision record's history file holds; null for every other
/// chapter and for a record without one, whose own <c>## History</c> is in
/// <c>Markdown</c>.</param>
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
    IReadOnlyList<ChapterDemoPayload> Demos,
    ChapterHistoryPayload? History = null);

/// <summary>A decision record's history file.</summary>
/// <param name="Path">The file, spelled as the record's <c>ChapterPath</c> is; a link in a row
/// resolves against it.</param>
/// <param name="Rows">Its rows, newest first; empty when it has no
/// <c>| Date | Change | Why |</c> table.</param>
/// <param name="Message">Why the file could not be read, and null when it was: no rows then
/// does not mean there are none.</param>
public sealed record ChapterHistoryPayload(
    string Path,
    IReadOnlyList<ChapterHistoryRowPayload> Rows,
    string? Message = null);

/// <summary>One row of a decision's history, cells as written.</summary>
public sealed record ChapterHistoryRowPayload(string Date, string Change, string Why);

/// <summary>One click demo a chapter's page has.</summary>
/// <param name="Path">The <c>*.demo.html</c>, repository-relative.</param>
/// <param name="Address">What follows the <c>#</c> of the address a <c>demo</c>
/// field wrote — a screen, <c>screen/anchor?role=…</c>, or
/// <c>walkthrough/&lt;id&gt;</c> — and null for the demo as a whole.</param>
/// <param name="PairedBy"><c>name</c> for a demo whose name pairs it with the page
/// (<c>features.demo.html</c>); <c>field</c> for a place a <c>demo</c> field names.</param>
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
/// <param name="Archived">Whether the repository is archived (local ADR 0102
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
