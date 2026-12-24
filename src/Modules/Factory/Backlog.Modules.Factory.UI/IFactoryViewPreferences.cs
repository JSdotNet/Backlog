namespace Backlog.Modules.Factory.UI;

/// <summary>The Factory tab's two views of a repository's lanes.</summary>
public enum FactoryView
{
    Map,
    Grid,
}

/// <summary>Which way the Factory map runs its lanes: one row per lane with its steps left to
/// right, or one box per lane side by side with its steps top to bottom.</summary>
public enum FactoryMapOrientation
{
    Horizontal,
    Vertical,
}

/// <summary>
/// The Factory tab's own view choices on this device (local ADR 0094 §23): whether the settings
/// panel beside the map is collapsed, so the map has the pane's full width, the Map or the Grid,
/// and which way the map runs. Kept by the host; a window whose host registers none holds each
/// choice in the tab for as long as it is shown.
/// </summary>
public interface IFactoryViewPreferences
{
    /// <summary>Whether the panel for the selection is collapsed to its rail. Expanded until
    /// collapsed.</summary>
    bool PanelCollapsed { get; }

    void SetPanelCollapsed(bool collapsed);

    /// <summary>The view the tab opens on. The Map until the Grid is chosen.</summary>
    FactoryView View { get; }

    void SetView(FactoryView view);

    /// <summary>Which way the map runs. Horizontal until Vertical is chosen.</summary>
    FactoryMapOrientation Orientation { get; }

    void SetOrientation(FactoryMapOrientation orientation);
}
