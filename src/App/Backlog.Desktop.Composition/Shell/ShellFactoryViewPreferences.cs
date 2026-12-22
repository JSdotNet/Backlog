using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.UI;

namespace Backlog.Desktop.Composition.Shell;

/// <summary>
/// Whether the Factory tab's settings panel is collapsed, kept per device in the shell's own
/// navigation file — the Factory's <see cref="IFactoryViewPreferences"/> (local ADR 0094 §23).
/// <para>
/// Stored as <c>factoryPanelCollapsed</c>, and only while collapsed: absent reads as expanded,
/// so a file written before the panel could collapse reads back unchanged.
/// </para>
/// </summary>
public sealed class ShellFactoryViewPreferences(ShellNavigationStore store) : IFactoryViewPreferences
{
    public bool PanelCollapsed => store.FactoryPanelCollapsed;

    public void SetPanelCollapsed(bool collapsed) => store.SetFactoryPanelCollapsed(collapsed);
}
