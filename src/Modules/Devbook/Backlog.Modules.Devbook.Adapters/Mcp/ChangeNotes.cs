using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using JSdotNet.Domain.Results;

namespace Backlog.Modules.Devbook.Adapters.Mcp;

/// <summary>
/// A note a person left on one changed line of a session's diff, kept as one of Backlog's private
/// notes (<see cref="IDevbookAnnotationStore"/>) so the session reads it with
/// <c>list_annotations</c> rather than from a clipboard.
/// <para>
/// The herdr Changes mod posts it through the listener's <c>/change-notes</c> route under its
/// Herdr mods grant (local ADR 0058 §4). A note is keyed as every other remark is — repository
/// alias, repository-relative path, block index — with the changed file's path where a chapter's
/// would be and the line number as the block. So <c>list_annotations</c> with that path answers
/// it, <c>resolve_annotation</c> marks it handled, and it replicates to the person's other devices
/// as any remark does. It is left on the branch the repository's remarks are kept under
/// (<see cref="IDevbookFolderSource.RemarkBranch"/>), the one <c>list_annotations</c> reads.
/// </para>
/// <para>
/// The line it is about is quoted above the person's words, so the session reads the code the note
/// was left on even after the file moved on; a removed line says so, since its number is the old
/// file's.
/// </para>
/// </summary>
public static class ChangeNotes
{
    /// <summary>The longest note taken: a review remark, not a pasted file.</summary>
    public const int MaxBodyLength = 8000;

    /// <summary>The longest quoted line kept; a longer one is cut.</summary>
    public const int MaxExcerptLength = 400;

    /// <summary>The code a refusal for an archived repository carries.</summary>
    public const string ArchivedCode = "repository.archived";

    /// <summary>Saves <paramref name="request"/> as a note and answers it as
    /// <c>list_annotations</c> would, or the error naming what was wrong with it.</summary>
    public static Result<ChangeNotePayload> Post(
        IDevbookAnnotationStore annotations,
        IDevbookFolderSource folders,
        IRepositoryDirectory repositories,
        ChangeNoteRequest request)
    {
        ArgumentNullException.ThrowIfNull(annotations);
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(request);

        return RepositoryScope.Resolve(repositories, request.Repository) switch
        {
            Ok<TasksRepositoryRef> ok => PostOn(ok.Value, annotations, folders, request),
            Error refused => refused,
            Failure failure => failure,
            _ => Error.Unexpected("repository.unresolved", "The repository could not be resolved."),
        };
    }

    private static Result<ChangeNotePayload> PostOn(
        TasksRepositoryRef repository,
        IDevbookAnnotationStore annotations,
        IDevbookFolderSource folders,
        ChangeNoteRequest request)
    {
        if (repository.IsArchived)
        {
            return Error.Conflict(ArchivedCode, $"{repository.Id} is archived, so no note is kept on it.");
        }

        var path = ChapterPaths.Normalize(request.Path);

        if (!IsRepositoryRelative(path))
        {
            return Error.Validation(
                "note.path",
                "A changed file's path is repository-relative, with forward slashes and no '..' — e.g. src/App/Program.cs.");
        }

        if (request.Line < 1)
        {
            return Error.Validation("note.line", "A line number starts at 1.");
        }

        var said = (request.Body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

        if (said.Length == 0) return Error.Validation("note.body_required", "A note has a body.");
        if (said.Length > MaxBodyLength) return Error.Validation("note.body_too_long", $"A note is at most {MaxBodyLength} characters.");

        var removed = string.Equals(request.Side, "old", StringComparison.OrdinalIgnoreCase);

        if (request.Side is { Length: > 0 } side && !removed && !string.Equals(side, "new", StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("note.side", $"A side is new or old, not '{side}'.");
        }

        var body = Compose(said, request.Excerpt, removed);
        var branch = folders.RemarkBranch(repository.Alias);

        var added = annotations.Add(
            repository.Alias,
            path,
            request.Line,
            DevbookLocalAuthor.Name,
            blockHash: null,
            DevbookAnnotationKind.Comment,
            branch);

        annotations.Edit(added.Id, body);

        var note = annotations.Find(added.Id) ?? added with { Body = body };

        return new ChangeNotePayload(repository.Id, repository.Alias, path, request.Line, removed ? "old" : "new", Projections.Note(note));
    }

    /// <summary>The note as the session reads it: the line quoted, then the person's words.</summary>
    internal static string Compose(string said, string? excerpt, bool removed)
    {
        var line = (excerpt ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).TrimEnd();

        if (line.Length > MaxExcerptLength) line = line[..MaxExcerptLength] + "…";

        if (line.Trim().Length == 0)
        {
            return removed ? "On a removed line.\n\n" + said : said;
        }

        var quote = "> `" + line.Replace("`", "'", StringComparison.Ordinal) + "`";

        return (removed ? "On a removed line:\n" : string.Empty) + quote + "\n\n" + said;
    }

    /// <summary>Whether <paramref name="path"/>, already normalized, names a file inside a
    /// repository: not empty, no segment that climbs or is blank, no drive or stream colon.</summary>
    internal static bool IsRepositoryRelative(string path) =>
        path.Length > 0
        && path.Split('/').All(segment => segment.Length > 0 && segment != "." && segment != ".." && !segment.Contains(':', StringComparison.Ordinal));
}

/// <summary>What the Changes mod posts: the repository in <c>owner/name</c> form, the changed
/// file's repository-relative path, the line and its side (<c>new</c>, the default, or
/// <c>old</c> for a removed line), the line's text, the note, and the session and entry it was
/// left for — those two are carried back, not stored.</summary>
public sealed record ChangeNoteRequest(
    string? Repository,
    string? Path,
    int Line,
    string? Body,
    string? Side = null,
    string? Excerpt = null,
    string? Session = null,
    Guid? Entry = null);

/// <summary>A saved change note: where <c>list_annotations</c> finds it — the repository, the
/// path to ask with — the line and side, and the note as that tool answers it.</summary>
public sealed record ChangeNotePayload(
    string Repository,
    string RepositoryAlias,
    string ChapterPath,
    int Line,
    string Side,
    ChapterNotePayload Note);
