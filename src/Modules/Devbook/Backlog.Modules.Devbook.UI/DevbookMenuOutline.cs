using Backlog.Modules.Devbook.Adapters.Sqlite;
using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// What the Devbook menu needs about a folder before it draws a row: the convention's
/// reading order for its directories (<see cref="DevbookReadingConvention"/>,
/// local ADR 0089 §2) and the chapters' titles from the devbook database, read once per area.
/// Neither opens a Markdown file. A directory the convention does not order keeps the
/// rail's sort and labels; with no database no row is titled.
/// </summary>
internal sealed class DevbookMenuOutline
{
    private readonly string? _folderKind;
    private readonly DevbookIndexDocument? _index;
    private readonly IReadOnlyDictionary<string, OutlineTitle> _titles;

    private DevbookMenuOutline(
        string? folderKind,
        DevbookIndexDocument? index,
        IReadOnlyDictionary<string, OutlineTitle> titles)
    {
        _folderKind = folderKind;
        _index = index;
        _titles = titles;
    }

    /// <summary>A folder with neither answer: every directory sorts itself and
    /// every row keeps its filename label. What the instruction area gets, since
    /// it is assembled out of agent folders rather than being a devbook folder
    /// with an order of its own.</summary>
    public static DevbookMenuOutline None { get; } = new(
        null,
        null,
        new Dictionary<string, OutlineTitle>(StringComparer.OrdinalIgnoreCase));

    /// <param name="folderPath">The folder on disk, where its database is looked up.</param>
    /// <param name="folderKind">The folder's kind, <c>domain</c> or <c>tech</c> —
    /// the area key — which picks its convention.</param>
    public static DevbookMenuOutline Read(string folderPath, string folderKind)
    {
        var index = DevbookIndexDocument.TryRead(folderPath);

        return new DevbookMenuOutline(folderKind, index, index is null ? None._titles : Titles(index));
    }

    /// <summary>
    /// <paramref name="names"/> — one directory's entries — in the convention's
    /// reading order, or empty when the convention says nothing about that
    /// directory and the rail's own sort stands.
    /// </summary>
    public IReadOnlyList<string> Order(string relativeDirectory, IEnumerable<string> names) =>
        Convention(relativeDirectory) is null
            ? []
            : DevbookReadingConvention.Order(_folderKind, Depth(relativeDirectory), names);

