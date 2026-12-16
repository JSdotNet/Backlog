namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// How a development host picks a sync-state store; the shipped heads register their own.
/// </summary>
/// <remarks>
/// The twin of <see cref="DeviceCredentialStoreFactory"/>: a harness's progress is scoped
/// as its credential is, or two harnesses stop being two devices. No platform branch:
/// nothing here is a secret, so one plain file is right everywhere.
/// </remarks>
public static class TaskSyncStateStoreFactory
{
    /// <summary>A store for a locally run host, at the path <paramref name="environmentVariableName"/>
    /// names or, failing that, under the host's own content root.</summary>
    /// <param name="contentRootPath">The host's content root, which is what makes
    /// two harnesses on one machine two devices rather than one seen twice.</param>
    /// <param name="environmentVariableName">The variable a session sets to move
    /// the progress elsewhere; one per harness, so two never share a file.</param>
    /// <param name="defaultRelativePath">Where the progress goes when that
    /// variable is unset, relative to <paramref name="contentRootPath"/>.</param>
    public static ITaskSyncStateStore CreateLocalDevelopmentStore(
        string contentRootPath,
        string environmentVariableName,
        string defaultRelativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(environmentVariableName);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultRelativePath);

        var statePath = Environment.GetEnvironmentVariable(environmentVariableName);
        if (string.IsNullOrWhiteSpace(statePath))
        {
            statePath = Path.Combine(contentRootPath, defaultRelativePath);
        }

        return new FileTaskSyncStateStore(statePath);
    }
}
