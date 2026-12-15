namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// What a chapter's remarks add up to: how many are open and how many resolved — the
/// two numbers the Devbook menu's mark beside a page is drawn from.
/// <para>
/// A remark counts once it is live and typed. A draft — opened and never written into —
/// is the read view's own business until it holds a word, and a deleted remark's
/// tombstone is only kept so the deletion replicates; neither is a remark anyone
/// left on the page.
/// </para>
/// </summary>
public readonly record struct DevbookRemarkTally(int Open, int Resolved)
{
    /// <summary>No remarks at all.</summary>
    public static DevbookRemarkTally None => default;

    /// <summary>Whether there is nothing to mark.</summary>
    public bool IsNone => Open == 0 && Resolved == 0;

    /// <summary>The open and resolved remarks among <paramref name="remarks"/>.</summary>
    public static DevbookRemarkTally Of(IEnumerable<DevbookAnnotation> remarks)
    {
        ArgumentNullException.ThrowIfNull(remarks);

        var open = 0;
        var resolved = 0;
        foreach (var remark in remarks)
        {
            if (!remark.IsLive || remark.IsDraft) continue;

            if (remark.Resolved) resolved++;
            else open++;
        }

        return new DevbookRemarkTally(open, resolved);
    }

    public static DevbookRemarkTally operator +(DevbookRemarkTally left, DevbookRemarkTally right) =>
        new(left.Open + right.Open, left.Resolved + right.Resolved);
}
