using System.Collections.Concurrent;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// The pairings this desktop has open: one per pairing code it issued, named by an id
/// given on issue, so a notification can be about a pairing without naming the code
/// (<see cref="SyncNotificationSubjects"/>).
/// <para>
/// While a code waits to be redeemed, the owner's device list is read every
/// <see cref="PollInterval"/> through <see cref="IDeviceRoster"/>, because the service does
/// not tell the issuing desktop when its code is redeemed. A device this desktop's code
/// paired is the redemption: the pairing stops expiring and the person is asked on this
/// desktop, and only here, "Pair &lt;device name&gt;?" — Allow or Refuse
/// (<c>.devbook/domain/notifications/context.md</c>). The pairing ends when that question is
/// settled (<see cref="SettledAsync"/>), or when the code expires unredeemed; every
/// notification about it then closes with <see cref="SyncNotificationSubjects.EndedReason"/>.
/// A code is watched for <see cref="ExpiryGrace"/> past its expiry, with one last read
/// before it ends, so a device that redeemed it in its final seconds is still asked about.
/// </para>
/// <para>
/// Kept in memory, as the code itself is: the desktop never stores a pairing code. A
/// question about a redeemed pairing must not vanish with the process, though — the device
/// is paired, and closing the question unanswered would keep it without the person saying
/// so. So the probe calls a pairing ended only when this process saw it end, and the question
/// from an earlier run stays open until it is answered; the answer handler reads the device from
/// its source key.
/// </para>
/// <para>
/// What is asked, and the close, are the Notifications context's: they go through
/// <see cref="IPairingNotices"/>, which its adapters answer, and its probe and answer handler ask
/// back through <see cref="IPairings"/>, which this answers (local ADR 0078, Q2).
/// </para>
/// </summary>
public sealed partial class PairingSubjects : IPairings, IDisposable
{
    /// <summary>How often the device list is read while a code waits to be redeemed.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    /// <summary>How long past its expiry a code is still watched: a redemption in the code's
    /// last seconds shows up in the device list a read later, and the service's clock and this
    /// one disagree a little.</summary>
    public static readonly TimeSpan ExpiryGrace = TimeSpan.FromSeconds(30);

    /// <summary>How much earlier than the code's issue a device may be stamped and still be
    /// taken as its redemption, for the same disagreement between clocks.</summary>
    private static readonly TimeSpan ClockAllowance = TimeSpan.FromMinutes(1);

    private readonly Func<IPairingNotices?> _notices;
    private readonly Func<IDeviceRoster?> _roster;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<Guid, Pairing> _open = new();
    private readonly ConcurrentDictionary<Guid, byte> _ended = new();
    private readonly ConcurrentDictionary<Guid, byte> _claimed = new();
    private readonly SemaphoreSlim _reading = new(1, 1);
    private readonly Lock _schedule = new();
    private readonly ITimer _poll;

