namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>
/// How this machine last had the system tools pane drawn: the tab it was on and the host filter
/// (.devbook/domain/dev-pc-management/requirements.md#requirement-the-tab-and-the-host-filter-are-remembered-on-this-machine),
/// kept per device and never synced, as the roadmap's Hours switch is (local ADR 0096 §11).
/// </summary>
/// <remarks>Optional: a host that composes none holds both choices for the life of the pane.</remarks>
public interface IToolsViewPreferences
{
    /// <summary>The tab the pane was last on, by its id — <c>overview</c>, <c>plugins</c>,
    /// <c>marketplaces</c>, <c>mcp-servers</c>, <c>applications</c> or <c>checklist</c>.
    /// Null until one was chosen on this device.</summary>
    string? Tab { get; }

    /// <summary>The host filter the pane was last on — <c>all</c>, <c>claude</c> or
    /// <c>copilot</c>. Null until one was chosen on this device.</summary>
    string? HostFilter { get; }

    /// <summary>Remembers the tab on this device.</summary>
    void SetTab(string tab);

    /// <summary>Remembers the host filter on this device.</summary>
    void SetHostFilter(string hostFilter);
}
