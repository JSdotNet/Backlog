using System.Net;
using System.Net.Sockets;

using Backlog.Modules.DevPc.Abstractions;
using Backlog.Modules.DevPc.Adapters.Mcp;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.DevPcs.Mcp;

/// <summary>
/// Dev PCs' own MCP listener, served from inside the app while it is open (local ADR 0103 §6), built
/// as Backlog's <c>McpServerWorker</c> is (local ADR 0012 §1, §2): Streamable HTTP on loopback alone,
/// both spellings of it, on its own port, with the <c>Origin</c> and bearer checks of
/// <see cref="DevPcsMcpGuard"/> in front of every request. It needs no Backlog.
/// </summary>
/// <remarks>
/// Constructed rather than hosted, as Backlog's is: a singleton whose first resolve starts the bind
/// on the thread pool, so the window never waits on it. The port is read once, when the app starts;
/// a collision is reported, never retried on another port.
/// </remarks>
public sealed partial class DevPcsMcpWorker : IDevPcsMcpServer, IDisposable
{
    /// <summary>How long a listener is given to stop: a connected session holds the stream open,
    /// and the host's own thirty seconds would hold the closing window as long.</summary>
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private readonly IServiceProvider _services;
    private readonly ILogger _log;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly int _port;
    private readonly DevPcsFolders _folders;
    private readonly Task _starting;

    /// <summary>Set before the listener starts, and never after.</summary>
    private string _token = string.Empty;
    private WebApplication? _app;
    private bool _disposed;

    public DevPcsMcpWorker(IServiceProvider services, IDevPcsSettingsStore settings, DevPcsFolders folders, ILogger<DevPcsMcpWorker>? log = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(folders);

        _services = services;
        _log = log ?? NullLogger<DevPcsMcpWorker>.Instance;
        _port = settings.Load().McpPort;
        _folders = folders;

        _starting = Task.Run(StartAsync);
    }

    public Uri? Address { get; private set; }

    public string? LastError { get; private set; }

    public event Action? Changed;

    /// <summary>Stops the listener and gives the port back before it returns, so a relaunch seconds
    /// later never meets this process still holding it.</summary>
    public void Dispose()
    {
        WebApplication? app;

        lock (_gate)
        {
            if (_disposed) return;

            _disposed = true;
            app = _app;
            _app = null;
            Address = null;
        }

        _lifetime.Cancel();

        if (app is not null) Release(app);

        try
        {
            _starting.Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is AggregateException or OperationCanceledException)
        {
            // Every failure of the start was logged where it happened.
        }

        _lifetime.Dispose();
    }

    private static void Release(WebApplication app) => ((IDisposable)app).Dispose();

    private async Task StartAsync()
    {
        WebApplication app;
        try
        {
            // Made here and not in the constructor, so a token file that cannot be written is a
            // server that says why rather than an app that does not open.
            _token = DevPcsMcpToken.GetOrCreate(_folders);
            app = CreateListener();
        }
        catch (Exception ex)
        {
            LogBuildFailed(_log, ex, _port);
            Report(error: $"Dev PCs' MCP server could not start on port {_port}. The application log has the reason.");
            return;
        }

        try
        {
            await app.StartAsync(_lifetime.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            Release(app);
            return;
        }
        catch (Exception ex)
        {
            Release(app);
            LogBindFailed(_log, ex, _port);
            Report(error: $"Port {_port} is already in use, so Dev PCs' MCP server could not start. Close whatever uses it, or name another port under \"mcp\" in settings.json and register again.");
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                Release(app);
                return;
            }

            _app = app;
            Address = DevPcsMcpServerRegistration.EndpointUri(_port);
            LastError = null;
        }

        LogListening(_log, _port);
        Changed?.Invoke();
    }

    private void Report(string error)
    {
        lock (_gate)
        {
            if (_disposed) return;

            LastError = error;
            Address = null;
        }

        Changed?.Invoke();
    }

    private WebApplication CreateListener()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(DevPcsMcpWorker).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory
        });

        // The head's logging, not a second log: the listener's own providers are cleared.
        builder.Logging.ClearProviders();
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);

        builder.WebHost.ConfigureKestrel(options =>
        {
            // Loopback and never Any: the binding is half of why a bearer token is enough.
            options.Listen(IPAddress.Loopback, _port);

            // And ::1, which Windows resolves localhost to first; guarded, since Listen only records
            // an endpoint and a machine with IPv6 off would fail the IPv4 bind with it.
            if (Socket.OSSupportsIPv6) options.Listen(IPAddress.IPv6Loopback, _port);
        });

        // The tools answer from the app's own instances: the list it has open, never a second one.
        builder.Services.AddSingleton(_services.GetRequiredService<IDevToolService>());
        builder.Services.AddSingleton(_services.GetRequiredService<IDevPcsToolList>());
        builder.Services.AddSingleton(_folders);

        builder.Services.AddDevPcsMcpServer().WithHttpTransport();

        var app = builder.Build();

        // Before MapMcp, so no tool runs for a request the guard refuses.
        app.Use(GuardAsync);
        app.MapMcp(DevPcsMcpServerRegistration.EndpointPath);

        return app;
    }

    private async Task GuardAsync(HttpContext context, RequestDelegate next)
    {
        var verdict = DevPcsMcpGuard.Check(
            context.Request.Headers.Origin.ToArray(),
            context.Request.Headers.Authorization.ToArray(),
            _token);

        switch (verdict)
        {
            case DevPcsMcpVerdict.ForeignOrigin:
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                LogRefusedOrigin(_log);
                return;
            case DevPcsMcpVerdict.NoToken:
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Bearer";
                LogRefusedToken(_log);
                return;
            default:
                await next(context).ConfigureAwait(false);
                return;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Dev PCs' MCP server is listening on http://localhost:{Port}/mcp.")]
    private static partial void LogListening(ILogger logger, int port);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dev PCs' MCP listener for port {Port} could not be built.")]
    private static partial void LogBuildFailed(ILogger logger, Exception exception, int port);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dev PCs' MCP server could not bind port {Port}. It will not try another port.")]
    private static partial void LogBindFailed(ILogger logger, Exception exception, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An MCP request was refused: its Origin is not loopback.")]
    private static partial void LogRefusedOrigin(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An MCP request was refused: no valid bearer token.")]
    private static partial void LogRefusedToken(ILogger logger);
}
