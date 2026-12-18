namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// The names of the owner's Brain areas, which the open task's Area picker suggests
/// before the areas already used on a task (<c>.devbook/domain/work/domain.md#area</c>,
/// <c>.devbook/domain/brain/domain.md#para-category</c>). A port, not a Brain reference: the
/// shell answers it; with no Brain composed, the picker suggests the areas in use alone.
/// </summary>
public interface IBrainAreaNames
{
    /// <summary>The Brain's area names, in its tab order; empty while no Brain is
    /// set or its folder is missing. Reads the folder's names, so a screen asks it off
    /// its render thread.</summary>
    Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken = default);
}
