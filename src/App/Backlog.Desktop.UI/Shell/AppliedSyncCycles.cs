using Backlog.Modules.Sync.Contracts.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// The sync cycles that applied something, each told apart once, so a window reloads once per
/// cycle however many raises carry it. One per window (<c>Home</c>, each <see cref="SurfaceWindow"/>).
/// <para>
/// Not thread-safe by design: the owner calls it only on its renderer's dispatcher.
/// </para>
/// </summary>
internal sealed class AppliedSyncCycles
{
    private DateTimeOffset? _lastAt;

    /// <summary>The replication loop's cycles, or null in a host that registers none or cannot
    /// construct them: neither replicates.</summary>
    public static ITaskSyncCycles? Resolve(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        try
        {
            return services.GetService<ITaskSyncCycles>();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="cycle"/> applied something and was not asked about
    /// before; asking marks it as seen.</summary>
    /// <param name="cycle">The last cycle that succeeded, or null before the first.</param>
    public bool IsNew(TaskSyncCycle? cycle)
    {
        if (cycle is not { Applied: > 0 } || cycle.At == _lastAt) return false;

        _lastAt = cycle.At;
        return true;
    }
}
