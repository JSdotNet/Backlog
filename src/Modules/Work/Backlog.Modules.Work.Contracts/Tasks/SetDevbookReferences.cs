namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>SetDevbookReferences</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>SetDevbookReferencesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetDevbookReferences
{
    /// <summary>
    /// Points a task at the Devbook pages and chapters it is about, replacing the
    /// whole list — an empty one clears it. Existence is not checked; see
    /// <see cref="TaskDevbookReference"/>. A use case of its own because the text save
    /// neither writes nor clears the references.
    /// </summary>
    /// <param name="ExpectedUpdatedAt">The version the caller read the entry at, or
    /// null to replace the list on whatever the store holds.</param>
    public sealed record Command(
        Guid Id,
        IReadOnlyList<string> References,
        DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>The task as it stands once its Devbook references are replaced.</summary>
    public sealed record Response(TaskView Entry);
}
