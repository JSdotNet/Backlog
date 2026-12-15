using System.Globalization;
using System.Net;

using Backlog.Desktop.UI.Mcp;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Backlog.Desktop.UI.Extensions;

/// <summary>
/// The MCP server both hosts register: the tool classes
/// <see cref="BacklogMcpTools"/> publishes, and the two filters that keep a tool
/// whose feature is switched off out of reach.
/// <para>
/// <b>Why it is here.</b> It has to be somewhere both hosts can call, and there
/// are exactly two: <c>src/App/Backlog.Desktop</c> (the MAUI head) and
/// <c>src/Harness/Backlog.Desktop.WebHarness</c>. The harness cannot reference
/// the MAUI head — it is a <c>WinExe</c> on a platform TFM — so the method
/// cannot live there, and writing it twice is what local ADR 0012 §2 rules out
/// when it says the two hosts keep "the tools one implementation with two
/// hosts". This project is the only one both of them already reference that
/// nothing on the <c>net11.0-android</c> path does: the mobile head reaches
/// <c>ServiceDefaults</c>, <c>Backlog.Mobile.UI</c>,
/// <c>Backlog.Modules.Sync.Adapters</c> and <c>Backlog.Modules.Work.Tasks</c>, and
/// none of those reaches back here.
/// </para>
/// <para>
/// <b>Why that is safe.</b> The package this file needs is
/// <c>ModelContextProtocol</c> — the dependency-injection half of the SDK, whose
/// nuspec declares <em>no</em> framework reference. <c>Microsoft.AspNetCore.App</c>
/// arrives only with <c>ModelContextProtocol.AspNetCore</c>, which carries
/// <c>MapMcp</c> and <c>WithHttpTransport</c> and is referenced by the two hosts
/// and by nothing else — so §2's rule that the framework reference lives in
/// <c>Backlog.Desktop.csproj</c> and nowhere else still holds literally.
/// </para>
/// <para>
/// <b>The better home is <c>Backlog.Infrastructure.Mcp</c></b>, which already
/// gives the same argument for holding <see cref="BacklogMcpTools"/> — "both
/// hosts need it and neither owns it" — and which is a leaf nothing mobile
/// references either. Taking <c>ModelContextProtocol</c> there would not put a
/// framework reference on it. This file sits here instead because that project
/// was being changed in parallel when this was written; moving it is a file move
/// and one csproj line.
/// </para>
/// </summary>
public static class BacklogMcpServerRegistration
{
    /// <summary>
    /// Where the endpoint is served from, under whichever address the host
    /// listens on.
    /// <para>
    /// Shared by the two hosts rather than written twice, and that is the whole
    /// of the reason: it has to match the path in the repository's
    /// <c>.mcp.json</c>, and a harness that answered on a different path from
    /// the installed app would be a harness that proved nothing about the app.
    /// Local ADR 0012 §3 wants one server id in every registration so a skill
    /// can name a tool without knowing which registration is in force; one path
    /// is the same requirement one level down.
    /// </para>
    /// </summary>
    public const string EndpointPath = "/mcp";

    /// <summary>
    /// The whole address, for a given port: loopback, that port, and
    /// <see cref="EndpointPath"/>.
    /// <para>
    /// Here rather than at each call site because there are two of them and they
    /// answer different questions about the same thing — the worker says where it
    /// just bound, and the tools pane says where a registration should point —
    /// and the day those two disagree is the day a row reports drift it caused
    /// itself. The path was already shared for exactly that reason; the host and
    /// the scheme are the rest of the same string.
    /// </para>
    /// <para>
    /// <see cref="IPAddress.Loopback"/> rather than the literal, and never a
    /// hostname: the request guard refuses a non-loopback <c>Origin</c>, and
    /// <c>localhost</c> is a name that can resolve to <c>::1</c> on a machine
    /// where the listener holds the v4 address.
    /// </para>
    /// </summary>
    public static Uri EndpointUri(int port) =>
        new($"http://{IPAddress.Loopback}:{port.ToString(CultureInfo.InvariantCulture)}{EndpointPath}");

