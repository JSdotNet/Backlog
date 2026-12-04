namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// The feature key the Factory owns (<c>.devbook/arc42/08-crosscutting-concepts.md#feature-enablement</c>,
/// local ADR 0079 §2).
/// <para>
/// One key, per device like every flag, off by default: off, the Factory tab is left out of the
/// shell, and the sequencer tools leave the endpoint. Its status — Dev — is authored in the
/// settings catalog with every other feature's. The value is persisted in each device's feature
/// settings, so it never changes.
/// </para>
/// </summary>
public static class FactoryFeatures
{
    /// <summary>The Factory tab and the sequencer it answers.</summary>
    public const string Factory = "factory";
}
