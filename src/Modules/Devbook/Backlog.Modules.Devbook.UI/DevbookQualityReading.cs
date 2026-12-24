using System.Text.Json;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem.Scenarios;
using Backlog.Modules.Devbook.Quality;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// What the Quality tab reads of one repository: its boundaries — Architecture, then
/// each bounded context — with their claims, the testing level they are read against,
/// and the line saying where the proof came from.
/// <para>
/// Claims are read from the chapters, so a repository with no trace still lists them
/// with their links and the check's flags; a trace row, when one speaks for a chapter,
/// gives its levels, flags and rung instead. Ran, passed and proven come only from a row.
/// </para>
/// </summary>
public sealed record DevbookQualityReading(
    IReadOnlyList<DevbookQualityBoundary> Boundaries,
    int TestingLevel,
    DevbookTraceTable? Trace)
{
    /// <summary>The trace row of each traced claim, by its address: what its proof mark reads.</summary>
    public IReadOnlyDictionary<string, DevbookTraceRow> Rows { get; init; } = new Dictionary<string, DevbookTraceRow>();

    /// <summary>The ref the repository is configured to read its evidence from, or null
    /// when its evidence source is turned off.</summary>
    public string? EvidenceRef { get; init; } = DevbookEvidence.DefaultRef;

    /// <summary>The arc42 chapter quality scenarios are written in.</summary>
    public const string QualityChapter = "10-quality-requirements.md";

    /// <summary>Whether a trace was read: only then do ran, passed and proven show.</summary>
    public bool Traced => Trace is not null;

    /// <summary>Where the proof was read from, worded as the Proof fold's source line.</summary>
    public string SourceLine => Trace is { } table
        ? $"Proof from {table.EvidenceRef ?? EvidenceRef ?? DevbookEvidence.DefaultRef} · trace of {table.ShortCommit ?? "an unnamed commit"}"
          + (table.RanAt is { } at ? $", run {at.ToLocalTime().ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}" : string.Empty)
          + $" · testing level {TestingLevel}"
        : EvidenceRef is null
            ? $"The evidence source is turned off · ran, passed and proven stay hidden · testing level {TestingLevel}"
            : $"No trace on {EvidenceRef} · ran, passed and proven show once a run publishes one · testing level {TestingLevel}";

    /// <summary>
    /// Reads the boundaries from a domain view: arc42's quality chapter for
    /// Architecture, and each bounded context's requirements and invariants files.
    /// Touches the disk: call it off the render thread.
    /// </summary>
    public static DevbookQualityReading Read(
        DomainDevbookView view,
        DevbookTraceTable? trace,
        DevbookScenarioCatalog? catalog,
        IReadOnlyList<DevbookFolderSetting>? folders)
    {
        ArgumentNullException.ThrowIfNull(view);

        var testingLevel = DevbookQualityLevels.Clamp(trace?.TestingLevel ?? ConfiguredTestingLevel(DomainDevbookStore.ReadDevbookConfig(view)));
        var claims = new List<DevbookQualityClaim>();
        var rows = new Dictionary<string, DevbookTraceRow>(StringComparer.OrdinalIgnoreCase);
        void Add(IEnumerable<(DevbookQualityClaim Claim, DevbookTraceRow? Row)> read)
        {
            foreach (var (claim, row) in read)
            {
                claims.Add(claim);
                if (row is not null) rows.TryAdd(claim.Address, row);
            }
        }

        if (view.IsReady && DomainDevbookStore.ReadArchitectureChapter(view, QualityChapter) is { } architecture)
        {
            Add(ClaimsOf(architecture.Path, architecture.Text, DevbookQuality.ArchitectureKey, "arc42", trace, catalog, folders, testingLevel));
        }

        var contexts = view.IsReady ? view.Contexts : [];
        foreach (var context in contexts)
        {
            foreach (var document in context.Documents.Where(IsRuleDocument))
            {
                string text;
                try
                {
                    text = DomainDevbookStore.ReadText(view, document);
                }
                catch (IOException)
                {
                    continue;
                }

                Add(ClaimsOf(document.Path, text, context.DisplayName, "domain", trace, catalog, folders, testingLevel));
            }
        }

        return new DevbookQualityReading(
            DevbookQuality.Boundaries(claims, testingLevel, [.. contexts.Select(context => context.DisplayName)]),
            testingLevel,
            trace)
        {
            Rows = rows
        };
    }

    /// <summary>
    /// Every file <see cref="Read"/> reads for <paramref name="view"/>, as full paths — the
    /// repository's <c>.devbook/config.json</c>, each place arc42's quality chapter may be,
    /// and each rule document — whether or not it exists, so one appearing counts as a move.
    /// </summary>
    public static IReadOnlyList<string> Sources(DomainDevbookView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (!view.IsReady) return [];

        var sources = new List<string>();
        if (!string.IsNullOrWhiteSpace(view.RepositoryRoot)) sources.Add(Path.Combine(view.RepositoryRoot, ".devbook", "config.json"));
        sources.AddRange(DomainDevbookStore.ArchitectureChapterCandidates(view, QualityChapter));
        sources.AddRange(view.Contexts.SelectMany(context => context.Documents.Where(IsRuleDocument)).Select(document => DomainDevbookStore.FullPath(view, document)));
        return sources;
    }

    /// <summary>The claims of one file, in chapter order, each with the trace row that speaks for it.</summary>
    internal static IEnumerable<(DevbookQualityClaim Claim, DevbookTraceRow? Row)> ClaimsOf(
        string documentPath,
        string text,
        string boundary,
        string folder,
        DevbookTraceTable? trace,
        DevbookScenarioCatalog? catalog,
        IReadOnlyList<DevbookFolderSetting>? folders,
        int testingLevel)
    {
        var rows = trace?.ForDocument(documentPath, folders);
        foreach (var chapter in MarkdownChapters.Split(text))
        {
            if (DevbookProof.For(documentPath, chapter, trace, catalog, folders, rows) is { } proof
                && Claim(proof, boundary, folder, testingLevel) is { } claim)
            {
                yield return (claim, proof.Row);
            }
        }
    }

    /// <summary>
    /// One chapter's proof as a claim: a trace row's levels, flags and rung when one
    /// speaks for it; otherwise its links' levels — a <c>Proved by:</c> journey as
    /// <c>e2e</c> — the check's flags with the journeys' run flags, and no rung past
    /// linked. Null for a chapter of a kind the tab does not count.
    /// </summary>
    internal static DevbookQualityClaim? Claim(DevbookProof proof, string boundary, string folder, int testingLevel)
    {
        ArgumentNullException.ThrowIfNull(proof);

        if (DevbookQualityLevels.KindOf(proof.Kind) is not { } kind) return null;

        var expected = DevbookQualityLevels.Expected(folder, kind);
        if (proof.Row is { } row)
        {
            return new DevbookQualityClaim(
                proof.Address,
                Heading(proof.Title),
                kind,
                boundary,
                row.Linked,
                row.Expected.Count > 0 ? row.Expected : expected,
                row.Flags,
                row.Rung,
                Traced: true);
        }

        var linkLevels = proof.Links.Select(link => link.Level).ToList();
        IReadOnlyList<string> linked = proof.Journeys.Count > 0 ? [.. linkLevels, DevbookQualityLevels.E2e] : linkLevels;
        var flags = DevbookQualityLevels.CheckFlags(
            linkLevels,
            proof.Journeys.Count,
            DevbookQualityLevels.CheckExpected(folder, kind),
            testingLevel,
            proof.Flags.Select(flag => flag.Flag).Where(flag => flag is "no run" or "stale run"));

        return new DevbookQualityClaim(
            proof.Address,
            Heading(proof.Title),
            kind,
            boundary,
            linked,
            expected,
            flags,
            linked.Any(DevbookQualityLevels.IsKnownLevel) ? DevbookProofRung.Linked : DevbookProofRung.Unlinked,
            Traced: false);
    }

    /// <summary>The chapter a claim lives in, as the pane selects it; null when its
    /// address names no section the pane reads.</summary>
    public static DevbookChapterLink? LinkFor(DevbookQualityClaim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);

        var hash = claim.Address.IndexOf('#');
        if (hash <= 0) return null;

        var path = claim.Address[..hash];
        return DevbookAreaCatalog.AreaKeyForPath(path) is { } areaKey
            ? new DevbookChapterLink(areaKey, path, claim.Address[(hash + 1)..])
            : null;
    }

    /// <summary>The heading without its kind's prefix: "Requirement: Guest pays" reads "Guest pays".</summary>
    private static string Heading(string title)
    {
        var colon = title.IndexOf(':');
        return colon > 0 && title[..colon] is "Requirement" or "Invariant" ? title[(colon + 1)..].Trim() : title;
    }

    /// <summary>A Domain file that holds rule chapters: a requirements file or an invariants subpage.</summary>
    private static bool IsRuleDocument(DomainDevbookDocument document)
    {
        var name = document.Path[(document.Path.LastIndexOf('/') + 1)..];
        return name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            && (name.StartsWith("requirements", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("invariants.md", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The <c>testing.level</c> a repository's <c>.devbook/config.json</c>
    /// sets under <c>policy</c>; 1 when it sets none or cannot be read.</summary>
    internal static int ConfiguredTestingLevel(string? config)
    {
        if (string.IsNullOrWhiteSpace(config)) return DevbookQualityLevels.Lowest;

        try
        {
            using var json = JsonDocument.Parse(config, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!json.RootElement.TryGetProperty("policy", out var policy) || policy.ValueKind != JsonValueKind.Object) return DevbookQualityLevels.Lowest;

            if (policy.TryGetProperty("testing.level", out var flat) && flat.TryGetInt32(out var level)) return level;
            if (policy.TryGetProperty("testing", out var testing) && testing.ValueKind == JsonValueKind.Object
                && testing.TryGetProperty("level", out var nested) && nested.TryGetInt32(out level)) return level;
        }
        catch (JsonException)
        {
        }

        return DevbookQualityLevels.Lowest;
    }
}
