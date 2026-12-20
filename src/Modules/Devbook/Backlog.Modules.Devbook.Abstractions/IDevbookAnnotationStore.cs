namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Where a person's remarks on Devbook chapters are kept — one port for the panels,
/// the file store and the replication; synchronous and in memory once loaded. The panel
/// verbs (<see cref="Add"/>, <see cref="Edit"/>, <see cref="SetResolved"/>,
/// <see cref="Delete"/>) stamp <c>UpdatedAt</c> from the store's clock; <see cref="Apply"/>
/// writes a replicated document exactly as it arrived.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#remark (local ADR 0087 §8)</remarks>
public interface IDevbookAnnotationStore
{
    /// <summary>Raised after any write, on whichever thread wrote. A panel
    /// subscribing to it has to marshal; replication is the one writer that is
    /// never on the renderer's thread.</summary>
    event Action? Changed;

    /// <summary>The live remarks on one chapter, drafts included, oldest first,
    /// left on <paramref name="branch"/> — null or blank for the default branch. An
    /// unscoped chapter is answered under the empty alias.</summary>
    IReadOnlyList<DevbookAnnotation> List(string? repositoryAlias, string chapterPath, string? branch = null);

    /// <summary>One remark by id, tombstone or not, or null. Replication asks
    /// this to decide whether an arriving version is newer.</summary>
    DevbookAnnotation? Find(Guid id);

    /// <summary>A fresh, empty remark against one block — a draft the read view
    /// opens straight into its textarea.
    /// <para>
    /// <paramref name="blockHash"/> is the digest of the block when clicked, optional
    /// (none means index-only anchoring); <paramref name="kind"/> a comment unless said;
    /// <paramref name="branch"/> null for the default branch; <paramref name="quote"/> the
    /// selected passage, shaped by <see cref="DevbookAnnotation.QuoteOf"/> and never changed.
    /// </para>
    /// </summary>
    DevbookAnnotation Add(
        string? repositoryAlias,
        string chapterPath,
        int blockIndex,
        string author,
        string? blockHash = null,
        DevbookAnnotationKind kind = DevbookAnnotationKind.Comment,
        string? branch = null,
        string? quote = null);

    /// <summary>Replaces the body. A no-op for an id the store does not hold.</summary>
    void Edit(Guid id, string body);

    /// <summary>Marks a remark dealt with, or not. A resolved remark stays
    /// visible and quiet rather than disappearing.</summary>
    void SetResolved(Guid id, bool resolved);

    /// <summary>
    /// Takes a remark away. A draft is removed outright — it never left this
    /// machine, so there is nothing anywhere else to tell — and anything else
    /// becomes a tombstone, because a deletion has to replicate and a row that is
    /// simply gone cannot.
    /// </summary>
    void Delete(Guid id);

    /// <summary>Writes a document as replication hands it over, tombstone or
    /// live, stamps and all. Nothing here decides whether it should win; the
    /// merge did.</summary>
    void Apply(DevbookAnnotation replicated);

    /// <summary>
    /// Writes each of <paramref name="imported"/> whose id the store does not hold
    /// at all — live, draft or tombstone — exactly as given, stamps included, and
    /// answers how many it wrote: the one-time import of a repository's open
    /// <c>annotation</c> fences. <see cref="Changed"/> is raised once when anything was
    /// written; it is not <see cref="Apply"/>, so no "left elsewhere" alert follows.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/domain.invariants.md#invariant-an-import-never-overwrites-a-remark-the-store-holds</remarks>
    int ImportIfAbsent(IReadOnlyList<DevbookAnnotation> imported);

    /// <summary>
    /// Everything this machine has changed strictly after <paramref name="watermark"/>,
    /// tombstones included and drafts excluded, ordered by <c>UpdatedAt</c> —
    /// what a push selects. Across every repository, because the watermark is
    /// the device's rather than a repository's.
    /// </summary>
    IReadOnlyList<DevbookAnnotation> ListChangedSince(DateTimeOffset watermark);
}
