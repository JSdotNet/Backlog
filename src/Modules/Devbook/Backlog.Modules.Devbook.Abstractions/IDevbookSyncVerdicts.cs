using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// The last thing a devbook sync sweep said about one chapter, filed against that
/// chapter. Every word is the sweep's, verbatim.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#sync-verdict</remarks>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="ChapterPath">The chapter's file as <see cref="DevbookChapterKey.Canonical"/>
/// spells it.</param>
/// <param name="Anchor">The heading inside that file, lower-cased, or empty for the
/// file itself.</param>
/// <param name="Verdict">The chapter's own verdict: <c>aligned</c>, <c>code-ahead</c>,
/// <c>spec-ahead</c>, <c>conflict</c> or <c>unresolved</c>.</param>
/// <param name="Evidence">The sweep's one line for it.</param>
/// <param name="Unit">The id of the sync unit the chapter belongs to — its root chapter,
/// <c>path#anchor</c>, as the sweep wrote it.</param>
/// <param name="UnitKind">The unit's kind.</param>
/// <param name="UnitVerdict">The unit's rolled-up verdict.</param>
/// <param name="Action">What the sweep did about the unit.</param>
/// <param name="Link">The pull request or drift issue that action produced, or
/// null.</param>
/// <param name="RecordedAt">When the run that said it finished.</param>
/// <param name="RunId">The run that said it.</param>
/// <param name="Sync">The unit's effective sync direction as the sweep resolved it —
/// <c>push</c>, <c>pull</c>, <c>sync</c>, <c>report</c> or <c>off</c> — or null when the
/// sweep stated none.</param>
/// <param name="SyncFrom">The file the direction was inherited from, as the sweep
/// wrote it, or null.</param>
public sealed record DevbookSyncVerdict(
    string Repository,
    string ChapterPath,
    string Anchor,
    string? Verdict,
    string? Evidence,
    string Unit,
    string? UnitKind,
    string? UnitVerdict,
    string? Action,
    string? Link,
    DateTimeOffset RecordedAt,
    string? RunId,
    string? Sync = null,
    string? SyncFrom = null)
{
    /// <summary>Whether this chapter is its unit's root — the chapter the unit is
    /// named for, which carries the unit's own badge beside its chapter's.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsUnitRoot =>
        DevbookSyncChapters.Same(Unit, ChapterPath, Anchor);
}

/// <summary>
/// The latest devbook sync verdict of every chapter a sweep has spoken about; a run
/// replaces exactly the chapters it names. A port of this context because the verdict
/// is about a chapter, though the run that carried it is the Sessions context's.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-sweep-replaces-only-the-verdicts-of-the-chapters-it-checked</remarks>
public interface IDevbookSyncVerdicts
{
    /// <summary>Raised after a record changed what is stored.</summary>
    event Action? Changed;

    /// <summary>Every verdict recorded for one file of one repository, any heading in
    /// it. Empty for a repository or a file no sweep has spoken about.</summary>
    /// <param name="repository"><c>owner/name</c>, matched without regard to case.</param>
    /// <param name="chapterPath">The file, in any spelling
    /// <see cref="DevbookChapterKey.Canonical"/> accepts.</param>
    /// <param name="folders">The folders configured for the repository, so a relocated
    /// folder keys like the conventional one.</param>
    IReadOnlyList<DevbookSyncVerdict> For(
        string repository,
        string chapterPath,
        IReadOnlyList<DevbookFolderSetting>? folders = null);

    /// <summary>Every verdict recorded for one repository, every chapter of every unit
    /// a sweep has spoken about. Empty for a repository no sweep has.</summary>
    /// <param name="repository"><c>owner/name</c>, matched without regard to case.</param>
    IReadOnlyList<DevbookSyncVerdict> ForRepository(string repository);

    /// <summary>Records one run's verdicts, replacing whatever was recorded for the
    /// chapters they name and leaving every other chapter's.</summary>
    Task RecordAsync(IReadOnlyList<DevbookSyncVerdict> verdicts, CancellationToken cancellationToken = default);
}

/// <summary>
/// The chapter ids a devbook sweep writes — <c>path#anchor</c> — split into the two
/// halves a verdict is filed under.
/// </summary>
public static class DevbookSyncChapters
{
    /// <summary>The file, canonical, and the anchor, lower-cased, of one chapter id.</summary>
    public static (string Path, string Anchor) Split(string? chapter, IReadOnlyList<DevbookFolderSetting>? folders = null)
    {
        if (string.IsNullOrWhiteSpace(chapter)) return (string.Empty, string.Empty);

        var hash = chapter.IndexOf('#', StringComparison.Ordinal);
        var anchor = hash < 0 ? string.Empty : chapter[(hash + 1)..].Trim().ToLowerInvariant();

        return (DevbookChapterKey.Canonical(chapter, folders), anchor);
    }

    /// <summary>Whether a chapter id names the file and heading given.</summary>
    public static bool Same(string? chapter, string path, string anchor)
    {
        var (otherPath, otherAnchor) = Split(chapter);

        return string.Equals(otherPath, DevbookChapterKey.Canonical(path), StringComparison.OrdinalIgnoreCase)
            && string.Equals(otherAnchor, anchor, StringComparison.OrdinalIgnoreCase);
    }
}
