using System.Globalization;
using System.Net;

using Backlog.Desktop.UI.Mcp;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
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
/// </summary>
/// <remarks>
/// Here because the desktop head and the web harness both reference this project and nothing
/// on the mobile path does; it needs only <c>ModelContextProtocol</c>, which carries no
/// framework reference (local ADR 0093 §2).
/// </remarks>
public static class BacklogMcpServerRegistration
{
    /// <summary>
    /// Where the endpoint is served from, under whichever address the host listens on; both
    /// hosts share it so it matches the path in the repository's <c>.mcp.json</c>.
    /// </summary>
    /// <remarks>Decision: local ADR 0093 §3.</remarks>
    public const string EndpointPath = "/mcp";

    /// <summary>
    /// The whole address, for a given port: loopback, that port, and
    /// <see cref="EndpointPath"/>. Shared so the worker's bound address and the tools pane's
    /// expected one cannot disagree.
    /// </summary>
    /// <remarks>
    /// Never <c>localhost</c>: it can resolve to <c>::1</c> while the listener holds the v4
    /// address, and the request guard refuses a non-loopback <c>Origin</c>.
    /// </remarks>
    public static Uri EndpointUri(int port) =>
        new($"http://{IPAddress.Loopback}:{port.ToString(CultureInfo.InvariantCulture)}{EndpointPath}");

    /// <summary>
    /// Registers the Backlog MCP server, its tools and filters, without a transport: each host
    /// adds <c>WithHttpTransport()</c> on its own pipeline.
    /// </summary>
    /// <remarks><see cref="McpServerOptions.ScopeRequests"/> stays <c>true</c>, or the scoped Tasks handlers would be captive to the root provider.</remarks>
    /// <param name="services">The host's container.</param>
    /// <param name="caller">The audit caller when the request's principal names none
    /// (<see cref="McpAudit.SharedTokenCaller"/> or <see cref="McpAudit.HarnessCaller"/>).</param>
    public static IMcpServerBuilder AddBacklogMcpServer(this IServiceCollection services, string caller)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(caller);

        // The scope policies the call filter below and the desktop listener's guard both ask
        // (local ADR 0093 §11).
        services.AddMcpScopePolicies();

        // The caller's principal, per request, for the tools that must know which grant
        // called them: request_access and the granting tools (local ADR 0093 §12), and
        // propose_restore, which names it (local ADR 0086 §10). Set by the filter below before
        // any tool runs.
        services.TryAddScoped<McpCallContext>();

        // The change sets MCP writes are grouped into (local ADR 0086 §8), held across the
        // stateless transport's per-call scopes.
        services.TryAddSingleton(provider => new McpChangeSets(provider.GetService<TimeProvider>()));

        // Which repository a call reaches, for a project manager's grant bound to one
        // (local ADR 0094 §16), and, registered as IQuestionRepositoryReader below, the repository
        // list_needs_you names on each question it lists. Each part the host did not compose
        // reads as unknown, which a bound grant is refused on.
        services.TryAddScoped(provider => new McpRepositoryReach(
            provider.GetService<IQueryHandler<GetTask.Query, TaskView?>>(),
            provider.GetService<IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>>(),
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
            // Inside the audit, so a record keeps the name the caller sent, and before every
            // check, so each one reads the published name.
            .WithRequestFilters(filters => filters.AddCallToolFilter(AnswerFormerNames))
            .WithRequestFilters(ApplyFeatureGates)
            // After the gates, so a switched-off tool is unknown whatever the caller holds,
            // and before the argument check, so a call no scope admits reads nothing.
            .WithRequestFilters(filters => filters.AddCallToolFilter(ApplyScopePolicy))
            // The tokenless caller's list alone, after the gates: it names only what the
            // Unauthenticated row's scopes reach (local ADR 0093 §13).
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
            // work:admin tool waits here for the person (local ADR 0093 §17).
            .WithRequestFilters(filters => filters.AddCallToolFilter(McpStepUp.Filter))
            // After every check, so only a write that is about to run takes the checkpoint
            // an agent's mistake can be put back from.
            .WithRequestFilters(filters => filters.AddCallToolFilter(AgentCheckpointFilter.Filter))
            // Inside the audit filter, so a write's change set keeps that call's correlation
            // id, and last, so a refused call opens none (local ADR 0086 §8).
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => McpChangeSetFilter.Filter(next, caller)));
    }

    /// <summary>
    /// Runs a call to a tool's former name (<see cref="McpToolCatalog.FormerNames"/>) as a call
    /// to the tool itself. The SDK matches the tool before any filter runs, so the match is
    /// made again here.
    /// </summary>
    /// <remarks>Decision: local ADR 0085 §4</remarks>
    private static McpRequestHandler<CallToolRequestParams, CallToolResult> AnswerFormerNames(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) => (request, cancellationToken) =>
        {
            if (request.Params is { } call
                && BacklogMcpTools.Catalog.FormerNames.TryGetValue(call.Name, out var current)
                && request.Server.ServerOptions.ToolCollection?.TryGetPrimitive(current, out var tool) == true)
            {
                call.Name = current;
                request.MatchedPrimitive = tool;
            }

            return next(request, cancellationToken);
        };

    /// <summary>
    /// Installs the list filter that leaves a switched-off group out of <c>tools/list</c> and the
    /// call filter that refuses it, together: a client caches its list, so a missing tool that
    /// still answered would only be undocumented. Both read the flags per request.
    /// </summary>
    /// <remarks>Decision: local ADR 0093 §7; Rule: .devbook/arc42/08-crosscutting-concepts.md#feature-enablement</remarks>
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
    /// Dispatches a call only when the request's principal (a grant's, a static token's, or the
    /// harness's) passes the named policy of the tool's scope (<see cref="McpScopePolicies.ToolPolicy"/>);
    /// a tool no scope serves meets the fallback-deny policy. The tool list is left to the feature
    /// gates, except for the tokenless caller (<see cref="ListOnlyWhatTheUnauthenticatedCallerReaches"/>).
    /// </summary>
    /// <remarks>Decision: local ADR 0093 §11</remarks>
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

            // A project manager's grant reaches its own repository alone (local ADR 0094 §16): the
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
            // (local ADR 0094 §17): a gate, a pairing or another context's question stays the person's.
            if (string.Equals(name, McpManagerAccess.AnswerQuestion, StringComparison.Ordinal)
                && !McpModAccess.Admits(request.User, name)
                && McpManagerAccess.Admits(request.User, name)
                && !await McpManagerAccess.MayAnswerAsync(request.Services?.GetService<INotificationCentre>(), arguments, cancellationToken).ConfigureAwait(false))
            {
                throw new McpException(
                    "The Manager grant answers only an open question a Claude session asked about itself; this one is the person's.");
            }

            // What a project manager answers or decides goes in the digest the person reads (local
            // ADR 0094 §16 and §17): read before the call, written once it succeeded.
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
    /// The one exception to "the tool list is left alone" (local ADR 0093 §13): a call the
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
