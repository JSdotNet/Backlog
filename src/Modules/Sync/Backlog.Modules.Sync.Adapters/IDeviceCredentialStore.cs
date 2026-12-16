namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// Where this device keeps its registration credential between runs.
/// <para>
/// The current value is read once when the store is constructed, and <see cref="Changed"/>
/// tells whatever holds a derived value, such as the token provider's cache, that it moved.
/// </para>
/// <para>
/// The port says nothing about how the secret is protected: Windows gets DPAPI, the Android
/// head <see cref="SecureValueDeviceCredentialStore"/>, and a test the in-memory store.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sync/domain.md#registration-credential</remarks>
public interface IDeviceCredentialStore
{
    /// <summary>The stored credential, or <c>null</c> when this device has never
    /// been registered or paired — which is also what a store answers when the
    /// file it reads turns out to be unreadable.</summary>
    DeviceCredential? Current { get; }

    /// <summary>Records the credential, replacing anything already stored, and
    /// raises <see cref="Changed"/>. A store that cannot record it throws — from
    /// the call or through the returned task — and leaves <see cref="Current"/>
    /// alone and <see cref="Changed"/> unraised, so no device is left half-paired.
    /// <para>
    /// Asynchronous because MAUI's SecureStorage writes through a task; a store with nothing
    /// to wait for completes synchronously.
    /// </para></summary>
    Task SaveAsync(DeviceCredential credential, CancellationToken cancellationToken = default);

    /// <summary>Forgets the credential, and raises <see cref="Changed"/>. The
    /// device is unpaired afterwards as far as this head is concerned; the
    /// service still has its record.</summary>
    void Clear();

    /// <summary>Where the credential is kept, for a settings screen to show.
    /// Never the credential itself.</summary>
    string StorePath { get; }

    /// <summary>Raised after <see cref="SaveAsync"/> and <see cref="Clear"/>.</summary>
    event Action? Changed;
}
