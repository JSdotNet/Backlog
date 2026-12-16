using System.Security.Claims;
using System.Text.Json;

using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The named authorization policies of local ADR 0058 §4, one per scope, and the fallback-deny
/// that stands behind them — the sync service's pattern (<c>SyncAuthenticationExtensions</c>),
/// applied per tool and per route rather than per endpoint, because every tool is one
/// <c>/mcp</c> endpoint.
/// <para>
/// <b>Every caller is a principal.</b> The listener puts one on every request it admits: a
/// grant token's own, or <see cref="SharedTokenCaller"/> for the <c>BACKLOG_MCP_TOKEN</c> escape
/// hatch where a debug setting switched it on, which holds neither the telemetry route nor
/// granting; the web harness, which asks for no token, puts <see cref="HarnessCaller"/> on. A
/// request with none is refused by every policy here.
/// </para>
/// <para>
/// <b>Fallback-deny.</b> A tool <see cref="McpToolScopes"/> does not name and a route
/// <see cref="RoutePolicy"/> does not name resolve to <see cref="Fallback"/>, which nobody
/// satisfies. The policies are named rather than set as <c>AuthorizationOptions.FallbackPolicy</c>
/// because the harness composes these into a Blazor app whose own pages must not inherit them.
/// </para>
/// </summary>
public static class McpScopePolicies
{
    /// <summary>What every policy name here starts with, so none collides with a host's own.</summary>
    public const string Prefix = "mcp:";

    /// <summary>The policy an unmapped tool or route resolves to: it admits nobody.</summary>
    public const string Fallback = Prefix + "fallback-deny";

    /// <summary>The policy of <c>/mcp</c> itself — <c>initialize</c>, <c>tools/list</c> and the
    /// protocol's housekeeping: any caller the listener admitted. A tool call then meets its
    /// scope's policy as well.</summary>
    public const string Caller = Prefix + "caller";

    /// <summary>The policy of <c>request_access</c> (<see cref="McpToolScopes.RequesterTools"/>):
    /// an admitted caller holding a grantable scope beyond <see cref="McpScopes.SinglePurpose"/>,
    /// so a grant made for the logs route or the Question hook alone calls no tool (local ADR
    /// 0024).</summary>
    public const string Requester = Prefix + "requester";

    /// <summary>The claim naming who a principal is for the audit log.</summary>
    public const string CallerClaim = McpGrantClaims.Caller;

    /// <summary>What a static caller's identity is authenticated as.</summary>
    public const string StaticAuthenticationType = McpGrantClaims.StaticAuthenticationType;

    /// <summary>The policy name for <paramref name="scope"/>: <see cref="Prefix"/> and the scope.</summary>
    public static string PolicyName(string scope) => Prefix + scope;

    /// <summary>The <c>BACKLOG_MCP_TOKEN</c> escape hatch (local ADR 0058, Phase 1): a dev or CI
    /// run's static token, accepted only where a debug setting switched it on. Every grantable
    /// scope but <see cref="McpScopes.TelemetryWrite"/>, <see cref="McpScopes.AgentsGrant"/> and
    /// <see cref="McpScopes.HerdrMods"/>: it stands in for no particular agent, yet it is a static
    /// secret, so a leaked one neither feeds the logs route, makes grants nor answers the person's
    /// questions. Audited as <see cref="McpAudit.SharedTokenCaller"/>, the name the retired shared
    /// token had.</summary>
    public static ClaimsPrincipal SharedTokenCaller { get; } = Static(
        McpAudit.SharedTokenCaller,
        McpScopes.Grantable.Where(scope => scope is not McpScopes.TelemetryWrite and not McpScopes.AgentsGrant and not McpScopes.HerdrMods));

    /// <summary>The web harness's caller, which presents nothing: every grantable scope, since
    /// the harness keeps no auth (ADR 0058) and its tools are QA's.</summary>
    public static ClaimsPrincipal HarnessCaller { get; } = Static(McpAudit.HarnessCaller, McpScopes.Grantable);

