using System.Net;
using System.Net.Sockets;
using System.Security.Claims;

using Backlog.Desktop.UI.Extensions;
using Backlog.Desktop.UI.Mcp;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Desktop.Mcp;

/// <summary>
/// The loopback listener local ADR 0012 §1 decided: a Streamable HTTP MCP
/// endpoint the desktop application serves from inside its own process, on
/// <c>127.0.0.1</c> and nothing else.
/// <para>
/// A plain object whose constructor queues the listener's build and bind,
/// on a thread pool thread rather than its own, instead of an
/// <c>IHostedService</c>, and shaped on <c>TaskSyncWorker</c> deliberately —
/// §2 names it as the pattern. The reasoning is that worker's own: "There is no
/// hosted service anywhere in this repository because there is nowhere for one
/// to start: a <c>BackgroundService</c> would be started by the generic host
/// behind the browser harness and never by the MAUI desktop head." Something
/// both heads can resolve after <c>Build()</c> starts in both. That is also why
/// nothing here is asynchronous at the edges — it is not started, it is
/// constructed.
/// </para>
/// <para>
/// <b>The web harness does not use this class</b>, and that is the arrangement
/// rather than an omission. The harness already has a Kestrel pipeline, so it
/// maps the same endpoint onto it with <c>MapMcp()</c>; what both hosts share is
/// <see cref="BacklogMcpServerRegistration.AddBacklogMcpServer"/>, which is the
/// tools and the feature gates. The two things this class adds — a listener of
/// its own, and the <c>Origin</c> and bearer-token checks in front of it — are
/// exactly the two the harness must not have: Aspire owns the harness's port, it
/// binds <c>localhost:0</c>, and the harness is not the installed app.
/// </para>
/// <para>
/// <b>Two containers.</b> The MAUI head's services are not the listener's: a
/// <c>WebApplication</c> builds a container of its own for Kestrel, routing and
/// the MCP session. §2 forbids that container from composing a second
/// <c>ITaskItems</c> or opening a second SQLite connection — "a second
/// composition would be a second <c>Changed</c> graph the panes do not listen to
/// and a second connection the sync loops do not know" — so it composes none of
/// them and forwards instead. See <see cref="BridgeToDesktopContainer"/>.
/// </para>
/// <para>
/// <b>Pop-out pages.</b> The listener also serves <c>/window/{surfaceId}</c> as an
/// interactive server page for Claude Desktop's browser pane (local ADR 0043 §7),
/// with the files it loads; see <see cref="SurfaceWindowPages"/>. A page renders this
/// head's panes, so the bridge forwards everything the head composed, one desktop
/// scope per circuit. A page carries no bearer token: it is held to the
/// <c>Origin</c> check, a loopback <c>Host</c> and the cookie its link token was
/// exchanged for (<see cref="WindowLinkTokens"/>).
/// </para>
/// </summary>
public sealed partial class McpServerWorker : IDisposable
{
    /// <summary>Where the endpoint is served from, under the listener's address.
    /// Shared with the web harness through
    /// <see cref="BacklogMcpServerRegistration.EndpointPath"/>, because the two
    /// hosts answering on different paths would make the harness prove nothing
    /// about the app.</summary>
    public const string EndpointPath = BacklogMcpServerRegistration.EndpointPath;

    /// <summary>
    /// How long a listener is given to stop before it is abandoned.
    /// <para>
    /// The generic host's own default is thirty seconds, and it is spent in full
    /// whenever a session is holding the Streamable-HTTP stream open — which is
    /// the ordinary state of a connected client rather than an unusual one. Thirty
    /// seconds is a reasonable wait for a web application draining real requests;
    /// for a switch on a settings screen it is the app appearing to have hung.
    /// </para>
    /// </summary>
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

    /// <summary>How long <see cref="Dispose"/> waits for a transition the chain
    /// has not reached yet. Longer than <see cref="ShutdownTimeout"/> because a
    /// queued step may be a release <em>and</em> a bind, and short enough that a
    /// closing window is never held on it.</summary>
    private static readonly TimeSpan DisposeDrainTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Guards <see cref="_listener"/> and <see cref="_disposed"/> together,
    /// because the two are what decide
    /// whether a listener may still be created: the settings store raising
    /// <c>McpChanged</c> on one thread while the window closes on another is
    /// otherwise a port bound after disposal, which nothing would ever release.
    /// </summary>
    private readonly Lock _gate = new();

    private readonly IServiceProvider _services;
    private readonly WorkspaceSettingsStore _settings;
    private readonly ILogger _log;

    /// <summary>Cancelled on disposal and handed to the start, so a bind still
    /// in progress when the window closes is asked to stop rather than left
    /// holding a socket in a process that is going away.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>
    /// The listener this worker currently means to have: the port it was asked
    /// for, and the host once the chain has built it.
    /// <para>
    /// A slot rather than the host itself because the host is no longer built
    /// where the decision is made. <see cref="ApplyGates"/> runs on the thread
    /// that raised the event - the one drawing the first window, or the Settings
    /// screen a port was typed into - and composing a <c>WebApplication</c> there
    /// is Kestrel, routing, the MCP server and the bridge into the head's
    /// container, all before a pixel is drawn. So the decision records a slot
    /// under <see cref="_gate"/>, and <see cref="TransitionAsync"/> builds the
    /// host into it on the chain, off that thread.
    /// </para>
    /// </summary>
    private Listener? _listener;

    /// <summary>
    /// Every start and every release this worker has queued, in order, as one
    /// chain.
    /// <para>
    /// The chain is what makes a change of the port safe to do twice in a
    /// second. Releasing a listener means disposing its host, which blocks until
    /// Kestrel has closed the socket; starting one means binding that same port.
    /// Run concurrently, the second change's start meets the first change's release
    /// still holding 5757 and reports a collision with itself — and this server
    /// does not retry on another port. Chained, the release is always finished
    /// before the next bind begins, and <see cref="_listener"/> — assigned under
    /// <see cref="_gate"/> before anything is queued — is never two listeners or
    /// one that has already been let go.
    /// </para>
    /// <para>
    /// Continued on <see cref="TaskScheduler.Default"/> on purpose: that is what
    /// takes the release off the thread that raised the event, which may be the
    /// one drawing a screen.
    /// </para>
    /// </summary>
    private Task _pending = Task.CompletedTask;

