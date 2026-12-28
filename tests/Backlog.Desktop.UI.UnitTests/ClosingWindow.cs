using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>A window whose services can be asked for until it closes, and throw
/// <see cref="ObjectDisposedException"/> after.</summary>
/// <remarks>Only the services added here go: a provider really disposed would also stop bUnit
/// creating the components a redraw adds.</remarks>
internal sealed class ClosingWindow
{
    private volatile bool _closed;

    public void Close() => _closed = true;

    /// <summary>Adds <paramref name="service"/> as a transient, so each ask reaches the window.</summary>
    public void Add<T>(IServiceCollection services, T service) where T : class =>
        services.AddTransient(_ => _closed ? throw new ObjectDisposedException(nameof(IServiceProvider)) : service);
}