    /// <summary>
    /// Registers the authorization services and one policy per scope in
    /// <see cref="McpScopes.All"/> but <see cref="McpScopes.DevbookDecide"/>, plus
    /// <see cref="Caller"/>, <see cref="Requester"/> and <see cref="Fallback"/>. Idempotent.
    /// </summary>
    public static IServiceCollection AddMcpScopePolicies(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddAuthorizationCore();

        // Singleton and stateless; TryAdd-free on purpose so a second call adds a second
        // handler, which answers the same.
        if (!services.Any(descriptor => descriptor.ImplementationType == typeof(ScopeHandler)))
        {
            services.AddSingleton<IAuthorizationHandler, ScopeHandler>();
        }

        if (!services.Any(descriptor => descriptor.ImplementationType == typeof(RequesterHandler)))
        {
            services.AddSingleton<IAuthorizationHandler, RequesterHandler>();
        }

        services.Configure<AuthorizationOptions>(options =>
        {
            options.AddPolicy(Fallback, policy => policy.AddRequirements(new DenyRequirement()));
            options.AddPolicy(Caller, policy => policy.RequireAuthenticatedUser().RequireClaim(CallerClaim));
            options.AddPolicy(Requester, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(CallerClaim)
                .AddRequirements(new RequesterRequirement()));

            foreach (var scope in McpScopes.Grantable)
            {
                options.AddPolicy(PolicyName(scope), policy => policy
                    .RequireAuthenticatedUser()
                    .RequireClaim(CallerClaim)
                    .AddRequirements(new ScopeRequirement(scope)));
            }
        });

        return services;
    }

    /// <summary>The policy a call to <paramref name="toolName"/> must pass: <see cref="Requester"/>
    /// for a tool <see cref="McpToolScopes.RequesterTools"/> names, its scope's, or
    /// <see cref="Fallback"/> for a tool no scope serves.</summary>
    public static string ToolPolicy(string? toolName) =>
        IsRequesterTool(toolName)
            ? Requester
            : McpToolScopes.ScopeOf(toolName) is { } scope ? PolicyName(scope) : Fallback;

    /// <summary>
    /// The policy a request to <paramref name="path"/> must pass on the listener: the OTLP logs
    /// route <see cref="McpScopes.TelemetryWrite"/>, the hook telemetry route
    /// <see cref="McpScopes.RunsWrite"/>, the schedule-run report route
    /// <see cref="McpScopes.RunsWrite"/> too, the wait route <see cref="McpScopes.SessionsDispatch"/>,
    /// the hook script <see cref="McpScopes.NotifyAsk"/>, the Changes mod's note route
    /// <see cref="McpScopes.HerdrMods"/>, <c>/mcp</c> <see cref="Caller"/>, and
    /// any other path <see cref="Fallback"/>. A path matches itself or its trailing-slash
    /// spelling, without regard to case, as ASP.NET routes it.
    /// </summary>
    public static string RoutePolicy(string? path)
    {
        var trimmed = (path ?? string.Empty).TrimEnd('/');

        bool Is(string route) => string.Equals(trimmed, route, StringComparison.OrdinalIgnoreCase);

        if (Is(McpLoopbackGuard.McpPath)) return Caller;
        if (Is(ClaudeCodeLogsEndpoint.RoutePath)) return PolicyName(McpScopes.TelemetryWrite);
        if (Is(BacklogTelemetryEndpoint.RoutePath)) return PolicyName(McpScopes.RunsWrite);
        if (Is(ScheduleRunReportEndpoint.RoutePath)) return PolicyName(McpScopes.RunsWrite);
        if (Is(SessionRequestWaitEndpoint.RoutePath)) return PolicyName(McpScopes.SessionsDispatch);
        if (Is(AskBacklogHook.RoutePath)) return PolicyName(McpScopes.NotifyAsk);
        if (Is(ChangeNoteEndpoint.RoutePath)) return PolicyName(McpScopes.HerdrMods);

        return Fallback;
    }