    /// <summary>
    /// The root document of a directory the convention does not order (<c>arc42/adr</c>,
    /// <c>arc42/tdr</c>), which the rail pins first; <see langword="null"/> where the
    /// convention orders it, for the instruction area, and where there is none. The database
    /// outline's <c>is_root</c> child answers first, else a <c>README.md</c> by name for a
    /// directory the outline does not know.
    /// </summary>
    public string? RootDocument(string relativeDirectory, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (_folderKind is null || Convention(relativeDirectory) is not null) return null;

        if (OutlineChildren(relativeDirectory) is { } children)
        {
            return children.FirstOrDefault(child => child.IsFile && child.Root)?.Name;
        }

        return names.FirstOrDefault(name => string.Equals(name, "README.md", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The outline's entries directly inside a directory, or
    /// <see langword="null"/> when there is no outline or it does not know the
    /// directory.</summary>
    private IEnumerable<DevbookIndexEntry>? OutlineChildren(string relativeDirectory)
    {
        if (_index is null) return null;
        if (string.IsNullOrEmpty(relativeDirectory)) return _index.Entries;

        return _titles.TryGetValue(relativeDirectory, out var directory) && directory.Entry.IsDirectory
            ? directory.Entry.Children ?? []
            : null;
    }

    private DevbookDirectoryConvention? Convention(string relativeDirectory) =>
        DevbookReadingConvention.For(_folderKind, Depth(relativeDirectory));

    private static int Depth(string relativeDirectory) =>
        string.IsNullOrEmpty(relativeDirectory) ? 0 : relativeDirectory.Split('/').Length;

    /// <summary>
    /// The generated title of one entry, when adopting it would say more than the filename.
    /// Never for a file, a directory the convention does not order, a directory titled
    /// after its parent's row, or a document in a bounded context, which all carry its H1.
    /// </summary>
    public bool TryTitle(string relativeDirectory, string name, out string title)
    {
        title = string.Empty;
        if (_index is null) return false;

        // Titles ride on the same rung as the order, because ADR 0089 §8's ladder is
        // about the folder and not about one artifact of it: a directory the
        // convention has no entry for reads as it did before there was a
        // convention or a database, byte for byte. `arc42` is why it matters.
        // Its chapters are numbered and it names no root, so its rail stays on
        // the alphabetical fallback that puts the record folders at 09.5 and
        // 11.5 — and those two rows are labelled ADR and TDR, which the outline
        // would replace with "Architecture Decision Records" and "Technical Debt
        // Records". Truer titles, and not this rail's rows.
        if (Convention(relativeDirectory) is not { } convention) return false;

        // Asked of the convention as well as of the generated `is_root` flag
        // below, so a database built before the root was there cannot title it.
        if (string.Equals(name, convention.Root, StringComparison.OrdinalIgnoreCase)) return false;

        var key = relativeDirectory.Length == 0 ? name : relativeDirectory + "/" + name;
        if (!_titles.TryGetValue(key, out var candidate)) return false;

        var entry = candidate.Entry;

        // A row takes its label from the outline only when the row is a
        // directory. That is where the labels the issue is about live — a
        // bounded context is "Dev PC Management" and a filename cannot say
        // it — and a chapter's H1 is a sentence
        // rather than a label: were a directory of records ever ordered, adopting
        // its files' titles would draw "ADR 0008: Devbook reads from a cached
        // branch snapshot when there is no clone; only a clone is editable"
        // into a rail 240px wide, where "0008 Devbook Reads From A Branch
        // Snapshot When There Is No Clone" at least starts with its number.
        if (!entry.IsDirectory) return false;

        if (entry.Root) return false;
        if (string.IsNullOrWhiteSpace(entry.Title)) return false;
        if (string.Equals(entry.Title.Trim(), candidate.ParentTitle?.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        if (LooksStale(entry)) return false;

        title = entry.Title.Trim();
        return true;
    }

    /// <summary>
    /// A file's own heading, as the outline recorded it — the label a split file's
    /// row takes in the Domain view (local ADR 0090 §4). Unlike
    /// <see cref="TryTitle"/> it answers for a file, because a split file is
    /// titled after the unit it holds rather than after its context; it shares
    /// the drift rung, so a chapter touched since the build keeps its name.
    /// </summary>
    public bool TryHeading(string relativeDirectory, string name, out string heading)
    {
        heading = string.Empty;
        if (_index is null) return false;

        var key = relativeDirectory.Length == 0 ? name : relativeDirectory + "/" + name;
        if (!_titles.TryGetValue(key, out var candidate)) return false;

        var entry = candidate.Entry;
        if (entry.IsDirectory || string.IsNullOrWhiteSpace(entry.Title) || LooksStale(entry)) return false;

        heading = entry.Title.Trim();
        return true;
    }

    /// <summary>
    /// A base file's heading when it names the file's kind rather than its
    /// context — the label a kind's row takes in the Domain view (local ADR
    /// 0090 §4): Fincent's <c>actors.md</c> is "Actoren". False where the heading is
    /// the folder's own title, as every chapter of a Backlog context is headed,
    /// and wherever <see cref="TryHeading"/> is.
    /// </summary>
    public bool TryKindHeading(string relativeDirectory, string name, out string heading)
    {
        if (!TryHeading(relativeDirectory, name, out heading)) return false;

        var key = relativeDirectory.Length == 0 ? name : relativeDirectory + "/" + name;
        if (!string.Equals(heading, _titles[key].ParentTitle?.Trim(), StringComparison.OrdinalIgnoreCase)) return true;

        heading = string.Empty;
        return false;
    }

    /// <summary>Whether the outline's answer for an entry is last build's. A
    /// directory is asked about through its root document, which is where its
    /// title came from.
    /// <para>Asked of the reader's hash-free check, never of
    /// <c>IsStale</c>: the panels are allowed to spend a file read to serve
    /// current content, and the rail is not. A file whose modification time has
    /// moved is treated as drifted here rather than hashed to find out, which
    /// costs this row its generated title and keeps the rail one folder walk.</para></summary>
    private bool LooksStale(DevbookIndexEntry entry)
    {
        if (_index is null) return true;

        var file = entry.IsDirectory ? entry.RootDocument : entry;
        return file is null || !_index.Exists(file) || _index.LooksStale(file);
    }

    /// <summary>
    /// The outline flattened to one row per folder-relative path, each carrying
    /// the title of the directory it sits in — which is the comparison that tells
    /// a chapter titled after its context from one titled after itself.
    /// </summary>
    private static Dictionary<string, OutlineTitle> Titles(DevbookIndexDocument index)
    {
        var titles = new Dictionary<string, OutlineTitle>(StringComparer.OrdinalIgnoreCase);
        Collect(index.Entries, parentTitle: null, titles);
        return titles;
    }

    private static void Collect(
        IEnumerable<DevbookIndexEntry> entries,
        string? parentTitle,
        Dictionary<string, OutlineTitle> titles)
    {
        foreach (var entry in entries)
        {
            var key = DevbookIndexDocument.RelativeToFolder(entry.Path).Replace(Path.DirectorySeparatorChar, '/');
            titles[key] = new OutlineTitle(entry, parentTitle);

            if (entry.Children is { Count: > 0 })
            {
                Collect(entry.Children, entry.Title, titles);
            }
        }
    }

    private sealed record OutlineTitle(DevbookIndexEntry Entry, string? ParentTitle);
}
