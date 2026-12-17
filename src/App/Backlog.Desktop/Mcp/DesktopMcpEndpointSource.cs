using Backlog.Desktop.UI.Extensions;
using Backlog.Desktop.UI.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.DevPc.Abstractions;
using Backlog.SharedKernel;

namespace Backlog.Desktop.Mcp;

/// <summary>
/// This machine's own MCP server, answered for the tools pane and the Settings
/// screen's MCP server page: the configured port, whether and where the listener
/// holds it, why nothing is listening when nothing is, and the escape hatch's
/// token where a debug setting switched it on.
/// </summary>
/// <remarks>Reads the workspace settings and the worker, and decides none of it.</remarks>
public sealed class DesktopMcpEndpointSource : IMcpEndpointSource, IDisposable
{
    private readonly WorkspaceSettingsStore _settings;

    /// <summary>The worker, asked for rather than held.</summary>
    /// <remarks>
    /// Constructing <c>McpServerWorker</c> binds the port, which the head does after
    /// <c>Build()</c>; resolving this source must never be a second way to do that, so the
    /// worker is reached only by the socket properties, <see cref="Retry"/> and the subscription.
    /// </remarks>
    private readonly Func<McpServerWorker> _worker;

    private bool _listening;
    private bool _disposed;

    public DesktopMcpEndpointSource(
        WorkspaceSettingsStore settings,
        Func<McpServerWorker> worker)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(worker);

        _settings = settings;
        _worker = worker;

        _settings.McpChanged += OnChanged;
    }

    /// <inheritdoc />
    public int Port => _settings.McpServerPort;

    /// <summary>Why nothing is listening, in the worker's own words — which for
    /// the overwhelmingly likely case is the port-collision sentence that ends by
    /// telling the reader to change it in every registration too. That is
    /// precisely what the row this feeds makes actionable.</summary>
    public string? Unavailable => _worker().LastError;

    /// <inheritdoc />
    public bool IsListening => _worker().IsListening;

    /// <inheritdoc />
    /// <remarks>The worker's own <c>Address</c>, which it builds with
    /// <c>BacklogMcpServerRegistration.EndpointUri</c> as it binds — the helper a
    /// registration is written with — so it is never restated here.</remarks>
    public Uri? Endpoint => _worker().Address;

    /// <inheritdoc />
    /// <remarks>Through the store and not the worker: the port is a setting, and
    /// the worker already follows the store's <c>McpChanged</c> to rebind. Going
    /// to the worker directly would be a second path to the same rebind.</remarks>
    public string? SetPort(int port) => _settings.SetMcpServerPort(port);

    /// <inheritdoc />
    public void Retry() => _worker().Retry();

    /// <inheritdoc />
    /// <remarks>The store's, which reads it off this process's environment and only while the
    /// debug setting is on; nothing is minted or saved.</remarks>
    public string? EnsureToken() => _settings.EnvironmentMcpToken;

    /// <inheritdoc />
    public string? CurrentToken => _settings.EnvironmentMcpToken;

    /// <inheritdoc />
    /// <remarks>The command <see cref="McpTokenRetirement"/> writes into a registration it
    /// rewrites, so a row applied after the migration and a registration the migration rewrote
    /// are the same string. Null until the first start after the upgrade has made the grant.</remarks>
    public string? HeadersHelper => _settings.McpServerGrants is { } grants
        ? McpHeadersHelperScript.Command(
            McpHeadersHelperScript.PathUnder(WorkspaceSettingsStore.DefaultAppDataDirectory),
            grants.Delivery,
            McpHeadersHelperScript.IsDebugBuild)
        : null;

    /// <inheritdoc />
    /// <remarks>
    /// Written out because <c>add</c> has work of its own (<see cref="Listen"/>); combine and
    /// remove use a compare-and-swap loop, as the compiler's would, since the raise and the
    /// subscription arrive on different threads.
    /// </remarks>
    public event Action? Changed
    {
        add
        {
            // The worker's own event, taken on the first subscriber rather than
            // in the constructor. See _worker: this is the point at which asking
            // for it is safe, because nothing subscribes to a pane that is not
            // open.
            Listen();

            Action? seen;
            Action? combined;
            do
            {
                seen = _changed;
                combined = (Action?)Delegate.Combine(seen, value);
            }
            while (!ReferenceEquals(Interlocked.CompareExchange(ref _changed, combined, seen), seen));
        }

        remove
        {
            Action? seen;
            Action? remaining;
            do
            {
                seen = _changed;
                remaining = (Action?)Delegate.Remove(seen, value);
            }
            while (!ReferenceEquals(Interlocked.CompareExchange(ref _changed, remaining, seen), seen));
        }
    }

    private Action? _changed;

    /// <summary>Lets go of both events. A source that stayed on a singleton
    /// store's event would be kept alive by it, which is
    /// <c>McpServerWorker.Dispose</c>'s own reasoning for the same line.</summary>
    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _settings.McpChanged -= OnChanged;

        if (_listening)
        {
            _worker().Changed -= OnChanged;
            _listening = false;
        }
    }

    private void Listen()
    {
        if (_listening || _disposed) return;

        _listening = true;
        _worker().Changed += OnChanged;
    }

    private void OnChanged() => _changed?.Invoke();
}