    /// <summary>
    /// Registers the Backlog MCP server and its tools, without a transport.
    /// <para>
    /// The transport is the caller's: the desktop head adds
    /// <c>WithHttpTransport()</c> on a Kestrel listener of its own, the harness
    /// adds it on the pipeline it already has. Everything above the transport —
    /// which tools exist, and which of them a given request may see — is the
    /// same in both, which is the whole reason this method exists.
    /// </para>
    /// <para>
    /// <see cref="McpServerOptions.ScopeRequests"/> is deliberately left at its
    /// default of <c>true</c>, and that default is load-bearing rather than
    /// incidental: it is what makes <c>request.Services</c> a per-request scope.
    /// <c>ITaskItems</c> and <c>IRoadmapPlanning</c> are registered
    /// <c>AddScoped</c>, so with it off every tool would resolve them from the
    /// root provider — a captive dependency in a process that also runs the
    /// panes off the same container.
    /// </para>
    /// <para>
    /// <b>The transport both hosts add is stateless</b>, which is the SDK's own
    /// default from 2.2.0 — SEP-2567 took <c>Mcp-Session-Id</c> out of the
    /// <c>2026-07-28</c> revision and <c>HttpServerTransportOptions.Stateless</c>
    /// followed it. So there is no long-lived session behind a client: every
    /// request builds a fresh server context over a fresh request scope, which is
    /// the arrangement the tools want anyway. Nothing here relies on it — the
    /// tools make no server-to-client request, and none of sampling, elicitation
    /// or roots is used — and
    /// <c>McpEndpointGateTests.Two_tool_calls_in_a_row_both_answer</c> holds the
    /// property that matters either way: a second call resolves out of a live
    /// scope rather than the first call's disposed one.
    /// </para>
    /// </summary>
    /// <param name="services">The host's container.</param>
    /// <param name="caller">Who a call comes from when its principal names nobody, as the
    /// audit log names it: <see cref="McpAudit.SharedTokenCaller"/> in the desktop app and
    /// <see cref="McpAudit.HarnessCaller"/> in the web harness. A principal the host put on the
    /// request names its own caller — a grant by its name and id (local ADR 0058 §3) — and the
    /// record says that instead.</param>
    public static IMcpServerBuilder AddBacklogMcpServer(this IServiceCollection services, string caller)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(caller);

        // The scope policies the call filter below and the desktop listener's guard both ask
        // (local ADR 0058 §4).
        services.AddMcpScopePolicies();

        // The caller's principal, per request, for the tools that must know which grant
        // called them: request_access and the granting tools (local ADR 0058 §5), and
        // propose_restore, which names it (local ADR 0071 §5). Set by the filter below before
        // any tool runs.
        services.TryAddScoped<McpCallContext>();

        // The change sets MCP writes are grouped into (local ADR 0071 §3), held across the
        // stateless transport's per-call scopes.
        services.TryAddSingleton(provider => new McpChangeSets(provider.GetService<TimeProvider>()));

        // Which repository a call reaches, for a project manager's grant bound to one (local ADR
        // 0080 §2) and for list_needs_you narrowed to one. Each part the host did not compose reads
        // as unknown, which a bound grant is refused on.
        services.TryAddScoped(provider => new McpRepositoryReach(
            provider.GetService<ITaskItems>(),
            provider.GetService<IAgentSessionSource>(),
            provider.GetService<IDeliveryRunSource>(),
            provider.GetService<INotificationCentre>(),
            provider.GetService<IRepositoryDirectory>(),
            provider.GetService<IHeldQuestions>()));
        services.TryAddScoped<IQuestionRepositoryReader>(provider => provider.GetRequiredService<McpRepositoryReach>());

