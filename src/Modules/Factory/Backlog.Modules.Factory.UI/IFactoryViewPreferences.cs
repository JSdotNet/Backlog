namespace Backlog.Modules.Factory.UI;

/// <summary>
/// The Factory tab's own view choice on this device (local ADR 0094 §23): whether the settings
/// panel beside the map is collapsed, so the map has the pane's full width. Kept by the host;
/// a window whose host registers none holds the choice in the tab for as long as it is shown.
/// </summary>
public interface IFactoryViewPreferences
{
    /// <summary>Whether the panel for the selection is collapsed to its rail. Expanded until
    /// collapsed.</summary>
    bool PanelCollapsed { get; }

    void SetPanelCollapsed(bool collapsed);
}
