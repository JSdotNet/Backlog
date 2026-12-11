using System.Text.Json;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// How far a chapter's proof reached in one run, the ladder devbook's test strategy
/// draws: a test is <see cref="Linked"/>, it <see cref="Ran"/>, it <see cref="Passed"/>,
/// and — with a proof report — it is shown to fail without its claim,
/// <see cref="Proven"/>. <see cref="Unlinked"/> is the rung below the ladder: a rule
/// chapter that names no test at all.
/// </summary>
public enum DevbookProofRung
{
    Unlinked,
    Linked,
    Ran,
    Passed,
    Proven
}

/// <summary>
/// One row of devbook's trace table: a chapter's <c>tests</c> links joined with one
/// run's evidence manifest, as <c>build.mjs --results</c> writes it to <c>trace.json</c>.
/// Every word is devbook's, verbatim.
/// </summary>
/// <param name="Chapter">The chapter's address, <c>&lt;path&gt;#&lt;slug&gt;</c>.</param>
/// <param name="Kind">Its <c>type</c> — <c>requirement</c>, <c>invariant</c>, <c>quality</c>, ….</param>
/// <param name="Expected">The levels its file implies.</param>
/// <param name="Linked">The levels its <c>tests</c> reach.</param>
/// <param name="Result"><c>passed</c>, <c>skipped</c> or <c>failed</c>; null when no result answered it.</param>
/// <param name="Proof">The weakest proof verdict — <c>PROVEN</c>, <c>VACUOUS</c>,
/// <c>MISWIRED</c>, <c>INCONCLUSIVE</c> — or <c>not run</c>; null without a proof report.</param>
/// <param name="Flags">Every flag the trace raised, each with the severity the testing level gave it.</param>
public sealed record DevbookTraceRow(
    string Chapter,
    string? Kind,
    IReadOnlyList<string> Expected,
    IReadOnlyList<string> Linked,
    string? Result,
    string? Proof,
    IReadOnlyList<DevbookTraceFlag> Flags)
{
    /// <summary>Whether the row is a claim the viewer marks: a requirement, an
    /// invariant or a quality scenario. A chapter that only links a test is not.</summary>
    public bool IsRule =>
        string.Equals(Kind, "requirement", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Kind, "invariant", StringComparison.OrdinalIgnoreCase)
        || IsQuality;

    /// <summary>Whether the row is a quality scenario: its proof is a measurement
    /// against a budget rather than a test's verdict alone.</summary>
    public bool IsQuality => string.Equals(Kind, "quality", StringComparison.OrdinalIgnoreCase);

    /// <summary>The highest rung the row reached. A failed test ran; a skipped one did
    /// not, and stays linked; only <c>passed</c> climbs past "ran", and only a
    /// <c>PROVEN</c> proof on a passing test reaches the top.</summary>
    public DevbookProofRung Rung =>
        Result switch
        {
            "passed" when string.Equals(Proof, "PROVEN", StringComparison.OrdinalIgnoreCase) => DevbookProofRung.Proven,
            "passed" => DevbookProofRung.Passed,
            "skipped" when Linked.Count > 0 => DevbookProofRung.Linked,
            "skipped" => DevbookProofRung.Unlinked,
            not null => DevbookProofRung.Ran,
            null when Linked.Count > 0 => DevbookProofRung.Linked,
            _ => DevbookProofRung.Unlinked
        };
}

