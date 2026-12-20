namespace Backlog.Modules.Sync.Abstractions.Services;

/// <summary>What the owner of notifications did with a pairing notice.</summary>
public enum PairingNoticeOutcome
{
    /// <summary>Published, or closed.</summary>
    Done,

    /// <summary>The owner refused it, for <see cref="PairingNoticeResult.Message"/>.</summary>
    Refused,

    /// <summary>This head composes no notifications, so nothing is asked or closed (local ADR
    /// 0085 §11, decision Q3).</summary>
    NotKept,
}

/// <summary>What became of a pairing notice.</summary>
/// <param name="Outcome">Done, refused or not kept.</param>
/// <param name="Message">Why it was refused; null otherwise.</param>
public sealed record PairingNoticeResult(PairingNoticeOutcome Outcome, string? Message = null)
{
    /// <summary>Published, or closed.</summary>
    public static PairingNoticeResult Done { get; } = new(PairingNoticeOutcome.Done);

    /// <summary>This head composes no notifications.</summary>
    public static PairingNoticeResult NotKept { get; } = new(PairingNoticeOutcome.NotKept);
}

/// <summary>
/// What a pairing raises on the desktop that issued its code, and settles there (local ADR 0085 §11,
/// decision Q2; <c>.devbook/domain/notifications/context.md</c>): the question about the device
/// that redeemed the code, the alert that a refusal was not confirmed, and the close of every
/// notification about the pairing once it ended. Sync keeps the pairing — the code, its expiry,
/// reading the device list, revoking — and declares this port; the Notifications context
/// answers it in its adapters, where the words and the subject are its own.
/// </summary>
public interface IPairingNotices
{
    /// <summary>Asks "Pair &lt;device name&gt;?" — Allow or Refuse, on this desktop only — about
    /// the device <paramref name="deviceId"/> that redeemed the code of <paramref name="pairingId"/>.</summary>
    Task<PairingNoticeResult> AskAsync(Guid pairingId, Guid deviceId, string deviceName, CancellationToken cancellationToken = default);

    /// <summary>Says the refusal of <paramref name="deviceId"/> was not confirmed, so it stays
    /// paired, worded by <paramref name="code"/>, and asks the person to refuse it again from
    /// Settings.</summary>
    Task<PairingNoticeResult> NotRefusedAsync(
        Guid pairingId,
        Guid deviceId,
        string? deviceName,
        string code,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>Closes every notification about <paramref name="pairingId"/>, which ended.</summary>
    Task<PairingNoticeResult> CloseAsync(Guid pairingId, CancellationToken cancellationToken = default);
}
