using Backlog.SharedKernel.Devbook;

namespace Backlog.SharedKernel.Metadata;

/// <summary>
/// Reads the fenced <c>meta</c> block a devbook chapter or file carries under
/// its heading. Hand-rolled: the block is flat scalars and one-level lists, and this
/// library takes no YAML dependency. Forgiving on purpose — <c>related: []</c>,
/// <c>issue: null</c>, quoted and bare lists all read the same; a viewer refuses nothing.
/// </summary>
public static class MetadataReader
{
    /// <summary>The fence language that marks a metadata block.</summary>
    public const string FenceLanguage = "meta";

    private static readonly string[] ReferenceFields = ["related", "depends-on", "implements"];

    /// <summary>
    /// Every key this reader recognises — every key that does <em>not</em> end up in
    /// <see cref="MetadataRecord.Extra"/>. <c>order</c> and <c>change</c> are recognised and
    /// dropped: neither is a fact about the chapter, and <c>Extra</c> would draw it as an
    /// unrecognised row. The state fields are modelled in <see cref="MetadataRecord.State"/>;
    /// <c>ext.*</c> keys are read by prefix on a pass of their own.
    /// </summary>
    private static readonly HashSet<string> KnownFields = new(
        [
            "status", "related", "depends-on", "implements", "issue",
            "order", "aliases", "alternatives", "type", "version",
            "effort", "roadmap", "feature-flag", "tests", "number", "index",
            "date", "c4", "c4-touches", "sync", "rating", "change",
            .. DevbookSchema.StateFields
        ],
        StringComparer.Ordinal);

    /// <summary>Whether a fence opened a metadata block.</summary>
    public static bool IsMetaBlock(string? language) =>
        language is not null && language.Trim().Equals(FenceLanguage, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The seam a renderer uses: hand it the fence language and the body, and a
    /// block that is not metadata comes back empty rather than half-parsed.
    /// </summary>
    public static MetadataRecord ParseFence(string? fenceLanguage, string? body) =>
        IsMetaBlock(fenceLanguage) ? Parse(body) : MetadataRecord.Empty;

    /// <summary>
    /// Parses the text <em>inside</em> the fence — the caller has already stripped
    /// the fence lines themselves.
    /// </summary>
    public static MetadataRecord Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return MetadataRecord.Empty;

        var fields = ReadFields(body);
        var ext = ReadExtensions(body);
        if (fields.Count == 0 && ext.Count == 0) return MetadataRecord.Empty;

        var extra = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        foreach (var (key, values) in fields)
        {
            if (KnownFields.Contains(key) || DevbookSchema.IsExtensionKey(key)) continue;
            extra[key] = values;
        }

        var references = new Dictionary<string, IReadOnlyList<DevbookReference>>(StringComparer.Ordinal);
        foreach (var field in ReferenceFields)
        {
            if (!fields.TryGetValue(field, out var values)) continue;

            var parsed = new List<DevbookReference>();
            var rejected = new List<string>();
            foreach (var value in values)
            {
                if (DevbookReference.TryParse(value, out var reference) && reference is not null)
                {
                    parsed.Add(reference);
                }
                else
                {
                    rejected.Add(value);
                }
            }

            references[field] = parsed;

            // An entry that is not addressable is still something the author
            // wrote. Dropping it would hide the typo that caused it.
            if (rejected.Count > 0) extra[field] = rejected;
        }

        return new MetadataRecord
        {
            Status = Scalar(fields, "status"),
            Rating = Scalar(fields, "rating"),
            Type = Scalar(fields, "type"),
            Related = references.GetValueOrDefault("related", []),
            DependsOn = references.GetValueOrDefault("depends-on", []),
            Implements = references.GetValueOrDefault("implements", []),
            Issue = Scalar(fields, "issue"),
            Aliases = fields.GetValueOrDefault("aliases", []),
            Alternatives = fields.GetValueOrDefault("alternatives", []),
            Version = Scalar(fields, "version"),
            Effort = ParseEffort(Scalar(fields, "effort")),
            Roadmap = fields.GetValueOrDefault("roadmap", []),
            FeatureFlag = fields.GetValueOrDefault("feature-flag", []),
            Tests = fields.GetValueOrDefault("tests", []),
            Number = ParseNonNegative(Scalar(fields, "number")),
            Index = Scalar(fields, "index"),
            Date = Scalar(fields, "date"),
            C4 = fields.GetValueOrDefault("c4", []),
            C4Touches = fields.GetValueOrDefault("c4-touches", []),
            Sync = Scalar(fields, "sync"),
            Ext = ext,
            State = new MetadataState
            {
                ApprovedBy = Scalar(fields, "approved-by"),
                ApprovedAt = Scalar(fields, "approved-at"),
                ApprovedHash = Scalar(fields, "approved-hash"),
                AcceptedBy = Scalar(fields, "accepted-by"),
                AcceptedAt = Scalar(fields, "accepted-at"),
                AcceptedHash = Scalar(fields, "accepted-hash"),
                Review = Scalar(fields, "review"),
                Reviewer = Scalar(fields, "reviewer"),
                ReviewAt = Scalar(fields, "review-at")
            },
            Extra = extra
        };
    }

