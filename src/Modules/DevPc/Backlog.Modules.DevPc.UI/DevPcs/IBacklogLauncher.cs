namespace Backlog.Modules.DevPc.UI.DevPcs;

/// <summary>Backlog on this PC, as Dev PCs sees it: whether it is there, and opening it. A host that
/// cannot tell registers none.</summary>
/// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-settings-opens-backlog-when-it-is-installed</remarks>
public interface IBacklogLauncher
{
    /// <summary>Whether an app on this PC opens Backlog's link; false when that cannot be told.</summary>
    Task<bool> IsInstalledAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens Backlog; false when it was not opened.</summary>
    Task<bool> OpenAsync(CancellationToken cancellationToken = default);
}
