using System.Globalization;
using System.Text.RegularExpressions;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem.Scenarios;
using Backlog.SharedKernel.Devbook;
using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Metadata;
using Backlog.UI.Components.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>Where a Proof fold's run was read from, as its source line says.</summary>
public enum DevbookProofSource
{
    /// <summary>The trace table and manifest on the evidence ref, <c>evidence/main</c>.</summary>
    Evidence,

    /// <summary>No trace on the evidence ref: the journey run committed beside
    /// <c>scenarios.md</c> is all there is.</summary>
    Committed,

    /// <summary>No trace and no run: the chapter's links and the check's flags alone.</summary>
    None
}

/// <summary>One <c>tests</c> link of a rule chapter: its level and what it names.</summary>
/// <param name="Level">The link's level — <c>unit</c>, <c>seam</c>, <c>e2e</c>, <c>bench</c>; empty when it names none.</param>
/// <param name="Name">What follows the level and runner: the test it selects.</param>
public sealed record DevbookProofLink(string Level, string Name, string Raw);

/// <summary>A journey part a <c>Proved by:</c> line of the chapter names, with the
/// journey's last run as the scenario catalog read it.</summary>
/// <param name="Target">The <c>Proved by:</c> target as written.</param>
/// <param name="Scenario">The journey, or null when the catalog holds none for the target.</param>
/// <param name="ShotLabel">The first screenshot point of the part, or null.</param>
public sealed record DevbookProofJourney(
    string Target,
    DevbookScenario? Scenario,
    string PartAnchor,
    string PartTitle,
    ScenarioState State,
    string? ShotLabel);

