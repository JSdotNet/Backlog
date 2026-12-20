using System.Text.RegularExpressions;

namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// One entry of a <c>related</c>, <c>depends-on</c>, or <c>implements</c> field:
/// <c>&lt;path&gt;#&lt;heading-slug&gt;</c> for a chapter, or a bare
/// <c>&lt;path&gt;</c> for a whole file.
///
/// <para>Chapters have no stored id — the path plus the heading's anchor slug
/// <em>is</em> the address, which is why <c>#</c> is a separator here and never a
/// comment marker. A parser that treated it as one would truncate every chapter
/// reference in the repository to its file.</para>
/// </summary>
public sealed partial record DevbookReference
{
    private DevbookReference(string raw, string path, string? slug)
    {
        Raw = raw;
        Path = path;
        Slug = slug;
        Folder = DevbookFolders.FromPath(path);
        FileName = NameOf(path);
    }

    /// <summary>The reference as authored, with surrounding quotes stripped and
    /// trimmed. Kept whole because it is what a reader recognises and what a
    /// <c>title</c> should show when the visible label is shortened.</summary>
    public string Raw { get; }

    /// <summary>The repository-relative path, without the heading slug.</summary>
    public string Path { get; }

    /// <summary>The heading slug, or <see langword="null"/> when the reference
    /// addresses the file as a whole.</summary>
    public string? Slug { get; }

    /// <summary>The devbook folder the target lives in, read from
    /// <see cref="Path"/>.</summary>
    public DevbookFolder Folder { get; }

    /// <summary>The file name at the end of <see cref="Path"/>.</summary>
    public string FileName { get; }

    /// <summary>Whether this addresses a chapter rather than the whole file.</summary>
    public bool IsChapter => Slug is not null;

    /// <summary>Whether this addresses a file rather than one of its chapters.</summary>
    public bool IsFile => Slug is null;

    /// <summary>
    /// Short display text: the file's name without its extension, or — for a
    /// chapter — the slug read back as words. A metadata strip that printed the
    /// full path of every reference would be mostly punctuation; the full form
    /// stays on <see cref="Raw"/> for the tooltip and the link target.
    /// </summary>
    public string Label => Slug is null
        ? StripExtension(FileName)
        : Slug.Replace('-', ' ');

    /// <summary>
    /// The reference in words, for prose: the file's name and, for a chapter, its
    /// section — <c>12-glossary.md#terms</c> reads "Glossary › Terms". The ordering
    /// number a file name opens with goes, unless it is the whole name; the full path
    /// stays on <see cref="Raw"/> for the tooltip.
    /// </summary>
    public string Name
    {
        get
        {
            var stem = KindFileOwner() ?? StripExtension(FileName);
            var file = Words(OrderingPrefix().Replace(stem, string.Empty));
            if (file.Length == 0) file = stem;

            return Slug is { Length: > 0 } slug ? $"{file} › {Words(slug)}" : file;
        }
    }

    [GeneratedRegex(@"^\d+(?:\.\d+)*[-_. ]+", RegexOptions.CultureInvariant)]
    private static partial Regex OrderingPrefix();

    /// <summary>File names that say what kind of file this is rather than what it
    /// is about: every bounded context keeps a <c>domain.md</c>, so two references
    /// to two contexts would read the same.</summary>
    private static readonly string[] KindFiles = ["domain", "index", "readme"];

    /// <summary>The folder a kind file belongs to, when it sits in one below its
    /// devbook folder's root; <see langword="null"/> otherwise, so the file keeps
    /// its own name — a root <c>domain.md</c> is the folder's own.</summary>
    private string? KindFileOwner()
    {
        if (!KindFiles.Contains(StripExtension(FileName), StringComparer.OrdinalIgnoreCase)) return null;

        var segments = Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3) return null;