    /// <summary>Whether <paramref name="user"/> may call <paramref name="toolName"/>. A tool
    /// <see cref="McpToolScopes.RequesterTools"/> names - <c>request_access</c> - passes
    /// <see cref="Requester"/>, and is refused to the tokenless caller of local ADR 0059: it asks
    /// on behalf of a grant, and that caller has none.</summary>
    public static Task<bool> AuthorizeToolAsync(IAuthorizationService authorization, ClaimsPrincipal? user, string? toolName) =>
        AuthorizeToolAsync(authorization, user, toolName, arguments: null);

    /// <summary>Whether <paramref name="user"/> may call <paramref name="toolName"/> with
    /// <paramref name="arguments"/>: the tool's own policy — or, for a herdr mods grant, a tool
    /// <see cref="McpModAccess"/> admits, for a Manager grant one <see cref="McpManagerAccess"/>
    /// admits, and for a grant bound to one repository only one <see cref="McpProjectManagerAccess"/>
    /// admits — and then the policy of the scope an argument needs
    /// beyond it (<see cref="McpToolScopes.ArgumentScopeOf"/>) — <c>images</c> on <c>notify</c>
    /// or <c>ask</c> needs <see cref="McpScopes.RunsWrite"/> (local ADR 0039 §8).</summary>
    public static async Task<bool> AuthorizeToolAsync(
        IAuthorizationService authorization,
        ClaimsPrincipal? user,
        string? toolName,
        IDictionary<string, JsonElement>? arguments)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        if (NeedsGrantToken(user, toolName)) return false;

        // A grant bound to one repository — a project manager's (local ADR 0080 §2) — reaches its
        // fixed tool list and nothing else, whatever scopes it holds; which repository each call
        // reaches is McpProjectManagerAccess.RefusalAsync's, asked by the call filter.
        if (McpProjectManagerAccess.IsBound(user))
        {
            if (!McpProjectManagerAccess.Admits(user, toolName)) return false;
        }
        // A herdr mods grant passes its tool list, and a Manager grant its three tools, in place
        // of the tool's own policy, never in place of the scope an argument needs beyond it.
        else if (!McpModAccess.Admits(user, toolName) && !McpManagerAccess.Admits(user, toolName))
        {
            var result = await authorization.AuthorizeAsync(user ?? Anonymous(), ToolPolicy(toolName)).ConfigureAwait(false);
            if (!result.Succeeded) return false;
        }

        if (McpToolScopes.ArgumentScopeOf(toolName, arguments) is not { Scope: var extra }) return true;

