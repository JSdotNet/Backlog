using Backlog.Modules.Sync.Adapters;

using Microsoft.Maui.Storage;

namespace Backlog.Mobile.Services;

/// <summary>
/// <see cref="IDeviceCredentialStore"/> over MAUI's <see cref="ISecureStorage"/>
/// — on Android, <c>EncryptedSharedPreferences</c> under a Keystore master key —
/// the OS credential store local ADR 0005 names, for the platform that has no DPAPI.
/// <see cref="Clear"/> removes the entry; uninstalling clears it too, so a fresh install
/// starts unpaired.
/// </summary>
/// <remarks>Only the shim and the label a settings screen shows: every decision worth a test lives
/// in <see cref="SecureValueDeviceCredentialStore"/>. Its constructor does one blocking read, so
/// <c>MauiProgram</c> resolves this store right after <c>Build()</c>.</remarks>
public sealed class SecureStorageDeviceCredentialStore : IDeviceCredentialStore
{
    /// <summary>User-facing copy: where the credential is kept, for the same
    /// slot a desktop settings screen shows a file path in.</summary>
    private const string Label = "Android secure storage (Keystore)";

    private readonly SecureValueDeviceCredentialStore _inner;

    public SecureStorageDeviceCredentialStore(ISecureStorage secureStorage)
    {
        ArgumentNullException.ThrowIfNull(secureStorage);

        _inner = new SecureValueDeviceCredentialStore(new MauiSecureValueStore(secureStorage), Label);
    }

    /// <inheritdoc />
    public event Action? Changed
    {
        add => _inner.Changed += value;
        remove => _inner.Changed -= value;
    }

    /// <inheritdoc />
    public DeviceCredential? Current => _inner.Current;

    /// <inheritdoc />
    public string StorePath => _inner.StorePath;

    /// <inheritdoc />
    public Task SaveAsync(DeviceCredential credential, CancellationToken cancellationToken = default) =>
        _inner.SaveAsync(credential, cancellationToken);

    /// <inheritdoc />
    public void Clear() => _inner.Clear();

    /// <summary>The forwarding shim. The two interfaces have the same shape on
    /// purpose, so there is nothing to translate.</summary>
    private sealed class MauiSecureValueStore(ISecureStorage secureStorage) : ISecureValueStore
    {
        public Task<string?> GetAsync(string key) => secureStorage.GetAsync(key);

        public Task SetAsync(string key, string value) => secureStorage.SetAsync(key, value);

        public bool Remove(string key) => secureStorage.Remove(key);
    }
}
