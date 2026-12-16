using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Sessions.UI;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// Retires the shared MCP token (local ADR 0058, Phase 1), once, on the first start after the
/// upgrade. It makes the grants the app's own installs use in its place — "Backlog
/// delivery", "Question hook", "Telemetry", the dispatch-sessions "Manager" and "Herdr mods" —
/// and one "Project manager" grant bound to each registered repository (local ADR 0080 §2),
/// records their ids in <c>settings.json</c>, and
/// rewrites what still names a retired token in Claude Code's own files: the <c>backlog</c>
/// server the Dev PC row registered, and the telemetry block the Settings page had a person
/// paste. Then it drops the retired tokens from <c>settings.json</c>.
/// <para>
/// <b>Only what names a retired token is touched.</b> An entry is rewritten when the bearer it
/// carries is, byte for byte, one of <see cref="WorkspaceSettingsStore.RetiredMcpTokens"/> — that
/// is the entry this app installed — and nothing else in either file changes. The question hook
/// needs no rewrite: the app writes its script on every start, and the script reads its grant
/// from <c>mcpServer.grants.questionHook</c> beside it.
/// </para>
/// <para>
/// <b>Idempotent.</b> The grants are made only while <see cref="WorkspaceSettingsStore.McpServerGrants"/>
/// is unrecorded, so a revoked one stays revoked; the rewrite runs only while a retired token is
/// still recorded, and a failed write keeps it recorded so the next start tries again.
/// </para>
/// </summary>
public static class McpTokenRetirement
{
    /// <summary>The delivery grant's name on the Agents card.</summary>
    public const string DeliveryGrantName = "Backlog delivery";

    /// <summary>The question hook's grant's name.</summary>
    public const string QuestionHookGrantName = "Question hook";

    /// <summary>The telemetry exporter's grant's name.</summary>
    public const string TelemetryGrantName = "Telemetry";

    /// <summary>The dispatch-sessions Manager's grant's name.</summary>
    public const string ManagerGrantName = "Manager";

    /// <summary>The herdr mods' grant's name.</summary>
    public const string HerdrModsGrantName = "Herdr mods";

    /// <summary>What a project manager's grant is named before its repository: "Project manager ·
    /// JSdotNet/Backlog" (local ADR 0080 §2).</summary>
    public const string ProjectManagerGrantPrefix = "Project manager · ";

    /// <summary>The name of the grant bound to <paramref name="repository"/>.</summary>
    public static string ProjectManagerGrantName(string repository) => ProjectManagerGrantPrefix + repository.Trim();

    /// <summary>What the migration's grants record as their creator.</summary>
    public const string CreatedBy = "Backlog, in place of the shared token";

    /// <summary>The Delivery flow role's preset: what the delivery grant was made with before
    /// <see cref="DeliveryAdditions"/>, and what an already-migrated grant still holds when
    /// nobody has changed its scopes since.</summary>
    internal static IReadOnlyList<string> DeliveryPreset { get; } = McpAgents.PresetOf("Delivery flow")
        ?? throw new InvalidOperationException("McpAgents has no Delivery flow role.");

    /// <summary>What the delivery grant holds beyond the Delivery flow preset, because the one
    /// registration it serves — a repository's <c>.mcp.json</c> with no <c>--grant</c>, and the
    /// user-scope one the Dev PC row installs — is what the delivery flows call through:
    /// <c>devbook:write</c> for their review notes, <c>ui:open</c> for the windows they open, and
    /// <c>factory:sequence</c> for the <c>delivery.sequencer@1</c> tools a run calls on Backlog's
    /// <c>backlog</c> MCP server (local ADR 0081 §4). <c>sessions:dispatch</c> is not among them: it is the
    /// <see cref="ManagerGrantName"/> grant's alone (local ADR 0058 §4).</summary>
    public static IReadOnlyList<string> DeliveryAdditions { get; } =
        [McpScopes.DevbookWrite, McpScopes.UiOpen, McpScopes.FactorySequence];

