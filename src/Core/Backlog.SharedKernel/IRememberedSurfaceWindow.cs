namespace Backlog.SharedKernel;

/// <summary>
/// A popped-out window remembered for the next start (local ADR 0098 §7), as far as the shell's
/// reopen plan reads it: the key that names it across runs and the surface it showed.
/// <c>Backlog.Infrastructure.FileSystem</c>'s remembered window answers it.
/// </summary>
public interface IRememberedSurfaceWindow
{
    /// <summary>The key that names the window across runs.</summary>
    string Key { get; }

    /// <summary>The surface the window showed last.</summary>
    string SurfaceId { get; }

    /// <summary>The query the surface showed last; empty when none.</summary>
    IReadOnlyDictionary<string, string> Query { get; }
}
