using Backlog.SharedKernel.Markdown;

namespace Backlog.UI.Components.Compare;

/// <summary>
/// The vocabulary the section-comparison feature speaks in: which change is
/// being looked at, which file, and what moved inside it. Everything here is data the
/// host has already computed; no component in this folder reads a repository or a file.
/// <para>
/// Named <em>compare</em>, never <em>diff</em>: it aligns sections by heading, never
/// lines (.devbook/architecture/05-building-block-view.md#content-editing).
/// </para>
/// </summary>
public enum ChangeKind
{
    /// <summary>Present on both sides and identical.</summary>
    Unchanged,

    /// <summary>Present only after.</summary>
    Added,

    /// <summary>Present only before.</summary>
    Removed,

    /// <summary>Present on both sides, and not the same.</summary>
    Changed
}

/// <summary>
/// One of the ranges at the top of the picker — "Committed", "Last commit",
/// "Uncommitted".
/// </summary>
/// <param name="Id">Identity within the picker's one id space. Scopes and
/// commits share it because exactly one thing is selected across both.</param>
/// <param name="Label">What the row is called.</param>
/// <param name="FileCount">How many files the range covers. Zero is a real,
/// selectable answer and not a reason to disable the row — see
/// <c>ChangeScopePicker</c>.</param>
public sealed record ChangeScope(string Id, string Label, int FileCount);

/// <summary>
/// One commit under the picker's divider.
/// </summary>
/// <param name="Id">Identity within the picker's one id space.</param>
/// <param name="ShortSha">The abbreviated hash, first in the row as its identity.</param>
/// <param name="Subject">The commit's first line.</param>
/// <param name="Age">How long ago, already written out — "36m ago". A string, not a
/// timestamp: a relative time computed here would go stale on screen.</param>
public sealed record ChangeCommit(string Id, string ShortSha, string Subject, string Age);

/// <summary>
/// One file in the selected scope, with what happened to it.
/// </summary>
/// <param name="Path">The full path — the row's identity and the host's selection key.</param>
/// <param name="Name">The file name, shown on the row's first line.</param>
/// <param name="Directory">The folders above it; null for a file at the root.</param>
/// <param name="Kind">Added, Removed or Changed; never renamed, since only heading
/// renames are detected.</param>
/// <param name="AddedSections">How many sections or blocks are new.</param>
/// <param name="RemovedSections">How many are gone.</param>
/// <param name="ChangedSections">How many were edited.</param>
public sealed record ChangedFile(
    string Path,
    string Name,
    string? Directory,
    ChangeKind Kind,
    int AddedSections,
    int RemovedSections,
    int ChangedSections);

/// <summary>
/// One block, on one or both sides of the comparison.
/// </summary>
/// <param name="Kind">What happened to it; <see cref="ChangeKind.Changed"/> means both
/// sides are present and differ.</param>
/// <param name="Before">The block as it was, or empty when it is new.</param>
/// <param name="After">The block as it is, or empty when it is gone.</param>
/// <remarks>Each list holds 0 or 1 blocks; a list so a <c>MarkdownView</c> takes it
/// without a wrapper array per render.</remarks>
public sealed record ComparedBlock(
    ChangeKind Kind,
    IReadOnlyList<MdBlock> Before,
    IReadOnlyList<MdBlock> After);

/// <summary>
/// One section of the document — a heading, its own prose, and the sections
/// written under it — aligned across the two versions.
/// </summary>
/// <param name="HeadingPath">The headings above and including this one, so a host can
/// address a section without walking the tree. Not printed: a changed section is never
/// folded away, so its nesting is always on screen.</param>
/// <param name="Level">The heading level, 1-6; 0 for the synthetic root holding the preamble.</param>
/// <param name="BeforeHeading">The heading text as it was, or null when the section is new.</param>
/// <param name="AfterHeading">The heading text as it is, or null when the section is gone.</param>
/// <param name="Kind">What happened to <em>the heading</em> only; changes beneath it are in
/// <paramref name="Blocks"/> and <paramref name="Children"/>.</param>
/// <param name="Blocks">This section's own prose — the blocks before its first child
/// heading — aligned block by block.</param>
/// <param name="Children">The sections written under this one, aligned as siblings.</param>
public sealed record ComparedSection(
    IReadOnlyList<string> HeadingPath,
    int Level,
    string? BeforeHeading,
    string? AfterHeading,
    ChangeKind Kind,
    IReadOnlyList<ComparedBlock> Blocks,
    IReadOnlyList<ComparedSection> Children)
{
    /// <summary>
    /// True when this section, its own prose and everything under it is
    /// <see cref="ChangeKind.Unchanged"/>: the one predicate the collapse rule is
    /// written against.
    /// </summary>
    /// <remarks>Computed, not stored, so a <c>with</c> expression can never leave it
    /// disagreeing with the data.</remarks>
    public bool IsWhollyUnchanged =>
        Kind == ChangeKind.Unchanged
        && Blocks.All(block => block.Kind == ChangeKind.Unchanged)
        && Children.All(child => child.IsWhollyUnchanged);

    /// <summary>The heading to show: what it says now, falling back to what it
    /// said before for a section that was removed.</summary>
    public string? Heading => AfterHeading ?? BeforeHeading;
}