    /// <summary>What the delivery grant held beyond its preset before <c>factory:sequence</c>
    /// joined <see cref="DeliveryAdditions"/>: a grant still holding exactly these with the preset
    /// is topped up once more.</summary>
    private static IReadOnlyList<string> EarlierDeliveryAdditions { get; } =
        [McpScopes.DevbookWrite, McpScopes.UiOpen];

    /// <summary>The delivery grant's scopes: the Delivery flow role's preset and
    /// <see cref="DeliveryAdditions"/>.</summary>
    public static IReadOnlyList<string> DeliveryScopes { get; } = [.. DeliveryPreset.Union(DeliveryAdditions, StringComparer.Ordinal)];

    /// <summary>The Manager grant's scopes: the Manager role's preset, <c>sessions:dispatch</c>
    /// with <c>work:read</c> and <c>work:write</c>. <c>agents:grant</c> is never granted at
    /// start: switching it on asks for Windows Hello (local ADR 0058 §5).</summary>
    public static IReadOnlyList<string> ManagerScopes { get; } = McpAgents.PresetOf("Manager")
        ?? throw new InvalidOperationException("McpAgents has no Manager role.");

    /// <summary>A project manager grant's scopes: <c>work:read</c> and <c>devbook:read</c>, the read
    /// tools. The tools it reaches are <see cref="McpProjectManagerAccess"/>'s fixed list, each for
    /// its own repository alone, whatever scopes the Agents card later gives it.</summary>
    public static IReadOnlyList<string> ProjectManagerScopes { get; } = [McpScopes.WorkRead, McpScopes.DevbookRead];

    /// <summary>The herdr mods grant's scopes: <c>herdr:mods</c> alone, which admits the fixed
    /// tool list <see cref="McpModAccess"/> names and nothing wider.</summary>
    public static IReadOnlyList<string> HerdrModsScopes { get; } = [McpScopes.HerdrMods];

    /// <summary>The two environment keys a pasted telemetry block carried the token in.</summary>
    private static readonly string[] OtelHeaderKeys = ["OTEL_EXPORTER_OTLP_LOGS_HEADERS", "OTEL_EXPORTER_OTLP_HEADERS"];

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        // Written back as Claude Code writes it: no escapes for quotes, angle brackets or
        // non-ASCII text that a person's own entries carry.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>The server name the Dev PC row registers Backlog under.</summary>
    private const string DevPcServerName = "backlog";

    /// <summary>
    /// The five grants, made and recorded when <paramref name="settings"/> has none recorded,
    /// else the recorded ones — revoked or not, they are the person's to keep or revoke. An
    /// install migrated before the Manager or the Herdr mods grant existed gets each missing one
    /// once, recorded beside the others; a recorded delivery grant made before <see cref="DeliveryAdditions"/> existed is
    /// given them once, by <see cref="TopUpDelivery"/>.
    /// </summary>
    public static McpInstalledGrants EnsureGrants(WorkspaceSettingsStore settings, IMcpGrantStore grants) =>
        EnsureGrants(settings, grants, repositories: null);

    /// <summary>
    /// <see cref="EnsureGrants(WorkspaceSettingsStore, IMcpGrantStore)"/>, and a project manager
    /// grant bound to each of <paramref name="repositories"/> (<c>owner/name</c>) that has none
    /// recorded yet (local ADR 0080 §2). Each is recorded once under
    /// <c>mcpServer.grants.projectManagers</c>, like the others: one the person revokes is never
    /// made again, and a repository registered later gets its grant on the next start.
    /// </summary>
    public static McpInstalledGrants EnsureGrants(WorkspaceSettingsStore settings, IMcpGrantStore grants, IEnumerable<string>? repositories)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(grants);

        var wanted = Repositories(repositories);

        if (settings.McpServerGrants is { } recorded)
        {
            _ = TopUpDelivery(grants, recorded.Delivery);
            var missing = wanted.Where(repository => recorded.ProjectManagerOf(repository) is null).ToList();
            if (recorded.Manager is not null && recorded.HerdrMods is not null && missing.Count == 0) return recorded;

            // Recorded once, like the other three: a Manager, Herdr mods or project manager grant
            // the person revokes later is never made again.
            var completed = recorded with
            {
                Manager = recorded.Manager ?? CreateManager(grants),
                HerdrMods = recorded.HerdrMods ?? CreateHerdrMods(grants),
                ProjectManagers = WithProjectManagers(grants, recorded.ProjectManagers, missing),
            };
            _ = settings.SetMcpServerGrants(completed);
            return completed;
        }

