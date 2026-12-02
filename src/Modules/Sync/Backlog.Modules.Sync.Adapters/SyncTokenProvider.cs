using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;

using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Polly;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// Turns the device's proof into the short-lived access token every other sync
/// call carries, and holds on to it until just before it expires. A key-bound
/// device proves itself with a fresh assertion its device key signs (local ADR
/// 0058 §2). A device paired before its key sends its long-lived registration
/// credential once more, beside the key; a device without a key store, or whose
/// key will not sign, still sends the credential alone.
/// <para>
/// It calls the token endpoint through a named client of its own,
/// <see cref="HttpClientName"/>, which deliberately has no
/// <see cref="SyncAuthenticationHandler"/> on it. A provider reached through the
/// same pipeline it feeds would ask itself for a token in order to ask for a
/// token; the second client is what makes that impossible rather than merely
/// unlikely.
/// </para>
/// <para>
/// A token is renewed <see cref="RenewalWindow"/> before it expires rather than
/// after it fails, because the alternative is a burst of calls that all 401 at
/// the same moment. The renewal is single-flight: several screens waking up
/// together share one request instead of racing to mint four tokens and keeping
/// the last one.
/// </para>
/// <para>
/// Failure is <c>null</c>, consistently — no credential, a 401 from the token
/// endpoint, an unreachable service. Callers cannot usefully tell those apart:
/// each of them means "send this request unauthenticated and let the service
/// answer", and the service's own 401 is the answer a screen reports. A 401 here
/// is never retried (inherited ADR 0015: an authentication failure is not a
/// transient one) — it clears the cache and returns, so the next call starts
/// from the credential again rather than from a token known to be rejected.
/// </para>
/// <para>
/// There is one thing callers can tell apart, and it is not the token: whether
/// the service has said this credential is no good. <see cref="CredentialRejected"/>
/// carries that verdict out of here, because nowhere else can reach it. The
/// token endpoint is anonymous and the only thing it authenticates is the
/// credential in the body, so a 401 from it means precisely that - unlike a 401
/// from a bearer endpoint, which a request sent with no token at all also earns.
/// Every other failure leaves the verdict alone: a service that is down has said
/// nothing about the credential, and a screen that unpaired a device over it
/// would throw away a good pairing every time a laptop woke on a dead network.
/// </para>
/// <para>
/// On a host with an <see cref="IDeviceKeyStore"/> the proof is the device's key
/// (local ADR 0058 §2). A device bound to it — a stored credential with no secret —
/// sends a fresh <see cref="DeviceAssertion"/> on every fetch. A device still holding
/// a secret moves onto the key on its next fetch: it sends the secret, the public key
/// and an assertion that key signed, and once a token comes back the secret is
/// deleted from this machine, as it is from the service. A host with no key store
/// goes on sending the secret.
/// </para>
/// <para>
/// A device bound to its key whose key cannot be opened, or will not sign, has no
/// proof to offer at all. That is <see cref="KeyUnavailable"/>, the second thing a
/// screen can tell apart: not a verdict from the service, but a device that cannot
/// sync until its key comes back or it registers again.
/// </para>
/// </summary>
public sealed partial class SyncTokenProvider : IDisposable
{
    /// <summary>The named client the token endpoint is called through.</summary>
    public const string HttpClientName = "sync-token";

    /// <summary>How long before expiry a token stops being handed out. Tokens
    /// live thirty minutes, so this spends about seven per cent of one to be
    /// sure a request never leaves with a token that expires in flight.</summary>
    internal static readonly TimeSpan RenewalWindow = TimeSpan.FromMinutes(2);

    private readonly IHttpClientFactory _clients;
    private readonly IDeviceCredentialStore _credentials;
    private readonly TimeProvider _time;
    private readonly IDeviceKeyStore? _keys;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string? _token;
    private DateTimeOffset _expiresAt;
    private bool _credentialRejected;
    private bool _keyUnavailable;

    /// <summary>Whether the last attempt to open or sign with the key failed, so a key
    /// that keeps failing is a warning once and a debug line on every fetch after it,
    /// rather than a warning per background sync. Read and written under the gate.</summary>
    private bool _keyFailing;
    private long _tokensRefused;

    /// <summary>Bumped every time the cache is dropped. A fetch reads it on the
    /// way out and again on the way back: a token minted under a credential that
    /// has since been cleared or replaced is thrown away rather than committed,
    /// because the request that produced it left before the device stopped being
    /// the device it was for.</summary>
    private int _generation;

