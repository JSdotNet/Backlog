namespace Backlog.Modules.Sync.Adapters;

/// <summary>What the sync loops share when their host is disposed under a running cycle.</summary>
internal static class HostShutdown
{
    /// <summary>Whether the host is going away, so an <see cref="ObjectDisposedException"/> in
    /// the loop's cycle is its end and not a fault.</summary>
    /// <param name="services">The loop's provider. It refuses requests before it disposes its
    /// first singleton, so it answers while the loop itself is still undisposed.</param>
    /// <param name="lifetime">The loop's own lifetime, cancelled when the loop is disposed.</param>
    public static bool IsUnderWay(IServiceProvider services, CancellationTokenSource lifetime) =>
        lifetime.IsCancellationRequested || IsDisposed(services);

    private static bool IsDisposed(IServiceProvider services)
    {
        try
        {
            services.GetService(typeof(IServiceProvider));
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }
}
