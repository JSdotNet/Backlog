namespace Backlog.SharedKernel;

/// <summary>
/// Where a module's settings page gets the short value the settings menu draws on
/// the right of its name - a count or a state.
/// Named by <see cref="SettingsSection.BadgeSource"/>; <see cref="Changed"/> may be raised
/// on any thread. Register it as a singleton: the shell holds one while settings are open.
/// </summary>
/// <remarks>Rule: .devbook/design/settings-pages.md#badges-and-the-off-state</remarks>
public interface ISettingsBadgeSource
{
    /// <summary>The value to draw, or null or blank for none.</summary>
    string? Badge { get; }

    /// <summary>Raised after <see cref="Badge"/> may have changed.</summary>
    event Action? Changed;
}
