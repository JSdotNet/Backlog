using Backlog.UI.Components.AppUpdate;

namespace Backlog.Modules.DevPc.UI.DevPcs;

/// <summary>
/// Whether a newer Dev PCs is published. It only asks: installing closes the app, which could end a
/// setup run halfway, so that stays with Windows. A host with no answer registers none.
/// </summary>
/// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-settings-says-whether-dev-pcs-is-up-to-date</remarks>
public interface IDevPcsAppUpdate
{
    /// <summary>Asks the update source. A check that goes wrong is <see cref="AppUpdateAvailability.Failed"/>,
    /// never an exception.</summary>
    Task<AppUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default);
}