        var made = new McpInstalledGrants(
            grants.Create(DeliveryGrantName, DeliveryScopes, CreatedBy).Id,
            grants.Create(QuestionHookGrantName, [McpScopes.NotifyAsk], CreatedBy).Id,
            grants.Create(TelemetryGrantName, [McpScopes.TelemetryWrite], CreatedBy).Id,
            CreateManager(grants),
            CreateHerdrMods(grants),
            WithProjectManagers(grants, null, wanted));

        _ = settings.SetMcpServerGrants(made);
        return made;
    }

    /// <summary>The repositories named, each a trimmed <c>owner/name</c> once, without regard to case.</summary>
    private static List<string> Repositories(IEnumerable<string>? repositories) =>
        [.. (repositories ?? [])
            .Where(repository => !string.IsNullOrWhiteSpace(repository) && repository.Contains('/', StringComparison.Ordinal))
            .Select(repository => repository.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary><paramref name="recorded"/> with a new grant bound to each of
    /// <paramref name="missing"/>; null when that leaves none.</summary>
    private static Dictionary<string, string>? WithProjectManagers(
        IMcpGrantStore grants,
        IReadOnlyDictionary<string, string>? recorded,
        IReadOnlyList<string> missing)
    {
        var all = new Dictionary<string, string>(recorded ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);

        foreach (var repository in missing)
        {
            all[repository] = grants.Create(ProjectManagerGrantName(repository), ProjectManagerScopes, CreatedBy, repository).Id;
        }

        return all.Count == 0 ? null : all;
    }

    private static string CreateManager(IMcpGrantStore grants) =>
        grants.Create(ManagerGrantName, ManagerScopes, CreatedBy).Id;

    private static string CreateHerdrMods(IMcpGrantStore grants) =>
        grants.Create(HerdrModsGrantName, HerdrModsScopes, CreatedBy).Id;

    /// <summary>
    /// Gives an already-migrated delivery grant <see cref="DeliveryAdditions"/>, when it still
    /// holds exactly the Delivery flow preset it was made with, or that preset with
    /// <see cref="EarlierDeliveryAdditions"/> — so each change reaches it once, on the first start
    /// after its upgrade, and never again. A revoked grant stays revoked, a
    /// grant made by someone else is not this migration's, and one whose scopes the person
    /// already changed on the Agents card keeps their choice. Answers whether it changed the grant.
    /// </summary>
    internal static bool TopUpDelivery(IMcpGrantStore grants, string deliveryId)
    {
        if (grants.Find(deliveryId) is not { Revoked: false } grant) return false;
        if (!string.Equals(grant.CreatedBy, CreatedBy, StringComparison.Ordinal)) return false;
        var held = grant.Scopes.ToHashSet(StringComparer.Ordinal);
        if (!held.SetEquals(DeliveryPreset) && !held.SetEquals(DeliveryPreset.Union(EarlierDeliveryAdditions, StringComparer.Ordinal))) return false;

        return grants.SetScopes(deliveryId, [.. grant.Scopes.Union(DeliveryAdditions, StringComparer.Ordinal)]) is not null;
    }

    /// <summary>
    /// Makes the grants when none are recorded, rewrites what names a retired token in
    /// <paramref name="files"/> to run the installed headers helper at
    /// <paramref name="helperScriptPath"/>, and drops the retired tokens once both files are done.
    /// Answers what it did and every file it could not change.
    /// </summary>
    public static McpTokenRetirementResult Run(
        WorkspaceSettingsStore settings,
        IMcpGrantStore grants,
        ClaudeConfigFiles files,
        string helperScriptPath,
        bool debug,
        IEnumerable<string>? repositories = null)
    {
        ArgumentNullException.ThrowIfNull(files);

        var installed = EnsureGrants(settings, grants, repositories);
        var retired = settings.RetiredMcpTokens;

        if (retired.Count == 0) return new McpTokenRetirementResult(installed, 0, false, []);

        var problems = new List<string>();

        var registrations = 0;
        var before = problems.Count;
        Edit(files.UserConfigPath, root => (registrations = RewriteRegistrations(
            root, retired, McpHeadersHelperScript.Command(helperScriptPath, installed.Delivery, debug))) > 0, problems);
        if (problems.Count > before) registrations = 0;

        var telemetry = false;
        before = problems.Count;
        Edit(files.UserSettingsPath, root => telemetry = RewriteTelemetry(
            root, retired, McpHeadersHelperScript.Command(helperScriptPath, installed.Telemetry, debug)), problems);
        if (problems.Count > before) telemetry = false;

        if (problems.Count == 0 && settings.ForgetRetiredMcpTokens() is { } kept) problems.Add(kept);

        return new McpTokenRetirementResult(installed, registrations, telemetry, problems);
    }

    /// <summary>
    /// Points every <c>backlog</c> server in a Claude Code configuration whose
    /// <c>Authorization</c> header carries a retired token at <paramref name="headersHelper"/>
    /// instead: the user-scope one in <c>mcpServers</c> and any project-scope one under
    /// <c>projects</c>. The header goes, the other headers stay. Answers how many it rewrote.
    /// </summary>
    internal static int RewriteRegistrations(JsonObject root, IReadOnlyList<string> retired, string headersHelper)
    {
        ArgumentNullException.ThrowIfNull(root);

        var servers = new List<JsonObject?> { root["mcpServers"] as JsonObject };
        if (root["projects"] is JsonObject projects)
        {
            servers.AddRange(projects.Select(project => (project.Value as JsonObject)?["mcpServers"] as JsonObject));
        }

        var rewritten = 0;

        foreach (var server in servers.OfType<JsonObject>().Select(registered => registered[DevPcServerName] as JsonObject).OfType<JsonObject>())
        {
            if (server["headers"] is not JsonObject headers) continue;

            var authorization = headers.FirstOrDefault(header => string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase));
            if (authorization.Value is not JsonValue value || !value.TryGetValue<string>(out var bearer)) continue;
            if (!retired.Any(token => McpLoopbackGuard.IsAuthorized(bearer, token))) continue;

            headers.Remove(authorization.Key);
            if (headers.Count == 0) server.Remove("headers");
            server["headersHelper"] = headersHelper;
            rewritten++;
        }

        return rewritten;
    }

    /// <summary>
    /// Swaps a Claude Code settings file's telemetry header for <paramref name="headersHelper"/>,
    /// when the header carries a retired token: the <c>OTEL_EXPORTER_OTLP_*HEADERS</c> entry goes,
    /// <c>otelHeadersHelper</c> runs the helper for the telemetry grant, and
    /// <c>CLAUDE_CODE_OTEL_HEADERS_HELPER_DEBOUNCE_MS</c> keeps the token it prints fresh. An
    /// <c>env</c> <c>BACKLOG_MCP_TOKEN</c> holding a retired token goes too. Answers whether it
    /// changed anything.
    /// </summary>
    internal static bool RewriteTelemetry(JsonObject root, IReadOnlyList<string> retired, string headersHelper)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (root["env"] is not JsonObject env) return false;

        // A BACKLOG_MCP_TOKEN copied in by hand from settings.json: a retired secret left on disk,
        // which every Backlog client would send ahead of nothing. It goes, whatever else is here.
        var copied = env[WorkspaceSettingsStore.EnvironmentTokenVariable] is JsonValue environment
            && environment.TryGetValue<string>(out var copiedToken)
            && retired.Contains(copiedToken.Trim(), StringComparer.Ordinal)
            && env.Remove(WorkspaceSettingsStore.EnvironmentTokenVariable);

        var removed = false;
        foreach (var key in OtelHeaderKeys)
        {
            if (env[key] is not JsonValue value || !value.TryGetValue<string>(out var header)) continue;
            if (!retired.Any(token => header.Contains("Bearer " + token, StringComparison.Ordinal))) continue;

            env.Remove(key);
            removed = true;
        }

        if (!removed) return copied;

        root["otelHeadersHelper"] = headersHelper;
        env[ClaudeCodeTelemetrySnippet.HeadersRefreshKey] =
            ClaudeCodeTelemetrySnippet.HeadersRefreshMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>How many times <see cref="Edit"/> starts over on a file another process keeps
    /// writing before it leaves the file for the next start.</summary>
    internal const int EditAttempts = 3;

    /// <summary>
    /// Reads <paramref name="path"/>, runs <paramref name="edit"/> on it and, when it answers true,
    /// writes the result to a temporary file beside it and moves that over the file in one
    /// replace. A file that is not there has nothing to rewrite; one that does not parse, or
    /// cannot be written, is a problem.
    /// <para>
    /// <b>Claude Code writes <c>~/.claude.json</c> all the time</b> — every session start, every
    /// project switch. So the file is read again right before the replace, and when it is no
    /// longer the text the edit was made on, the edit starts over on what is there now rather
    /// than overwriting that write with a copy of the old file. A file still changing after
    /// <see cref="EditAttempts"/> tries is a problem, kept for the next start. The window
    /// between that last read and the replace is narrowed to a compare and a rename, not
    /// closed: Claude Code takes no lock another process could share.
    /// <paramref name="beforeReplace"/> is the test seam for that window.
    /// </para>
    /// </summary>
    internal static void Edit(string path, Func<JsonObject, bool> edit, List<string> problems, Action? beforeReplace = null)
    {
        if (!File.Exists(path)) return;

        try
        {
            for (var attempt = 1; ; attempt++)
            {
                var read = File.ReadAllText(path);

                if (JsonNode.Parse(read, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is not JsonObject root)
                {
                    problems.Add($"{path} is not a JSON object, so what in it still names the retired MCP token was left as it was.");
                    return;
                }

                if (!edit(root)) return;

                var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
                try
                {
                    File.WriteAllText(temporary, root.ToJsonString(Indented));
                    beforeReplace?.Invoke();

                    if (string.Equals(File.ReadAllText(path), read, StringComparison.Ordinal))
                    {
                        File.Move(temporary, path, overwrite: true);
                        return;
                    }
                }
                finally
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }

                if (attempt == EditAttempts)
                {
                    problems.Add($"{path} kept changing while it was being rewritten, so what in it still names the retired MCP token was left for the next start.");
                    return;
                }
            }
        }
#pragma warning disable CA1031 // Whatever stops the rewrite, the app starts; the next start tries again.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            problems.Add($"{path} could not be rewritten: {ex.Message}");
        }
    }
}

