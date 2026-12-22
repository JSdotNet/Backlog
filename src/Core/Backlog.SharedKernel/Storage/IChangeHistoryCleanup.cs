namespace Backlog.SharedKernel.Storage;

/// <summary>
/// The change history's Clear action on the Storage settings page (local ADR 0086 §11): drops every
/// recorded change. How long the history is kept is a workspace setting (<see cref="IWorkspaceStorage"/>).
/// <c>Backlog.Infrastructure.FileSystem</c>'s change history worker answers it (local ADR 0085 §5).
/// </summary>
public interface IChangeHistoryCleanup
{
    /// <summary>Clears the change history. Null when it was cleared, else why not.</summary>
    Task<string?> ClearAsync(CancellationToken cancellationToken = default);
}