/// <summary>
/// What a rule chapter's Proof fold holds: the linked tests with their results, the
/// journey parts its <c>Proved by:</c> lines name, the proof verdict, a quality scenario's
/// measurements against budget, and the flags. Without a trace only the links and the
/// chapter's own flags are shown.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-without-a-trace-the-fold-keeps-the-links-and-hides-the-ladder</remarks>
public sealed partial record DevbookProof(
    string Address,
    string Kind,
    IReadOnlyList<DevbookProofLink> Links,
    DevbookTraceRow? Row,
    DevbookTraceTable? Table,
    IReadOnlyList<DevbookEvidenceItem> Results,
    IReadOnlyList<DevbookEvidenceItem> Proofs,
    IReadOnlyList<DevbookEvidenceItem> Measurements,
    IReadOnlyList<DevbookProofJourney> Journeys,
    IReadOnlyList<DevbookTraceFlag> Flags,
    DevbookProofSource Source)
{
    /// <summary>Whether a trace row speaks for the chapter: only then are ran, passed
    /// and proven shown.</summary>
    public bool Traced => Row is not null;

    public bool IsQuality => string.Equals(Kind, "quality", StringComparison.OrdinalIgnoreCase);

    /// <summary>The proof verdict, as the trace's row gives it: the weakest any proof
    /// item gave, or <c>not run</c>.</summary>
    public string? Verdict => Row?.Proof;

    /// <summary>The chapter's heading, as the fold's trigger names it.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The ref the repository is configured to read its evidence from, or null
    /// when its evidence source is turned off.</summary>
    public string? EvidenceRef { get; init; } = DevbookEvidence.DefaultRef;

    /// <summary>The source line: where the fold's proof was read from.</summary>
    public string SourceLine => Source switch
    {
        DevbookProofSource.Evidence =>
            $"Proof from {Table?.EvidenceRef ?? EvidenceRef ?? DevbookEvidence.DefaultRef} · trace of {Table?.ShortCommit ?? "an unnamed commit"}"
            + (Table?.RanAt is { } at ? $", run {at.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture)}" : string.Empty)
            + $" · testing level {Table?.TestingLevel ?? 1}",
        DevbookProofSource.Committed =>
            $"Proof from the run committed beside scenarios.md{CommittedRanAt} · {NoRow}",
        _ when Table is null && EvidenceRef is null => "The evidence source is turned off · ran, passed and proven stay hidden",
        _ => Table is null
            ? "No trace yet · ran, passed and proven show once a run publishes one"
            : $"{char.ToUpperInvariant(NoRow[0])}{NoRow[1..]} · ran, passed and proven show once a run traces it"
    };

    /// <summary>Why a source line has no trace to name: the configured ref holds none, or
    /// the evidence source is turned off (null).</summary>
    internal static string NoTrace(string? evidenceRef) =>
        evidenceRef is null ? "the evidence source is turned off" : $"{evidenceRef} holds no trace";

    /// <summary>Why no trace row speaks for the chapter: there is no trace
    /// (<see cref="NoTrace"/>), or the trace it holds has no row for this chapter.</summary>
    private string NoRow => Table is null
        ? NoTrace(EvidenceRef)
        : $"the trace of {Table.ShortCommit ?? "an unnamed commit"} on {Table.EvidenceRef ?? EvidenceRef ?? DevbookEvidence.DefaultRef} has no row for this chapter";

    private string CommittedRanAt =>
        Journeys.Select(journey => journey.Scenario?.Run?.RanAt).Where(at => at is not null).Max() is { } ranAt
            ? $" ({DevbookScenarioFormat.Time(ranAt)})"
            : string.Empty;

    /// <summary>The kinds of chapter that carry a Proof fold.</summary>
    private static readonly string[] RuleKinds = ["requirement", "invariant"];

    /// <summary>The levels a quality scenario's links reach (devbook's <c>QUALITY_TEST_LEVELS</c>).</summary>
    private static readonly string[] QualityLevels = ["count", "bench"];

    /// <summary>
    /// The Proof of one chapter of a file, or null when the chapter is no rule: not a
    /// requirement, an invariant or a quality scenario by its own <c>meta</c> block, and
    /// no claim the trace table marks.
    /// </summary>
    /// <param name="documentPath">The file, as the pane keys it — <c>.domain/orders/requirements.md</c>.</param>
    /// <param name="chapter">The chapter, its heading and everything under it.</param>
    /// <param name="trace">The trace table on the evidence ref, or null.</param>
    /// <param name="catalog">The journeys and their runs, or null.</param>
    /// <param name="folders">The repository's devbook folders, or null for the defaults.</param>
    /// <param name="rows">The trace's rows for this file, where the caller already read them.</param>
    /// <param name="evidenceRef">The configured evidence ref, or null when the source is off.</param>
    public static DevbookProof? For(
        string documentPath,
        MarkdownChapter chapter,
        DevbookTraceTable? trace,
        DevbookScenarioCatalog? catalog,
        IReadOnlyList<DevbookFolderSetting>? folders = null,
        IReadOnlyDictionary<string, DevbookTraceRow>? rows = null,
        string? evidenceRef = DevbookEvidence.DefaultRef)
    {
        ArgumentNullException.ThrowIfNull(documentPath);
        ArgumentNullException.ThrowIfNull(chapter);

        var path = DevbookChapterKey.Canonical(documentPath, folders);
        var anchor = HeadingAnchor.Of(chapter.Title);
        if (anchor.Length == 0) return null;

        var (meta, rule) = OwnMeta(chapter.Text);
        var links = meta.Tests.Select(Link).ToList();
        rows ??= trace?.ForDocument(documentPath, folders);
        var row = rows is not null && rows.TryGetValue(anchor, out var found) ? found : null;

        var kind = row?.Kind ?? meta.Type;
        var quality = row?.IsQuality == true
            || (IsQualityDocument(path) && chapter.Level == 2 && links.Any(link => QualityLevels.Contains(link.Level, StringComparer.OrdinalIgnoreCase)));
        if (quality) kind = "quality";
        if (row is null && !quality && !RuleKinds.Contains(kind ?? string.Empty, StringComparer.OrdinalIgnoreCase)) return null;

        var address = $"{path}#{anchor}";
        var items = row is null ? [] : trace?.Manifest?.ForChapter(address, rule, folders) ?? [];
        var journeys = ProvedBy(path, chapter.Text, catalog, folders);

        var flags = row?.Flags ?? CheckFlags(links, journeys);
        var source = row is not null
            ? DevbookProofSource.Evidence
            : journeys.Any(journey => journey.Scenario?.Run is not null) ? DevbookProofSource.Committed : DevbookProofSource.None;

        return new DevbookProof(
            address,
            kind!,
            links,
            row,
            trace,
            [.. items.Where(item => item.Kind is "test" or "journey")],
            [.. items.Where(item => item.Kind == "proof")],
            [.. items.Where(item => item.Kind == "perf")],
            journeys,
            flags,
            source)
        {
            Title = chapter.Title,
            EvidenceRef = evidenceRef
        };
    }

    /// <summary>The flags a rule chapter raises with no trace to read: no test linked,
    /// and each journey a <c>Proved by:</c> names that has no run, or a stale one. The
    /// testing level that would make one block is the trace's, so each is a warning.</summary>
    private static IReadOnlyList<DevbookTraceFlag> CheckFlags(IReadOnlyList<DevbookProofLink> links, IReadOnlyList<DevbookProofJourney> journeys)
    {
        var flags = new List<DevbookTraceFlag>();
        if (links.Count == 0 && journeys.Count == 0) flags.Add(new DevbookTraceFlag("no test linked", "warning"));
        // Only a journey the catalog holds can be said to have no run: one it does not
        // hold yet — not loaded, or no catalog at all — says nothing either way.
        if (journeys.Any(journey => journey.Scenario is { Run: null })) flags.Add(new DevbookTraceFlag("no run", "warning"));
        if (journeys.Any(journey => journey.State == ScenarioState.Stale)) flags.Add(new DevbookTraceFlag("stale run", "warning"));
        return flags;
    }

    private static IReadOnlyList<DevbookProofJourney> ProvedBy(string path, string text, DevbookScenarioCatalog? catalog, IReadOnlyList<DevbookFolderSetting>? folders)
    {
        var journeys = new List<DevbookProofJourney>();
        // A target is written from the file's real place, which the key is one folder
        // shallower than in a .devbook layout: resolved from there first, then from
        // the key, and compared by key.
        var from = path.StartsWith('.') && !path.StartsWith(".devbook/", StringComparison.OrdinalIgnoreCase) ? ".devbook/" + path[1..] : path;
        foreach (var target in ScenarioReferences.ProvedByTargets(text, null))
        {
            if ((ScenarioReferences.ResolveTarget(from, target) ?? ScenarioReferences.ResolveTarget(path, target)) is not { } resolved) continue;

            var page = DevbookChapterKey.Canonical(resolved.Page, folders);
            var scenario = catalog?.Scenarios.FirstOrDefault(candidate =>
                string.Equals(DevbookChapterKey.Canonical(candidate.Journey.Path, folders), page, StringComparison.OrdinalIgnoreCase)
                && ScenarioReferences.FindPart(candidate.Journey, resolved.Anchor) is not null);
            var part = scenario is null ? null : ScenarioReferences.FindPart(scenario.Journey, resolved.Anchor);

            journeys.Add(new DevbookProofJourney(
                target,
                scenario,
                part?.Anchor ?? resolved.Anchor,
                part?.Title ?? resolved.Anchor,
                scenario is null || part is null ? ScenarioState.NeverRun : ScenarioReferences.PartState(scenario.Signature, scenario.Run, part.Anchor),
                part?.Shots.FirstOrDefault()?.Label));
        }

        return journeys;
    }

    /// <summary>The chapter's own <c>meta</c> block — the first fence under its heading,
    /// before any sub-heading — read, and its <c>rule</c> field.</summary>
    private static (MetadataRecord Meta, string? Rule) OwnMeta(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('#')) break;
            if (!line.StartsWith("```", StringComparison.Ordinal)) continue;
            if (!MetadataReader.IsMetaBlock(line[3..])) break;

            var end = Array.FindIndex(lines, i + 1, candidate => candidate.Trim().StartsWith("```", StringComparison.Ordinal));
            if (end < 0) break;

            var body = string.Join('\n', lines[(i + 1)..end]);
            var rule = lines[(i + 1)..end].Select(field => RuleField().Match(field)).FirstOrDefault(match => match.Success)?.Groups[1].Value;
            return (MetadataReader.Parse(body), rule);
        }

        return (MetadataRecord.Empty, null);
    }

    /// <summary>A <c>tests</c> entry taken apart: <c>level:runner:selector</c>.</summary>
    private static DevbookProofLink Link(string raw)
    {
        var parts = raw.Split(':', 3);
        return parts.Length == 3 ? new DevbookProofLink(parts[0], parts[2], raw) : new DevbookProofLink(string.Empty, raw, raw);
    }

    /// <summary>Whether the file is arc42's quality document, numbered 10.</summary>
    private static bool IsQualityDocument(string path)
    {
        var forward = path.Replace('\\', '/');
        var name = forward[(forward.LastIndexOf('/') + 1)..];
        return name.StartsWith("10-", StringComparison.Ordinal)
            && DevbookPaths.FolderSpellings(DevbookPaths.ArchitectureArea).Any(folder => forward.Contains(folder + "/", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"^\s*rule:\s*[""']?([^""'\s]+)")]
    private static partial Regex RuleField();
}
