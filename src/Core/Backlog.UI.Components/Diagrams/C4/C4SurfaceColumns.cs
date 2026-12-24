namespace Backlog.UI.Components.Diagrams.C4;

/// <summary>The sizes of the architecture surface's side columns, in rem, for the zoom
/// explorer and for a host that draws a column of its own on the surface.</summary>
public static class C4SurfaceColumns
{
    /// <summary>The left navigation until the reader resizes it.</summary>
    public const double NavigationRem = 20;

    /// <summary>The narrowest the left navigation gets.</summary>
    public const double NavigationMinRem = 10;

    /// <summary>The right-hand column until the reader resizes it.</summary>
    public const double PanelRem = 24;

    /// <summary>The narrowest the right-hand column gets. The outer split's floor
    /// (<c>.c4-zoom-split--outer</c> in components.css) reserves it.</summary>
    public const double PanelMinRem = 15;
}
