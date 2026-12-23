using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.UI;

namespace Backlog.Desktop.Composition.Shell;

/// <summary>
/// The Factory tab's view choices, kept per device in the shell's own navigation file — the
/// Factory's <see cref="IFactoryViewPreferences"/> (local ADR 0094 §23).
/// <para>
/// Each is stored only while off its default, so a file written before a choice existed reads
/// back unchanged: <c>factoryPanelCollapsed</c> while collapsed, <c>factoryView</c> as
/// <c>grid</c>, <c>factoryMapOrientation</c> as <c>vertical</c>. A value it does not know
/// reads as the default.
/// </para>
/// </summary>
public sealed class ShellFactoryViewPreferences(ShellNavigationStore store) : IFactoryViewPreferences
{
    public bool PanelCollapsed => store.FactoryPanelCollapsed;

    public void SetPanelCollapsed(bool collapsed) => store.SetFactoryPanelCollapsed(collapsed);

    private const string Grid = "grid";
    private const string Vertical = "vertical";

    public FactoryView View => store.FactoryView == Grid ? FactoryView.Grid : FactoryView.Map;

    public void SetView(FactoryView view) => store.SetFactoryView(view == FactoryView.Grid ? Grid : null);

    public FactoryMapOrientation Orientation =>
        store.FactoryMapOrientation == Vertical ? FactoryMapOrientation.Vertical : FactoryMapOrientation.Horizontal;

    public void SetOrientation(FactoryMapOrientation orientation) =>
        store.SetFactoryMapOrientation(orientation == FactoryMapOrientation.Vertical ? Vertical : null);
}
