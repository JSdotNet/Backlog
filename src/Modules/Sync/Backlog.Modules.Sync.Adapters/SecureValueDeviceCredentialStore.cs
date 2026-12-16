using System.Text.Json;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// The credential store over a platform's encrypted key-value store (on Android,
/// MAUI's <c>SecureStorage</c>). The head contributes only the
/// <see cref="ISecureValueStore"/> adapter; the whole <see cref="DeviceCredential"/>
/// goes under one key as camelCase JSON.
/// <para>
/// The value is read once, in the constructor, blocking on the platform's task,
/// because the Inbox reads <see cref="IDeviceCredentialStore.Current"/> synchronously
/// on every render; MAUI runs that read on the thread pool, so blocking is safe.
/// </para>
/// <para>
/// A stored value this device cannot read is "not paired", and the key is removed
/// so the next launch does not trip over it again. Nothing here logs, for the
/// reason the DPAPI store gives.
/// </para>
/// </summary>
public sealed class SecureValueDeviceCredentialStore : IDeviceCredentialStore
{
    /// <summary>The one key. Namespaced so a second secret this head ever keeps
    /// cannot collide with it.</summary>
    internal const string Key = "backlog.sync.device-credential";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ISecureValueStore _store;

    /// <param name="store">The platform's encrypted store.</param>
    /// <param name="storePath">What a settings screen shows as the location —
    /// a label such as "Android secure storage (Keystore)", never a path,
    /// because there is no path a person could do anything with.</param>
    public SecureValueDeviceCredentialStore(ISecureValueStore store, string storePath)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(storePath);

        _store = store;
        StorePath = storePath;
        Current = Read();
    }

    public event Action? Changed;

    public DeviceCredential? Current { get; private set; }

    public string StorePath { get; }

    /// <summary>
    /// Writes the credential, then adopts it: a write that fails throws and leaves
    /// <see cref="Current"/> and <see cref="Changed"/> as they were. Whatever the
    /// platform threw arrives as an <see cref="IOException"/>, the one the pairing
    /// client turns into a message; on Android the original is a Java exception.
    /// </summary>
    public async Task SaveAsync(DeviceCredential credential, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await _store.SetAsync(Key, JsonSerializer.Serialize(credential, JsonOptions)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not IOException)
        {
            throw new IOException("The device credential could not be written to secure storage.", ex);
        }

        Current = credential;
        Changed?.Invoke();
    }

    public void Clear()
    {
        Current = null;

        Forget();

        Changed?.Invoke();
    }

    private DeviceCredential? Read()
    {
        string? stored;

        try
        {
            stored = _store.GetAsync(Key).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // The platform boundary. Whatever could not be opened — the Keystore
            // entry, the preferences file — is not something this head can
            // repair from here, and the screen that reads Current already knows
            // what to offer when it is null.
            return null;
        }

        if (stored is null) return null;

        DeviceCredential? credential;
        try
        {
            credential = JsonSerializer.Deserialize<DeviceCredential>(stored, JsonOptions);
        }
        catch (JsonException)
        {
            credential = null;
        }

        if (credential is not { IsUsable: true })
        {
            Forget();
            return null;
        }

        return credential;
    }

    private void Forget()
    {
        try
        {
            _store.Remove(Key);
        }
        catch (Exception)
        {
            // A key that cannot be removed is already unreadable or already
            // gone; either way the next read answers null, which is the state
            // being asked for.
        }
    }
}