        var also = await authorization.AuthorizeAsync(user ?? Anonymous(), PolicyName(extra)).ConfigureAwait(false);
        return also.Succeeded;
    }

    /// <summary>Whether <paramref name="user"/> may reach <paramref name="path"/>.</summary>
    public static async Task<bool> AuthorizeRouteAsync(IAuthorizationService authorization, ClaimsPrincipal? user, string? path)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        var result = await authorization.AuthorizeAsync(user ?? Anonymous(), RoutePolicy(path)).ConfigureAwait(false);
        return result.Succeeded;
    }

    /// <summary>Who <paramref name="user"/> is for the audit log: its <see cref="CallerClaim"/>,
    /// or null when it carries none.</summary>
    public static string? CallerOf(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true && user.FindFirst(CallerClaim)?.Value is { Length: > 0 } caller
            ? caller
            : null;

    /// <summary>How a grant names itself in the audit log: its name and its id.</summary>
    public static string GrantCaller(McpGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        return $"{grant.Name} ({grant.Id})";
    }

    /// <summary>The scopes <paramref name="user"/> holds: every space-separated value of its
    /// <see cref="McpGrantClaims.Scope"/> claims, as RFC 8693 writes them, each under the name it
    /// goes by now: a token minted before a scope was renamed still holds it (local ADR 0073 §10).</summary>
    public static IReadOnlySet<string> ScopesOf(ClaimsPrincipal? user) =>
        user is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : user.FindAll(McpGrantClaims.Scope)
                .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Select(McpScopes.Resolve)
                .ToHashSet(StringComparer.Ordinal);

    /// <summary>A principal for a caller that presented no grant: its name, and the scopes it
    /// is held to.</summary>
    public static ClaimsPrincipal Static(string caller, IEnumerable<string> scopes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caller);
        ArgumentNullException.ThrowIfNull(scopes);

        return new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(CallerClaim, caller),
                new Claim(McpGrantClaims.Scope, string.Join(' ', scopes.Where(McpScopes.IsGrantable)))
            ],
            StaticAuthenticationType));
    }

    /// <summary>The principal the listener admits a call with no <c>Authorization</c> header as
    /// (local ADR 0059 §3): <see cref="McpAudit.UnauthenticatedCaller"/>, holding the row's
    /// <paramref name="scopes"/> that the row may offer and nothing else.</summary>
    public static ClaimsPrincipal Unauthenticated(IEnumerable<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        return Static(McpAudit.UnauthenticatedCaller, scopes.Where(McpScopes.IsUnauthenticatedOfferable));
    }

    /// <summary>Whether <paramref name="toolName"/> is one a requester may call that
    /// <paramref name="user"/>, the tokenless caller, may not, for want of a grant token.</summary>
    public static bool NeedsGrantToken(ClaimsPrincipal? user, string? toolName) =>
        IsRequesterTool(toolName) && IsUnauthenticated(user);

    /// <summary>Whether <paramref name="toolName"/> is one <see cref="Requester"/> guards.</summary>
    public static bool IsRequesterTool(string? toolName) =>
        toolName is not null && McpToolScopes.RequesterTools.Contains(toolName);

    /// <summary>Whether <paramref name="user"/> is the tokenless caller of local ADR 0059.</summary>
    public static bool IsUnauthenticated(ClaimsPrincipal? user) =>
        string.Equals(CallerOf(user), McpAudit.UnauthenticatedCaller, StringComparison.Ordinal);

    private static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());

    /// <summary>The requirement one scope's policy adds.</summary>
    internal sealed class ScopeRequirement(string scope) : IAuthorizationRequirement
    {
        public string Scope { get; } = scope;
    }

    /// <summary>The requirement nobody meets: <see cref="Fallback"/>'s.</summary>
    internal sealed class DenyRequirement : IAuthorizationRequirement;

    /// <summary>The requirement <see cref="Requester"/> adds.</summary>
    internal sealed class RequesterRequirement : IAuthorizationRequirement;

    /// <summary>Meets a <see cref="RequesterRequirement"/> when the principal holds a grantable
    /// scope beyond <see cref="McpScopes.SinglePurpose"/>, and never for the tokenless caller —
    /// the second guard behind <see cref="NeedsGrantToken"/>.</summary>
    internal sealed class RequesterHandler : AuthorizationHandler<RequesterRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, RequesterRequirement requirement)
        {
            if (!IsUnauthenticated(context.User) && McpScopes.MayRequestAccess(ScopesOf(context.User)))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Meets a <see cref="ScopeRequirement"/> when the principal holds the scope, and
    /// never one for <see cref="McpScopes.DevbookDecide"/>, whatever a token claims; nor, for
    /// the tokenless caller, one the Unauthenticated row never offers (local ADR 0059 §2) —
    /// the second guard behind <see cref="Unauthenticated"/>.</summary>
    internal sealed class ScopeHandler : AuthorizationHandler<ScopeRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ScopeRequirement requirement)
        {
            if (IsUnauthenticated(context.User) && !McpScopes.IsUnauthenticatedOfferable(requirement.Scope))
            {
                return Task.CompletedTask;
            }

            if (McpScopes.IsGrantable(requirement.Scope) && ScopesOf(context.User).Contains(requirement.Scope))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }
}
