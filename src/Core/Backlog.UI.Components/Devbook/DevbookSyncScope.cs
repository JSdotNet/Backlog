using Backlog.SharedKernel.Devbook;

namespace Backlog.UI.Components.Devbook;

/// <summary>
/// What a devbook pane tells the records it draws about <c>sync</c>: where each block
/// sits, the direction in force there, and how to change it. Cascaded: the direction is
/// resolved from blocks only the pane holds. Without one, <c>sync</c> shows read-only.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#sync-unit</remarks>
/// <param name="describe">The state of the block at a level and heading, or null for no sync level.</param>
/// <param name="change">Writes a direction, null removing it; null for a pane that cannot write.</param>
/// <param name="editable">Which described blocks offer a picker; null for every one.</param>
public sealed class DevbookSyncScope(
    Func<DevbookMetadataLevel, string?, DevbookSyncState?> describe,
    Func<DevbookMetadataLevel, string?, string?, Task>? change = null,
    Func<DevbookMetadataLevel, string?, bool>? editable = null)
{
    /// <summary>Whether a reader may change a direction here.</summary>
    public bool CanChange => change is not null;

    /// <summary>Whether a reader may change the direction of the block at a level
    /// and heading.</summary>
    public bool CanChangeAt(DevbookMetadataLevel level, string? heading) =>
        change is not null && (editable?.Invoke(level, heading) ?? true);

    /// <summary>The block's state, or null for one that takes no direction.</summary>
    public DevbookSyncState? Describe(DevbookMetadataLevel level, string? heading) => describe(level, heading);

    /// <summary>Write <paramref name="direction"/> to the block, or remove the
    /// field for null. A scope that cannot write does nothing.</summary>
    public Task ChangeAsync(DevbookMetadataLevel level, string? heading, string? direction) =>
        change is null ? Task.CompletedTask : change(level, heading, direction);
}