    private bool _disposed;

    /// <summary>A static web assets manifest the pages' files are read through
    /// instead of the head's own web root, or null for that web root. Only a test,
    /// which has no head output to serve from, names one.</summary>
    private readonly string? _staticWebAssetsManifest;

    /// <summary>The link tokens that admit a browser to the pop-out pages, or null
    /// in a container that registered none, whose listener then admits no page.
    /// Resolved where the listener is built and not in the constructor, which must
    /// return without waiting on the head's container.</summary>
    private volatile WindowLinkTokens? _windowLinkTokens;

    /// <summary>The grant tokens the broker mints (local ADR 0058 §3), or null in a container
    /// that composed none — the web harness — whose listener then has no grant path. The head's
    /// own instance, never a second one: a token is signed with a key that instance alone holds.
    /// Resolved where the listener is built, as <see cref="_windowLinkTokens"/> is.</summary>
    private volatile McpGrantTokens? _grantTokens;

    /// <summary>The limit on failed bearer attempts, kept by the worker rather than a
    /// listener so a port change does not reset a lockout under way.</summary>
    private readonly McpBearerLimiter _bearerLimiter;

    public McpServerWorker(
        IServiceProvider services,
        WorkspaceSettingsStore settings,
        ILogger<McpServerWorker>? log = null)
        : this(services, settings, log, staticWebAssetsManifest: null)
    {
    }

    /// <summary>The worker with the pop-out pages' files read through
    /// <paramref name="staticWebAssetsManifest"/> when it is given — for a test,
    /// which has no head output to serve them from — and the bearer limit's clock
    /// <paramref name="time"/>, the system's when null. Internal, so the container
    /// never picks it.</summary>
    internal McpServerWorker(
        IServiceProvider services,
        WorkspaceSettingsStore settings,
        ILogger<McpServerWorker>? log,
        string? staticWebAssetsManifest,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);

        _services = services;
        _settings = settings;
        _log = log ?? NullLogger<McpServerWorker>.Instance;
        _staticWebAssetsManifest = staticWebAssetsManifest;
        _bearerLimiter = new McpBearerLimiter(time);

        // The port can move while the app is running, and somebody changing it
        // is watching to see whether the listener followed.
        _settings.McpChanged += OnGateChanged;