        var owner = segments[^2];
        var above = segments[^3];
        return owner.StartsWith('.') || string.Equals(above, ".devbook", StringComparison.OrdinalIgnoreCase)
            ? null
            : owner;
    }

    /// <summary>A file or slug spelling read back as words: separators become
    /// spaces and the first letter is raised, the rest left as written.</summary>
    private static string Words(string spelling)
    {
        var words = string.Join(' ', spelling.Split(['-', '_', ' '], StringSplitOptions.RemoveEmptyEntries));
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }

    /// <summary>
    /// Reads a reference, or returns <see langword="null"/> when there is nothing
    /// addressable there. Splits on the <em>first</em> <c>#</c>: everything after
    /// it belongs to the slug, so a heading whose own slug contains a hyphen or a
    /// second hash still resolves to one chapter.
    /// </summary>
    public static DevbookReference? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var text = Unquote(raw);
        if (text.Length == 0) return null;

        var hash = text.IndexOf('#');
        if (hash < 0) return new DevbookReference(text, text, null);

        var path = text[..hash].Trim();
        if (path.Length == 0) return null;

        // A trailing `#` with nothing after it addresses no chapter. Keeping it
        // as an empty slug would make the reference read as a chapter that does
        // not exist rather than as the file it plainly points at.
        var slug = text[(hash + 1)..].Trim();
        return new DevbookReference(text, path, slug.Length == 0 ? null : slug);
    }

    /// <summary>
    /// The same reading, refused unless the text is unmistakably a reference to a
    /// knowledge file: a known devbook folder at the front, <c>.md</c> at the end, and
    /// no whitespace. Stricter than <see cref="Parse"/>, which reads a metadata field,
    /// because a code span in prose is as often a command or a type name as a path.
    /// </summary>
    public static DevbookReference? ParseDevbookPath(string? raw)
    {
        if (Parse(raw) is not { } reference) return null;
        if (reference.Folder is DevbookFolder.Unknown) return null;

        return MarkdownFile(reference);
    }

    /// <summary>The reference when it names a Markdown file and nothing else, else null.</summary>
    private static DevbookReference? MarkdownFile(DevbookReference reference)
    {
        if (!reference.Path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        // `.domain/naming.md and .domain/model.md` clears both tests above and is
        // two references written as one span, which is a link to neither.
        return reference.Raw.Any(char.IsWhiteSpace) ? null : reference;
    }

    /// <summary>
    /// The same reading, for text written relative to the document it appears in, as a
    /// prose link is (<c>../work/domain.md#task</c>). It refuses what
    /// <see cref="ParseDevbookPath(string?)"/> refuses; a target already opening with a
    /// section's folder is left alone, and an anchor alone addresses <paramref name="fromDocument"/>.
    /// A relative target that resolves outside a devbook section, or outside the repository
    /// (<c>assets/diagram.png</c>, <c>../../..</c>), reads as null, unless it is a Markdown
    /// file in <paramref name="reviewFolder"/>.
    /// </summary>
    /// <param name="raw">The target as authored, rooted or relative.</param>
    /// <param name="fromDocument">The repository-relative path of the document the target
    /// was written in, in a devbook folder or not; without it a relative target resolves
    /// to nothing rather than to a guess.</param>
    /// <param name="reviewFolder">The review folder the document is read in, repository-relative:
    /// a Markdown file inside it is addressable too, with <see cref="Folder"/> unknown. Null
    /// for a document read in a devbook section.</param>
    public static DevbookReference? ParseDevbookPath(string? raw, string? fromDocument, string? reviewFolder = null)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var text = Unquote(raw);

        // A colon is a scheme, and a scheme is somebody else's destination. No
        // knowledge path has ever contained one, so this is a cheaper and blunter
        // rule than the renderer's allow-list and refuses the same things: an
        // `https:` link stays the anchor it is, and a `javascript:` one stays the
        // text the renderer already refuses to navigate to.
        if (text.Contains(':', StringComparison.Ordinal)) return null;

        var hash = text.IndexOf('#');
        var target = hash < 0 ? text : text[..hash];
        var slug = hash < 0 ? string.Empty : text[(hash + 1)..];

        // Nothing before the `#`: the author is naming a heading of the document
        // they are writing in, so the document is the path.
        var resolved = target.Trim().Length == 0
            ? Normalize(fromDocument)
            : Resolve(target, fromDocument);

        // A store may name its documents in the root layout's spelling
        // (.domain/work/x.md) while the folder actually sits at
        // .devbook/domain, where a relative link to a neighbouring folder is
        // written ../../arc42/… rather than ../../.arc42/…. Walked from the
        // spelling the store used, that lands outside every section; walked from
        // where the file really is, it lands in one.
        if ((resolved is null || DevbookFolders.FromPath(resolved) is DevbookFolder.Unknown)
            && target.Trim().Length > 0
            && DevbookLayoutSpelling(fromDocument) is { } nested
            && Resolve(target, nested) is { } fromNested
            && DevbookFolders.FromPath(fromNested) is not DevbookFolder.Unknown)
        {
            resolved = fromNested;
        }

        if (resolved is null) return null;

        var address = slug.Trim().Length == 0 ? resolved : $"{resolved}#{slug}";

        return ReviewFolderPath.Contains(reviewFolder, resolved) && Parse(address) is { } reference
            ? MarkdownFile(reference)
            : ParseDevbookPath(address);
    }

    /// <summary>
    /// The repository-relative path a target names, or <see langword="null"/> when
    /// it names none.
    ///
    /// <para>Walked segment by segment rather than handed to
    /// <see cref="System.IO.Path"/>: these are repository paths and they must read
    /// the same on every platform, and <c>Path.GetFullPath</c> would answer with
    /// the machine's own root for a target that climbed past this one.</para>
    /// </summary>
    private static string? Resolve(string target, string? fromDocument)
    {
        var forward = target.Replace('\\', '/').Trim();

        // Already rooted at a section — today's reading, and the one form that
        // needs no document to make sense of it.
        if (DevbookFolders.FromPath(forward) is not DevbookFolder.Unknown) return Normalize(forward);

        // `./` is dropped first, before anything is asked about the first segment,
        // and the question below is why the order matters: `./.github/x.md` and
        // `.github/x.md` are the same target, and asking while the marker is still
        // there would let the one spelling walk into the chapter's folder that the
        // other is refused for.
        while (forward.StartsWith("./", StringComparison.Ordinal)) forward = forward[2..];

        // Rooted at the repository rather than at the document, which is the same
        // walk from an empty starting point.
        var segments = forward.StartsWith('/') || OpensWithDotFolder(forward)
            ? []
            : DirectorySegments(fromDocument);
        if (segments is null) return null;

        foreach (var segment in forward.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;

            if (segment == "..")
            {
                // Above the repository root there is nothing this product can
                // address, so a target that keeps climbing resolves to nothing
                // rather than to whatever happens to be up there.
                if (segments.Count == 0) return null;
                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? null : string.Join('/', segments);
    }

    /// <summary>
    /// Whether the target opens with the name of a dot folder (<c>.github</c>,
    /// <c>.agents</c>), which means it is rooted at the repository and not at the
    /// document. <c>./</c> and <c>../</c> name no folder, so a segment of dots alone
    /// does not count; walked against the chapter, <c>.github/…</c> in a <c>.design</c>
    /// chapter would become a followable link to <c>.design/.github/…</c>.
    /// </summary>
    private static bool OpensWithDotFolder(string path)
    {
        var end = path.IndexOf('/');
        var segment = end < 0 ? path : path[..end];

        return segment.Length > 1 && segment[0] == '.' && !segment.All(character => character == '.');
    }

    /// <summary>The folders a document sits in, innermost last, or
    /// <see langword="null"/> when no document was given — which is the answer that
    /// makes a relative target unresolvable rather than root-relative.</summary>
    private static List<string>? DirectorySegments(string? documentPath)
    {
        if (Normalize(documentPath) is not { } normalized) return null;

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();

        // The document's own file name is not a folder to resolve against.
        if (segments.Count > 0) segments.RemoveAt(segments.Count - 1);

        return segments;
    }

    /// <summary>The same document in the devbook layout's spelling —
    /// <c>.domain/work/domain.md</c> as <c>.devbook/domain/work/domain.md</c> — or
    /// <see langword="null"/> for a document not spelled against a root-level
    /// section folder.</summary>
    private static string? DevbookLayoutSpelling(string? documentPath)
    {
        if (Normalize(documentPath) is not { } normalized) return null;
        if (normalized.StartsWith(".devbook/", StringComparison.OrdinalIgnoreCase)) return null;
        if (DevbookFolders.FromPath(normalized) is DevbookFolder.Unknown or DevbookFolder.Backlog) return null;

        return ".devbook/" + normalized[1..];
    }

    /// <summary>One spelling for a repository path: forward slashes, and none of
    /// the leading <c>./</c> or <c>/</c> a hand-authored path picks up. The same
    /// leniency <see cref="DevbookFolders.FromPath"/> already grants, because a
    /// host carrying one of those is naming the same document and should not lose
    /// every link in the file for it.</summary>
    private static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        var forward = path.Replace('\\', '/').Trim();
        while (forward.StartsWith("./", StringComparison.Ordinal)) forward = forward[2..];
        forward = forward.TrimStart('/');

        return forward.Length == 0 ? null : forward;
    }

    /// <summary>The <c>Try</c> shape of <see cref="Parse"/>, for callers that
    /// keep unparseable entries rather than dropping them.</summary>
    public static bool TryParse(string? raw, out DevbookReference? reference)
    {
        reference = Parse(raw);
        return reference is not null;
    }

    /// <summary>Quotes are how a YAML inline list keeps a path with a comma or a
    /// colon in one piece; they are never part of the reference itself.</summary>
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

    /// <summary>Split by hand rather than through <see cref="System.IO.Path"/>:
    /// these paths are always <c>/</c>-separated repository paths, and they must
    /// read the same on every platform.</summary>
    private static string NameOf(string path)
    {
        var separator = path.LastIndexOfAny(['/', '\\']);
        return separator < 0 ? path : path[(separator + 1)..];
    }

    private static string StripExtension(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot <= 0 ? fileName : fileName[..dot];
    }
}
