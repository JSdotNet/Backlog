namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>
/// The feature keys Dev PC Management owns (.devbook/domain/dev-pc-management/context.md#system-tools).
/// Kept with this context's port, not the Shell's keys, though only the Shell gates on it:
/// the question is about this context, and the pane may need to read it too.
/// </summary>
public static class DevPcFeatures
{
    /// <summary>Check, update, enable, and disable the configured Copilot
    /// plugins, repository tools, and MCP servers this port reports.</summary>
    public const string SystemTools = "system-tools";
}
