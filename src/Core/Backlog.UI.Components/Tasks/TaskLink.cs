namespace Backlog.UI.Components.Tasks;

/// <summary>
/// A row was dragged by its link handle and dropped on another row. What a dependency
/// means and where it is written down is the host's.
/// </summary>
/// <param name="Id">The row that was picked up: the one that now waits.</param>
/// <param name="DependsOnId">The row it was dropped on, which it now waits for.</param>
/// <remarks>
/// No <c>ApplyTo</c>, unlike <see cref="TaskMove"/>: a chain lives in the entry's own text,
/// so rewriting <see cref="TaskRow.DependsOn"/> here would only hand back rows to discard.
/// </remarks>
public sealed record TaskLink(string Id, string DependsOnId);

/// <summary>
/// What part a row plays in the link drag in flight; every row gets one while a link
/// drag is on, since the whole row is the drop target. Depends only on the two rows,
/// never on the pointer: that is <c>TaskItem.LinkArmed</c>, a separate axis.
/// </summary>
public enum TaskLinkRole
{
    /// <summary>No link drag in flight, or nobody listening for one. The row is
    /// the row it was before any of this existed.</summary>
    None,

    /// <summary>The row that was picked up: the one that will end up waiting.
    /// It is the payload rather than a place to drop anything, and it is the one
    /// row a link drag cannot land on.</summary>
    Source,

    /// <summary>Release here and the source row waits for this one.</summary>
    Target,

    /// <summary>Present, and it will not take the drop — it is finished, or the
    /// source row already waits for it. Refusing rather than falling back to a
    /// reorder: a reader who aimed a link at a row must not get a move out of
    /// it.</summary>
    Refused
}
