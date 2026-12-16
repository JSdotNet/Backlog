namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// How a development host picks a credential store.
/// <para>
/// Shared by the desktop and mobile web harnesses, so their overridable path and their
/// fallback where DPAPI does not exist cannot drift apart between the two sides of a pairing.
/// </para>
/// <para>
/// Development only. The shipped heads register their own store: the desktop
/// head takes DPAPI directly, and the Android head wraps MAUI SecureStorage in
/// <see cref="SecureValueDeviceCredentialStore"/>.
/// </para>
/// </summary>
public static class DeviceCredentialStoreFactory
{
    /// <summary>
    /// A store for a locally run host, at the path
    /// <paramref name="environmentVariableName"/> names or, failing that, under
    /// the host's own content root.
    /// </summary>
    /// <param name="contentRootPath">The host's content root, which makes two harnesses
    /// on one machine two devices.</param>
    /// <param name="environmentVariableName">The variable a session sets to move the
    /// credential elsewhere; one per harness, so moving one never moves the other.</param>
    /// <param name="defaultRelativePath">Where the credential goes when that
    /// variable is unset, relative to <paramref name="contentRootPath"/>.</param>
    public static IDeviceCredentialStore CreateLocalDevelopmentStore(
        string contentRootPath,
        string environmentVariableName,
        string defaultRelativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(environmentVariableName);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultRelativePath);

        var credentialPath = Environment.GetEnvironmentVariable(environmentVariableName);
        if (string.IsNullOrWhiteSpace(credentialPath))
        {
            credentialPath = Path.Combine(contentRootPath, defaultRelativePath);
        }

        // DPAPI is the Windows half of the port and these harnesses are normally
        // run on Windows. Somewhere else the credential is kept for the life of
        // the process instead, which costs a re-pair per run and never writes a
        // secret in the clear — the one thing that would not be acceptable
        // either way.
        return OperatingSystem.IsWindows()
            ? new DpapiDeviceCredentialStore(credentialPath)
            : new InMemoryDeviceCredentialStore();
    }
}