/// <summary>Claude Code's two files the migration may rewrite: <c>~/.claude.json</c>, where the
/// user-scope <c>backlog</c> server is registered, and <c>~/.claude/settings.json</c>, where a
/// telemetry block is pasted.</summary>
public sealed record ClaudeConfigFiles(string UserConfigPath, string UserSettingsPath)
{
    /// <summary>The files of this Windows user: under <c>CLAUDE_CONFIG_DIR</c> when it is set, as
    /// Claude Code reads it, else the home folder.</summary>
    public static ClaudeConfigFiles ForCurrentUser()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var configured = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");

        return string.IsNullOrWhiteSpace(configured)
            ? new ClaudeConfigFiles(Path.Combine(home, ".claude.json"), Path.Combine(home, ".claude", "settings.json"))
            : new ClaudeConfigFiles(Path.Combine(configured, ".claude.json"), Path.Combine(configured, "settings.json"));
    }
}

/// <summary>What one run of <see cref="McpTokenRetirement.Run"/> did.</summary>
/// <param name="Grants">The five grants, made now or recorded before.</param>
/// <param name="RegistrationsRewritten">How many <c>backlog</c> registrations now run the headers helper.</param>
/// <param name="TelemetryRewritten">Whether the telemetry block now runs it.</param>
/// <param name="Problems">Every file left as it was, and why; the retired tokens stay recorded while there is one.</param>
public sealed record McpTokenRetirementResult(
    McpInstalledGrants Grants,
    int RegistrationsRewritten,
    bool TelemetryRewritten,
    IReadOnlyList<string> Problems);
