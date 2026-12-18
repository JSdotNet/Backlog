namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>What <see cref="EntryTextMerge.Merge"/> made of two edits to one
/// entry. <paramref name="Overlapped"/> is true when both edits changed the same
/// lines differently, so the text holds both versions — or, where that line is the
/// title or the metadata line, only the reader's — and somebody has to look.</summary>
public sealed record EntryTextMergeResult(string Text, bool Overlapped);

/// <summary>
/// Carries a write somebody else made to an entry onto the reader's own edit of it: a line-wise
/// three-way merge of the entry text. An entry is saved whole, so an edit built on the older text
/// would otherwise erase the other writer's change. Lines one side only added around what the
/// other rewrote are carried onto the rewrite.
/// </summary>
/// <remarks>Rules: .devbook/domain/work/requirements.task.md#saving-one-task-from-two-places</remarks>
public static class EntryTextMerge
{
    /// <summary>The title line and the metadata line under it.</summary>
    private const int HeadLineCount = 2;

    public static EntryTextMergeResult Merge(string baseText, string ours, string theirs)
    {
        ArgumentNullException.ThrowIfNull(baseText);
        ArgumentNullException.ThrowIfNull(ours);
        ArgumentNullException.ThrowIfNull(theirs);

        var b = Lines(baseText);
        var o = Lines(ours);
        var t = Lines(theirs);

        if (o.SequenceEqual(b)) return new(theirs, false);
        if (t.SequenceEqual(b) || t.SequenceEqual(o)) return new(ours, false);

        var merged = new List<string>();
        var overlapped = false;

        // The title and metadata lines touch, so the anchors below would take a change
        // to each for one overlap. Their place says which is which: settle them by it.
        var (fromB, fromO, fromT) = (FromTitle(b), FromTitle(o), FromTitle(t));
        var head = HeadLinesInPlace(fromB, fromO, fromT);
        if (head > 0)
        {
            for (var line = 0; line < head; line++)
            {
                overlapped |= Resolve([fromB[line]], [fromO[line]], [fromT[line]], atHead: true, merged);
            }

            (b, o, t) = (fromB[head..], fromO[head..], fromT[head..]);
        }

        var oursAt = Match(b, o);
        var theirsAt = Match(b, t);

        int i = 0, x = 0, y = 0;

        while (true)
        {
            // The next base line both sides kept is an anchor; everything before
            // it on each side is one chunk to resolve.
            var j = i;
            while (j < b.Length && (oursAt[j] < 0 || theirsAt[j] < 0)) j++;

            var xEnd = j < b.Length ? oursAt[j] : o.Length;
            var yEnd = j < b.Length ? theirsAt[j] : t.Length;

            overlapped |= Resolve(b[i..j], o[x..xEnd], t[y..yEnd], atHead: i + head < HeadLineCount, merged);

            if (j >= b.Length) break;

            merged.Add(b[j]);
            i = j + 1;
            x = xEnd + 1;
            y = yEnd + 1;
        }

        return new(string.Join('\n', merged), overlapped);
    }

    /// <summary>How many of the title and metadata lines, from the top, stand in the same place
    /// in all three texts. A line that moved, down under an added one or up over deleted ones, is
    /// not in place, and neither is a metadata line that is not right under the title.</summary>
    private static int HeadLinesInPlace(string[] b, string[] o, string[] t)
    {
        var lines = HeadLineCount;
        foreach (var text in new[] { b, o, t })
        {
            if (string.IsNullOrWhiteSpace(text[0])) return 0;

            var at = Match(b, text);
            if (Moved(at, 0)) return 0;

            if (text.Length < HeadLineCount || !EntryTextParser.IsMetadataLine(text[1]) || Moved(at, 1)) lines = 1;
        }

        return lines;

        // Whether the base line kept at this place came from another one, or this base
        // line was kept somewhere else.
        static bool Moved(int[] at, int line)
        {
            var from = Array.IndexOf(at, line);
            return (from >= 0 && from != line) || (line < at.Length && at[line] >= 0 && at[line] != line);
        }
    }

    /// <summary>Appends one chunk's resolution and answers whether the two sides
    /// overlapped.</summary>
    private static bool Resolve(string[] b, string[] o, string[] t, bool atHead, List<string> merged)
    {
        var oursChanged = !o.SequenceEqual(b);
        var theirsChanged = !t.SequenceEqual(b);

        if (!theirsChanged || o.SequenceEqual(t))
        {
            merged.AddRange(o);
            return false;
        }

        if (!oursChanged)
        {
            merged.AddRange(t);
            return false;
        }

        // One side only added lines before or after the base lines it kept whole:
        // carry the addition onto the other side's rewrite.
        if (Surrounds(t, b, out var before, out var after))
        {
            merged.AddRange(before);
            merged.AddRange(o);
            merged.AddRange(after);
            return false;
        }

        if (Surrounds(o, b, out before, out after))
        {
            merged.AddRange(before);
            merged.AddRange(t);
            merged.AddRange(after);
            return false;
        }

        merged.AddRange(o);
        if (!atHead) merged.AddRange(t);
        return true;
    }

    /// <summary>Whether <paramref name="side"/> is <paramref name="b"/> with lines
    /// only added around it.</summary>
    private static bool Surrounds(string[] side, string[] b, out string[] before, out string[] after)
    {
        for (var k = 0; k + b.Length <= side.Length; k++)
        {
            if (side.AsSpan(k, b.Length).SequenceEqual(b))
            {
                before = side[..k];
                after = side[(k + b.Length)..];
                return true;
            }
        }

        before = after = [];
        return false;
    }

    /// <summary>For each base line, the index of the line the other text kept it
    /// as, or -1 — a longest common subsequence, so the matches only ever move
    /// forward.</summary>
    private static int[] Match(string[] b, string[] other)
    {
        var lengths = new int[b.Length + 1, other.Length + 1];
        for (var i = b.Length - 1; i >= 0; i--)
        {
            for (var j = other.Length - 1; j >= 0; j--)
            {
                lengths[i, j] = string.Equals(b[i], other[j], StringComparison.Ordinal)
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var at = new int[b.Length];
        Array.Fill(at, -1);

        int bi = 0, oi = 0;
        while (bi < b.Length && oi < other.Length)
        {
            if (string.Equals(b[bi], other[oi], StringComparison.Ordinal))
            {
                at[bi++] = oi++;
            }
            else if (lengths[bi + 1, oi] >= lengths[bi, oi + 1])
            {
                bi++;
            }
            else
            {
                oi++;
            }
        }

        return at;
    }

    /// <summary><paramref name="lines"/> without the blank ones above the title, which the
    /// grammar skips; a text of nothing but blank lines as it is.</summary>
    private static string[] FromTitle(string[] lines)
    {
        var title = Array.FindIndex(lines, line => !string.IsNullOrWhiteSpace(line));
        return title > 0 ? lines[title..] : lines;
    }

    private static string[] Lines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
}
