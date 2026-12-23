using Backlog.Modules.Factory.UI;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>The host's view preferences, held in memory, recording each collapse set.</summary>
internal sealed class FakeViewPreferences : IFactoryViewPreferences
{
    public bool PanelCollapsed { get; set; }

    public List<bool> Set { get; } = [];

    public void SetPanelCollapsed(bool collapsed)
    {
        Set.Add(collapsed);
        PanelCollapsed = collapsed;
    }

    public FactoryView View { get; set; }

    public void SetView(FactoryView view) => View = view;

    public FactoryMapOrientation Orientation { get; set; }

    public void SetOrientation(FactoryMapOrientation orientation) => Orientation = orientation;
}
