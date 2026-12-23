using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Metadata;

namespace Backlog.Modules.Devbook.Adapters.Mcp;

/// <summary>
/// The demos a chapter's page has, as a session is told about them: by path and
/// address, never by content, since a demo is a whole HTML document a caller pays
/// per token for. Paired by name and by a <c>demo</c> field, per
/// <see cref="DevbookReadingConvention.DemoPage"/>; field block indexes are
/// <see cref="ChapterReading"/>'s.
/// </summary>
internal static class ChapterDemos
{
    internal const string ByName = "name";
    internal const string ByField = "field";

    /// <summary>
    /// The demos beside a page that pair with it by name, spelled the way the
    /// chapter path is — <c>.devbook/domain/{context}/features.demo.html</c> for
    /// <c>.devbook/domain/{context}/features.md</c>.
    /// </summary>
    /// <param name="chapterPath">The chapter as the caller named it, normalized.</param>
    /// <param name="chapterFile">The chapter's full path on disk.</param>
    /// <param name="files">What lists the folder: the disk for a clone, the branch's
    /// listing for a snapshot, which holds files not fetched.</param>
    internal static IReadOnlyList<string> BesidePage(string chapterPath, string chapterFile, IDevbookFileTree files)
    {
        var directory = Path.GetDirectoryName(chapterFile);
        if (directory is null) return [];

        string[] names;
        try
        {
            names = [.. files.EnumerateFiles(directory, "*").Select(Path.GetFileName).OfType<string>()];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be listed has no demos to report; the chapter
            // itself was readable, and that is the answer the caller asked for.
            return [];
        }

        var slash = chapterPath.LastIndexOf('/');
        var prefix = slash < 0 ? string.Empty : chapterPath[..(slash + 1)];

        return [.. DevbookReadingConvention.DemosOf(Path.GetFileName(chapterFile), names).Select(name => prefix + name)];
    }

    /// <summary>
    /// The demos a page has: <paramref name="besidePage"/> first, then each place
    /// a <c>demo</c> field names, in document and field order.
    /// </summary>
    /// <param name="blocks">The full parse, indexed as the payload's blocks are.</param>
    /// <param name="besidePage">From <see cref="BesidePage"/>.</param>
    /// <param name="exists">Whether a repository-relative demo path is there, or
    /// null when that cannot be told — a branch snapshot without its listing.</param>
    internal static IReadOnlyList<ChapterDemoPayload> Of(
        IReadOnlyList<MdBlock> blocks,
        IReadOnlyList<string> besidePage,
        Func<string, bool?> exists)
    {
        var demos = besidePage.Select(path => new ChapterDemoPayload(path, null, ByName, null, true)).ToList();

        for (var index = 0; index < blocks.Count; index++)
        {
            if (blocks[index] is not MdCode code || !MetadataReader.IsMetaBlock(code.Language)) continue;

            foreach (var reference in DevbookReadingConvention.DemoField(FieldValue(code.Text, "demo")))
            {
                demos.Add(new ChapterDemoPayload(reference.Path, reference.Address, ByField, index, exists(reference.Path)));
            }
        }

        return demos;
    }

    /// <summary>One field's raw value in a <c>meta</c> block body, or null. A
    /// later line wins, as it does in the metadata parse.</summary>
    private static string? FieldValue(string body, string field)
    {
        string? value = null;

        foreach (var line in body.Split('\n'))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0) continue;
            if (line[..colon].Trim() == field) value = line[(colon + 1)..].Trim();
        }

        return value;
    }
}
