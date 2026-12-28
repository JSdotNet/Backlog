using System.Net;
using System.Net.Sockets;
using System.Security.Claims;

using Backlog.Channel.Mcp;
using Backlog.Channel.Mcp.Extensions;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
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
/// The loopback Streamable HTTP MCP listener the desktop head serves from inside its own
/// process, on <c>127.0.0.1</c> only (local ADR 0093 §1), and the pop-out pages at
/// <c>/window/{surfaceId}</c> beside it (local ADR 0098 §10, <see cref="SurfaceWindowPages"/>).
/// </summary>
/// <remarks>
/// Constructed rather than hosted, like <c>TaskSyncWorker</c> (local ADR 0093 §2). The web
/// harness maps the same endpoint with <c>MapMcp()</c> and has neither this listener nor its
/// checks (local ADR 0093 §20). See <see cref="BridgeToDesktopContainer"/> for the two containers.
/// </remarks>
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
    /// </summary>
    /// <remarks>
    /// A slot, not the host: building a <c>WebApplication</c> on the thread that raised the
    /// event would hold up a screen, so <see cref="TransitionAsync"/> builds it on the chain.
    /// </remarks>
    private Listener? _listener;

    /// <summary>
    /// Every start and every release this worker has queued, in order, as one chain.
    /// </summary>
    /// <remarks>
    /// Chained so a release always finishes before the next bind of the same port begins;
    /// run concurrently, a quick second port change collides with itself. Continued on
    /// <see cref="TaskScheduler.Default"/> to keep the release off a screen's thread.
    /// </remarks>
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

    /// <summary>The grant tokens the broker mints (local ADR 0093 §10), or null in a container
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
    /// to be — most often a port already in use.
    /// </summary>
    /// <remarks>A collision is reported, never retried on another port (local ADR 0093 §1).</remarks>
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
        // here: the chain finds it is not the current one any more and lets the host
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
    /// Tries the configured port again after a bind that failed — the Settings page's
    /// Retry. Does nothing while a listener is current or once the worker is disposed;
    /// otherwise clears <see cref="LastError"/> and queues the start on <see cref="_pending"/>
    /// as a port change does.
    /// </summary>
    /// <remarks>Always the same port, never another (local ADR 0093 §1).</remarks>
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
    /// </summary>
    /// <remarks>
    /// Through <see cref="IDisposable"/> because <see cref="WebApplication"/> implements
    /// <see cref="IHost"/> explicitly. Synchronous on purpose: Kestrel closes its socket before
    /// <c>Dispose</c> returns, so a relaunch never meets its own process holding the port.
    /// </remarks>
    private static void Release(WebApplication listener) => ((IDisposable)listener).Dispose();

    /// <summary>
    /// Brings the listener into line with the configured port: started when there is
    /// none, and rebound when the port moved under it. There is no switch to turn it off.
    /// </summary>
    /// <remarks>
    /// A running listener on its port is left alone: <c>McpChanged</c> also fires for other
    /// settings, and rebinding would drop a session mid-call. Nothing blocks here, since this may
    /// run on a screen's thread; the work is queued on <see cref="_pending"/>.
    /// </remarks>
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
            // a port the previous one has not given back yet.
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
    /// </summary>
    /// <remarks>
    /// <c>Unwrap</c> so the chain carries the task that finishes the transition, not the one
    /// that starts it; <see cref="CancellationToken.None"/> because a queued release still has
    /// to run while the window closes, to give the port back.
    /// </remarks>
    private Task Continue(Task previous, Listener? releasing, Listener? starting) =>
        previous
            .ContinueWith(
                _ => TransitionAsync(releasing, starting),
                CancellationToken.None,
                TaskContinuationOptions.DenyChildAttach,
                TaskScheduler.Default)
            .Unwrap();

    /// <summary>Let the previous listener go, then build and bind the new one. Never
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
    /// </summary>
    /// <remarks>
    /// The ownership check is under <see cref="_gate"/>, so a host is either handed to a
    /// current slot or released here, never both and never neither.
    /// </remarks>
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
        // categories, Backlog's own and the Razor components' reach it, at Warning and
        // above - the SDK's error for a tool that throws, an audit write that failed, a
        // page whose circuit broke - and never Kestrel's, routing's or hosting's
        // per-request lines.
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new HeadLogForwarder(_services.GetService<ILoggerFactory>(), _log));
        builder.Logging.AddFilter<HeadLogForwarder>(category: null, LogLevel.None);
        builder.Logging.AddFilter<HeadLogForwarder>("ModelContextProtocol", LogLevel.Warning);
        builder.Logging.AddFilter<HeadLogForwarder>("Backlog", LogLevel.Warning);
        builder.Logging.AddFilter<HeadLogForwarder>("Microsoft.AspNetCore.Components", LogLevel.Warning);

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
        // principal names nobody (ADR 0093 §14).
        builder.Services.AddBacklogMcpServer(McpAudit.SharedTokenCaller).WithHttpTransport();

        // The pop-out pages' own services, before the bridge: what the listener
        // composes itself is never forwarded, so a page's IShellWindows is the
        // listener's and never the head's own instance.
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

        // The pop-out pages and their files (local ADR 0098 §10), behind the same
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

        // And Claude Code's own OpenTelemetry logs (local ADR 0093 §8), on the same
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

        // And the question relay's hook script (local ADR 0094 §10), the bytes this app embeds
        // and writes to <app data>\hooks on start, behind the same guard.
        app.MapGet(AskBacklogHook.RoutePath, () => Results.Bytes(AskBacklogHook.Bytes, AskBacklogHook.ContentType));

        // And the long poll a dispatcher waits on for session requests (local ADR 0094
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

        // And the report a scheduled run's hook posts (local ADR 0094 §11), behind the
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
        // for the Herdr mods grant alone (McpScopePolicies.RoutePolicy, local ADR 0093 §11).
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
    /// Binds the port, and reports it either way through <see cref="Changed"/>. Never
    /// throws, so the chain is never left faulted; awaited in <see cref="TransitionAsync"/>
    /// only so the next transition queues behind this bind.
    /// </summary>
    private async Task StartAsync(Listener slot, WebApplication listener)
    {
        var port = slot.Port;

        try
        {
            // No token to mint first: since the shared token was retired (local ADR 0093 §10) every client presents a grant token the broker mints on demand.
            await listener.StartAsync(_lifetime.Token).ConfigureAwait(false);

            lock (_gate)
            {
                // Somebody moved the port while this was binding: that
                // listener has already been disposed and this one is not ours
                // to report.
                if (!ReferenceEquals(_listener, slot)) return;

                IsListening = true;
                LastError = null;
                // Built by the shared helper, not restated here: the Claude
                // registration is written from the same helper, and a listener
                // answering at one string while Claude is given another would be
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
    /// The checks in front of every request, in the order a refusal is cheapest, all before
    /// <c>MapMcp</c> so none can let a tool run first. The predicates are
    /// <see cref="McpLoopbackGuard"/>'s, in <c>Backlog.Channel.Mcp</c>, where a test can reach them.
    /// </summary>
    /// <remarks>
    /// A header sent more than once is refused: honouring either copy would be choosing which
    /// caller to believe. Decision: local ADR 0093 §1
    /// </remarks>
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
        // the right token included, before the token is even compared (local ADR 0093 §14).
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

        // A grant token (local ADR 0093 §10), or the BACKLOG_MCP_TOKEN escape hatch where a debug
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
        // needs no restart (local ADR 0093 §13). Only a missing header qualifies — a header that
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
        // ADR 0093 §10 and §11).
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
    /// listener's container, without composing any of them twice (local ADR 0093 §2).
    /// </summary>
    /// <remarks>
    /// One desktop scope per listener request, as <c>TaskSyncWorker.ResolveSession</c> opens per
    /// cycle; a singleton port is handed over as the instance, because the listener's container
    /// disposes what a factory gives it. The ports are read off the tool constructors, not listed.
    /// </remarks>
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
        // 0098 §10): a pane injects whatever it needs, so no list read off a few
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
    /// Every service the tool classes are constructed from, plus the services the
    /// request filters and the routes beside <c>/mcp</c> resolve, narrowed by the probe
    /// to the ones the desktop container has.
    /// </summary>
    /// <remarks>
    /// The appended types appear in no tool's constructor, so the reflection would miss them.
    /// A host with no <see cref="IServiceProviderIsService"/> forwards everything, which fails
    /// loudly rather than serving a tool the wrong instance.
    /// </remarks>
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
            // Windows Hello for a work:admin tool (local ADR 0093 §17), which the step-up filter
            // reads from this container: missing, every such call would be refused unlogged.
            .Append(typeof(Backlog.SharedKernel.IUserConsent))
            .Append(typeof(ILoopRegister))
            .Append(typeof(DispatcherContact))
            // The routes and call filters beside /mcp read these too. A Sessions tool's constructor named them until
            // its use case took them in its handler, which resolves in the head's own container.
            .Append(typeof(IScheduleRegister))
            .Append(typeof(IRepositoryDirectory))
            .Append(typeof(IDeliveryRunSource))
            .Append(typeof(IAgentLimitsReader))
            .Append(typeof(IProjectManagerDigest))
            .Append(typeof(TimeProvider))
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
