using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Tests;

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
        services.AddTransient(_ => _closed ? throw Gone() : service);

    /// <summary>Makes <see cref="IServiceProviderIsService"/> go with the window.</summary>
    /// <remarks>The container answers for that one itself, whatever is registered, so the
    /// provider is wrapped instead.</remarks>
    public void AddServiceCheck(BunitServiceProvider services) =>
        services.UseServiceProviderFactory(registered =>
        {
            var container = registered.BuildServiceProvider();
            return new WindowProvider(this, container, container);
        });

    /// <summary>Fails with the error a redraw let out to the page, if one did.</summary>
    public static async Task AssertNoRedrawFailedAsync(BunitContext context)
    {
        var failure = context.Renderer.UnhandledException;
        Assert.False(failure.IsCompleted, failure.IsCompleted ? $"The redraw failed: {await failure}" : null);
    }

    private static ObjectDisposedException Gone() => new(nameof(IServiceProvider));

    /// <summary>Answers for itself wherever a provider is asked for, so no component gets hold
    /// of the container behind it.</summary>
    private sealed class WindowProvider(ClosingWindow window, IServiceProvider inner, IAsyncDisposable owned)
        : IServiceProvider, IServiceScopeFactory, IServiceScope, IAsyncDisposable
    {
        public IServiceProvider ServiceProvider => this;

        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IServiceProvider) || serviceType == typeof(IServiceScopeFactory)) return this;
            if (serviceType == typeof(IServiceProviderIsService) && window._closed) throw Gone();
            return inner.GetService(serviceType);
        }

        public IServiceScope CreateScope()
        {
            var scope = inner.CreateAsyncScope();
            return new WindowProvider(window, scope.ServiceProvider, scope);
        }

        public void Dispose() => ((IDisposable)owned).Dispose();

        public ValueTask DisposeAsync() => owned.DisposeAsync();
    }
}
