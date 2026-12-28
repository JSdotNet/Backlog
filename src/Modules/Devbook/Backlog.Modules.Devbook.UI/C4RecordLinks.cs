using Backlog.SharedKernel.C4;
using Backlog.UI.Components.Diagrams.C4;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>Which of the two fields a link was written in.</summary>
public enum C4LinkKind
{
    /// <summary><c>c4</c>: the record is about the element.</summary>
    About,

    /// <summary><c>c4-touches</c>: the record's consequences name the element, but its
    /// decision is not about it.</summary>
    Touches
}

/// <summary>What sort of chapter a linked record is, as the folder it sits in says.</summary>
public enum C4RecordKind
{
    /// <summary>An arc42 chapter that is none of the others.</summary>
    Chapter,

    /// <summary>A decision record, <c>arc42/adr/</c>.</summary>
    Decision,

    /// <summary>A debt record, <c>arc42/tdr/</c>.</summary>
    Debt,

    /// <summary>A building block's own file, <c>arc42/building-blocks/&lt;slug&gt;.md</c>.</summary>
    BuildingBlock,

    /// <summary>A chapter of the domain folder.</summary>
    Domain
}

/// <summary>One chapter file that names the model, with what the overlays and the
/// inspector show about it.</summary>
/// <param name="Path">The file in the conventional <c>.arc42/…</c> spelling the surface
/// links by; the on-disk path is <see cref="StoredAs"/>.</param>
/// <param name="Title">The file's title heading.</param>
/// <param name="Kind">What sort of record it is, read from where it sits.</param>
/// <param name="Severity">A debt record's severity; null for every other kind.</param>
/// <param name="Lifecycle">A debt record's rung on the debt ladder; null for every other kind.</param>
/// <param name="History">A decision record's history rows, newest first, as
/// <see cref="DevbookDocument.History"/> has them; empty for every other kind.</param>
public sealed record C4LinkedRecord(
    string Path,
    string Title,
    C4RecordKind Kind,
    DevbookDebtSeverity? Severity,
    DevbookDebtLifecycle? Lifecycle,
    IReadOnlyList<DevbookHistoryRow> History)
{
    /// <summary>A decision record's <c>status</c> as written — <c>proposed</c>,
    /// <c>accepted</c> — which the inspector reads its "proposed" chip from. Null for
    /// every other kind: a debt record's status is its <see cref="Lifecycle"/>.</summary>
    public string? Status { get; init; }

    /// <summary>The file's path on disk where <see cref="Path"/> spells it another
    /// way — <c>defaults/arc42/adr/0001-x.md</c> beside <c>.arc42/adr/0001-x.md</c> —
    /// and null where the two are one. A record's stored state is keyed by it.</summary>
    public string? StoredAs { get; init; }

    /// <summary>A decision whose state, stored or stated by its file, is <c>proposed</c>.</summary>
    public bool Proposed =>
        Kind == C4RecordKind.Decision && string.Equals(Status?.Trim(), "proposed", StringComparison.OrdinalIgnoreCase);

    /// <summary>A decision in force: see <see cref="IsAcceptedStatus"/>.</summary>
    public bool Accepted => Kind == C4RecordKind.Decision && IsAcceptedStatus(Status);

    /// <summary>
    /// Whether a decision's state means it is in force. A decision's state is the
    /// host's (local ADR 0089 §9) — <c>proposed</c>, <c>decided</c>, <c>declined</c> —
    /// and a merged record with none stored stands, so no state counts as accepted, as
    /// <c>decided</c> and a file's own <c>accepted</c> do. Anything else — proposed,
    /// declined, superseded — does not.
    /// </summary>
    public static bool IsAcceptedStatus(string? status) =>
        status?.Trim().ToLowerInvariant() is null or "" or "accepted" or "decided";
}

/// <summary>
/// One edge from a record to an element of the workspace.
/// </summary>
/// <param name="ElementId">The element's identifier as the workspace spells it, not as
/// the field did: the identifier is matched case-insensitively, as the workspace's
/// own lookup is, and stored the one way every later lookup agrees on.</param>
/// <param name="Section">The heading of the block the field sat under, when that is a
/// section rather than the file's title — a domain chapter links per feature or
/// aggregate. Null for the file's own block.</param>
public sealed record C4ElementLink(string ElementId, C4LinkKind Kind, C4LinkedRecord Record, string? Section = null);

/// <summary>
/// The chapters' <c>c4</c>, <c>c4-touches</c> and <c>code</c> fields, resolved against
/// the workspace (local ADR 0090 §2). Read from the chapter text, not the devbook
/// database, which keeps neither <c>severity</c> nor <c>code</c> and is absent on a
/// branch snapshot. Handed text, never a folder: <see cref="C4DevbookStore"/> reads.
/// </summary>
internal static class C4RecordLinks
{
    /// <summary>One knowledge folder to read, and the root its paths are spelled
    /// against.</summary>
    public sealed record Folder(string FullPath, string? RootPath, bool IsDomain);

    /// <summary>One chapter file as the store read it: its repository-relative path,
    /// its text, and whether it is a domain chapter — or, for a file that would not
    /// read, why not.</summary>
    public sealed record Chapter(string Path, string? Text, bool IsDomain, string? ReadError = null)
    {
        /// <summary>The path the file has on disk, where the store spelled
        /// <see cref="Path"/> another way; null where the two are one.</summary>
        public string? OnDisk { get; init; }