    /// <summary>
    /// Every <c>ext.&lt;plugin&gt;.&lt;key&gt;</c> line, keyed by what follows
    /// <c>ext.</c> and valued by what follows the first colon — both exactly as
    /// the author wrote them.
    /// An empty value is an empty string, and a value is never unquoted, split or read as
    /// <c>null</c>; the same key twice keeps the last value. A pass of its own because
    /// <see cref="ReadFields"/> lower-cases keys and drops empty ones, which <c>ext</c> keeps.
    /// </summary>
    private static Dictionary<string, string> ReadExtensions(string body)
    {
        var ext = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var raw in body.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || IsItem(line)) continue;

            var separator = line.IndexOf(':');
            if (separator <= 0) continue;

            var key = line[..separator].Trim();
            if (!DevbookSchema.IsExtensionKey(key)) continue;

            var name = key[DevbookSchema.ExtensionPrefix.Length..];
            if (name.Length == 0) continue;

            ext[name] = line[(separator + 1)..].Trim();
        }

        return ext;
    }

    // Story points are an integer the UI wants to show and compare, and this
    // side is a reader: a value it cannot read back as a non-negative integer is
    // treated as "no effort" rather than allowed to throw. The raw text is not
    // kept — the number is the whole value, and an unparseable one carries
    // nothing a viewer could honestly display.
    //
    // `number` is read the same way and for the same reason: a document's place
    // in its directory is a count, and one that does not parse is no place.
    private static int? ParseEffort(string? value) => ParseNonNegative(value);

    private static int? ParseNonNegative(string? value) =>
        int.TryParse(value, out var number) && number >= 0 ? number : null;

    /// <summary>
    /// Every field the block writes, as the person reads it: in the block's own
    /// order, schema field or not, with the values <see cref="Parse"/> would read.
    /// A field with no value is left out, extension or not; a key written twice
    /// keeps its first place and its last value; an extension key keeps its spelling and its
    /// value unsplit and unquoted. The typed record cannot answer this: it files a note's own
    /// fields under <see cref="MetadataRecord.Extra"/> without their place.
    /// </summary>
    /// <remarks>Drawn by: .devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane</remarks>
    public static IReadOnlyList<MetadataProperty> ReadProperties(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return [];

        var lines = body.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var properties = new List<MetadataProperty>();

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (line.Length == 0 || IsItem(line)) continue;

            var separator = line.IndexOf(':');
            if (separator <= 0) continue;

            var written = line[..separator].Trim();
            var extension = DevbookSchema.IsExtensionKey(written);
            var key = extension ? written : written.ToLowerInvariant();
            if (key.Length == 0) continue;

            var value = line[(separator + 1)..].Trim();
            IReadOnlyList<string> values = extension
                ? value.Length == 0 ? [] : [value]
                : value.Length == 0 ? ReadBlockList(lines, ref index) : ReadInlineValue(value);

            var at = properties.FindIndex(property => string.Equals(property.Key, key, StringComparison.Ordinal));
            if (values.Count == 0)
            {
                if (at >= 0) properties.RemoveAt(at);
                continue;
            }

            if (at >= 0) properties[at] = new MetadataProperty(key, values);
            else properties.Add(new MetadataProperty(key, values));
        }

        return properties;
    }

    private static string? Scalar(IReadOnlyDictionary<string, IReadOnlyList<string>> fields, string key) =>
        fields.TryGetValue(key, out var values) && values.Count > 0 ? values[0] : null;

    /// <summary>
    /// Splits the block into keys and their values. Everything is a list here —
    /// a scalar is simply a list of one — so the field mapping above has one
    /// shape to read rather than two.
    /// Keys come back lower-cased, so a caller looks up <c>applyto</c> and not
    /// <c>applyTo</c>. Internal because <see cref="Markdown.MarkdownFrontmatter"/> reads
    /// YAML frontmatter, written in the same three shapes, through here.
    /// </summary>
    internal static Dictionary<string, IReadOnlyList<string>> ReadFields(string body)
    {
        var lines = body.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var fields = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();
            if (line.Length == 0) continue;

            // A list item reaching this loop belongs to no key — the key that
            // owned it would already have swallowed it below.
            if (IsItem(line)) continue;

            // The first colon only: `issue: https://…` and every chapter
            // reference carry colons and hashes of their own further along.
            var separator = line.IndexOf(':');
            if (separator <= 0) continue;

            var key = line[..separator].Trim().ToLowerInvariant();
            if (key.Length == 0) continue;

            var value = line[(separator + 1)..].Trim();
            var values = value.Length == 0
                ? ReadBlockList(lines, ref index)
                : ReadInlineValue(value);

            if (values.Count == 0)
            {
                // `related: []`, `issue: null`, or a key with nothing under it.
                // All three mean the field was not stated.
                fields.Remove(key);
                continue;
            }

            fields[key] = values;
        }

        return fields;
    }

    /// <summary>The dash-prefixed lines under a key that gave no value on its own
    /// line. Indentation is not load-bearing: these blocks are one level deep.</summary>
    private static IReadOnlyList<string> ReadBlockList(string[] lines, ref int index)
    {
        var items = new List<string>();

        var lookahead = index + 1;
        while (lookahead < lines.Length)
        {
            var line = lines[lookahead].Trim();
            if (line.Length == 0)
            {
                lookahead++;
                continue;
            }

            if (!IsItem(line)) break;

            var item = Unquote(line[1..].Trim());
            if (item.Length > 0) items.Add(item);

            index = lookahead;
            lookahead++;
        }

        return items;
    }

    /// <summary>A value written on the key's own line: either an inline list or a
    /// single scalar.</summary>
    private static IReadOnlyList<string> ReadInlineValue(string value)
    {
        if (value.StartsWith('[') && value.EndsWith(']'))
        {
            var inner = value[1..^1];
            return [.. SplitInline(inner)
                .Select(Unquote)
                .Where(item => item.Length > 0)];
        }

        var scalar = Unquote(value);

        // `null` is how the template spells "no value"; the convention would
        // rather the field were left out entirely, and here the two agree.
        return scalar.Length == 0 || scalar.Equals("null", StringComparison.OrdinalIgnoreCase)
            ? []
            : [scalar];
    }

    /// <summary>An inline list's items, split on the commas outside quotes: a
    /// quoted entry may hold a comma of its own — an <c>ai/</c> <c>feeds</c>
    /// label is quoted for exactly that reason.</summary>
    private static IEnumerable<string> SplitInline(string inner)
    {
        var start = 0;
        char? quote = null;

        for (var index = 0; index < inner.Length; index++)
        {
            var ch = inner[index];
            if (quote is not null)
            {
                if (ch == quote) quote = null;
            }
            else if ((ch == '"' || ch == '\'') && inner[start..index].Trim().Length == 0)
            {
                quote = ch;
            }
            else if (ch == ',')
            {
                yield return inner[start..index];
                start = index + 1;
            }
        }

        yield return inner[start..];
    }

    private static bool IsItem(string trimmedLine) =>
        trimmedLine.StartsWith("- ", StringComparison.Ordinal) || trimmedLine == "-";

    private static string Unquote(string value)
    {
        var text = value.Trim();
        if (text.Length >= 2
            && ((text[0] == '"' && text[^1] == '"') || (text[0] == '\'' && text[^1] == '\'')))
        {
            text = text[1..^1].Trim();
        }

        return text;
    }
}
