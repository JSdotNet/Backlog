using System.Text.Json;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// One item of a run's evidence manifest: what an evidence procedure produced, the
/// claim it backs, and how it came out. Every word is devbook's
/// (<c>evidence-manifest.schema.json</c>), verbatim.
/// </summary>
/// <param name="Claim">The chapter's address it backs, <c>&lt;path&gt;#&lt;slug&gt;</c>,
/// a journey's, or <c>rule:&lt;id&gt;</c> for a proof; null for an item that backs none.</param>
/// <param name="Kind"><c>test</c>, <c>journey</c>, <c>perf</c>, <c>proof</c>, <c>screenshot</c>, ….</param>
/// <param name="Path">The file the item is, relative to the manifest.</param>
/// <param name="Outcome"><c>passed</c>, <c>failed</c>, <c>skipped</c> or <c>captured</c>.</param>
/// <param name="Verdict">A proof item's verdict — <c>PROVEN</c>, <c>VACUOUS</c>, <c>MISWIRED</c>,
/// <c>INCONCLUSIVE</c>; null for any other kind.</param>
/// <param name="Value">A perf item's measurement, in <paramref name="Unit"/>; null when skipped.</param>
/// <param name="Budget">A perf item's budget: the most <paramref name="Value"/> may be and pass.</param>
/// <param name="Unit">What a perf item's value and budget count — <c>ms</c>, <c>queries</c>.</param>
public sealed record DevbookEvidenceItem(
    string? Claim,
    string Kind,
    string Path,
    string Outcome,
    string? Verdict = null,
    double? Value = null,
    double? Budget = null,
    string? Unit = null)
{
    /// <summary>Whether the item is a result the trace's result column reads: a test,
    /// a journey run or a performance measurement.</summary>
    public bool IsResult => Kind is "test" or "journey" or "perf";
}

/// <summary>
/// A run's evidence manifest, read from the <c>manifest.json</c> beside its
/// <c>trace.json</c>: the items a chapter's Proof fold lists under it — each test result,
/// each proof verdict, each measurement against its budget.
/// </summary>
public sealed record DevbookEvidenceManifest(
    string? Branch,
    string? Commit,
    DateTimeOffset? RanAt,
    IReadOnlyList<DevbookEvidenceItem> Items)
{
    /// <summary>The manifest version this reader understands.</summary>
    public const int SupportedVersion = 1;

    /// <summary>The file a run's evidence is indexed by.</summary>
    public const string FileName = "manifest.json";

    /// <summary>
    /// The items backing one chapter — by its address, or for a proof by the
    /// <c>rule:&lt;id&gt;</c> its <c>rule</c> field names — in manifest order.
    /// </summary>
    public IReadOnlyList<DevbookEvidenceItem> ForChapter(
        string chapterAddress,
        string? rule = null,
        IReadOnlyList<DevbookFolderSetting>? folders = null)
    {
        ArgumentNullException.ThrowIfNull(chapterAddress);

        var (path, anchor) = DevbookSyncChapters.Split(chapterAddress, folders);
        return [.. Items.Where(item => item.Claim is { Length: > 0 } claim && (Same(claim) || IsRule(claim)))];

        bool Same(string claim)
        {
            var (claimPath, claimAnchor) = DevbookSyncChapters.Split(claim, folders);
            return string.Equals(claimPath, path, StringComparison.OrdinalIgnoreCase)
                && string.Equals(claimAnchor, anchor, StringComparison.OrdinalIgnoreCase);
        }

        bool IsRule(string claim) =>
            rule is { Length: > 0 }
            && claim.StartsWith("rule:", StringComparison.Ordinal)
            && string.Equals(claim[5..], rule, StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads a <c>manifest.json</c>. Null for anything that is not one this reader
    /// understands — malformed JSON, another version, no items array. An item without
    /// a kind, a path or an outcome is skipped.
    /// </summary>
    public static DevbookEvidenceManifest? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind is not JsonValueKind.Object) return null;
            if (!root.TryGetProperty("version", out var version) || version.ValueKind is not JsonValueKind.Number || version.GetInt32() != SupportedVersion) return null;
            if (!root.TryGetProperty("items", out var items) || items.ValueKind is not JsonValueKind.Array) return null;

            var parsed = new List<DevbookEvidenceItem>();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind is not JsonValueKind.Object) continue;
                if (Text(item, "kind") is not { Length: > 0 } kind || Text(item, "path") is not { Length: > 0 } path || Text(item, "outcome") is not { Length: > 0 } outcome) continue;

                parsed.Add(new DevbookEvidenceItem(
                    Text(item, "claim"),
                    kind,
                    path,
                    outcome,
                    Text(item, "verdict"),
                    Number(item, "value"),
                    Number(item, "budget"),
                    Text(item, "unit")));
            }

            return new DevbookEvidenceManifest(
                Text(root, "branch"),
                Text(root, "commit"),
                Text(root, "ranAt") is { } ranAt && DateTimeOffset.TryParse(ranAt, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var at) ? at : null,
                parsed);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.Number ? value.GetDouble() : null;
}