    public PairingSubjects(
        Func<IPairingNotices?> notices,
        TimeProvider? time = null,
        ILogger<PairingSubjects>? logger = null,
        Func<IDeviceRoster?>? roster = null)
    {
        ArgumentNullException.ThrowIfNull(notices);

        _notices = notices;
        _roster = roster ?? (() => null);
        _time = time ?? TimeProvider.System;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _poll = _time.CreateTimer(_ => LastPoll = PollAsync(), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>The pairing most recently issued whose code still works, or null — what a
    /// notification about the code on screen is about.</summary>
    public Guid? Current =>
        _open.Values.Where(pairing => pairing.RedeemedBy is null && pairing.ExpiresAt > _time.GetUtcNow())
            .OrderByDescending(pairing => pairing.IssuedAt)
            .Select(pairing => (Guid?)pairing.Id)
            .FirstOrDefault();

    /// <summary>Opens a pairing for a code the service just issued, timed to end once the
    /// code has expired, starts watching for its redemption, and answers its id.</summary>
    public Guid Issued(PairingCodeResponse code)
    {
        ArgumentNullException.ThrowIfNull(code);

        var id = Guid.NewGuid();
        var now = _time.GetUtcNow();
        var due = code.ExpiresAt + ExpiryGrace - now;

        // The timer exists, stopped, before the pairing is open, so an end — the expiry, or
        // an answer racing it — always finds a timer to stop.
        var expiry = _time.CreateTimer(_ => LastEnd = ExpireAsync(id), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        lock (_schedule)
        {
            _open[id] = new Pairing(id, now, code.ExpiresAt) { Expiry = expiry };
            _poll.Change(PollInterval, PollInterval);
        }

        expiry.Change(due > TimeSpan.Zero ? due : TimeSpan.Zero, Timeout.InfiniteTimeSpan);

        return id;
    }

    /// <summary>Whether <paramref name="pairingId"/> names a pairing still open here: issued
    /// by this process, and either waiting for its code to be redeemed or redeemed with the
    /// question about its device not yet settled.</summary>
    public bool IsOpen(Guid pairingId) => _open.ContainsKey(pairingId);

    /// <summary>Whether this process saw <paramref name="pairingId"/> end: its code expired
    /// unredeemed, or the question about its device was settled.</summary>
    public bool HasEnded(Guid pairingId) => _ended.ContainsKey(pairingId);

    /// <summary>
    /// A device redeemed the code of <paramref name="pairingId"/>: the pairing stops
    /// expiring, and the question "Pair &lt;device name&gt;?" is published on this desktop,
    /// to be answered here only. Nothing for a pairing already redeemed or ended.
    /// </summary>
    public Task RedeemedAsync(Guid pairingId, Guid deviceId, string deviceName)
    {
        if (!_open.TryGetValue(pairingId, out var pairing)) return Task.CompletedTask;

        lock (pairing)
        {
            if (pairing.Ended || pairing.RedeemedBy is not null) return Task.CompletedTask;

            pairing.RedeemedBy = deviceId;
            pairing.DeviceName = deviceName;
        }

        _claimed[deviceId] = 0;
        pairing.Expiry?.Dispose();
        StopPollingWhenNothingWaits();

        return LastAsk = AskAsync(pairing, deviceId, deviceName);
    }

    /// <summary>The question about the device that redeemed <paramref name="pairingId"/> was
    /// settled: the pairing ends. Nothing for one already ended.</summary>
    public Task SettledAsync(Guid pairingId) => EndAsync(pairingId);

    /// <summary>
    /// The person answered Refuse about the device that redeemed <paramref name="pairingId"/>,
    /// but did not confirm it with Windows Hello, so the device is still paired: an alert says
    /// so and asks them to refuse it again from Settings → Devices. The device is named from
    /// the pairing while this process holds it, else from the device list, else not at all.
    /// Never throws: the device stays paired either way, and the answer is settled.
    /// </summary>
    /// <param name="pairingId">The pairing the refusal answered.</param>
    /// <param name="deviceId">The device that stays paired.</param>
    /// <param name="code">Which step-up failure it was, which words the alert's next step.</param>
    /// <param name="reason">Why nothing was sent, in the step-up's own words.</param>
    public async Task NotRefusedAsync(Guid pairingId, Guid deviceId, string code, string reason)
    {
        try
        {
            if (_notices() is not { } notices) return;

            var name = _open.TryGetValue(pairingId, out var pairing) ? pairing.DeviceName : null;
            name ??= await NameFromRosterAsync(deviceId).ConfigureAwait(false);

            var alerted = await notices.NotRefusedAsync(pairingId, deviceId, name, code, reason).ConfigureAwait(false);
            if (alerted.Outcome == PairingNoticeOutcome.Refused) LogNotRefusedAlertNotPublished(_logger, pairingId, alerted.Message ?? string.Empty);
        }
        catch (Exception exception)
        {
            LogNotRefusedAlertFailed(_logger, exception, pairingId);
        }
    }

    /// <summary>
    /// Revokes <paramref name="deviceId"/> through the device list's client, which asks for
    /// Windows Hello where the host composed it (local ADR 0058 §6). A device already gone counts
    /// as revoked; a refusal the person did not confirm keeps the device, under the step-up's code.
    /// </summary>
    public async Task<PairingRefusal> RefuseDeviceAsync(Guid deviceId, CancellationToken cancellationToken = default)
    {
        if (_roster() is not { } roster) return new PairingRefusal(PairingRefusalOutcome.NoClient);

        var revoked = await roster.RefuseDeviceAsync(deviceId, cancellationToken).ConfigureAwait(false);

        return revoked switch
        {
            Error unconfirmed when IsUnconfirmed(unconfirmed.Code) =>
                new PairingRefusal(PairingRefusalOutcome.NotConfirmed, unconfirmed.Code, unconfirmed.Message),
            Error error when error.Code != SyncErrorCodes.DeviceNotFound =>
                new PairingRefusal(PairingRefusalOutcome.Failed, error.Code, error.Message),
            _ => PairingRefusal.Refused,
        };
    }

    /// <summary>Whether a refusal failed because the person did not confirm it — the step-up's
    /// codes — rather than because the service did not take it.</summary>
    private static bool IsUnconfirmed(string code) =>
        code is DeviceStepUp.DeclinedCode or DeviceStepUp.UnavailableCode or DeviceStepUp.ExpiredCode;

    private async Task<string?> NameFromRosterAsync(Guid deviceId)
    {
        if (_roster() is not { } roster) return null;

        var listed = await roster.ListDevicesAsync().ConfigureAwait(false);

        return listed is Ok<DeviceListResponse> ok
            ? ok.Value.Devices.FirstOrDefault(device => device.DeviceId == deviceId)?.Name
            : null;
    }

    /// <summary>The close the last end started; what a test awaits.</summary>
    internal Task LastEnd { get; private set; } = Task.CompletedTask;

    /// <summary>The publish the last redemption started; what a test awaits.</summary>
    internal Task LastAsk { get; private set; } = Task.CompletedTask;

    /// <summary>The device-list read the poll timer started last; what a test awaits.</summary>
    internal Task LastPoll { get; private set; } = Task.CompletedTask;

    /// <summary>The code's window and its grace are over: one last read of the device list,
    /// then the pairing ends unless that read found its redemption.</summary>
    private async Task ExpireAsync(Guid id)
    {
        if (!_open.TryGetValue(id, out var pairing) || pairing.RedeemedBy is not null) return;

        await ReadAsync(final: id).ConfigureAwait(false);

        lock (pairing)
        {
            if (pairing.RedeemedBy is not null) return;

            pairing.Ended = true;
        }

        await EndAsync(id).ConfigureAwait(false);
    }

    private Task EndAsync(Guid id)
    {
        if (!_open.TryRemove(id, out var pairing)) return Task.CompletedTask;

        lock (pairing) pairing.Ended = true;

        _ended[id] = 0;
        pairing.Expiry?.Dispose();
        StopPollingWhenNothingWaits();

        return LastEnd = CloseAsync(id);
    }

    private void StopPollingWhenNothingWaits()
    {
        lock (_schedule)
        {
            if (!_open.Values.Any(Waiting)) _poll.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    private bool Waiting(Pairing pairing) =>
        pairing.RedeemedBy is null && !pairing.Ended && pairing.ExpiresAt + ExpiryGrace > _time.GetUtcNow();

    private Task PollAsync()
    {
        if (!_open.Values.Any(Waiting))
        {
            StopPollingWhenNothingWaits();
            return Task.CompletedTask;
        }

        return ReadAsync(final: null);
    }

    /// <summary>One read of the device list, attributing each device this desktop's codes
    /// paired to the newest waiting code issued before it came in. One read at a time: a slow
    /// service must not stack reads up behind the timer. A tick that finds a read under way
    /// skips; the final read before an expiry waits for it and reads again.</summary>
    private async Task ReadAsync(Guid? final)
    {
        if (final is null)
        {
            if (!_reading.Wait(0)) return;
        }
        else
        {
            await _reading.WaitAsync().ConfigureAwait(false);
        }

        try
        {
            if (_roster() is not { } roster) return;

            var listed = await roster.ListDevicesAsync().ConfigureAwait(false);
            await (listed switch
            {
                Ok<DeviceListResponse>(var devices) => ClaimAsync(devices),
                Error error => NotRead(error),
                Failure { Error: var error } => NotRead(error),
            }).ConfigureAwait(false);

            Task NotRead(Error error)
            {
                LogDeviceListNotRead(_logger, error.Message);
                return Task.CompletedTask;
            }

            async Task ClaimAsync(DeviceListResponse devices)
            {
                foreach (var device in devices.Devices.Where(device => device.PairedBy == devices.CallerDeviceId))
                {
                    if (_claimed.ContainsKey(device.DeviceId)) continue;

                    var redeemed = _open.Values
                        .Where(pairing => Waiting(pairing) || pairing.Id == final)
                        .Where(pairing => pairing.RedeemedBy is null && device.RegisteredAt >= pairing.IssuedAt - ClockAllowance)
                        .OrderByDescending(pairing => pairing.IssuedAt)
                        .FirstOrDefault();

                    if (redeemed is not null) await RedeemedAsync(redeemed.Id, device.DeviceId, device.Name).ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception)
        {
            LogDeviceListReadFailed(_logger, exception);
        }
        finally
        {
            _reading.Release();
        }
    }

    private async Task AskAsync(Pairing pairing, Guid deviceId, string deviceName)
    {
        try
        {
            if (_notices() is not { } notices) return;

            var asked = await notices.AskAsync(pairing.Id, deviceId, deviceName).ConfigureAwait(false);
            if (asked.Outcome == PairingNoticeOutcome.Refused) LogQuestionNotPublished(_logger, pairing.Id, asked.Message ?? string.Empty);
        }
        catch (Exception exception)
        {
            LogQuestionPublishFailed(_logger, exception, pairing.Id);
        }
    }

    private async Task CloseAsync(Guid id)
    {
        try
        {
            if (_notices() is not { } notices) return;

            var closed = await notices.CloseAsync(id).ConfigureAwait(false);
            if (closed.Outcome == PairingNoticeOutcome.Refused) LogNotificationsNotClosed(_logger, id, closed.Message ?? string.Empty);
        }
        catch (Exception exception)
        {
            LogCloseNotificationsFailed(_logger, exception, id);
        }
    }

    public void Dispose()
    {
        _poll.Dispose();
        foreach (var pairing in _open.Values) pairing.Expiry?.Dispose();
        _open.Clear();
        _reading.Dispose();
    }

    private sealed record Pairing(Guid Id, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt)
    {
        public ITimer? Expiry { get; set; }

        public Guid? RedeemedBy { get; set; }

        public string? DeviceName { get; set; }

        public bool Ended { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "The alert that the device of pairing {Id} was not refused was not published: {Error}")]
    private static partial void LogNotRefusedAlertNotPublished(ILogger logger, Guid id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing the alert that the device of pairing {Id} was not refused failed; the device stays paired.")]
    private static partial void LogNotRefusedAlertFailed(ILogger logger, Exception exception, Guid id);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The device list was not read while a pairing code is open: {Error}")]
    private static partial void LogDeviceListNotRead(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the device list while a pairing code is open failed; the next read tries again.")]
    private static partial void LogDeviceListReadFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The question about the device that redeemed pairing {Id} was not published: {Error}")]
    private static partial void LogQuestionNotPublished(ILogger logger, Guid id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing the question about the device that redeemed pairing {Id} failed; the device stays paired.")]
    private static partial void LogQuestionPublishFailed(ILogger logger, Exception exception, Guid id);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Notifications about pairing {Id} were not closed: {Error}")]
    private static partial void LogNotificationsNotClosed(ILogger logger, Guid id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closing the notifications about pairing {Id} failed.")]
    private static partial void LogCloseNotificationsFailed(ILogger logger, Exception exception, Guid id);
}
