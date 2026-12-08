namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Removing the resolved remarks on a chapter at once — the panels'
/// "Remove resolved" and <c>devbook_remove_resolved_notes</c> alike, so the two
/// cannot disagree about which remarks go.
/// <para>
/// Composed from <see cref="IDevbookAnnotationStore.Delete"/> rather than a verb
/// of its own on the port, so every store and decorator behind it already does
/// the right thing: each removal is a tombstone that replicates, and raises
/// <see cref="IDevbookAnnotationStore.Changed"/> once per remark — a chapter's
/// handful.
/// </para>
/// </summary>
public static class DevbookResolvedRemarks
{
    /// <summary>
    /// Deletes each of <paramref name="remarks"/> that is live, typed into and
    /// resolved, and answers their ids in the order given. An open remark, a
    /// draft and a tombstone are left as they are; which chapter, branch and
    /// repository is the caller's choice of <paramref name="remarks"/>.
    /// </summary>
    public static IReadOnlyList<Guid> Remove(IDevbookAnnotationStore store, IEnumerable<DevbookAnnotation> remarks)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(remarks);

        var removed = remarks
            .Where(remark => remark is { IsLive: true, IsDraft: false, Resolved: true })
            .Select(remark => remark.Id)
            .Distinct()
            .ToList();

        foreach (var id in removed)
        {
            store.Delete(id);
        }

        return removed;
    }
}
