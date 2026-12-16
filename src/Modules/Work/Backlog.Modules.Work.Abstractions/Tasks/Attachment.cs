namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// What is attached to a task: one place on disk, a folder or an archive, as a path that is
/// never validated.
/// </summary>
/// <remarks>
/// Term: .devbook/domain/work/domain.task.md#attachment. In Abstractions, as
/// <see cref="Recurrence"/> is, because the parser, the DTO and the aggregate all name it.
/// </remarks>
public sealed record Attachment(string Path)
{
    /// <summary>The extensions that make a path an archive rather than a folder.
    /// Deliberately short: these are the two a person means by "zip it up", and a
    /// longer list would be this type claiming to know about formats when all it
    /// does is choose a word for a row.</summary>
    private static readonly string[] ArchiveExtensions = [".zip", ".tar.gz"];

    /// <summary>
    /// Whether the path names an archive, read off the path and nothing else.
    /// <para>
    /// By spelling rather than by asking the disk, because this record is
    /// comparable and serializable and a value that changed when a file was
    /// renamed underneath it would be neither. A folder called
    /// <c>backup.zip</c> is an archive to this type and that is the right answer
    /// for the only thing the answer is used for: which word the row shows.
    /// </para>
    /// </summary>
    public bool IsArchive =>
        ArchiveExtensions.Any(extension => Path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The last segment of the path — what a reader would call the thing.
    /// <para>
    /// Both separators, because a path written on Windows is read on the phone and
    /// committed to a repository that has seen both. Splitting on one of them
    /// would leave the other's whole path as the "name".
    /// </para>
    /// </summary>
    public string Name
    {
        get
        {
            var trimmed = Path.TrimEnd('/', '\\');
            var cut = trimmed.LastIndexOfAny(['/', '\\']);

            // No separator at all is a bare name, which is already the answer.
            return cut < 0 ? trimmed : trimmed[(cut + 1)..];
        }
    }

    /// <summary>
    /// The path, if there is one worth keeping, and null otherwise.
    /// <para>
    /// Absent means absent everywhere in this grammar: an unset field carries no
    /// token rather than an empty one, so a blank path is not an attachment to
    /// nowhere — it is no attachment. One place decides that, here, so the parser,
    /// the aggregate and the pane cannot disagree about what an empty string was
    /// supposed to mean.
    /// </para>
    /// </summary>
    public static Attachment? From(string? path)
    {
        var trimmed = path?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : new Attachment(trimmed);
    }
}