        /// <summary>The path a reader finds the file by, which a problem names.</summary>
        public string FilePath => OnDisk ?? Path;
    }

    public sealed record Reading(
        IReadOnlyList<C4ElementLink> Links,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Code,
        IReadOnlyList<C4WorkspaceProblem> Problems);

    /// <summary>
    /// Every link the folders' chapters write, resolved against
    /// <paramref name="workspace"/>. An identifier the workspace does not define is a
    /// problem filed under <paramref name="workspaceFile"/> — the devbook check reports
    /// it as an error, and a panel that dropped it silently would show an element with
    /// fewer records than its chapters claim.
    /// </summary>
    public static Reading Read(C4Workspace workspace, string workspaceFile, IEnumerable<Chapter> chapters)
    {
        var links = new List<C4ElementLink>();
        var code = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<C4WorkspaceProblem>();

        // A record sorts before its history file, so the histories are found before any
        // record is read.
        var files = chapters.ToList();
        var histories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chapter in files)
        {
            if (chapter.Text is { } rows && DevbookDecisionHistory.IsHistoryPath(chapter.Path)) histories[chapter.Path] = rows;
        }

        foreach (var chapter in files)
        {
            if (histories.ContainsKey(chapter.Path)) continue;

            var path = chapter.FilePath;
            if (chapter.Text is not { } text)
            {
                problems.Add(new C4WorkspaceProblem(workspaceFile, new C4Problem(0, path, chapter.ReadError ?? "The chapter could not be read.")));
                continue;
            }

            var headings = DevbookMarkdownParser.ReadHeadings(text);

            // Most chapters name no element; only those are worth a full parse.
            if (!headings.Any(heading => heading.Metadata.C4.Count > 0 || heading.Metadata.C4Touches.Count > 0)) continue;

            var record = Record(chapter.Path, text, headings, chapter.IsDomain, histories) with { StoredAs = chapter.OnDisk };
            var title = headings.FirstOrDefault(heading => heading.Level == 1);

            foreach (var heading in headings)
            {
                var section = ReferenceEquals(heading, title) ? null : heading.Text;
                Resolve(heading.Metadata.C4, C4LinkKind.About, "c4", section);
                Resolve(heading.Metadata.C4Touches, C4LinkKind.Touches, "c4-touches", section);
            }

            // A building block's file names its element in `c4` and its folders in
            // `code`, both in its top-level block; the folders are that element's.
            if (record.Kind == C4RecordKind.BuildingBlock && title is { Metadata: var meta } && meta.Code.Count > 0)
            {
                foreach (var element in meta.C4.Select(workspace.Element).OfType<C4Element>())
                {
                    if (!code.TryGetValue(element.Id, out var owned)) code[element.Id] = owned = [];
                    owned.AddRange(meta.Code.Where(entry => !owned.Contains(entry, StringComparer.Ordinal)));
                }
            }

            void Resolve(IReadOnlyList<string> identifiers, C4LinkKind kind, string field, string? section)
            {
                foreach (var identifier in identifiers)
                {
                    if (workspace.Element(identifier) is { } element)
                    {
                        links.Add(new C4ElementLink(element.Id, kind, record, section));
                    }
                    else
                    {
                        var at = section is null ? path : $"{path} ({section})";
                        problems.Add(new C4WorkspaceProblem(
                            workspaceFile,
                            new C4Problem(0, path, $"{at} names `{identifier}` in `{field}`, but {workspaceFile} defines no such element.")));
                    }
                }
            }
        }

        return new Reading(
            links,
            code.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value, StringComparer.OrdinalIgnoreCase),
            problems);
    }

    private static C4LinkedRecord Record(string path, string text, IReadOnlyList<DevbookHeadingSummary> headings, bool isDomain, IReadOnlyDictionary<string, string> histories)
    {
        var kind = isDomain ? C4RecordKind.Domain
            : Arc42DevbookCatalog.IsDebtRecord(path) ? C4RecordKind.Debt
            : Arc42DevbookCatalog.IsArchitectureDecision(path) ? C4RecordKind.Decision
            : Arc42DevbookCatalog.IsBuildingBlock(path) ? C4RecordKind.BuildingBlock
            : C4RecordKind.Chapter;

        var title = headings.FirstOrDefault(heading => heading.Level == 1);
        var meta = title?.Metadata ?? DevbookMeta.Empty;

        // Only a decision record's history is read, and its own takes the full parse: the
        // table is body, not a field.
        var history = kind != C4RecordKind.Decision ? []
            : DevbookDecisionHistory.HistoryPathOf(path) is { } historyPath && histories.TryGetValue(historyPath, out var rows) ? DevbookHistoryRows.OfFile(rows)
            : DevbookMarkdownParser.Parse(path, text).History;

        return new C4LinkedRecord(
            path,
            title?.Text ?? Path.GetFileNameWithoutExtension(path),
            kind,
            kind == C4RecordKind.Debt ? meta.DebtSeverity : null,
            kind == C4RecordKind.Debt ? meta.DebtLifecycle : null,
            history)
        {
            Status = kind == C4RecordKind.Decision ? meta.Status : null
        };
    }
}
