using Backlog.SharedKernel.Metadata;

namespace Backlog.SharedKernel.Markdown;

/// <summary>
/// The YAML frontmatter a markdown file may open with, and the body underneath it.
/// <see cref="Description"/>, <see cref="ApplyTo"/> and <see cref="Tools"/> are lifted
/// out; every other key comes back through <see cref="Other"/> in file order, none
/// dropped (.devbook/architecture/05-building-block-view.md#content-editing).
/// <para>Not a YAML parser: the lines between the leading <c>---</c> and the next go to
/// <see cref="MetadataReader.ReadFields"/>, the <c>meta</c> fence's reader. No block, an
/// unterminated one or an empty one is <see cref="None"/> with the text unchanged, so
/// <see cref="IsEmpty"/> means both "draw nothing" and "change nothing".</para>
/// </summary>
public sealed record MarkdownFrontmatter
{
    /// <summary>The fence line, exactly. <c>----</c> is a divider somebody drew,
    /// not a frontmatter delimiter.</summary>
    private const string Fence = "---";

    /// <summary>The keys with a field of their own here, lower-cased the way the
    /// shared reader hands keys back.</summary>
    private static readonly HashSet<string> Named = new(StringComparer.Ordinal)
    {
        "description", "applyto", "tools"
    };

    /// <summary>A file that stated nothing. <see cref="Body"/> is the text it was
    /// read from, untouched.</summary>
    public static MarkdownFrontmatter None { get; } = new();

    /// <summary>What the file says it is about, as prose. Unquoted in most files
    /// and quoted in some; either way it reads back the same.</summary>
    public string? Description { get; init; }

    /// <summary>The globs a path-specific instruction file applies to, one entry
    /// per glob.</summary>
    public IReadOnlyList<string> ApplyTo { get; init; } = [];

    /// <summary>The tools a prompt or chat mode declares.</summary>
    public IReadOnlyList<string> Tools { get; init; } = [];

    /// <summary>
    /// Every other key the block states, in the order it was written.
    ///
    /// <para><c>name</c> on a skill file, <c>mode</c> and <c>model</c> on a
    /// prompt: keys this record has nothing particular to say about, and which a
    /// viewer still has to show, because the block is taken out of the body the
    /// moment anything in it is drawn.</para>
    /// </summary>
    public IReadOnlyList<MarkdownFrontmatterField> Other { get; init; } = [];

    /// <summary>The file without its frontmatter — or the whole file when there
    /// was none to take out. Verbatim either way: line endings, trailing
    /// newline and all, because a caller may be showing this text beside the
    /// file it came from.</summary>
    public string? Body { get; init; }

