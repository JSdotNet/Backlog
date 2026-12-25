using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Devbook.Chapters;

/// <summary>
/// How a write into a knowledge file finds what it writes: the file an item path
/// names inside a folder, the heading it is addressed to, that heading's
/// <c>meta</c> fence, and the fields in it — one set of helpers, so every writer
/// (<see cref="DevbookMarkdownRatingWriter"/>, <see cref="DevbookSyncReading"/>,
/// <see cref="DevbookChapterStatusText"/>) finds and slugs a heading the same way.
/// <para>None writes a chapter's workflow state or <c>sync</c> direction (local ADR 0089 §11).</para>
/// </summary>
internal static class DevbookHeadingDocument
{
    internal static readonly Regex Heading = new("^(#{1,6})[ \\t]+(.+?)\\s*$", RegexOptions.Compiled);

    /// <summary>
    /// The decision-record fields that cannot stand beside
    /// <paramref name="status"/>: none under <c>accepted</c>, the three <c>accepted-*</c>
    /// under <c>approved</c>, and all six under anything else, absent included.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/domain.invariants.md#invariant-leaving-a-decision-step-withdraws-the-decisions-above-it</remarks>
    internal static IReadOnlyList<string> RecordFieldsThatNoLongerStand(string? status)
    {
        var value = status?.Trim();
        if (string.Equals(value, DevbookSchema.DecisionRungs[1], StringComparison.OrdinalIgnoreCase)) return [];
        if (string.Equals(value, DevbookSchema.DecisionRungs[0], StringComparison.OrdinalIgnoreCase)) return DevbookSchema.AcceptanceRecordFields;

        return DevbookSchema.DecisionRecordFields;
    }

    /// <summary>Delete the named fields from the fence opened at
    /// <paramref name="fenceIndex"/>, and only from it: the scan stops at the
    /// closing fence, so a field of the same name under another heading is never
    /// touched. Returns how many lines went.</summary>
    internal static int RemoveFields(List<string> lines, int fenceIndex, IReadOnlyList<string> fields)
    {
        if (fenceIndex < 0 || fields.Count == 0) return 0;

        var removed = 0;
        var i = fenceIndex + 1;
        while (i < lines.Count && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            if (IsField(lines[i], fields))
            {
                lines.RemoveAt(i);
                removed++;
                continue;
            }

            i++;
        }

        return removed;
    }

    // Only an unindented key is the fence's own field; an indented one is a value
    // nested under another field, and is never removed with it.
    private static bool IsField(string line, IReadOnlyList<string> fields)
    {
        if (line.Length == 0 || char.IsWhiteSpace(line[0])) return false;

        var colon = line.IndexOf(':');
        if (colon <= 0) return false;

        return fields.Contains(line[..colon].Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Resolve the item path to a file inside the folder, read it, and
    /// find the addressed heading — a chapter's, by <c>&lt;path&gt;#&lt;slug&gt;</c>,
    /// or the file's own, by the bare path.</summary>
    internal static HeadingDocument Open(string folderRoot, string itemPath, string folderPrefix)
    {
        var (relativePath, anchor) = SplitItemPath(itemPath);

        // A reader spells its paths relative to the repository, so a folder in the
        // devbook layout names its chapters .devbook/arc42/... where one at the
        // legacy root names them .arc42/... — the same folder either way.
        var prefix = DevbookLayoutPrefixes(folderPrefix).Append(folderPrefix)
            .FirstOrDefault(candidate => relativePath.StartsWith(candidate, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Devbook item path must be inside {folderPrefix.TrimEnd('/')}: {itemPath}");

        var filePath = Path.GetFullPath(Path.Combine(folderRoot, relativePath[prefix.Length..].Replace('/', Path.DirectorySeparatorChar)));
        var normalizedRoot = Path.GetFullPath(folderRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!filePath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Devbook item path escapes the devbook root: {itemPath}");
        }

        if (!File.Exists(filePath)) throw new FileNotFoundException($"Devbook item file was not found: {relativePath}", filePath);

        var text = File.ReadAllText(filePath);

        // The file's own newline, kept and written back. Removing a line changes
        // the line count, which is exactly where rejoining with the wrong newline
        // would turn a one-field edit into a whole-file diff.
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();

        var headingIndex = FindHeading(lines, anchor);
        if (headingIndex < 0) throw new InvalidOperationException($"Devbook item heading was not found: {itemPath}");

        return new HeadingDocument(filePath, newline, lines, headingIndex);
    }

    /// <summary>The same folder's prefixes in the devbook layout, one per name it may have:
    /// <c>.domain/</c> becomes <c>.devbook/domain/</c>.</summary>
    private static IEnumerable<string> DevbookLayoutPrefixes(string folderPrefix) =>
        DevbookPaths.FolderSpellings(folderPrefix.Trim('.', '/')).Select(name => $"{DevbookFolderSetting.DevbookRoot}/{name}/");

    /// <summary>One knowledge file, opened at the heading a write is addressed
    /// to.</summary>
    internal sealed record HeadingDocument(string FilePath, string Newline, List<string> Lines, int HeadingIndex)
    {
        public void Save() => File.WriteAllText(FilePath, string.Join(Newline, Lines));
    }

    private static (string RelativePath, string? Anchor) SplitItemPath(string itemPath)
    {
        var parts = itemPath.Split('#', 2, StringSplitOptions.TrimEntries);
        return (parts[0], parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1] : null);
    }

    private static int FindHeading(IReadOnlyList<string> lines, string? anchor)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var match = Heading.Match(lines[i]);
            if (!match.Success) continue;
            if (anchor is null && match.Groups[1].Value.Length == 1) return i;
            if (anchor is not null && string.Equals(Slug(match.Groups[2].Value.Trim()), anchor, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return -1;
    }

    /// <summary>The index of the heading's <c>meta</c> fence opener, or -1 when the
    /// heading carries no fence. Blank lines between the heading and the fence are
    /// skipped, because that is how the convention writes them. A literal compare
    /// rather than <see cref="Backlog.SharedKernel.Metadata.MetadataFence.IsGeneratorOpener"/>,
    /// which is case-sensitive where this takes <c>```META</c> too.</summary>
    internal static int FindFence(IReadOnlyList<string> lines, int headingIndex)
    {
        var index = headingIndex + 1;
        while (index < lines.Count && string.IsNullOrWhiteSpace(lines[index])) index++;

        return index < lines.Count && string.Equals(lines[index].Trim(), "```meta", StringComparison.OrdinalIgnoreCase)
            ? index
            : -1;
    }

    /// <summary>The anchor every writer and panel finds a heading by: letters and
    /// digits kept, every run of anything else one hyphen. Not
    /// <see cref="Backlog.SharedKernel.Markdown.HeadingAnchor.Of"/>, which keeps runs
    /// and drops punctuation: a chapter link written in this form would stop
    /// finding its heading.</summary>
    internal static string Slug(string heading)
    {
        var chars = heading
            .ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray();

        return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }
}
