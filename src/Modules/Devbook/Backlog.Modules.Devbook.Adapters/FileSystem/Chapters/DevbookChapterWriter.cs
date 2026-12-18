using Backlog.SharedKernel.Devbook;
using System.Text;
using System.Text.RegularExpressions;

using Backlog.Modules.Devbook.Chapters;
namespace Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;

/// <summary>
/// Writes an edited devbook chapter back over its source <c>.md</c> file, whole.
/// <para>
/// The line endings, final newline and byte-order mark are the file's, so a one-line edit
/// is a one-line diff. The write is atomic (temp sibling, then a replacing swap): the
/// surface saves on a debounce while somebody types, and a torn chapter is lost work.
/// </para>
/// </summary>
public sealed class DevbookChapterWriter
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly byte[] Utf8ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Writes <paramref name="rawText"/> over the chapter, reconciling the one
    /// field a concurrent status write could have moved underneath it.
    /// </summary>
    /// <param name="chapter">Which chapter, and the root it may not leave.</param>
    /// <param name="rawText">The whole chapter as the editor holds it.</param>
    /// <param name="baseline">The status of every <c>meta</c> fence as the buffer was
    /// loaded; without it "still says draft" and "changed to draft" are the same string.</param>
    /// <returns>The text written and the statuses it carries, so the caller can keep its
    /// buffer and baseline in step with the file.</returns>
    public async Task<DevbookChapterWriteResult> WriteAsync(
        DevbookChapterRef chapter,
        string rawText,
        DevbookChapterStatus? baseline = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chapter);
        ArgumentNullException.ThrowIfNull(rawText);
        cancellationToken.ThrowIfCancellationRequested();

        // Checked again here regardless of what the resolver decided. A ref is a
        // plain record anybody can construct, and this is the last place before
        // a file is replaced.
        var filePath = DevbookChapterPaths.ResolveWithin(chapter.RootPath, chapter.RelativePath)
            ?? throw new InvalidOperationException($"Devbook chapter path escapes the devbook root: {chapter.RelativePath}");

        // The same last-place reasoning, for the same reason. A chapter read out
        // of a branch snapshot is a copy of a commit: writing it would succeed,
        // look like it worked, and be gone at the next fetch. The panels do not
        // offer the edit at all, so reaching here means a caller built its own
        // ref — and silently discarding somebody's work is the one outcome worth
        // throwing over.
        if (!chapter.CanEdit)
        {
            throw new InvalidOperationException(
                $"Devbook chapter is read-only because it was read from a branch snapshot: {chapter.RelativePath}");
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Devbook chapter file was not found: {chapter.RelativePath}", filePath);
        }

        // Bytes rather than text: a byte-order mark is not part of the decoded
        // string, so reading the file as text is reading it with one of the
        // details that has to survive the write already discarded.
        var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false);
        var byteOrderMark = StartsWithUtf8ByteOrderMark(bytes);
        var offset = byteOrderMark ? Utf8ByteOrderMark.Length : 0;
        var original = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);

        var newline = DominantNewline(original);
        var originalEndedWithNewline = original.EndsWith('\n');

        // A leading U+FEFF in the buffer is the mark round-tripped as a character
        // by something upstream rather than content: whether the file carries one
        // is decided from its bytes and nowhere else.
        var body = DevbookChapterStatusText.ToLineFeeds(rawText.TrimStart('\uFEFF'));
        var merged = MergeStatuses(body, original, baseline, FolderOf(chapter));

        // Translated and re-terminated rather than split into lines and joined
        // with the file's newline: string.Join drops the trailing newline that
        // the last empty line stands for, and it does it silently, so every
        // chapter ever saved would lose its final newline exactly once.
        var text = merged.Replace("\n", newline, StringComparison.Ordinal);
        text = WithFinalNewlineConvention(text, newline, originalEndedWithNewline);

        await WriteAtomicallyAsync(filePath, text, byteOrderMark, cancellationToken).ConfigureAwait(false);

        return new DevbookChapterWriteResult(text, DevbookChapterStatus.Read(text));
    }

    /// <summary>
    /// Three-way merge on <c>status:</c> alone, per <c>meta</c> fence paired by owning
    /// heading: a status write and a body debounce race on one file with no lock.
    /// Disk wins a fence only while the text still carries the baseline; a disk fence
    /// whose heading the buffer lacks (renamed here) is dropped, and a status disk removed
    /// is removed from the buffer. A merged status goes through the folder's rules.
    /// </summary>
    /// <remarks>Per-field last-write-wins: .devbook/arc42/08-crosscutting-concepts.md#storage-and-sync
    /// Folder rules: .devbook/domain/devbook/model.md#chapter-metadata-the-panels-read</remarks>
    private static string MergeStatuses(string body, string onDisk, DevbookChapterStatus? baseline, DevbookFolder folder)
    {
        var onDiskStatuses = DevbookChapterStatus.Read(onDisk);
        var inText = DevbookChapterStatus.Read(body);
        var merged = body;

        foreach (var (heading, onDiskValue) in onDiskStatuses.ByHeading)
        {
            var textStillCarriesBaseline = Matches(inText.For(heading), baseline?.For(heading));
            var diskHasMoved = !Matches(onDiskValue, baseline?.For(heading));

            if (textStillCarriesBaseline && diskHasMoved)
            {
                merged = DevbookChapterStatusText.WithStatus(merged, heading, onDiskValue, folder);
            }
        }

        if (baseline is null) return merged;

        var onDiskLines = DevbookChapterStatusText.ToLineFeeds(onDisk);
        foreach (var (heading, baselineValue) in baseline.ByHeading)
        {
            var diskRemovedIt = onDiskStatuses.For(heading) is null && DevbookChapterStatusText.HasFence(onDiskLines, heading);
            var textStillCarriesBaseline = Matches(inText.For(heading), baselineValue);

            if (diskRemovedIt && textStillCarriesBaseline)
            {
                merged = DevbookChapterStatusText.WithoutStatus(merged, heading, folder);
            }
        }

        return merged;
    }

    /// <summary>
    /// Which devbook folder the chapter belongs to, from the area key the ref
    /// carries — <c>arc42</c>, <c>domain</c>, <c>design</c>. Its relative path
    /// cannot say: it is spelled beneath the area's root, with no area prefix. An
    /// area that is not a devbook folder — <c>instructions</c> — is
    /// <see cref="DevbookFolder.Unknown"/>, where no folder rule applies.
    /// </summary>
    private static DevbookFolder FolderOf(DevbookChapterRef chapter) =>
        DevbookFolders.FromPath($".{chapter.AreaKey.Trim().TrimStart('.')}/");

    private static bool Matches(string? left, string? right) =>
        string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool StartsWithUtf8ByteOrderMark(byte[] bytes) =>
        bytes.Length >= Utf8ByteOrderMark.Length && bytes.AsSpan(0, Utf8ByteOrderMark.Length).SequenceEqual(Utf8ByteOrderMark);

    /// <summary>
    /// The line ending the file is written in: whichever of the two it already
    /// uses for most of its lines.
    /// <para>
    /// The majority, so one pasted CRLF line does not turn a whole chapter over; a mixed file
    /// is normalized to its majority, since the editor's buffer keeps no per-line endings.
    /// </para>
    /// </summary>
    private static string DominantNewline(string original)
    {
        var carriageReturnLineFeeds = CountCarriageReturnLineFeeds(original);
        var bareLineFeeds = original.Count(character => character == '\n') - carriageReturnLineFeeds;

        if (carriageReturnLineFeeds > bareLineFeeds) return "\r\n";
        if (bareLineFeeds > carriageReturnLineFeeds) return "\n";

        // A tie is a file with no convention to preserve — including a file with
        // no newline in it at all. The first newline decides, because that is the
        // one an editor reports as the file's style; with none, line feeds, which
        // is what the repository stores.
        var first = original.IndexOf('\n');
        return first > 0 && original[first - 1] == '\r' ? "\r\n" : "\n";
    }

    private static int CountCarriageReturnLineFeeds(string text)
    {
        var count = 0;
        for (var i = text.IndexOf("\r\n", StringComparison.Ordinal); i >= 0; i = text.IndexOf("\r\n", i + 2, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// The text with the file's own habit about a final newline applied to it, and
    /// nothing else about its ending touched.
    /// <para>
    /// A file ending with a newline keeps one; one ending without loses a single trailing
    /// newline (what an editing surface adds), never two. Trailing blank lines are the author's.
    /// </para>
    /// </summary>
    private static string WithFinalNewlineConvention(string text, string newline, bool originalEndedWithNewline)
    {
        if (originalEndedWithNewline)
        {
            return text.EndsWith(newline, StringComparison.Ordinal) ? text : text + newline;
        }

        if (!text.EndsWith(newline, StringComparison.Ordinal)) return text;

        var withoutFinalNewline = text[..^newline.Length];
        return withoutFinalNewline.EndsWith(newline, StringComparison.Ordinal) ? text : withoutFinalNewline;
    }

    /// <summary>Written beside the chapter and swapped in, so a reader either
    /// sees the previous chapter or the new one. The temp file is a sibling rather
    /// than a temp-folder file because a move across volumes is a copy, and a copy
    /// is the non-atomic thing this is avoiding.</summary>
    private static async Task WriteAtomicallyAsync(string filePath, string text, bool byteOrderMark, CancellationToken cancellationToken)
    {
        var tempPath = filePath + ".backlog-tmp-" + Guid.NewGuid().ToString("N")[..8];

        try
        {
            await File.WriteAllTextAsync(tempPath, text, byteOrderMark ? Utf8WithBom : Utf8WithoutBom, cancellationToken).ConfigureAwait(false);
            ReplaceInPlace(tempPath, filePath);
        }
        catch
        {
            // The caller still gets the failure; what it must not also get is a
            // half-written sibling left in the devbook folder. In the instructions
            // area, whose menu lists every file it finds rather than only *.md, it
            // would be offered as a chapter; in the four dotted areas nothing in the
            // app would ever show it, and it would simply sit in git status beside
            // the chapter, in somebody's repository, until they wondered what it was.
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            throw;
        }
    }

    /// <summary>
    /// Puts the temp file in the chapter's place with <see cref="File.Replace(string, string, string)"/>
    /// rather than a move, so the chapter keeps its own access control list, attributes and
    /// creation time.
    /// </summary>
    private static void ReplaceInPlace(string tempPath, string filePath)
    {
        try
        {
            File.Replace(tempPath, filePath, destinationBackupFileName: null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // Replace wants both files on one volume, a file system that supports
            // it, and the destination still there. When one of those stops being
            // true the atomic move is still the right write — what is lost is the
            // destination's metadata, not the chapter.
            File.Move(tempPath, filePath, overwrite: true);
        }
    }
}

/// <summary>What ended up on disk: the exact text written, and the statuses it
/// carries after the merge. Handed back so a buffer that lost a status race can
/// adopt the reconciled text instead of re-proposing the stale one on the next
/// keystroke.</summary>
public sealed record DevbookChapterWriteResult(string Text, DevbookChapterStatus Status);

/// <summary>
/// The <c>status:</c> value of every <c>meta</c> fence in a chapter, keyed by the
/// heading that owns it.
/// <para>
/// Per fence, because panels address sections inside a chapter (<c>document.md#slug</c>,
/// <c>.tech/layer.md#slug</c>); keyed by heading slug, not position, because position is
/// what an edit destroys.
/// </para>
/// </summary>
public sealed class DevbookChapterStatus
{
    private readonly List<KeyValuePair<string, string>> _byHeading;

    private DevbookChapterStatus(List<KeyValuePair<string, string>> byHeading) => _byHeading = byHeading;

    /// <summary>A chapter with no status anywhere in it, which is also what an
    /// empty buffer reads as.</summary>
    internal static DevbookChapterStatus None { get; } = new([]);

    /// <summary>Reads the statuses out of a chapter's markdown. This is how a
    /// caller takes the baseline it will hand back to
    /// <see cref="DevbookChapterWriter.WriteAsync"/>.</summary>
    public static DevbookChapterStatus Read(string? markdown) => DevbookChapterStatusText.ReadStatuses(markdown);

    /// <summary>Built by the reader below, which is the only thing that knows
    /// how to find a fence and whose heading it is under.</summary>
    internal static DevbookChapterStatus Of(List<KeyValuePair<string, string>> byHeading) =>
        byHeading.Count == 0 ? None : new DevbookChapterStatus(byHeading);

    internal bool IsEmpty => _byHeading.Count == 0;

    /// <summary>Every status in the chapter, in the order the fences appear.</summary>
    internal IReadOnlyList<KeyValuePair<string, string>> ByHeading => _byHeading;

    /// <summary>The chapter's own status: the first fence in the file, which is the
    /// one under its title.</summary>
    internal string? Chapter => _byHeading.Count == 0 ? null : _byHeading[0].Value;

    /// <summary>The status under one heading, or null when that heading has no
    /// fence — or is not in this text at all, which for a merge is the same
    /// answer.</summary>
    internal string? For(string heading)
    {
        foreach (var (candidate, value) in _byHeading)
        {
            if (string.Equals(candidate, heading, StringComparison.OrdinalIgnoreCase)) return value;
        }

        return null;
    }
}

/// <summary>
/// Reading and rewriting the one metadata field a chapter write has to reason about.
/// Fences, headings and slugs are <see cref="DevbookHeadingDocument"/>'s
/// (<see cref="DevbookHeadingDocument.Slug"/>), so this merge finds the fence it wrote.
/// The decision-record rule is shared with the fence writers, so a merge never writes
/// back a record a status change deleted.
/// </summary>
internal static class DevbookChapterStatusText
{
    private static readonly Regex Heading = new("^(#{1,6})[ \\t]+(.+?)\\s*$", RegexOptions.Compiled);

    internal static string ToLineFeeds(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>The status in every <c>meta</c> fence, keyed by the heading that
    /// owns it.</summary>
    internal static DevbookChapterStatus ReadStatuses(string? markdown)
    {
        if (string.IsNullOrEmpty(markdown)) return DevbookChapterStatus.None;

        var lines = ToLineFeeds(markdown).Split('\n');
        var statuses = new List<KeyValuePair<string, string>>();

        foreach (var fence in MetaFences(lines))
        {
            if (fence.StatusLine < 0) continue;

            var value = lines[fence.StatusLine].Trim()["status:".Length..].Trim();
            if (value.Length == 0) continue;
            if (statuses.Any(entry => string.Equals(entry.Key, fence.Heading, StringComparison.OrdinalIgnoreCase))) continue;

            statuses.Add(new KeyValuePair<string, string>(fence.Heading, value));
        }

        return DevbookChapterStatus.Of(statuses);
    }

    /// <summary>
    /// The same text with <paramref name="status"/> in the <c>meta</c> fence under
    /// <paramref name="heading"/>, inserting the line or the whole fence when there is none,
    /// and changing nothing when the heading is gone. Split and joined on <c>'\n'</c> only:
    /// the caller normalized to line feeds. A resting value is <see cref="WithoutStatus"/>
    /// instead, and in <c>domain/</c> a decision record that cannot stand beside
    /// <paramref name="status"/> leaves the fence.
    /// </summary>
    /// <remarks>Folder rules: .devbook/domain/devbook/model.md#chapter-metadata-the-panels-read</remarks>
    internal static string WithStatus(string lineFeedText, string heading, string status, DevbookFolder folder = DevbookFolder.Unknown)
    {
        if (DevbookSchema.IsResting(folder, status)) return WithoutStatus(lineFeedText, heading, folder);

        var lines = lineFeedText.Split('\n').ToList();
        var owned = OwnedFence(lines, heading);

        if (owned is { } fence)
        {
            if (fence.StatusLine >= 0)
            {
                var indent = lines[fence.StatusLine][..(lines[fence.StatusLine].Length - lines[fence.StatusLine].TrimStart().Length)];
                lines[fence.StatusLine] = $"{indent}status: {status}";
            }
            else
            {
                lines.Insert(fence.Open + 1, $"status: {status}");
            }

            if (DevbookSchema.AllowsDecisionRungs(folder))
            {
                DevbookHeadingDocument.RemoveFields(lines, fence.Open, DevbookHeadingDocument.RecordFieldsThatNoLongerStand(status));
            }

            return string.Join('\n', lines);
        }

        // The heading is here but has no fence: place one exactly where the status
        // writer would, directly under the heading, so a section that gains its
        // metadata this way is indistinguishable from one that gained it there.
        var headingLine = FindHeading(lines, heading);
        if (headingLine >= 0)
        {
            lines.InsertRange(headingLine + 1, [string.Empty, "```meta", $"status: {status}", "```"]);
            return string.Join('\n', lines);
        }

        // A status that belongs to no heading at all, in a chapter that has none
        // either: the file opens with its fence.
        if (heading.Length == 0)
        {
            lines.InsertRange(0, ["```meta", $"status: {status}", "```", string.Empty]);
            return string.Join('\n', lines);
        }

        // The heading this status was written against is not in the buffer, so
        // there is nowhere to put it that would still mean what it meant.
        return lineFeedText;
    }

    /// <summary>
    /// The same text with the <c>status</c> line under <paramref name="heading"/>
    /// deleted — and, in <c>domain/</c>, the decision record with it, since no
    /// status is not a rung. The fence stays even when that empties it, for the
    /// reason the index generator gives it: a heading carrying a <c>meta</c> block
    /// is an addressable chapter, and one without is not. Unchanged when the heading
    /// has no fence here, or its fence states nothing to remove.
    /// </summary>
    internal static string WithoutStatus(string lineFeedText, string heading, DevbookFolder folder = DevbookFolder.Unknown)
    {
        var lines = lineFeedText.Split('\n').ToList();
        if (OwnedFence(lines, heading) is not { } fence) return lineFeedText;

        var changed = false;
        if (fence.StatusLine >= 0)
        {
            lines.RemoveAt(fence.StatusLine);
            changed = true;
        }

        if (DevbookSchema.AllowsDecisionRungs(folder))
        {
            changed |= DevbookHeadingDocument.RemoveFields(lines, fence.Open, DevbookHeadingDocument.RecordFieldsThatNoLongerStand(null)) > 0;
        }

        return changed ? string.Join('\n', lines) : lineFeedText;
    }

    /// <summary>Whether <paramref name="heading"/> owns a <c>meta</c> fence in
    /// this text, whatever the fence states.</summary>
    internal static bool HasFence(string lineFeedText, string heading) =>
        OwnedFence(lineFeedText.Split('\n'), heading) is not null;

    /// <summary>The fence under <paramref name="heading"/>, or null when that
    /// heading has none — or is not in these lines at all.</summary>
    private static MetaFence? OwnedFence(IReadOnlyList<string> lines, string heading)
    {
        foreach (var fence in MetaFences(lines))
        {
            if (string.Equals(fence.Heading, heading, StringComparison.OrdinalIgnoreCase)) return fence;
        }

        return null;
    }

    /// <summary>
    /// Every <c>meta</c> fence in the text, with the heading that owns it: the nearest
    /// above. Only the first fence under a heading counts and only a <c>```meta</c> line
    /// opens one, agreeing with the fence writers and <see cref="DevbookHeadingDocument.FindFence"/>.
    /// </summary>
    private static List<MetaFence> MetaFences(IReadOnlyList<string> lines)
    {
        var fences = new List<MetaFence>();
        var heading = string.Empty;

        for (var i = 0; i < lines.Count; i++)
        {
            var match = Heading.Match(lines[i]);
            if (match.Success)
            {
                heading = DevbookHeadingDocument.Slug(match.Groups[2].Value.Trim());
                continue;
            }

            if (!string.Equals(lines[i].Trim(), "```meta", StringComparison.OrdinalIgnoreCase)) continue;

            var close = i + 1;
            var statusLine = -1;
            while (close < lines.Count && !lines[close].TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                if (statusLine < 0 && lines[close].TrimStart().StartsWith("status:", StringComparison.OrdinalIgnoreCase))
                {
                    statusLine = close;
                }

                close++;
            }

            fences.Add(new MetaFence(heading, i, statusLine));
            i = close;
        }

        return fences;
    }

    private static int FindHeading(IReadOnlyList<string> lines, string heading)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var match = Heading.Match(lines[i]);
            if (match.Success && string.Equals(DevbookHeadingDocument.Slug(match.Groups[2].Value.Trim()), heading, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>One <c>meta</c> fence: whose heading it is under, where it opens,
    /// and which line inside it carries the status — <c>-1</c> when none
    /// does.</summary>
    private readonly record struct MetaFence(string Heading, int Open, int StatusLine);
}
