using Backlog.Infrastructure;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// The device credential store on Windows: the record as UTF-8 JSON, sealed by
/// <see cref="UserDpapi"/> under <see cref="DataProtectionScope.CurrentUser"/> and written as
/// base64 text, so another account or another machine reads nothing.
/// <para>
/// The file keeps the <c>.json</c> name because what is inside the envelope is JSON.
/// </para>
/// <para>
/// An envelope this user cannot open reads as "no credential" rather than an error: the one
/// recovery is pairing again, which the unpaired screen offers. No logger on purpose: hosts
/// construct it as a plain object, and its one failure shows on that screen.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0005, local ADR 0030</remarks>
[SupportedOSPlatform("windows")]
public sealed class DpapiDeviceCredentialStore : IDeviceCredentialStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;

    /// <summary>A store at <paramref name="path"/>. No default: which per-user
    /// folder is the app's — Backlog.Debug for a debug head, Backlog for the
    /// installed one — is the host's to say, and a default here would put a
    /// debug head on the installed app's credential.</summary>
    public DpapiDeviceCredentialStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Current = Read();
    }

    public event Action? Changed;

    public DeviceCredential? Current { get; private set; }

    public string StorePath => _path;

    /// <summary>
    /// Writes the credential, then adopts it. In that order on purpose: a write
    /// that fails throws, and leaves <see cref="Current"/> and
    /// <see cref="Changed"/> exactly as they were. Keeping the credential for
    /// the run and telling everybody it changed would put the app in a state it
    /// cannot get back to — paired until the process exits, unpaired after it,
    /// with nothing on screen having said so. The caller — the pairing client —
    /// turns the exception into a failure a person can read.
    /// </summary>
    public void Save(DeviceCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(credential, JsonOptions);

        try
        {
            File.WriteAllText(_path, UserDpapi.Seal(plaintext));
        }
        finally
        {
            // The plaintext is cleared rather than left for the collector: it is
            // the one buffer in this class that holds the secret in the clear,
            // and a failed write is exactly when it must not survive.
            Array.Clear(plaintext);
        }

        Current = credential;
        Changed?.Invoke();
    }

    /// <summary>The port's save: <see cref="Save"/>, which has nothing to wait
    /// for, under a completed task. A failure throws from the call, as the port
    /// allows.</summary>
    public Task SaveAsync(DeviceCredential credential, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Save(credential);
        return Task.CompletedTask;
    }

    public void Clear()
    {
        Current = null;

        try
        {
            if (File.Exists(_path)) File.Delete(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        Changed?.Invoke();
    }

    private DeviceCredential? Read()
    {
        try
        {
            if (!File.Exists(_path)) return null;

            var plaintext = UserDpapi.Open(File.ReadAllText(_path));
            var credential = JsonSerializer.Deserialize<DeviceCredential>(plaintext, JsonOptions);

            Array.Clear(plaintext);

            return credential is { IsUsable: true } ? credential : null;
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or FormatException
            or CryptographicException
            or JsonException
            or ArgumentException)
        {
            return null;
        }
    }
}
