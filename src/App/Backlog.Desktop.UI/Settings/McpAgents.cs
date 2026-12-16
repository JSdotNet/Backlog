using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.SharedKernel.Mcp;
using Backlog.UI.Components.Settings;

// The component's published namespace, not the folder's: see the note at the top
// of Settings.razor for why the two must differ.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What the MCP server page's Agents card says about a grant (local ADR 0058 §3 and §4): the
/// scopes it offers as switches and the line each one carries, the roles that fill those
/// switches in, the line under an agent's name, and the registration a new agent is given.
/// Words and shapes only, so the page and its tests agree on them without rendering.
/// <para>
/// <b>A role is a preset, not a stored fact.</b> The grant stores scopes; the row names the
/// role whose preset the scopes equal, and Custom when none does — so trimming one switch
/// turns a Coding agent into Custom, exactly as it would have in the Add agent form.
/// </para>
/// </summary>
public static class McpAgents
{
    /// <summary>What a grant made on the Agents card records as its creator, so its row can
    /// say where it came from.</summary>
    public const string CreatedInSettings = "Settings";

    /// <summary>The scopes drawn locked: <see cref="McpScopes.DevbookDecide"/>, which no grant
    /// holds and no tool serves (ADR 0058 §7), so the boundary shows; and
    /// <see cref="McpScopes.AppOnly"/>, which only the grant the app makes on start holds.</summary>
    public static IReadOnlyList<string> Locked { get; } = [McpScopes.DevbookDecide, .. McpScopes.AppOnly];

    /// <summary>The scopes whose switching on asks for Windows Hello first (ADR 0058 §5 and §6):
    /// <see cref="McpScopes.AgentsGrant"/>, which lets an agent grant others.</summary>
    public static IReadOnlyList<string> NeedsHello { get; } = [McpScopes.AgentsGrant];

    /// <summary>What Windows Hello asks when <paramref name="name"/> is given agents:grant.</summary>
    public static string GranterConsent(string name) =>
        $"Let {name} grant other agents in Backlog, within its own scopes?";

    /// <summary>What the card says when Windows Hello did not confirm agents:grant.</summary>
    public const string GranterNotConfirmed = "Windows Hello did not confirm it, so agents:grant stays off.";

    /// <summary>What the card says where Windows Hello cannot ask.</summary>
    public const string GranterHelloUnavailable = "Windows Hello is not available here, so agents:grant cannot be switched on.";

