namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>What became of refusing the device that redeemed a pairing's code.</summary>
public enum PairingRefusalOutcome
{
    /// <summary>The device is revoked, or was gone already.</summary>
    Refused,

    /// <summary>The person did not confirm it — cancelled, could not, or let the prompt expire —
    /// so the device stays paired; <see cref="PairingRefusal.Code"/> says which.</summary>
    NotConfirmed,

    /// <summary>The service did not revoke it, for another reason; the answer is to be replayed.</summary>
    Failed,

    /// <summary>This head composes no sync client to revoke it with.</summary>
    NoClient,
}

/// <summary>What became of refusing a device.</summary>
/// <param name="Outcome">Refused, not confirmed, failed, or no client.</param>
/// <param name="Code">The step-up's or the service's code, when not refused.</param>
/// <param name="Message">Why, in the step-up's or the service's own words, when not refused.</param>
public sealed record PairingRefusal(PairingRefusalOutcome Outcome, string? Code = null, string? Message = null)
{
    /// <summary>The person cancelled the Windows Hello prompt.</summary>
    public const string DeclinedCode = "sync.step_up_declined";

    /// <summary>Nothing here could confirm it: no Windows Hello set up.</summary>
    public const string UnavailableCode = "sync.step_up_unavailable";

    /// <summary>Nobody answered the prompt within its window.</summary>
    public const string ExpiredCode = "sync.step_up_expired";

    /// <summary>Revoked, or gone already.</summary>
    public static PairingRefusal Refused { get; } = new(PairingRefusalOutcome.Refused);
}

/// <summary>
/// The pairings this desktop's codes opened, as the answer to a pairing question and the
/// startup probe ask after them (local ADR 0085 §11, decision Q2). Sync answers it over the pairings
/// it keeps in memory and the device list; the Notifications context's adapters ask it from the
/// answer handler and the probe they register for the <c>sync</c> source.
/// </summary>
public interface IPairings
{
    /// <summary>Whether this process saw <paramref name="pairingId"/> end: its code expired
    /// unredeemed, or the question about its device was settled.</summary>
    bool HasEnded(Guid pairingId);

    /// <summary>The question about the device that redeemed <paramref name="pairingId"/> was
    /// settled: the pairing ends. Nothing for one already ended.</summary>
    Task SettledAsync(Guid pairingId);

    /// <summary>Revokes <paramref name="deviceId"/>, asking the person to confirm it where the
    /// host composed that (local ADR 0093 §17).</summary>
    Task<PairingRefusal> RefuseDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default);

    /// <summary>The refusal of <paramref name="deviceId"/> was not confirmed: say so, naming the
    /// device as well as this desktop can. Never throws.</summary>
    Task NotRefusedAsync(Guid pairingId, Guid deviceId, string code, string reason);
}
