using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Notifications.Adapters.Sync;

/// <summary>
/// The <see cref="INotificationAnswerHandler"/> for the <c>sync</c> source: the answer to
/// "Pair &lt;device name&gt;?" (<see cref="PairingQuestion"/>). Refuse revokes the device
/// that redeemed the code; Allow keeps it. Either way the pairing then ends
/// (<see cref="IPairings.SettledAsync"/>). Sync keeps the pairings and revokes; this handler,
/// the Notifications context's, reads the answer and says what to do (local ADR 0078, Q2).
/// <para>
/// Idempotent, as the contract asks: the pairing and the device are read from the answer's
/// source key, not from memory, so an answer replayed after a restart revokes the same
/// device, and a device already gone counts as revoked.
/// </para>
/// <para>
/// Refusing asks for Windows Hello where the host composed it, as revoking does
/// (<see cref="IPairings.RefuseDeviceAsync"/>, local ADR 0058 §6), and that prompt expires
/// unanswered. A refusal replayed at the next start can raise it before anyone is at the
/// desktop, and answers are handed over one at a time, so the expiry keeps an unattended
/// desktop from holding every other answer back for long. A
/// refusal the person cancelled, could not confirm, or left to expire is consumed, not
/// replayed — a replay would ask again on every start: the device stays paired, the pairing
/// ends, and an alert (<see cref="IPairings.NotRefusedAsync"/>) asks the person to refuse
/// it again from Settings → Devices. A revocation that fails for any other reason throws, so
/// the answer stays undelivered and is replayed on the next start.
/// </para>
/// </summary>
public sealed partial class PairingAnswers : INotificationAnswerHandler
{
    private readonly IPairings _pairings;
    private readonly ILogger _logger;

    public PairingAnswers(IPairings pairings, ILogger<PairingAnswers>? logger = null)
    {
        _pairings = pairings ?? throw new ArgumentNullException(nameof(pairings));
        _logger = (ILogger?)logger ?? NullLogger.Instance;
    }

    public string Source => SyncNotificationSubjects.Context;

    public async Task HandleAnswerAsync(NotificationAnswer answer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (SyncNotificationSubjects.ParseSourceKey(answer.Source.Key) is not { } named)
        {
            LogAnswerNamesNoPairing(_logger, answer.Source.Key);
            return;
        }

        var (pairingId, deviceId) = named;

        if (answer.ChoiceIds.Contains(SyncNotificationSubjects.RefuseChoice, StringComparer.Ordinal))
        {
            var refused = await _pairings.RefuseDeviceAsync(deviceId, cancellationToken).ConfigureAwait(false);

            // A switch statement over every outcome, each arm its own effect; a new outcome
            // fails the default arm rather than being taken as revoked.
            switch (refused.Outcome)
            {
                case PairingRefusalOutcome.NoClient:
                    throw new InvalidOperationException("No sync client is composed to revoke the refused device with.");

                case PairingRefusalOutcome.NotConfirmed:
                    LogRefusalNotConfirmed(_logger, pairingId, refused.Code ?? string.Empty);
                    await _pairings.NotRefusedAsync(pairingId, deviceId, refused.Code ?? string.Empty, refused.Message ?? string.Empty).ConfigureAwait(false);
                    break;

                case PairingRefusalOutcome.Failed:
                    throw new InvalidOperationException($"The refused device {deviceId:D} was not revoked: {refused.Message}");

                case PairingRefusalOutcome.Refused:
                    LogDeviceRefused(_logger, pairingId);
                    break;

                default:
                    throw new InvalidOperationException($"Refusing the device answered {refused.Outcome}, which this handler does not know.");
            }
        }

        await _pairings.SettledAsync(pairingId).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "An answer with source key {Key} names no pairing; nothing to do.")]
    private static partial void LogAnswerNamesNoPairing(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Information, Message = "The refusal of the device that redeemed pairing {Pairing} was not confirmed ({Code}); it stays paired.")]
    private static partial void LogRefusalNotConfirmed(ILogger logger, Guid pairing, string code);

    [LoggerMessage(Level = LogLevel.Information, Message = "Refused the device that redeemed pairing {Pairing}; it is revoked.")]
    private static partial void LogDeviceRefused(ILogger logger, Guid pairing);
}