        ApplyGates();
    }

    /// <summary>Raised when the listener starts, fails to start, or stops, so a
    /// screen showing <see cref="LastError"/> or <see cref="Address"/> can
    /// redraw. It arrives on a thread pool thread whenever a start or a stop
    /// produced it: a renderer subscribing to it has to marshal.</summary>
    public event Action? Changed;

    /// <summary>True while the listener holds its port.</summary>
    public bool IsListening { get; private set; }

    /// <summary>
    /// Why the listener is not running, or null when it is or was never asked
    /// to be.
    /// <para>
    /// The overwhelmingly likely value is a port already in use, and local ADR
    /// 0012 is explicit about what happens then: "a collision at start is
    /// reported on the row, not retried on another port, because every
    /// registration names the port". A listener that moved to 5758 by itself
    /// would be a server no <c>.mcp.json</c> in the world points at, reporting
    /// success.
    /// </para>
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>Where the endpoint is, for a settings screen to show beside the
    /// token, or null while nothing is listening. Always loopback, and always
    /// the configured port.</summary>
    public Uri? Address { get; private set; }

    /// <summary>What a person is told when the port could not be taken. The
    /// exception's own message names a socket error code and an address, which
    /// is written for whoever reads the log rather than for a settings screen;
    /// the detail goes to the log and the sentence goes here, the way
    /// <c>TaskSyncWorker.UnexpectedFailure</c> does it.</summary>
    private static string PortUnavailable(int port) =>
        $"Port {port} is already in use, so the MCP server could not start. "
        + "Close whatever is using it, or choose another port — and change it in every registration too.";

    /// <summary>What a person is told when the listener could not even be built -
    /// not a port collision, so not <see cref="PortUnavailable"/>'s sentence.</summary>
    private static string CouldNotStart(int port) =>
        $"The MCP server could not start on port {port}. The application log has the reason.";

    /// <summary>Stops the listener, releases the port, and lets go of both
    /// stores. Unsubscribing matters more than stopping the listener does, for
    /// the reason <c>TaskSyncWorker.Dispose</c> gives: a worker that stayed on a
    /// singleton store's event would be kept alive by it and would go on
    /// building listeners over a provider that has been disposed underneath
    /// it.</summary>
    public void Dispose()
    {
        Listener? listener;
        Task pending;

        lock (_gate)
        {
            if (_disposed) return;

            _disposed = true;
            listener = _listener;
            pending = _pending;
            _listener = null;
            IsListening = false;
            Address = null;
        }

        _settings.McpChanged -= OnGateChanged;

        _lifetime.Cancel();

        // Synchronously, and on purpose. Disposing the host disposes Kestrel,
        // which closes its listening socket before it returns - so by the time
        // this method ends the port is free. Handing it to the thread pool
        // instead would let a relaunch seconds later meet its own previous
        // process still holding 5757, and this server does not retry on another
        // port; it would simply report a collision with itself.
        //
        // That reasoning is shutdown's alone. A port change goes the other way -
        // see ApplyGates - because there the thread being blocked may be drawing
        // a screen, and the app carries on afterwards.
        // A slot whose host the chain has not built yet has nothing to release
        // here: the chain finds it is no longer the current one and lets the host
        // go itself, which the drain below waits for.
        if (listener?.App is { } app) Release(app);

        // And whatever the chain still owes, bounded. A listener queued by a port change
        // the window closed on top of is one this method never saw, and it holds
        // the port until its release runs. The wait is short and swallowed: a
        // chain that has not finished by now is not worth keeping the window open
        // for, and ShutdownTimeout below already caps each step of it.
        try
        {
            pending.Wait(DisposeDrainTimeout);
        }
        catch (Exception ex) when (ex is AggregateException or OperationCanceledException)
        {
            // Every failure in the chain was already logged where it happened.
        }

        _lifetime.Dispose();
    }

    /// <summary>
    /// Tries the configured port again after a bind that failed — the Settings
    /// page's Retry, for the person who has just closed whatever held the port.
    /// <para>
    /// Not a second way to start: it does nothing while a listener is current,
    /// running or still being built, and nothing once the worker is disposed. A
    /// listener that is running is left alone for the reason <see cref="ApplyGates"/>
    /// gives — a click is no reason to drop a session mid-call. Only the state a
    /// failure leaves behind, no slot at all, is one this can act on, and then it
    /// queues the start on <see cref="_pending"/> exactly as a port change does, so
    /// it never builds or binds on the thread that clicked.
    /// </para>
    /// <para>
    /// The same port, never another: §1's "not retried on another port" is about
    /// which port, not about how many times. <see cref="LastError"/> is cleared
    /// as the attempt is queued, so a screen can say it is trying instead of
    /// going on showing the last failure as if nothing had happened; a second
    /// failure sets the same sentence again.
    /// </para>
    /// </summary>
    public void Retry()
    {
        lock (_gate)
        {
            if (_disposed || _listener is not null) return;

            LastError = null;
            var starting = _listener = new Listener(_settings.McpServerPort);
            _pending = Continue(_pending, releasing: null, starting);
        }

        Changed?.Invoke();
    }

    private void OnGateChanged() => ApplyGates();

    /// <summary>
    /// Stops a listener and gives its port back.
    /// <para>
    /// Through <see cref="IDisposable"/> because <see cref="WebApplication"/>
    /// implements <see cref="IHost"/> explicitly and has no <c>Dispose</c> of
    /// its own to call. Synchronous on purpose: disposing the host disposes
    /// Kestrel, and Kestrel closes its listening socket before it returns — so
    /// when this method ends, the port is free. The asynchronous form would let
    /// a relaunch seconds later meet the previous process still holding 5757,
    /// and this server does not retry on another port; it would report a
    /// collision with itself and stop.
    /// </para>
    /// </summary>
    private static void Release(WebApplication listener) => ((IDisposable)listener).Dispose();

    /// <summary>
    /// Brings the listener into line with the configured port: started when
    /// there is none, and rebound when the port moved under it. There is no
    /// switch to turn it off — the MCP server is always on while the app runs.
    /// <para>
    /// An already-running listener on the port it was asked for is left alone
    /// rather than recycled — the same reasoning <c>TaskSyncWorker.ApplyGates</c>
    /// gives for not rescheduling its timer. That matters more here than there:
    /// <c>McpChanged</c> also fires the first time a token is generated, and
    /// tearing the port down for that would drop whatever session was mid-call.
    /// The token is read per request, so a listener never needs rebuilding for
    /// one.
    /// </para>
    /// <para>
    /// <b>Nothing blocks here, and that is the point.</b> This runs on the thread
    /// that raised the event, which may be a screen's own. Releasing a listener in place would block that
    /// thread inside <c>Host.Dispose()</c> — <c>StopAsync().GetAwaiter().GetResult()</c>,
    /// up to <see cref="HostOptions.ShutdownTimeout"/>, and with a session holding
    /// the Streamable-HTTP stream open it really does take that long — while
    /// <see cref="_gate"/> was held, so a <c>McpChanged</c> from another thread
    /// queued behind it. So the decision is made under the lock and the work is
    /// handed to <see cref="_pending"/>, which runs it off this thread and in
    /// order.
    /// </para>
    /// </summary>
    private void ApplyGates()
    {
        lock (_gate)
        {
            if (_disposed) return;

            var port = _settings.McpServerPort;
            Listener? releasing = null;
            Listener? starting = null;

            // The slot's port, because the running listener cannot be asked: a
            // port change has to rebind, and a McpChanged raised for the token
            // cannot be allowed to.
            if (_listener is not null && port != _listener.Port)
            {
                releasing = _listener;
                _listener = null;
                IsListening = false;
                Address = null;
                LastError = null;
            }

            // Recorded, not built: the build is the chain's, off this thread.
            if (_listener is null) _listener = starting = new Listener(port);

            // Both under the gate, and queued as one step: a release and the
            // start that replaces it must not overlap, or the new listener binds
            // a port the old one has not given back yet.
            if (releasing is not null || starting is not null)
            {
                _pending = Continue(_pending, releasing, starting);
            }
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Queues one transition behind whatever the chain is already doing, on a
    /// thread pool thread.
    /// <para>
    /// <c>Unwrap</c> because the continuation is itself asynchronous: without it
    /// the chain would carry the task that <em>starts</em> the transition rather
    /// than the one that finishes it, and the next change would run on top of this
    /// one. <see cref="CancellationToken.None"/> for the same reason
    /// <see cref="Dispose"/> waits: a queued release still has to run when the
    /// window is closing, because it is what gives the port back.
    /// </para>
    /// </summary>
    private Task Continue(Task previous, Listener? releasing, Listener? starting) =>
        previous
            .ContinueWith(
                _ => TransitionAsync(releasing, starting),
                CancellationToken.None,
                TaskContinuationOptions.DenyChildAttach,
                TaskScheduler.Default)
            .Unwrap();

    /// <summary>Let the old listener go, then build and bind the new one. Never
    /// throws: every failure inside it is caught and reported through
    /// <see cref="LastError"/> and the log, so the chain is never faulted and the
    /// next change is never queued behind a broken task.</summary>
    private async Task TransitionAsync(Listener? releasing, Listener? starting)
    {
        if (releasing is not null)
        {
            try
            {
                // Null when the slot was replaced before its own step built it:
                // that step found itself superseded and let its host go already.
                if (releasing.App is { } app) Release(app);
            }
            catch (Exception ex)
            {
                // A host that would not stop is not a reason to refuse to start
                // the next one; the bind below will say so if the port is still
                // held.
                LogPreviousListenerStopFailed(_log, ex);
            }

            // The port is free and the screen says "not listening" already - but
            // only now is that true, and a person who moved the port is watching
            // the row say so.
            Changed?.Invoke();
        }

        if (starting is not null && Build(starting) is { } built) await StartAsync(starting, built).ConfigureAwait(false);
    }

    /// <summary>
    /// Builds the slot's host and hands it to the slot, or answers null when there
    /// is nothing to start: the slot was superseded or the worker disposed while
    /// this step waited, or the build itself failed.
    /// <para>
    /// The ownership check is under <see cref="_gate"/>, the lock
    /// <see cref="Dispose"/> and <see cref="ApplyGates"/> take to replace the
    /// slot, so a host is either handed to a slot that is still current - and
    /// whoever replaces it later finds it there to release - or released here.
    /// Never both and never neither.
    /// </para>
    /// </summary>
    private WebApplication? Build(Listener slot)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_listener, slot)) return null;
        }

        WebApplication app;
        try
        {
            app = CreateListener(slot.Port);
        }
        catch (Exception ex)
        {
            bool current;
            lock (_gate)
            {
                current = ReferenceEquals(_listener, slot);
                if (current)
                {
                    _listener = null;
                    LastError = CouldNotStart(slot.Port);
                }
            }

            // A slot replaced meanwhile - a port change, or the window closing
            // and disposing the head's container under the build - is nobody's
            // failure to report.
            if (current)
            {
                LogListenerBuildFailed(_log, ex, slot.Port);
                Changed?.Invoke();
            }

            return null;
        }

        lock (_gate)
        {
            if (ReferenceEquals(_listener, slot))
            {
                slot.App = app;
                return app;
            }
        }

        try
        {
            Release(app);
        }
        catch (Exception ex)
        {
            // Never bound, so it holds no port; nothing to tell anyone but the log.
            LogSupersededListenerDisposeFailed(_log, ex);
        }

        return null;
    }

    /// <summary>
    /// The listener, built but not yet bound.
    /// <para>
    /// A <c>WebApplication</c> rather than a bare Kestrel host because
    /// <c>MapMcp</c> is an endpoint and needs routing under it, and because the
    /// slim builder is the arrangement the ASP.NET Core team maintains for a
    /// host embedded in something else.
    /// </para>
    /// </summary>
    private WebApplication CreateListener(int port)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(McpServerWorker).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory
        });

        // The MAUI head already has logging arranged - a file in an installed
        // build, the debugger in a Debug one - and this listener is not a second
        // application with a second log. Its own providers are cleared and what
        // matters is written to the head's log: the worker's own lines through
        // _log, and the listener's through HeadLogForwarder. Only the MCP SDK's
        // categories and Backlog's own reach it, at Warning and above - the SDK's
        // error for a tool that throws, an audit write that failed - and never
        // Kestrel's, routing's or hosting's per-request lines.
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new HeadLogForwarder(_services.GetService<ILoggerFactory>(), _log));
        builder.Logging.AddFilter<HeadLogForwarder>(category: null, LogLevel.None);
        builder.Logging.AddFilter<HeadLogForwarder>("ModelContextProtocol", LogLevel.Warning);
        builder.Logging.AddFilter<HeadLogForwarder>("Backlog", LogLevel.Warning);

        // Shutdown is a port change here, not a deployment draining traffic.
        // See ShutdownTimeout: the host's own thirty seconds is spent in full
        // whenever a session holds the stream open.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);

        builder.WebHost.ConfigureKestrel(options =>
        {
            // Loopback and not Any: §1 binds this to the loopback interface, and
            // the binding is half of why a bearer token is enough. A listener on
            // Any would be reachable from the network the laptop is on, where
            // neither the token's strength nor the Origin check was chosen to be
            // the only defence.
            options.Listen(IPAddress.Loopback, port);

            // And both spellings of loopback, because a registration says
            // "localhost" and Windows resolves that to ::1 first. Bound to 127.0.0.1
            // alone, a hand-written http://localhost:5757/mcp is refused while the
            // app is running and listening - the failure that looks exactly like
            // the app not being open.
            //
            // Guarded rather than tried and caught: Listen only records an
            // endpoint, so a machine with IPv6 switched off would fail at the
            // bind, taking the working IPv4 listener down with it. A bind that
            // fails with IPv6 supported is a port collision, and §1 has that
            // reported rather than worked around - quietly falling back to IPv4
            // would be a server half the registrations cannot reach, reporting
            // success.
            if (Socket.OSSupportsIPv6) options.Listen(IPAddress.IPv6Loopback, port);
        });

        // The audit names the caller the guard's principal carries — a grant by its name and
        // id, or the escape hatch's fixed caller — and that fixed name only for a call whose
        // principal names nobody (ADR 0058 §3).
        builder.Services.AddBacklogMcpServer(McpAudit.SharedTokenCaller).WithHttpTransport();

        // The pop-out pages' own services, before the bridge: what the listener
        // composes itself is never forwarded, so a page's IShellWindows is a
        // browser's and not the head's windows.
        SurfaceWindowPages.AddTo(builder.Services);

        if (_staticWebAssetsManifest is not null)
        {
            builder.WebHost.UseSetting(WebHostDefaults.StaticWebAssetsKey, _staticWebAssetsManifest);
            builder.WebHost.UseStaticWebAssets();
        }

        BridgeToDesktopContainer(builder.Services);

        _windowLinkTokens ??= _services.GetService<WindowLinkTokens>();
        _grantTokens ??= _services.GetService<McpGrantTokens>();

        var app = builder.Build();

        // Before MapMcp and therefore before any tool runs, which is the
        // requirement rather than a preference: a refusal that happened after
        // dispatch would already have read somebody's backlog.
        app.Use(GuardAsync);

        // The pop-out pages and their files (local ADR 0043 §7), behind the same
        // Use: a page is held to the Origin check, and its bearer token is the link
        // token's cookie, because a browser loading a page has none to send.
        SurfaceWindowPages.Map(app);

        app.MapMcp(EndpointPath);

        // The hook telemetry beside it, behind the same guard: the Use above covers
        // every path on this listener, not only /mcp.
        app.MapPost(BacklogTelemetryEndpoint.RoutePath, async context =>
        {
            context.Response.StatusCode = await BacklogTelemetryEndpoint.AcceptAsync(
                context.Request.Body,
                context.Request.ContentLength,
                context.RequestServices.GetRequiredService<IDeliveryRunTelemetry>(),
                context.RequestServices.GetService<SessionPrompts>(),
                context.RequestAborted).ConfigureAwait(false);
        });

        // And Claude Code's own OpenTelemetry logs (local ADR 0024), on the same
        // port and behind the same guard: the exporter carries the bearer token as
        // an OTLP header, and sends no Origin.
        app.MapPost(ClaudeCodeLogsEndpoint.RoutePath, async context =>
        {
            var reply = await ClaudeCodeLogsEndpoint.AcceptAsync(
                context.Request.Body,
                context.Request.ContentLength,
                context.Request.ContentType,
                context.Request.Headers.ContentEncoding,
                context.RequestServices.GetRequiredService<IClaudeApiRequestStore>(),
                context.RequestAborted).ConfigureAwait(false);

            context.Response.StatusCode = reply.StatusCode;
            if (reply.ContentType is not null) context.Response.ContentType = reply.ContentType;
            if (reply.Failure is not null) LogTelemetryStoreFailed(_log, reply.Failure);
            if (reply.RetryAfterSeconds is { } retryAfter) context.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (reply.Body.Length > 0) await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted).ConfigureAwait(false);
        });

        // And the question relay's hook script (local ADR 0041), the bytes this app embeds
        // and writes to <app data>\hooks on start, behind the same guard.
        app.MapGet(AskBacklogHook.RoutePath, () => Results.Bytes(AskBacklogHook.Bytes, AskBacklogHook.ContentType));

        // And the long poll a dispatcher waits on for session requests (local ADR 0038
        // §4), behind the same guard: the bearer token is the one /mcp takes. It
        // answers 404 while the session-requests flag is off.
        app.MapGet(SessionRequestWaitEndpoint.RoutePath, async context =>
        {
            SessionRequestWaitEndpoint.Reply reply;

            try
            {
                reply = await SessionRequestWaitEndpoint.WaitAsync(
                    context.RequestServices.GetRequiredService<ISessionRequestStore>(),
                    context.RequestServices.GetRequiredService<IAppFeatureSettings>(),
                    TimeProvider.System,
                    context.RequestAborted,
                    questions: context.RequestServices.GetService<IWaitingQuestionStore>(),
                    sessions: context.RequestServices.GetService<IAgentSessionSource>(),
                    sessionId: context.Request.Query["sessionId"].ToString(),
                    loops: context.RequestServices.GetService<ILoopRegister>(),
                    contact: context.RequestServices.GetService<DispatcherContact>(),
                    limits: context.RequestServices.GetService<IAgentLimitsReader>()).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                // The dispatcher went away mid-wait; there is nobody to answer.
                return;
            }

            context.Response.StatusCode = reply.StatusCode;
            if (reply.Failure is not null && reply.StatusCode == 503) LogSessionRequestQueueReadFailed(_log, reply.Failure);
            else if (reply.Failure is not null) LogSessionRequestWaitServedPastFailure(_log, reply.Failure);
            if (reply.RetryAfterSeconds is { } retryAfter) context.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (reply.Body.Length == 0) return;

            context.Response.ContentType = SessionRequestWaitEndpoint.Reply.ContentType;
            await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted).ConfigureAwait(false);
        });

        // And the report a scheduled run's hook posts (local ADR 0051 §1), behind the
        // same guard and bearer token. It answers 404 while the sessions flag is off.
        app.MapPost(ScheduleRunReportEndpoint.RoutePath, async context =>
        {
            var reply = await ScheduleRunReportEndpoint.AcceptAsync(
                context.Request.Body,
                context.Request.ContentLength,
                context.RequestServices.GetRequiredService<IScheduleRegister>(),
                context.RequestServices.GetRequiredService<IAppFeatureSettings>(),
                context.RequestServices.GetService<IAgentSessionSource>(),
                TimeProvider.System,
                context.RequestAborted).ConfigureAwait(false);

            context.Response.StatusCode = reply.StatusCode;
            if (reply.Failure is not null) LogScheduledRunReportFailed(_log, reply.Failure);
            if (reply.RetryAfterSeconds is { } retryAfter) context.Response.Headers.RetryAfter = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (reply.Body.Length == 0) return;

            context.Response.ContentType = ScheduleRunReportEndpoint.Reply.ContentType;
            await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted).ConfigureAwait(false);
        });

        // And the note the herdr Changes mod leaves on a changed line, behind the same guard and
        // for the Herdr mods grant alone (McpScopePolicies.RoutePolicy, local ADR 0058 §4).
        app.MapPost(ChangeNoteEndpoint.RoutePath, async context =>
        {
            var reply = await ChangeNoteEndpoint.AcceptAsync(
                context.Request.Body,
                context.Request.ContentLength,
                context.RequestServices.GetRequiredService<IDevbookAnnotationStore>(),
                context.RequestServices.GetRequiredService<IDevbookFolderSource>(),
                context.RequestServices.GetRequiredService<IRepositoryDirectory>(),
                context.RequestAborted).ConfigureAwait(false);

            context.Response.StatusCode = reply.StatusCode;
            context.Response.ContentType = ChangeNoteEndpoint.Reply.ContentType;
            await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted).ConfigureAwait(false);
        });

        return app;
    }

    /// <summary>
    /// Binds the port, and reports it either way.
    /// <para>
    /// Never awaited by the thread that asked for it: the constructor and a port
    /// change both run on the thread drawing the window, and what happened arrives
    /// through <see cref="Changed"/> the way a sync cycle's result does. It is
    /// awaited inside <see cref="TransitionAsync"/> only so the next transition
    /// queues behind this bind rather than beside it. Everything is caught, so
    /// the chain is never left faulted.
    /// </para>
    /// </summary>
    private async Task StartAsync(Listener slot, WebApplication listener)
    {
        var port = slot.Port;

        try
        {
            // No token to mint first: since the shared token was retired (local ADR 0058,
            // Phase 1) every client presents a grant token the broker mints on demand.
            await listener.StartAsync(_lifetime.Token).ConfigureAwait(false);

            lock (_gate)
            {
                // Somebody moved the port while this was binding: that
                // listener has already been disposed and this one is not ours
                // to report.
                if (!ReferenceEquals(_listener, slot)) return;

                IsListening = true;
                LastError = null;
                // Built by the shared helper, not restated here: the tools pane
                // writes a registration from the same helper, and a listener
                // answering at one string while a row registers another would be
                // drift this app caused itself.
                Address = BacklogMcpServerRegistration.EndpointUri(port);
            }

            LogListening(_log, port, EndpointPath);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window closed mid-bind. Nothing failed, and there is nobody
            // left to tell about it.
            Release(listener);
            return;
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_listener, slot))
                {
                    _listener = null;
                    IsListening = false;
                    Address = null;
                    LastError = PortUnavailable(port);
                }
            }

            Release(listener);

            LogBindFailed(_log, ex, port);
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// The two checks in front of every request, in the order a refusal is
    /// cheapest. Both reject before <c>MapMcp</c> is reached, so neither can let
    /// a tool run first.
    /// <para>
    /// The predicates themselves are <see cref="McpLoopbackGuard"/>'s, in
    /// <c>Backlog.Desktop.UI</c>, because no test project can reference a MAUI
    /// head and this is the security surface of the feature. What is left here
    /// is the header plumbing and the status codes.
    /// </para>
    /// <para>
    /// A header sent more than once is refused outright, which is a decision
    /// this method makes rather than the predicate. Two <c>Origin</c>s is not
    /// something a browser produces, so it is a confused proxy or an attempt to
    /// have one of the two read — and honouring either would be choosing which
    /// caller to believe.
    /// </para>
    /// </summary>
    private async Task GuardAsync(HttpContext context, RequestDelegate next)
    {
        var origin = context.Request.Headers.Origin;

        if (origin.Count > 1 || !McpLoopbackGuard.IsLoopbackOrigin(origin.Count == 0 ? null : origin[0]))
        {
            // Forbidden rather than Unauthorized: this is not a credential the
            // caller could supply and retry with, and answering "authenticate"
            // would invite it to try.
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            LogRefusedNonLoopbackOrigin(_log);
            return;
        }

        // A page and its files carry no bearer token: a browser loading a page has
        // none to send. They carry the link token's cookie instead, and only their
        // paths do; /mcp and the routes beside it never accept it.
        if (SurfaceWindowPages.IsPagePath(context.Request.Path))
        {
            // Addressed to loopback by name, or it is a rebound site reading a
            // page with no Origin to refuse it on.
            if (!SurfaceWindowPages.IsLoopbackHost(context.Request.Host))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                LogPopOutRefusedNonLoopbackHost(_log);
                return;
            }

            if (!await SurfaceWindowPages.AdmitAsync(context, _windowLinkTokens).ConfigureAwait(false))
            {
                if (context.Response.StatusCode == StatusCodes.Status401Unauthorized)
                {
                    LogPopOutRefusedNoLinkToken(_log);
                }

                return;
            }

            await next(context).ConfigureAwait(false);
            return;
        }

        // Locked out after too many failed attempts: every bearer request is refused,
        // the right token included, before the token is even compared (local ADR 0058,
        // Phase 0).
        if (_bearerLimiter.RetryAfter() is { } wait)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            // Debug, not Warning: the trip was the warning, and a minute of every
            // session's retries would bury it.
            LogRefusedLockedOut(_log);
            return;
        }

        var authorization = context.Request.Headers.Authorization;

        // A grant token (local ADR 0058 §3), or the BACKLOG_MCP_TOKEN escape hatch where a debug
        // setting switched it on. No token kept in settings.json is accepted: the shared token
        // and the hook and telemetry tokens beside it were retired with Phase 1.
        var environmentToken = _settings.EnvironmentMcpToken;
        var credential = authorization.Count > 1
            ? McpCredential.None
            : McpLoopbackGuard.Identify(authorization.Count == 0 ? null : authorization[0], environmentToken);

        // A grant token only when the escape hatch did not match, so its fixed-time comparison
        // runs first and a static token is never parsed as a JWT.
        McpGrantValidation? grant = null;

        if (credential == McpCredential.None
            && authorization.Count == 1
            && _grantTokens is { } grantTokens
            && McpLoopbackGuard.GrantTokenCandidate(authorization[0]) is { } candidate)
        {
            grant = await grantTokens.ValidateAsync(candidate, context.RequestAborted).ConfigureAwait(false);

            if (grant.Principal is not null) credential = McpCredential.Grant;
        }

        // No Authorization header at all, and the person opened the Unauthenticated row: the
        // call is admitted under the row's scopes, read per request so opening or closing it
        // needs no restart (local ADR 0059 §3). Only a missing header qualifies — a header that
        // is present but bad stays a 401 below, so the headersHelper mints again, and is never
        // downgraded to these scopes.
        ClaimsPrincipal? principal = null;

        if (credential == McpCredential.None
            && authorization.Count == 0
            && _settings.McpServerUnauthenticatedScopes is { Count: > 0 } opened)
        {
            principal = McpScopePolicies.Unauthenticated(opened);
        }

        if (credential == McpCredential.None && principal is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Bearer";

            if (grant is { Refusal: { } refusal })
            {
                // The refusal and nothing else: the token is a credential, and a refused one
                // names no grant this listener has checked.
                LogRefusedGrantToken(_log, refusal);

                // A token this listener never signed is a guess and counts towards the
                // lockout. An expired, revoked or superseded one was signed here, so its
                // client is real and the headersHelper's next mint is the fix.
                if (refusal == McpGrantRefusal.BadToken
                    && _bearerLimiter.Fail() is { } trippedByGrant)
                {
                    await RecordLockoutAsync(trippedByGrant).ConfigureAwait(false);
                }

                return;
            }

            if (McpLoopbackGuard.GrantTokenCandidate(authorization.Count == 1 ? authorization[0] : null) is null
                && authorization.Count == 1)
            {
                // A bearer that is no grant token: most likely a registration still carrying the
                // retired shared token. The log says what fixes it.
                LogRefusedStaticBearer(_log);
            }
            else
            {
                LogRefusedNoBearer(_log);
            }

            // Counted towards the lockout only while a static token is accepted at all: with the
            // escape hatch off there is no static secret to guess, a JWT's signature is not one
            // a guesser reaches, and a session still sending the retired token would otherwise
            // lock every other session out the moment it restarted against this build.
            if (environmentToken is not null
                && _bearerLimiter.Fail() is { } tripped)
            {
                await RecordLockoutAsync(tripped).ConfigureAwait(false);
            }
            return;
        }

        // Who the call is: the tokenless caller admitted above, a grant's own principal, or the
        // fixed one of the static token it matched. The route's named policy is asked of it
        // here, and each tool's by the call filter after it; the audit names its caller (local
        // ADR 0058 §3, §4).
        principal ??= credential switch
        {
            McpCredential.Grant => grant!.Principal!,
            McpCredential.Mcp => McpScopePolicies.SharedTokenCaller,
            _ => throw new InvalidOperationException($"No principal is defined for the credential {credential}.")
        };

        var policies = context.RequestServices.GetRequiredService<IAuthorizationService>();

        if (!await McpScopePolicies.AuthorizeRouteAsync(policies, principal, context.Request.Path.Value).ConfigureAwait(false))
        {
            // Forbidden with insufficient_scope, as RFC 6750 §3.1 words it: the token is good,
            // and a new one for the same grant would be refused the same way.
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.Headers.WWWAuthenticate = "Bearer error=\"insufficient_scope\"";
            LogRefusedInsufficientScope(_log, McpScopePolicies.CallerOf(principal), context.Request.Path.Value);
            return;
        }

        context.User = principal;

        await next(context).ConfigureAwait(false);
    }

    /// <summary>Says a lockout started, in the log and in the audit log. A write the
    /// audit log refuses goes to the log instead: the lockout holds either way.</summary>
    private async Task RecordLockoutAsync(McpAuditRecord record)
    {
        LogLockoutStarted(_log, McpBearerLimiter.MaxFailures, McpBearerLimiter.Window.TotalSeconds, McpBearerLimiter.Lockout.TotalSeconds);

        try
        {
            if (_services.GetService<IMcpAuditLog>() is { } audit)
            {
                await audit.AppendAsync(record, CancellationToken.None).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // The audit write must never be the reason the guard fails.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogLockoutAuditWriteFailed(_log, ex);
        }
    }

    /// <summary>
    /// Makes the desktop application's own instances answerable from inside the
    /// listener's container, without composing any of them twice.
    /// <para>
    /// One scope of the MAUI container is opened per listener request and
    /// registered as a scoped service, so the container disposes it with the
    /// request; every port is then resolved out of <em>that</em> scope. It is
    /// the arrangement <c>TaskSyncWorker.ResolveSession</c> uses per cycle, for
    /// the same reason: <c>ITaskItems</c> and <c>IRoadmapPlanning</c> are
    /// registered <c>AddScoped</c>, and a singleton holding one would pin it.
    /// </para>
    /// <para>
    /// A port the head composed as a singleton is the exception: it is handed over
    /// as the instance, resolved from the desktop root here, at build, the way
    /// <see cref="SurfaceWindowPages.Forward"/> hands over every other singleton. The
    /// listener's container disposes whatever a factory gives it when the scope that
    /// asked ends, so a singleton store forwarded through a scoped factory was
    /// disposed with the first request or page that ended, and went on serving the
    /// main window disposed. An instance registered as one is never the container's
    /// to dispose. The lifetime is read off <see cref="DesktopServiceRegistrations"/>;
    /// a head that registered no snapshot forwards every port out of the request's
    /// desktop scope, as before.
    /// </para>
    /// <para>
    /// Which ports, read off the tool classes' own constructors rather than
    /// listed here. A list would be a second statement of what the tools need,
    /// in a project that does not own them — and the group table is already
    /// where a group is added or split, so a tool that grows a dependency is
    /// carried across without this file being edited. Anything the desktop
    /// container does not provide is deliberately left un-forwarded, so that the
    /// listener's own container still answers for <c>ILogger&lt;T&gt;</c>,
    /// <c>IOptions&lt;T&gt;</c> and the rest of the framework's own services.
    /// </para>
    /// </summary>
    private void BridgeToDesktopContainer(IServiceCollection listenerServices)
    {
        var probe = _services.GetService<IServiceProviderIsService>();

        var desktop = _services.GetService<DesktopServiceRegistrations>();

        listenerServices.AddScoped(_ => _services.CreateScope());

        foreach (var port in ForwardedPorts(probe))
        {
            if (IsSingleton(desktop, port) && SingletonInstance(port) is { } instance)
            {
                listenerServices.Add(new ServiceDescriptor(port, instance));
                continue;
            }

            listenerServices.Add(new ServiceDescriptor(
                port,
                request => request.GetRequiredService<IServiceScope>().ServiceProvider.GetRequiredService(port),
                ServiceLifetime.Scoped));
        }

        // And, for the pop-out pages, everything else the head composed (local ADR
        // 0043 §7): a pane injects whatever it needs, so no list read off a few
        // constructors would do. A Blazor circuit is one scope of this container, so
        // the desktop scope opened above is one per circuit — a page has a window's
        // own view state, as a native window does. A head that registered no
        // snapshot forwards nothing more, and its page fails on the first service
        // it asks for rather than being served by a second composition.
        if (desktop is not null)
        {
            SurfaceWindowPages.Forward(listenerServices, desktop.Descriptors, _services, _log);
        }
    }

    /// <summary>Whether the head composed <paramref name="port"/> as a singleton, and
    /// only as one: a port with a scoped or transient registration beside it comes
    /// out of the request's desktop scope.</summary>
    private static bool IsSingleton(DesktopServiceRegistrations? desktop, Type port)
    {
        if (desktop is null) return false;

        var lifetimes = desktop.Descriptors
            .Where(descriptor => descriptor.ServiceType == port && !descriptor.IsKeyedService)
            .Select(descriptor => descriptor.Lifetime)
            .ToList();

        return lifetimes.Count > 0 && lifetimes.All(lifetime => lifetime == ServiceLifetime.Singleton);
    }

    /// <summary>The desktop root's own instance of a singleton port, or null when it
    /// cannot be built — that port is then forwarded through the request's desktop
    /// scope, where the tool that needs it fails as loudly as it did before.</summary>
    private object? SingletonInstance(Type port)
    {
        try
        {
            return _services.GetService(port);
        }
#pragma warning disable CA1031 // Any failure leaves the port to the scoped forward, which reports it per call.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogSingletonPortUnavailable(_log, ex, port.Name);
            return null;
        }
    }

    /// <summary>
    /// Every service the tool classes are constructed from, plus the feature
    /// switches the two request filters read, narrowed to the ones the desktop
    /// container actually has.
    /// <para>
    /// <see cref="IAppFeatureSettings"/> is named rather than discovered because
    /// nothing constructs it: <see cref="BacklogMcpServerRegistration"/>'s
    /// filters resolve it from the request, so it appears in no tool's
    /// constructor and would be missed by the reflection below.
    /// <see cref="IDeliveryRunTelemetry"/> is named for the same reason: the
    /// telemetry route beside <c>/mcp</c> resolves it, and no tool does, and
    /// <see cref="SessionPrompts"/> beside it, which the same route feeds; and
    /// <see cref="IClaudeApiRequestStore"/> for the OTLP logs route beside it, and
    /// <see cref="ISessionRequestStore"/> for the session-request wait route, which the
    /// dispatcher tools would carry across anyway but the route must not depend on, and
    /// <see cref="IWaitingQuestionStore"/> and <see cref="IAgentSessionSource"/> beside it
    /// for the answer deliveries the same route hands out, on the same grounds;
    /// <see cref="IMcpAuditLog"/>, which the audit call filter resolves per request and
    /// no tool constructs;
    /// <see cref="ILoopRegister"/> for the check-in a Manager's wait records (local ADR 0051 §3), and
    /// <see cref="DispatcherContact"/>, which the route records into and the Tasks pane
    /// reads, so the two must be the app's one instance.
    /// </para>
    /// <para>
    /// The probe is <see cref="IServiceProviderIsService"/>, which every
    /// <c>Microsoft.Extensions.DependencyInjection</c> provider offers. A host
    /// that somehow has none forwards everything, which is the behaviour that
    /// fails loudly rather than the one that silently serves a tool with the
    /// wrong instance.
    /// </para>
    /// </summary>
    private static IEnumerable<Type> ToolPorts() =>
        BacklogMcpTools.Groups
            .Select(group => group.ToolType)
            .SelectMany(type => type.GetConstructors())
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .Append(typeof(IAppFeatureSettings))
            .Append(typeof(IDeliveryRunTelemetry))
            .Append(typeof(SessionPrompts))
            .Append(typeof(IClaudeApiRequestStore))
            .Append(typeof(ISessionRequestStore))
            .Append(typeof(IWaitingQuestionStore))
            .Append(typeof(IAgentSessionSource))
            .Append(typeof(IMcpAuditLog))
            // Windows Hello for a work:admin tool (local ADR 0058 §6), which the step-up filter
            // reads from this container: missing, every such call would be refused unlogged.
            .Append(typeof(Backlog.SharedKernel.IUserConsent))
            .Append(typeof(ILoopRegister))
            .Append(typeof(DispatcherContact))
            // The caller of one request, which the listener's own container scopes per request
            // (AddBacklogMcpServer): forwarded from the head it would be one for every call.
            .Where(port => port != typeof(McpCallContext))
            .Distinct();

    private IEnumerable<Type> ForwardedPorts(IServiceProviderIsService? probe)
    {
        var ports = ToolPorts().ToList();
        var forwarded = ports.Where(port => probe?.IsService(port) ?? true).ToList();

        // Named at error rather than left to fail per request. A port the head
        // never composed is a tool that throws every time a session calls it,
        // and the exception it throws names a type rather than the arrangement
        // that is wrong. tests/Backlog.HostComposition.UnitTests is the gate
        // that stops this reaching a build; this is what says so on a machine
        // where it already did.
        var missing = ports.Except(forwarded).ToList();

        if (missing.Count > 0)
        {
            LogPortsNotComposed(_log, string.Join(", ", missing.Select(port => port.Name)));
        }

        return forwarded;
    }

    /// <summary>One listener this worker meant to have: the port it was asked
    /// for, and the host once <see cref="Build"/> has made it. Read and written
    /// under <see cref="_gate"/>.</summary>
    private sealed class Listener(int port)
    {
        public int Port { get; } = port;

        public WebApplication? App { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The MCP server's previous listener could not be stopped cleanly.")]
    private static partial void LogPreviousListenerStopFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The MCP server's listener for 127.0.0.1:{Port} could not be built.")]
    private static partial void LogListenerBuildFailed(ILogger logger, Exception exception, int port);

    [LoggerMessage(Level = LogLevel.Error, Message = "A superseded MCP listener could not be disposed.")]
    private static partial void LogSupersededListenerDisposeFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Claude Code's telemetry could not be stored; the exporter was asked to retry.")]
    private static partial void LogTelemetryStoreFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The session request queue could not be read; the dispatcher was asked to retry.")]
    private static partial void LogSessionRequestQueueReadFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The session request wait was served past a failure to read the deliveries or record the dispatcher's check-in.")]
    private static partial void LogSessionRequestWaitServedPastFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A scheduled run's report could not be recorded; the hook was asked to retry.")]
    private static partial void LogScheduledRunReportFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The MCP server is listening on http://127.0.0.1:{Port}{Path}.")]
    private static partial void LogListening(ILogger logger, int port, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The MCP server could not bind 127.0.0.1:{Port}. It will not try another port.")]
    private static partial void LogBindFailed(ILogger logger, Exception exception, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An MCP request was refused: its Origin is not loopback.")]
    private static partial void LogRefusedNonLoopbackOrigin(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A pop-out page request was refused: its Host is not loopback.")]
    private static partial void LogPopOutRefusedNonLoopbackHost(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A pop-out page request was refused: no valid link token or cookie.")]
    private static partial void LogPopOutRefusedNoLinkToken(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "An MCP request was refused with 429: failed bearer attempts locked the listener out.")]
    private static partial void LogRefusedLockedOut(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An MCP request was refused: its grant token was refused ({Refusal}).")]
    private static partial void LogRefusedGrantToken(ILogger logger, McpGrantRefusal refusal);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An MCP request was refused: it carries a static bearer token, and since the shared token was retired only grant tokens are accepted. Register it with headersHelper --grant <id> from Settings, MCP server.")]
    private static partial void LogRefusedStaticBearer(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An MCP request was refused: no valid bearer token.")]
    private static partial void LogRefusedNoBearer(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An MCP request from {Caller} was refused: its scopes do not reach {Path}.")]
    private static partial void LogRefusedInsufficientScope(ILogger logger, string? caller, string? path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Failures} failed bearer attempts within {Window}s: every bearer request is refused for {Lockout}s.")]
    private static partial void LogLockoutStarted(ILogger logger, int failures, double window, double lockout);

    [LoggerMessage(Level = LogLevel.Error, Message = "The bearer lockout could not be written to the audit log.")]
    private static partial void LogLockoutAuditWriteFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The MCP listener cannot use the desktop app's {Port} as an instance; it is forwarded per request.")]
    private static partial void LogSingletonPortUnavailable(ILogger logger, Exception exception, string port);

    [LoggerMessage(Level = LogLevel.Error, Message = "The desktop container composes no {Missing}, so the MCP tools that need them will fail when called.")]
    private static partial void LogPortsNotComposed(ILogger logger, string missing);
}