    /// <summary>Whether the file stated any frontmatter at all. A file that did
    /// not should not leave a strip where the strip would have been — and keeps
    /// every line it arrived with, per the invariant above.</summary>
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Description)
        && ApplyTo.Count == 0
        && Tools.Count == 0
        && Other.Count == 0;

    /// <summary>Reads a file's leading frontmatter block, if it has one.</summary>
    public static MarkdownFrontmatter Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return None with { Body = text };

        // Split on '\n' and joined back on '\n', so a CRLF file round-trips: the
        // '\r' stays on the end of its own line and the fence test trims it off.
        // Normalising the whole text instead would rewrite every line ending in a
        // file this only means to take four lines off the top of.
        var lines = text.Split('\n');

        // The block has to be the file's first line. A divider further down is a
        // divider, and a file that opens with prose has no frontmatter at all.
        if (!IsFence(lines[0])) return None with { Body = text };

        var close = -1;
        for (var index = 1; index < lines.Length; index++)
        {
            if (!IsFence(lines[index])) continue;

            close = index;
            break;
        }

        // Unterminated. Reading on to the end of the file would swallow the whole
        // document as metadata on the strength of one line.
        if (close < 0) return None with { Body = text };

        var block = string.Join('\n', lines[1..close]);
        var fields = MetadataReader.ReadFields(block);

        var frontmatter = new MarkdownFrontmatter
        {
            // Lower-cased keys: that is what the shared reader hands back.
            Description = Scalar(fields, "description"),
            ApplyTo = Globs(fields.GetValueOrDefault("applyto", [])),
            Tools = fields.GetValueOrDefault("tools", []),
            Other = OtherFields(block, fields)
        };

        // Nothing stated means nothing to show, and a block nobody is showing
        // stays where its author put it.
        return frontmatter.IsEmpty
            ? None with { Body = text }
            : frontmatter with { Body = string.Join('\n', lines[(close + 1)..]) };
    }

    private static bool IsFence(string line) => line.Trim().Equals(Fence, StringComparison.Ordinal);

    private static string? Scalar(IReadOnlyDictionary<string, IReadOnlyList<string>> fields, string key) =>
        fields.TryGetValue(key, out var values) && values.Count > 0 ? values[0] : null;

    /// <summary>
    /// One entry per glob, which means splitting on commas here rather than in
    /// the shared reader.
    ///
    /// <para>This repository writes several globs as a single double-quoted
    /// scalar — <c>applyTo: "src/App/**,src/Modules/**"</c> — and the shared
    /// reader splits only the bracketed list form, correctly: a comma in a
    /// <c>meta</c> field's scalar is punctuation. It is a separator only in this
    /// one field, so that is where it is read.</para>
    /// </summary>
    private static IReadOnlyList<string> Globs(IReadOnlyList<string> values) =>
    [
        .. values
            .SelectMany(value => value.Split(','))
            .Select(glob => glob.Trim())
            .Where(glob => glob.Length > 0)
    ];

    /// <summary>
    /// The keys with no field of their own, in the order the block wrote them. The
    /// order is read off the block's lines because the shared reader's dictionary loses
    /// it on removal; a key that states no value (<c>mode:</c>, <c>null</c>, <c>[]</c>) is no row.
    /// </summary>
    private static IReadOnlyList<MarkdownFrontmatterField> OtherFields(
        string block,
        IReadOnlyDictionary<string, IReadOnlyList<string>> fields)
    {
        var other = new List<MarkdownFrontmatterField>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var line in block.Split('\n'))
        {
            var trimmed = line.Trim();

            // A list item belongs to the key above it, which has already taken it.
            if (trimmed.Length == 0 || trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed == "-") continue;

            var separator = trimmed.IndexOf(':');
            if (separator <= 0) continue;

            // Kept as the file spelled it, for the label; looked up lower-cased,
            // which is the only spelling the reader answers to.
            var key = trimmed[..separator].Trim();
            var lookup = key.ToLowerInvariant();

            if (Named.Contains(lookup) || !seen.Add(lookup)) continue;
            if (!fields.TryGetValue(lookup, out var values) || values.Count == 0) continue;

            other.Add(new MarkdownFrontmatterField(key, values));
        }

        return other;
    }
}

/// <summary>
/// One frontmatter key a viewer has no particular field for, and what it said.
/// </summary>
/// <param name="Key">The key as the file spelled it.</param>
/// <param name="Values">Its values — one for a scalar, several for a list.</param>
public sealed record MarkdownFrontmatterField(string Key, IReadOnlyList<string> Values)
{
    /// <summary>
    /// The key as a label, reading the way the labels beside it do: <c>name</c>
    /// becomes "Name", <c>agent-name</c> becomes "Agent name".
    ///
    /// <para>No friendlier wording is invented for a key nobody here recognises.
    /// A label that renamed <c>mode</c> to something a reader could not find in
    /// the file would be a machine key translated into a guess.</para>
    /// </summary>
    public string Label
    {
        get
        {
            var words = Key.Replace('-', ' ').Replace('_', ' ').Trim();
            return words.Length == 0 ? Key : char.ToUpperInvariant(words[0]) + words[1..];
        }
    }

    /// <summary>The values as one line of text. A list of two is read as two
    /// things, so it is punctuated as two rather than run together.</summary>
    public string Text => string.Join(", ", Values);
}