/// <summary>One flag of a trace row, and whether the repository's testing level makes
/// it block (<c>error</c>) or only warn.</summary>
public sealed record DevbookTraceFlag(string Flag, string Severity)
{
    /// <summary>Whether the flag fails the check at the repository's testing level.</summary>
    public bool Blocks => string.Equals(Severity, "error", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Devbook's trace table for one run, read from the <c>trace.json</c> its check writes
/// beside the evidence manifest. The Devbook viewer marks each requirement,
/// invariant and quality scenario heading with the row the table holds for it; a repository whose evidence
/// carries no table has no marks.
/// </summary>
public sealed record DevbookTraceTable(
    string? Branch,
    string? Commit,
    DateTimeOffset? RanAt,
    int TestingLevel,
    IReadOnlyList<DevbookTraceRow> Rows)
{
    /// <summary>The <c>trace.json</c> version this reader understands.</summary>
    public const int SupportedVersion = 1;

    /// <summary>The file devbook's check writes beside the manifest.</summary>
    public const string FileName = "trace.json";

    /// <summary>The evidence manifest the table was joined from, read from the
    /// <c>manifest.json</c> beside it; null when the evidence holds none there.</summary>
    public DevbookEvidenceManifest? Manifest { get; init; }

    /// <summary>The evidence ref the table was read from — <c>evidence/main</c> —
    /// as the Proof fold's source line names it; null when it was not read from one.</summary>
    public string? EvidenceRef { get; init; }

    /// <summary>The commit as a tooltip names it.</summary>
    public string? ShortCommit => Commit is { Length: > 7 } ? Commit[..7] : Commit;

    /// <summary>
    /// The rows of one file, keyed by their heading's anchor, lower-cased — rule
    /// chapters and quality scenarios only. Empty when the table holds no row for the file.
    /// </summary>
    public IReadOnlyDictionary<string, DevbookTraceRow> ForDocument(
        string documentPath,
        IReadOnlyList<DevbookFolderSetting>? folders = null)
    {
        ArgumentNullException.ThrowIfNull(documentPath);

        var path = DevbookChapterKey.Canonical(documentPath, folders);
        var rows = new Dictionary<string, DevbookTraceRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Rows)
        {
            if (!row.IsRule) continue;
            var (rowPath, anchor) = DevbookSyncChapters.Split(row.Chapter, folders);
            if (anchor.Length == 0 || !string.Equals(rowPath, path, StringComparison.OrdinalIgnoreCase)) continue;
            rows.TryAdd(anchor, row);
        }

        return rows;
    }

    /// <summary>
    /// Reads a <c>trace.json</c>. Null for anything that is not one this reader
    /// understands — malformed JSON, another version, no rows array — so a table the
    /// viewer cannot read draws no marks rather than wrong ones. A row without a
    /// chapter is skipped.
    /// </summary>
    public static DevbookTraceTable? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind is not JsonValueKind.Object) return null;
            if (!root.TryGetProperty("version", out var version) || version.ValueKind is not JsonValueKind.Number || version.GetInt32() != SupportedVersion) return null;
            if (!root.TryGetProperty("rows", out var rows) || rows.ValueKind is not JsonValueKind.Array) return null;

            var parsed = new List<DevbookTraceRow>();
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind is not JsonValueKind.Object || Text(row, "chapter") is not { Length: > 0 } chapter) continue;
                parsed.Add(new DevbookTraceRow(
                    chapter,
                    Text(row, "kind"),
                    Texts(row, "expected"),
                    Texts(row, "linked"),
                    Text(row, "result"),
                    Text(row, "proof"),
                    Flags(row)));
            }

            return new DevbookTraceTable(
                Text(root, "branch"),
                Text(root, "commit"),
                Text(root, "ranAt") is { } ranAt && DateTimeOffset.TryParse(ranAt, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var at) ? at : null,
                root.TryGetProperty("testingLevel", out var level) && level.ValueKind is JsonValueKind.Number ? level.GetInt32() : 1,
                parsed);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    private static IReadOnlyList<string> Texts(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.Array
            ? [.. value.EnumerateArray().Where(item => item.ValueKind is JsonValueKind.String).Select(item => item.GetString()!)]
            : [];

    private static IReadOnlyList<DevbookTraceFlag> Flags(JsonElement row) =>
        row.TryGetProperty("flags", out var flags) && flags.ValueKind is JsonValueKind.Array
            ? [.. flags.EnumerateArray()
                .Select(flag => flag.ValueKind switch
                {
                    JsonValueKind.String => new DevbookTraceFlag(flag.GetString()!, "warning"),
                    JsonValueKind.Object when Text(flag, "flag") is { Length: > 0 } name => new DevbookTraceFlag(name, Text(flag, "severity") ?? "warning"),
                    _ => null
                })
                .OfType<DevbookTraceFlag>()]
            : [];
}
