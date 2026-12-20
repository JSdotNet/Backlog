namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Replying to a remark — a Devbook panel's Reply and <c>devbook_post_note</c> with
/// <c>replyTo</c> alike. Composed from <see cref="IDevbookAnnotationStore.Find"/> and
/// <see cref="IDevbookAnnotationStore.Edit"/>, so a reply is an edit of the whole remark:
/// stamped later and replicated whole.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#remark (local ADR 0087 §8)</remarks>
public static class DevbookRemarkReplies
{
    /// <summary>
    /// Folds <paramref name="said"/> into the remark <paramref name="remarkId"/> as its last
    /// reply (<see cref="DevbookNoteReplies.Fold"/>), by <paramref name="by"/> at
    /// <paramref name="at"/> spelled through <see cref="DevbookTimestamp.Utc"/>, and answers
    /// the remark as stored. Its note, resolved state, kind, quote, anchor and earlier
    /// replies stay as they were.
    /// <para>
    /// Answers null and writes nothing when <paramref name="said"/> is blank, or when the
    /// store holds no live remark typed into by that id — unknown, a tombstone, a draft.
    /// Which remark a caller may reply to beyond that — its chapter, its branch — is the
    /// caller's to check.
    /// </para>
    /// </summary>
    /// <param name="by">Who replied: <see cref="DevbookLocalAuthor.Name"/> for the person,
    /// <see cref="DevbookLocalAuthor.AgentViaMcp"/> for an MCP write.</param>
    public static DevbookAnnotation? Append(IDevbookAnnotationStore store, Guid remarkId, string by, DateTimeOffset at, string said)
    {
        ArgumentNullException.ThrowIfNull(store);

        if (string.IsNullOrWhiteSpace(said)) return null;
        if (store.Find(remarkId) is not { IsLive: true, IsDraft: false } remark) return null;

        var folded = DevbookNoteReplies.Fold(remark.Body, by, DevbookTimestamp.Utc(at), said);
        store.Edit(remark.Id, folded);

        return store.Find(remark.Id) ?? remark with { Body = folded };
    }
}