    /// <param name="keys">This device's key, or none on a host that keeps none.</param>
    /// <param name="log">Where a key that cannot be used, and a secret that cannot be
    /// forgotten, are written.</param>
    public SyncTokenProvider(
        IHttpClientFactory clients,
        IDeviceCredentialStore credentials,
        TimeProvider time,
        IDeviceKeyStore? keys = null,
        ILogger<SyncTokenProvider>? log = null)
    {
        ArgumentNullException.ThrowIfNull(clients);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(time);

        _clients = clients;
        _credentials = credentials;
        _time = time;
        _keys = keys;
        _log = log ?? NullLogger<SyncTokenProvider>.Instance;

        // Pairing, unpairing and re-registering all replace the credential the
        // cached token was minted from, so the cache is dropped the moment the
        // store says so rather than when the old token happens to expire.
        _credentials.Changed += OnCredentialChanged;
    }

    /// <summary>
    /// Whether the token endpoint has told this device its credential is not one
    /// the service knows - the state a screen offers registering again from,
    /// rather than going on showing a paired device that cannot talk.
    /// <para>
    /// Only the token endpoint's own 401 sets it. It is taken back by a token
    /// that is subsequently issued, and by the credential being replaced or
    /// forgotten; it is deliberately <em>not</em> taken back by
    /// <see cref="Invalidate"/>, which throws a token away and says nothing
    /// about the pairing behind it.
    /// </para>
    /// </summary>
    public bool CredentialRejected => _credentialRejected;

    /// <summary>Raised when <see cref="CredentialRejected"/> changes, so a screen
    /// showing that state redraws without having to poll for it. Raised on the
    /// thread the change happened on, which for a background sync is not the UI
    /// one - a handler that touches a component has to marshal.</summary>
    public event Action? CredentialRejectedChanged;

    /// <summary>
    /// Whether this device is bound to a key it cannot use right now - the store will
    /// not open it, or it will not sign - so it has nothing to prove itself with and
    /// does not sync. A screen offers registering again from it, as from
    /// <see cref="CredentialRejected"/>.
    /// <para>
    /// Set by a fetch that found no usable key and taken back by one that did, and by
    /// the credential being replaced or forgotten. Nothing is remembered between
    /// fetches: a TPM out of lockout is asked again on the next one.
    /// </para>
    /// </summary>
    public bool KeyUnavailable => _keyUnavailable;

    /// <summary>Raised when <see cref="KeyUnavailable"/> changes, on the thread the
    /// change happened on, as <see cref="CredentialRejectedChanged"/> is.</summary>
    public event Action? KeyUnavailableChanged;

    /// <summary>
    /// A token for the next call, or <c>null</c> when this device cannot get
    /// one. Never throws for an expected failure.
    /// </summary>
    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        // No credential is answered before the cache, before the gate and
        // before the network. Before the cache because an unpaired device must
        // not go on bearing the token the previous pairing minted; before the
        // gate because an unpaired device asking for a token is the ordinary
        // case on first run, not something to serialize every caller behind.
        if (_credentials.Current is null) return null;

        if (Cached() is { } cached) return cached;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var credential = _credentials.Current;
            if (credential is null) return null;

            // Whoever was ahead in the queue has already renewed it.
            if (Cached() is { } fresh) return fresh;

            return await FetchAsync(credential, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Forgets the cached token. The next call mints a new one, and any
    /// fetch already in flight no longer counts. It leaves
    /// <see cref="CredentialRejected"/> where it is: the token is what is being
    /// thrown away, not the pairing.</summary>
    public void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        _token = null;
        _expiresAt = default;
    }

    /// <summary>
    /// How many bearer tokens the service has refused since this provider was
    /// made. A caller reads it before and after a piece of work to learn whether
    /// that work met a token that was already dead - the one failure that the
    /// next attempt, starting from the credential again, can clear.
    /// <para>
    /// A count rather than a flag, because nobody owns the resetting of a flag
    /// that several callers read.
    /// </para>
    /// </summary>
    public long TokensRefused => Interlocked.Read(ref _tokensRefused);

    /// <summary>A token this provider handed out was refused by a bearer
    /// endpoint. Drops it, as <see cref="Invalidate"/> does, and counts it in
    /// <see cref="TokensRefused"/>; says nothing about the credential.</summary>
    public void Refused()
    {
        Interlocked.Increment(ref _tokensRefused);
        Invalidate();
    }

