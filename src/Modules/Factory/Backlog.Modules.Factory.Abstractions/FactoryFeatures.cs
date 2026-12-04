namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// The Factory's feature keys (local ADR 0079 §2). The key's display name, description and
/// default live with the Shell's catalog that renders it, as every other context's do.
/// </summary>
public static class FactoryFeatures
{
    /// <summary>
    /// The Factory: its tab, and the <c>delivery.sequencer@1</c> tools. Off by default. Off, the
    /// Factory tab is left out of the shell, the sequencer tools leave the MCP endpoint (ADR 0012
    /// §7), the <c>delivery-backlog</c> proxy answers <c>none</c>, and every run follows the
    /// engine's built-in order.
    /// </summary>
    public const string Factory = "factory";
}