        return services
            .AddMcpServer()
            // Read off the group table rather than named one by one, so a group
            // added or split there arrives here without this file being touched.
            // Distinct because the table maps keys to types and nothing stops two
            // groups naming one class; registering a class twice would list its
            // tools twice.
            .WithTools([.. BacklogMcpTools.Groups.Select(group => group.ToolType).Distinct()])
            // First, so it is the outermost call filter: it sees the refusals the
            // gates and the argument check below throw, as well as what the tool
            // answered.
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => McpCallAudit.Filter(next, caller)))
            .WithRequestFilters(ApplyFeatureGates)
            // After the gates, so a switched-off tool is unknown whatever the caller holds,
            // and before the argument check, so a call no scope admits reads nothing.
            .WithRequestFilters(filters => filters.AddCallToolFilter(ApplyScopePolicy))
            // The tokenless caller's list alone, after the gates: it names only what the
            // Unauthenticated row's scopes reach (local ADR 0059 §3).
            .WithRequestFilters(filters => filters.AddListToolsFilter(ListOnlyWhatTheUnauthenticatedCallerReaches))
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => (request, cancellationToken) =>
            {
                if (request.Services?.GetService<McpCallContext>() is { } call) call.User = request.User;

                return next(request, cancellationToken);
            }))
            // After the scopes, so a switched-off tool is unknown before its
            // arguments are read. See ToolArguments for why the surface's are read
            // here at all: the SDK answers a binding failure with no reason.
            .WithRequestFilters(filters => filters.AddCallToolFilter(ToolArguments.Filter(BacklogMcpTools.Catalog.PreparesArguments)))
            // Last, so Windows Hello is asked only for a call every check above admitted: a
            // work:admin tool waits here for the person (local ADR 0058 §6).
            .WithRequestFilters(filters => filters.AddCallToolFilter(McpStepUp.Filter))
            // After every check, so only a write that is about to run takes the checkpoint
            // an agent's mistake can be put back from.
            .WithRequestFilters(filters => filters.AddCallToolFilter(AgentCheckpointFilter.Filter))
            // Inside the audit filter, so a write's change set keeps that call's correlation
            // id, and last, so a refused call opens none (local ADR 0071 §3).
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => McpChangeSetFilter.Filter(next, caller)));
    }

    /// <summary>
    /// The two halves of local ADR 0012 §7, which are one rule and have to be
    /// installed together.
    /// <para>
    /// The list filter is what makes a switched-off group <em>absent</em> from
    /// <c>tools/list</c> rather than present and refusing, which is what
    /// <c>08-crosscutting-concepts.md#feature-enablement</c> asks of every
    /// switchable capability. The call filter is what makes that true: a client
    /// caches the list it was given, so one taken at 9am still names a tool
    /// switched off at 10, and a tool that is missing from the list but answers
    /// the call anyway is not absent — it is merely undocumented.
    /// </para>
    /// <para>
    /// Both read the flags per request rather than at startup, which is what lets
    /// a person switch a feature and have the next <c>tools/list</c> say so
    /// without restarting the app or the session.
    /// </para>
    /// </summary>
    private static void ApplyFeatureGates(IMcpRequestFilterBuilder filters)
    {
        filters.AddListToolsFilter(next => async (request, cancellationToken) =>
        {
            var result = await next(request, cancellationToken).ConfigureAwait(false);
            var features = FeaturesFor(request);

            result.Tools = [.. result.Tools.Where(tool => BacklogMcpTools.IsExposed(tool.Name, features))];

            return result;
        });

        filters.AddCallToolFilter(next => async (request, cancellationToken) =>
        {
            var name = request.Params?.Name;

            // IsCallable and not IsExposed: a name this library does not publish
            // is still left alone — a host may map other tools onto the same
            // server and this filter is not theirs — but one of ours is
            // recognised whatever case it arrives in, so no dispatcher matching
            // more loosely than the list filter does could route list_ENTRIES to
            // a switched-off group.
            if (name is not null && !BacklogMcpTools.IsCallable(name, FeaturesFor(request)))
            {
                // Worded as the SDK words a name it has never heard of, and
                // deliberately so: to the caller a switched-off tool and a
                // misspelt one are the same thing, and saying "that feature is
                // off" would describe a capability the answer is meant to be
                // denying the existence of.
                throw new McpException($"Unknown tool: '{name}'");
            }

            return await next(request, cancellationToken).ConfigureAwait(false);
        });
    }

    // Read from McpScopes so the refusal cannot drift from the scopes the requester check excludes.
    private static readonly string SinglePurposeList = string.Join(" and ", McpScopes.SinglePurpose);

    /// <summary>
    /// The scope half of local ADR 0058 §4: a call is dispatched only when the request's
    /// principal passes the named policy of the tool's scope (<see cref="McpScopePolicies.ToolPolicy"/>),
    /// and a tool no scope serves meets the fallback-deny policy. The principal is the one the
    /// host put on the HTTP request — a grant's, a static token's, or the harness's.
    /// <para>
    /// <b>The tool list is left alone.</b> A scope decides who may call a listed tool; what
    /// is listed is the feature flags' (§4, ADR 0012 §7), and those filters run first. The
    /// tokenless caller of local ADR 0059 is the one exception, filtered by
    /// <see cref="ListOnlyWhatTheUnauthenticatedCallerReaches"/>.
    /// </para>
    /// </summary>
    private static McpRequestHandler<CallToolRequestParams, CallToolResult> ApplyScopePolicy(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) => async (request, cancellationToken) =>
        {
            var name = request.Params?.Name;
            var authorization = request.Services?.GetService<IAuthorizationService>()
                ?? throw new InvalidOperationException(
                    "The MCP request carries no authorization service, so its scope cannot be checked. "
                    + "AddBacklogMcpServer registers it; leave McpServerOptions.ScopeRequests at its default.");

            var arguments = request.Params?.Arguments;

            if (!await McpScopePolicies.AuthorizeToolAsync(authorization, request.User, name, arguments).ConfigureAwait(false))
            {
                // Names the scope and not what the caller holds: the caller knows its own
                // grant, and a refusal is not where to list it.
                var scope = McpToolScopes.ScopeOf(name);
                var extra = McpToolScopes.ArgumentScopeOf(name, arguments);

                throw new McpException(
                    McpScopePolicies.NeedsGrantToken(request.User, name)
                        ? $"The tool '{name}' needs a grant token, which a call with no token does not carry."
                        : McpScopePolicies.IsRequesterTool(name)
                            ? $"The tool '{name}' needs a grant that holds a scope beyond {SinglePurposeList}; ask with headersHelper --request."
                        : scope is null
                            ? $"The tool '{name}' is served under no scope, so no grant may call it."
                        : extra is null
                            ? $"The tool '{name}' needs the scope '{scope}', which this caller does not hold."
                            : $"The tool '{name}' with {extra.Value.Argument} needs the scope '{extra.Value.Scope}' as well as '{scope}', which this caller does not both hold.");
            }

            // A project manager's grant reaches its own repository alone (local ADR 0080 §2): the
            // repository each call names, or the entry, plan, question or run it names, is read
            // and held to the grant's.
            if (McpProjectManagerAccess.IsBound(request.User)
                && await McpProjectManagerAccess.RefusalAsync(
                    request.User,
                    name,
                    arguments,
                    request.Services?.GetService<McpRepositoryReach>(),
                    cancellationToken).ConfigureAwait(false) is { } outside)
            {
                throw new McpException(outside);
            }

            // The Manager grant answers only a question a Claude session asked about itself
            // (local ADR 0080 §3): a gate, a pairing or another context's question stays the person's.
            if (string.Equals(name, McpManagerAccess.AnswerQuestion, StringComparison.Ordinal)
                && !McpModAccess.Admits(request.User, name)
                && McpManagerAccess.Admits(request.User, name)
                && !await McpManagerAccess.MayAnswerAsync(request.Services?.GetService<INotificationCentre>(), arguments, cancellationToken).ConfigureAwait(false))
            {
                throw new McpException(
                    "The Manager grant answers only an open question a Claude session asked about itself; this one is the person's.");
            }

            // What a project manager answers or decides goes in the digest the person reads (local
            // ADR 0080 §2–§3): read before the call, written once it succeeded.
            var digested = McpProjectManagerAccess.RepositoryOf(request.User) is { } managed
                ? await McpProjectManagerDigestRecording.PrepareAsync(
                    managed,
                    name,
                    arguments,
                    request.Services?.GetService<IHeldQuestions>(),
                    request.Services?.GetService<INotificationCentre>(),
                    (request.Services?.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow(),
                    cancellationToken).ConfigureAwait(false)
                : null;

            var result = await next(request, cancellationToken).ConfigureAwait(false);

            if (digested is not null && McpProjectManagerDigestRecording.Confirmed(digested, result) is { } kept)
            {
                await McpProjectManagerDigestRecording.RecordAsync(
                    request.Services?.GetService<IProjectManagerDigest>(), kept, cancellationToken).ConfigureAwait(false);
            }

            return result;
        };

    /// <summary>
    /// The one exception to "the tool list is left alone" (local ADR 0059 §3): a call the
    /// listener admitted with no token lists only the tools whose scope the Unauthenticated row
    /// holds, and never <c>request_access</c>, which asks on behalf of a grant it does not have.
    /// A grant, the escape hatch and the harness's caller list as before — what they list is
    /// the feature flags' alone.
    /// </summary>
    private static McpRequestHandler<ListToolsRequestParams, ListToolsResult> ListOnlyWhatTheUnauthenticatedCallerReaches(
        McpRequestHandler<ListToolsRequestParams, ListToolsResult> next) => async (request, cancellationToken) =>
        {
            var result = await next(request, cancellationToken).ConfigureAwait(false);

            if (McpScopePolicies.IsUnauthenticated(request.User))
            {
                var held = McpScopePolicies.ScopesOf(request.User);

                result.Tools = [.. result.Tools.Where(tool =>
                    !McpToolScopes.RequesterTools.Contains(tool.Name)
                    && McpToolScopes.ScopeOf(tool.Name) is { } scope
                    && McpScopes.IsUnauthenticatedOfferable(scope)
                    && held.Contains(scope))];
            }

            return result;
        };

    /// <summary>The feature switches for this request, out of the request's own
    /// scope. Resolved per call rather than captured when the filter was built,
    /// because the filter is built once for the process and the answer has to be
    /// current — and because the scope is where a scoped collaborator of the
    /// settings adapter would have to come from.</summary>
    private static IAppFeatureSettings FeaturesFor<TParams>(RequestContext<TParams> request) =>
        request.Services is { } scope
            ? scope.GetRequiredService<IAppFeatureSettings>()
            : throw new InvalidOperationException(
                "The MCP request carries no service provider, so the feature switches cannot be read. "
                + "That means McpServerOptions.ScopeRequests was turned off; leave it at its default.");
}