    public void Dispose()
    {
        _credentials.Changed -= OnCredentialChanged;
        _gate.Dispose();
    }

    /// <summary>The credential was replaced or forgotten. The cached token was
    /// minted from the old one, and whatever the service said about the old one
    /// is not a verdict on the new one.</summary>
    private void OnCredentialChanged()
    {
        Invalidate();
        SetCredentialRejected(false);
        SetKeyUnavailable(false);
    }

    /// <returns>Whether the state moved.</returns>
    private bool SetKeyUnavailable(bool unavailable)
    {
        if (_keyUnavailable == unavailable) return false;

        _keyUnavailable = unavailable;
        KeyUnavailableChanged?.Invoke();
        return true;
    }

    private void SetCredentialRejected(bool rejected)
    {
        if (_credentialRejected == rejected) return;

        _credentialRejected = rejected;
        CredentialRejectedChanged?.Invoke();
    }

    private string? Cached() =>
        _token is not null && _expiresAt - _time.GetUtcNow() >= RenewalWindow ? _token : null;

    private async Task<string?> FetchAsync(DeviceCredential credential, CancellationToken cancellationToken)
    {
        var client = _clients.CreateClient(HttpClientName);
        var generation = Volatile.Read(ref _generation);

        if (Proof(credential) is not { } request)
        {
            // Bound to a key that cannot be used: nothing to send, and nothing the
            // service could say would help. Said rather than left to look like a
            // device that has simply gone quiet - but only while the credential that
            // went looking for the key is still the one this device holds, as with
            // CredentialRejected below: opening a TPM key takes a moment, and a
            // device unpaired or paired again meanwhile is not the one that failed.
            // Read before Invalidate, which moves the generation.
            var current = Volatile.Read(ref _generation) == generation
                && _credentials.Current is { } holder
                && holder.DeviceId == credential.DeviceId;

            Invalidate();
            if (current && SetKeyUnavailable(true))
            {
                LogKeyUnusable(_log, credential.DeviceId);
            }

            return null;
        }

        SetKeyUnavailable(false);

        // A migration re-sent for a device the service already bound - the app
        // stopped between the bind and forgetting the secret here - is answered on
        // its assertion, the secret beside it ignored, so it lands on the same
        // success path as the first one and the secret is forgotten then.
        var migrating = request.Credential is not null && request.PublicKey is not null;

        try
        {
            using var response = await client
                .PostAsJsonAsync(SyncRoutes.Absolute(SyncRoutes.DeviceToken), request, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                // 401 means the credential itself is no longer accepted, which
                // sending it again cannot fix. Anything else is the service
                // being unavailable, which the caller reports rather than
                // hammers.
                //
                // The verdict is recorded only while the credential that earned
                // it is still the one this device holds: a 401 for a credential
                // that has since been replaced judges a device that no longer
                // exists. Read before Invalidate, which moves the generation.
                var rejected = response.StatusCode == HttpStatusCode.Unauthorized
                    && Volatile.Read(ref _generation) == generation
                    && _credentials.Current is { } holder
                    && holder.DeviceId == credential.DeviceId;

                Invalidate();
                if (rejected) SetCredentialRejected(true);
                return null;
            }

            var token = await response.Content
                .ReadFromJsonAsync<DeviceTokenResponse>(cancellationToken)
                .ConfigureAwait(false);

            if (token is null || string.IsNullOrWhiteSpace(token.AccessToken))
            {
                Invalidate();
                return null;
            }

            // The credential moved under this request — the device was unpaired,
            // or paired again as somebody else. What came back was minted for
            // the device that asked, so it is dropped rather than cached, and
            // the caller goes out unauthenticated to hear the service's own
            // answer. Committing it here is what would let a device that is no
            // longer paired keep bearing the previous owner's token.
            if (Volatile.Read(ref _generation) != generation) return null;
            if (_credentials.Current is not { } current || current.DeviceId != credential.DeviceId) return null;

            if (migrating)
            {
                // The service has bound the key and forgotten the secret, so this
                // machine forgets it too. The save raises Changed, which drops the
                // cache: this provider's own save is no reason to lose the token it
                // just earned, which is committed below regardless. A save that fails
                // leaves the secret here; the token is still good, and the next
                // fetch's re-sent migration is answered on its assertion and forgets
                // the secret then.
                await ForgetSecretAsync(current).ConfigureAwait(false);
                if (_credentials.Current is not { } saved || saved.DeviceId != credential.DeviceId) return null;
            }

            _token = token.AccessToken;
            _expiresAt = token.ExpiresAt;

            // A service that has just minted a token for this credential is not
            // one that refuses it, whatever it said last time. This is what
            // makes the state recoverable without a restart.
            SetCredentialRejected(false);

            return _token;
        }
        // ExecutionRejectedException is the resilience pipeline giving up — a
        // total timeout, an open circuit — and this request runs inside the
        // authentication handler of every other one, so left to propagate it
        // would take the whole exchange down as an unplanned failure. See
        // SyncHttp for the same clause on the data calls.
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException
            && !cancellationToken.IsCancellationRequested)
        {
            Invalidate();
            return null;
        }
    }

    /// <summary>
    /// What this device offers the token endpoint, or null when it has nothing it
    /// can offer — a device bound to a key it cannot open, or that will not sign.
    /// <list type="bullet">
    /// <item>No secret: an assertion its key signs.</item>
    /// <item>A secret and a key: the secret, the public key, and an assertion that
    /// key signs — the migration, which proves possession of the key it binds.</item>
    /// <item>A secret and no key — no key store, or one that cannot give a key or a
    /// signature: the secret alone, as before keys.</item>
    /// </list>
    /// </summary>
    private DeviceTokenRequest? Proof(DeviceCredential credential)
    {
        var key = KeyOrNull();
        var assertion = key is null ? null : AssertionOrNull(credential.DeviceId, key);
        if (assertion is not null) _keyFailing = false;

        if (credential.Credential is not { } secret)
        {
            return assertion is null
                ? null
                : new DeviceTokenRequest(
                    credential.DeviceId,
                    ClientAssertionType: SyncAssertion.ClientAssertionType,
                    ClientAssertion: assertion);
        }

        return assertion is null
            ? new DeviceTokenRequest(credential.DeviceId, secret)
            : new DeviceTokenRequest(credential.DeviceId, secret, SyncAssertion.ClientAssertionType, assertion, key!.PublicKey);
    }

    private IDeviceKey? KeyOrNull()
    {
        if (_keys is null) return null;

        try
        {
            return _keys.GetOrCreate();
        }
        catch (CryptographicException ex)
        {
            LogKeyNotOpened(_log, KeyFailureLevel(), ex);
            return null;
        }
    }

    /// <summary>An assertion, or null when the key would not sign — a TPM that is
    /// locked out or gone. That is a failed fetch, not a verdict on the device.</summary>
    private string? AssertionOrNull(Guid deviceId, IDeviceKey key)
    {
        try
        {
            return DeviceAssertion.Create(deviceId, key, _time);
        }
        catch (CryptographicException ex)
        {
            LogKeyWouldNotSign(_log, KeyFailureLevel(), ex);
            return null;
        }
    }

    /// <summary>Warning for the failure that starts a run of them, debug for the rest.</summary>
    private LogLevel KeyFailureLevel()
    {
        var level = _keyFailing ? LogLevel.Debug : LogLevel.Warning;
        _keyFailing = true;
        return level;
    }

    /// <summary>Stores <paramref name="current"/> without its secret. A store that
    /// will not write is logged and left: the token already minted is still kept,
    /// and the next fetch's re-sent migration - answered on its assertion - tries the
    /// forgetting again.</summary>
    private async Task ForgetSecretAsync(DeviceCredential current)
    {
        try
        {
            // Not cancellable: the service has already forgotten the secret.
            await _credentials.SaveAsync(current with { Credential = null }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            LogOldSecretNotDeleted(_log, ex, current.DeviceId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Device {DeviceId} is bound to a key this machine cannot use, so it cannot sync.")]
    private static partial void LogKeyUnusable(ILogger logger, Guid deviceId);

    [LoggerMessage(Message = "This device's key could not be opened; the token fetch goes without it.")]
    private static partial void LogKeyNotOpened(ILogger logger, LogLevel level, Exception exception);

    [LoggerMessage(Message = "This device's key would not sign; the token fetch goes without it.")]
    private static partial void LogKeyWouldNotSign(ILogger logger, LogLevel level, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Device {DeviceId} moved onto its key, but its old secret could not be deleted here; the next token fetch tries again.")]
    private static partial void LogOldSecretNotDeleted(ILogger logger, Exception exception, Guid deviceId);
}
