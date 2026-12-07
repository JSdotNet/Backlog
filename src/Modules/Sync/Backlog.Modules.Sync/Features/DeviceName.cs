using Backlog.Modules.Sync.Abstractions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.Features;

/// <summary>
/// The one rule both ways into the device table share: a device has to be
/// called something, and not something unbounded. Registration and pairing
/// would otherwise each carry their own copy of it, and only one of them would
/// get fixed.
/// </summary>
internal static class DeviceName
{
    /// <summary>Long enough for "Job's ThinkPad in the study", short enough that
    /// a device list stays a list.</summary>
    internal const int MaxLength = 100;

    /// <summary>
    /// A device has a name (local ADR 0079; <c>.devbook/domain/sync/domain.invariants.md</c>): one
    /// that is not blank. <see cref="Validate"/> answers a violation with
    /// <see cref="SyncErrorCodes.DeviceNameRequired"/>, the code the clients already read, and
    /// trims what it keeps to <see cref="MaxLength"/>.
    /// </summary>
    internal static readonly Guard<string?> DeviceHasAName = Rule.Guard<string?>(
        "sync.device.has-a-name",
        name => !string.IsNullOrWhiteSpace(name),
        "A device needs a name so it can be told apart from the others.");

    internal static Result<string> Validate(string? name)
    {
        if (!DeviceHasAName.Check(name))
        {
            return Error.Validation(
                SyncErrorCodes.DeviceNameRequired,
                "A device needs a name so it can be told apart from the others.");
        }

        var trimmed = (name ?? string.Empty).Trim();

        return trimmed.Length > MaxLength
            ? trimmed[..MaxLength]
            : trimmed;
    }
}
