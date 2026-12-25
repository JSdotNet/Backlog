using System;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Where one row of the list stands on this PC: one word, which also decides whether it
/// needs action.</summary>
public enum DevToolState
{
    Current,
    Update,
    Missing,
    Off,
    Confirmed,
    NotConfirmed,
    Unknown
}

/// <summary>The one reading of a row's <see cref="DevToolState"/>, shared by the tools pane and the
/// Dev PCs overview so both count the same rows.</summary>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-each-kind-tab-counts-the-entries-that-need-action</remarks>
public static class DevToolStates
{
    /// <summary>Switched off first, whatever it reports; then a row confirmed by hand and a
    /// marketplace; then the version rows, where a drifted registration is an update. Missing
    /// counts whether or not anything can install it.</summary>
    public static DevToolState Of(DevToolInfo tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        return tool switch
        {
            { ConfiguredEnabled: false } => DevToolState.Off,
            { ConfirmedByHand: true } => tool.Acknowledged ? DevToolState.Confirmed : DevToolState.NotConfirmed,
            { Kind: DevToolKind.Marketplace } => !tool.Installed ? DevToolState.Missing : tool.MarketplaceMoved ? DevToolState.Update : DevToolState.Current,
            _ when tool.CanUpdate || tool.CanReRegister => DevToolState.Update,
            _ when tool.CanInstall => DevToolState.Missing,
            _ when ReportsDetection(tool) => tool.Installed ? DevToolState.Current : DevToolState.Missing,
            { Installed: false } => DevToolState.Missing,
            { AvailableVersionKnown: false } => DevToolState.Unknown,
            _ => DevToolState.Current
        };
    }

    /// <summary>Whether a row in <paramref name="state"/> still wants something done.</summary>
    public static bool IsOutstanding(DevToolState state) =>
        state is DevToolState.Update or DevToolState.Missing or DevToolState.NotConfirmed;

    /// <summary>Whether a row in <paramref name="state"/> counts in the figures: one switched off here
    /// wants nothing, and one whose lookup did not answer cannot be said to match.</summary>
    public static bool IsCounted(DevToolState state) => state is not (DevToolState.Off or DevToolState.Unknown);

    /// <summary>Whether this row answers "is it there" rather than "which version": an application
    /// whose installed column holds <see cref="DevToolOutput.NoVersion"/>.</summary>
    public static bool ReportsDetection(DevToolInfo tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        return tool.Kind is DevToolKind.Application
            && !tool.ConfirmedByHand
            && string.Equals(tool.InstalledVersion.Trim(), DevToolOutput.NoVersion, StringComparison.Ordinal);
    }
}