    /// <summary>What each scope lets the agent do, one line per name in <see cref="McpScopes.All"/>.</summary>
    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.Ordinal)
    {
        [McpScopes.WorkRead] = "Find and read items, goals, the roadmap",
        [McpScopes.WorkWrite] = "Create, comment, transition, block",
        [McpScopes.WorkAdmin] = "Delete goals, bulk changes; Windows Hello each time",
        [McpScopes.DevbookRead] = "Chapters, notes, states",
        [McpScopes.DevbookWrite] = "Post and resolve notes, set to draft",
        [McpScopes.DevbookDecide] = "Never for an agent: approve and accept happen in the app",
        [McpScopes.RunsWrite] = "Report delivery runs",
        [McpScopes.FactorySequence] = "Follow the Factory's order and hold its gates; only for the delivery flows",
        [McpScopes.NotifyAsk] = "Ask you a question, tell you something",
        [McpScopes.UiOpen] = "Open a Backlog window or page",
        [McpScopes.SessionsDispatch] = "Only for the Manager session",
        [McpScopes.TelemetryWrite] = "Send log records; only for the telemetry hook",
        [McpScopes.InboxCapture] = "Capture into your Inbox",
        [McpScopes.AgentsGrant] = "Grant other agents a subset of its own scopes; Windows Hello to switch on",
        [McpScopes.HerdrMods] = "Only the app's Herdr mods grant holds it: read work, sessions and the devbook; answer, start a session, pause",
    };

    /// <summary>Every scope ADR 0058 §4 names, as <see cref="McpScopes.All"/> orders them, with
    /// what each lets the agent do and whether it is drawn locked. A scope added there without a
    /// line here fails the first read of this list.</summary>
    public static IReadOnlyList<AgentScopeOption> Scopes { get; } =
        [.. McpScopes.All.Select(name => new AgentScopeOption(name, Descriptions[name], Locked.Contains(name, StringComparer.Ordinal)))];

    /// <summary>The built-in row a call with no token is judged by (local ADR 0059 §1).</summary>
    public const string UnauthenticatedName = "Unauthenticated";

    /// <summary>The Unauthenticated row's line: what it is, and how it is closed, since it has
    /// no Revoke.</summary>
    public const string UnauthenticatedMeta = "Built in · what a call with no token gets · switch every scope off to close it";

    /// <summary>The Unauthenticated row's switches (local ADR 0059 §2): every scope in
    /// <see cref="McpScopes.All"/>'s order, with <see cref="McpScopes.NeverUnauthenticated"/>
    /// drawn locked so the boundary shows.</summary>
    public static IReadOnlyList<AgentScopeOption> UnauthenticatedScopes { get; } =
        [.. Scopes.Select(option => McpScopes.IsUnauthenticatedOfferable(option.Name)
            ? option with { Locked = false }
            : option with { Locked = true, Description = UnauthenticatedLockedReason(option.Name) })];

    /// <summary>Why <paramref name="scope"/> is never opened to calls with no token (local ADR
    /// 0059 §2), shown on its locked switch in place of the agent-worded description.</summary>
    public static string UnauthenticatedLockedReason(string scope) => scope switch
    {
        McpScopes.WorkAdmin => "Never without a token: deletes and bulk changes need a grant",
        McpScopes.DevbookDecide => "Never without a token: approve and accept happen in the app",
        McpScopes.UiOpen => "Never without a token: a pop-out link outlives the call",
        McpScopes.SessionsDispatch => "Never without a token: only the Manager session",
        McpScopes.FactorySequence => "Never without a token: it records answers at a run's gates",
        McpScopes.TelemetryWrite => "Never without a token: only the telemetry hook",
        McpScopes.AgentsGrant => "Never without a token: it would grant real access",
        McpScopes.HerdrMods => "Never without a token: only herdr mods",
        _ => "Never without a token",
    };

    /// <summary>What Windows Hello asks before <paramref name="scope"/> is opened to calls with
    /// no token (local ADR 0059 §4).</summary>
    public static string UnauthenticatedConsent(string scope) =>
        $"Let calls with no token use {scope}?";

    /// <summary>What the card says when Windows Hello did not confirm opening
    /// <paramref name="scope"/>.</summary>
    public static string UnauthenticatedNotConfirmed(string scope) =>
        $"Windows Hello did not confirm it, so {scope} stays closed to calls with no token.";

    /// <summary>What the card says where Windows Hello cannot ask, so nothing can be opened.</summary>
    public static string UnauthenticatedHelloUnavailable(string scope) =>
        $"Windows Hello is not available here, so {scope} cannot be opened to calls with no token.";

    /// <summary>The scopes drawn in the alert tone on a row: the ones that reach furthest.</summary>
    public static IReadOnlyList<string> Highlighted { get; } = [McpScopes.AgentsGrant, McpScopes.WorkAdmin];

    /// <summary>The role that matches no preset, and the one a changed switch turns any role into.</summary>
    public const string Custom = "Custom";

    /// <summary>The roles the Add agent form offers, each with the scopes it fills in, Custom last.
    /// Every preset holds only <see cref="McpScopes.Grantable"/> scopes that are not locked.</summary>
    public static IReadOnlyList<McpAgentRole> Roles { get; } =
    [
        new("Coding agent", [McpScopes.WorkRead, McpScopes.WorkWrite, McpScopes.DevbookRead, McpScopes.DevbookWrite, McpScopes.NotifyAsk, McpScopes.UiOpen]),
        new("Delivery flow", [McpScopes.WorkRead, McpScopes.WorkWrite, McpScopes.RunsWrite, McpScopes.DevbookRead, McpScopes.NotifyAsk]),
        new("Read-only + capture", [McpScopes.WorkRead, McpScopes.DevbookRead, McpScopes.InboxCapture]),
        new("Manager", [McpScopes.SessionsDispatch, McpScopes.WorkRead, McpScopes.WorkWrite]),
        new(Custom, []),
    ];

    /// <summary>The scopes a grant may be written with: <paramref name="scopes"/> in the switches'
    /// order, less any the store would refuse — a name a hand-written grant carries that no
    /// policy knows grants nothing, and is dropped on the next change rather than refusing it —
    /// and less any <see cref="McpScopes.AppOnly"/> scope the grant does not already hold in
    /// <paramref name="held"/>: the card keeps the Herdr mods grant's own scope through an edit,
    /// and never adds it to another grant.</summary>
    public static IReadOnlyList<string> Writable(IEnumerable<string> scopes, IEnumerable<string>? held = null)
    {
        var kept = McpScopes.Resolve(held ?? []).ToHashSet(StringComparer.Ordinal);

        return [.. Ordered(scopes).Where(scope => McpScopes.IsGrantable(scope) && (!McpScopes.IsAppOnly(scope) || kept.Contains(scope)))];
    }

    /// <summary>The scopes switched on, in the switches' order: the order a grant stores them
    /// in, whatever order they were flipped.</summary>
    public static IReadOnlyList<string> Ordered(IEnumerable<string> scopes)
    {
        var on = McpScopes.Resolve(scopes).ToHashSet(StringComparer.Ordinal);
        var known = Scopes.Select(scope => scope.Name).Where(on.Contains);
        var unknown = on.Where(scope => Scopes.All(option => option.Name != scope)).Order(StringComparer.Ordinal);

        return [.. known, .. unknown];
    }

    /// <summary>The role whose preset is exactly <paramref name="scopes"/>, else Custom.</summary>
    public static string RoleOf(IEnumerable<string> scopes)
    {
        var held = scopes.ToHashSet(StringComparer.Ordinal);

        return Roles.FirstOrDefault(role => role.Name != Custom && held.SetEquals(role.Scopes))?.Name ?? Custom;
    }

    /// <summary>The preset scopes of <paramref name="role"/>, or null for Custom or a name no
    /// role has: those keep the switches as they are.</summary>
    public static IReadOnlyList<string>? PresetOf(string? role) =>
        Roles.FirstOrDefault(candidate => candidate.Name == role && candidate.Name != Custom)?.Scopes;

    /// <summary>Where a grant came from, as its row says it.</summary>
    public static string? Source(McpGrant grant) => grant.CreatedBy switch
    {
        CreatedInSettings => "added in Settings",
        { } who when !string.IsNullOrWhiteSpace(who) => $"created by {who}",
        _ => null,
    };

    /// <summary>
    /// The line under a delegated agent's name (ADR 0058 §5): who granted it, when it expires,
    /// and when it was last used. No role: its scopes are its granter's to set.
    /// </summary>
    public static string DelegatedMeta(McpGrant grant, string granterName, DateTimeOffset? lastUsed, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(grant);

        var used = lastUsed is { } at ? $"last used {AiProvidersOverview.Ago(at, now)}" : "not used yet";

        return $"Granted by {granterName} · {Expiry(grant.ExpiresAt, now)} · {used}";
    }

    /// <summary>When a delegated grant expires, as its row says it.</summary>
    public static string Expiry(DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (expiresAt is not { } at) return "does not expire";

        var left = at - now;
        if (left <= TimeSpan.Zero) return "expired";
        if (left < TimeSpan.FromHours(1)) return "expires within the hour";
        if (left < TimeSpan.FromDays(1)) return $"expires in {(int)left.TotalHours} h";

        var days = (int)left.TotalDays;
        return days == 1 ? "expires in 1 day" : $"expires in {days.ToString(CultureInfo.InvariantCulture)} days";
    }

    /// <summary>
    /// The agents in the order the card lists them (ADR 0058 §5): each grant the person made,
    /// followed by the grants it delegated, indented under it. A delegated grant whose granter is
    /// not in the list is drawn last, on its own, so nothing is hidden.
    /// </summary>
    public static IReadOnlyList<McpAgentListed> Listed(IReadOnlyList<McpGrant> agents)
    {
        ArgumentNullException.ThrowIfNull(agents);

        var listed = new List<McpAgentListed>();
        var placed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var grant in agents.Where(agent => !agent.IsDelegated))
        {
            listed.Add(new McpAgentListed(grant, null));
            placed.Add(grant.Id);

            foreach (var delegated in agents.Where(agent => string.Equals(agent.GrantedBy, grant.Id, StringComparison.Ordinal)))
            {
                listed.Add(new McpAgentListed(delegated, grant));
                placed.Add(delegated.Id);
            }
        }

        listed.AddRange(agents.Where(agent => !placed.Contains(agent.Id)).Select(agent => new McpAgentListed(agent, null)));

        return listed;
    }

    /// <summary>The role a grant bound to one repository goes by: a project manager's (local ADR
    /// 0080 §2), whose tools are a fixed list rather than its scopes.</summary>
    public const string ProjectManagerRole = "Project manager";

    /// <summary>The line under an agent's name: its role — a grant bound to one repository is a
    /// project manager for it — where it came from, and when it was last used, or that it has not been.</summary>
    public static string Meta(McpGrant grant, DateTimeOffset? lastUsed, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(grant);

        var used = lastUsed is { } at ? $"last used {AiProvidersOverview.Ago(at, now)}" : "not used yet";
        var source = Source(grant);
        var role = grant.IsBound ? $"{ProjectManagerRole} of {grant.Repository}" : RoleOf(grant.Scopes);

        return source is null
            ? $"Role: {role} · {used}"
            : $"Role: {role} · {source} · {used}";
    }

    /// <summary>
    /// When each grant last made a call, from the audit log: the newest record whose caller
    /// names the grant's id — <c>McpScopePolicies.GrantCaller</c> writes <c>name (id)</c>. By id
    /// and not by name, so an agent added under a revoked agent's name never borrows its time.
    /// A grant with none is not in the map.
    /// </summary>
    public static IReadOnlyDictionary<string, DateTimeOffset> LastUsed(
        IEnumerable<McpGrant> grants,
        IReadOnlyList<McpAuditRecord> newestFirst)
    {
        var used = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        foreach (var grant in grants)
        {
            var record = newestFirst.FirstOrDefault(call => NamesGrant(call.Caller, grant.Id));

            if (record is not null) used[grant.Id] = record.At;
        }

        return used;
    }

    /// <summary>Whether an audit caller is the grant with <paramref name="id"/>: the id alone, or
    /// a name followed by the id in brackets.</summary>
    private static bool NamesGrant(string caller, string id) =>
        string.Equals(caller, id, StringComparison.Ordinal)
        || caller.EndsWith($"({id})", StringComparison.Ordinal);

    /// <summary>The headers helper a registration runs, naming the grant: the repository's own
    /// <c>tools/mcp/backlog-mcp-headers.mjs</c>, with <c>--debug</c> for a Debug build, whose
    /// broker listens on a pipe of its own.</summary>
    public static string HeadersHelper(string grantId, bool debug) =>
        $"node tools/mcp/backlog-mcp-headers.mjs --grant {grantId}{(debug ? " --debug" : string.Empty)}";

    /// <summary>The <c>backlog</c> entry as Claude Code's <c>mcpServers</c> takes it — a
    /// repository's <c>.mcp.json</c> or the user's own configuration.</summary>
    public static string ClaudeCode(Uri endpoint, string grantId, bool debug) => Entry(new JsonObject
    {
        ["type"] = "http",
        ["url"] = endpoint.ToString(),
        ["headersHelper"] = HeadersHelper(grantId, debug),
    });

    /// <summary>The <c>backlog</c> entry as the Copilot CLI's <c>mcp-config.json</c> takes it:
    /// Claude Code's, with the <c>tools</c> list Copilot asks every server for.</summary>
    public static string Copilot(Uri endpoint, string grantId, bool debug) => Entry(new JsonObject
    {
        ["type"] = "http",
        ["url"] = endpoint.ToString(),
        ["headersHelper"] = HeadersHelper(grantId, debug),
        ["tools"] = new JsonArray("*"),
    });

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>One <c>"backlog": { … }</c> member, ready to paste inside an <c>mcpServers</c>
    /// object, indented two spaces the way both files are.</summary>
    private static string Entry(JsonObject server)
    {
        var body = server.ToJsonString(Indented).ReplaceLineEndings("\n");

        return string.Create(CultureInfo.InvariantCulture, $"\"backlog\": {body}");
    }
}

/// <summary>One row of the Agents card: a grant, and the granter it is drawn under, or null
/// for a top-level row.</summary>
public sealed record McpAgentListed(McpGrant Grant, McpGrant? Granter)
{
    /// <summary>Whether it is drawn as delegated — indented, Revoke only.</summary>
    public bool Delegated => Grant.IsDelegated;
}

/// <summary>A role the Add agent form offers, and the scopes it fills the switches with.</summary>
public sealed record McpAgentRole(string Name, IReadOnlyList<string> Scopes);
