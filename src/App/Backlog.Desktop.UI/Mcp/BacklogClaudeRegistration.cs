using System.Text.Json.Nodes;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// Backlog's own registration in a Claude folder, which Settings › MCP server writes and the Dev
/// PC tool list never does (local ADR 0103): the user-scope <c>backlog</c> server in the folder's
/// <c>.claude.json</c>, and beside it the question relay's five hooks in its <c>settings.json</c>
/// (<see cref="ClaudeQuestionHooks"/>, local ADR 0041 §4).
/// </summary>
/// <remarks>Only the user-scope <c>mcpServers.backlog</c> entry and the hooks are Backlog's. A
/// project-scope <c>backlog</c> under <c>projects</c> is the person's and is read, never written.</remarks>
public static class BacklogClaudeRegistration
{
    /// <summary>The name Backlog is registered under in Claude.</summary>
    public const string ServerName = "backlog";

    private const string ServersPropertyName = "mcpServers";

    /// <summary>Why a registration with no headers helper is refused: Claude would call with no
    /// credential, and the listener answers every such call 401.</summary>
    public const string NoGrant =
        "Backlog was not registered: it has no delivery grant yet, so every call would be refused. "
        + "Restart Backlog so it makes its grants, then register again.";

    /// <summary>
    /// Registers Backlog in <paramref name="target"/>, or takes the registration out, and answers
    /// the state the folder is left in. A file that cannot be read or written is left as it was
    /// and the outcome is <see cref="BacklogClaudeState.Failed"/>, naming it; when that is
    /// <c>.claude.json</c>, <c>settings.json</c> is not touched either. A registration with no
    /// headers helper is refused with <see cref="NoGrant"/> and writes nothing.
    /// </summary>
    public static async Task<BacklogClaudeOutcome> ApplyAsync(
        BacklogClaudeTarget target,
        bool register,
        BacklogClaudeEndpoint endpoint,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(endpoint);

        if (register && endpoint.HeadersHelper is null)
        {
            return new BacklogClaudeOutcome(target, BacklogClaudeState.Failed, NoGrant);
        }

        var problems = new List<string>();

        try
        {
            if (await ClaudeJsonFile.EditAsync(
                    target.Files.UserConfigPath,
                    root => register ? PutServer(root, endpoint) : TakeServer(root),
                    createWhenAbsent: register,
                    ct).ConfigureAwait(false) is { } configProblem)
            {
                problems.Add(configProblem);
            }
        }
        catch (InvalidOperationException ex)
        {
            problems.Add($"{target.Files.UserConfigPath}: {ex.Message} It was left as it was.");
        }

        // The hooks travel with the server (local ADR 0041 §4), so they are changed only once the
        // server entry was: a folder whose entry could not be changed keeps its hooks as they were.
        // A hooks file that then fails leaves the entry changed, and the outcome Failed names it.
        if (problems.Count == 0)
        {
            var hooks = await ClaudeQuestionHooks.ApplyAsync(target.Files.UserSettingsPath, register, endpoint.QuestionHookScript, ct).ConfigureAwait(false);
            if (!hooks.Succeeded) problems.Add(hooks.Message);
        }

        return problems.Count > 0
            ? new BacklogClaudeOutcome(target, BacklogClaudeState.Failed, string.Join(" ", problems))
            : await DescribeAsync(target, endpoint, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="ApplyAsync"/> on each of <paramref name="targets"/> in turn, one outcome each in
    /// the same order: a folder that fails is reported and the next is still written.
    /// </summary>
    public static async Task<IReadOnlyList<BacklogClaudeOutcome>> ApplyAllAsync(
        IEnumerable<BacklogClaudeTarget> targets,
        bool register,
        BacklogClaudeEndpoint endpoint,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(targets);

        var outcomes = new List<BacklogClaudeOutcome>();
        foreach (var target in targets)
        {
            outcomes.Add(await ApplyAsync(target, register, endpoint, ct).ConfigureAwait(false));
        }

        return outcomes;
    }

    /// <summary>
    /// The state of <paramref name="target"/> against <paramref name="endpoint"/>, read without
    /// writing: registered when its user-scope server and its hooks are exactly what
    /// <see cref="ApplyAsync"/> would write.
    /// </summary>
    public static async Task<BacklogClaudeOutcome> DescribeAsync(
        BacklogClaudeTarget target,
        BacklogClaudeEndpoint endpoint,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(endpoint);

        var (config, configProblem) = await ClaudeJsonFile.ReadAsync(target.Files.UserConfigPath, ct).ConfigureAwait(false);
        if (configProblem is not null) return new BacklogClaudeOutcome(target, BacklogClaudeState.Failed, configProblem);

        if ((config![ServersPropertyName] as JsonObject)?[ServerName] is not { } server)
        {
            return new BacklogClaudeOutcome(target, HasProjectScope(config) ? BacklogClaudeState.ProjectScope : BacklogClaudeState.NotRegistered);
        }

        if (!JsonNode.DeepEquals(server, Server(endpoint)))
        {
            return new BacklogClaudeOutcome(target, BacklogClaudeState.PointsElsewhere);
        }

        var (settings, settingsProblem) = await ClaudeJsonFile.ReadAsync(target.Files.UserSettingsPath, ct).ConfigureAwait(false);
        if (settingsProblem is not null) return new BacklogClaudeOutcome(target, BacklogClaudeState.Failed, settingsProblem);

        try
        {
            // Merged into a copy: whether the hooks would change is whether they are someone else's.
            return new BacklogClaudeOutcome(
                target,
                ClaudeQuestionHooks.Merge(settings!, endpoint.QuestionHookScript) ? BacklogClaudeState.PointsElsewhere : BacklogClaudeState.Registered);
        }
        catch (InvalidOperationException ex)
        {
            return new BacklogClaudeOutcome(target, BacklogClaudeState.Failed, $"{target.Files.UserSettingsPath}: {ex.Message}");
        }
    }

    /// <summary>The user-scope entry Backlog writes: an HTTP server at the endpoint, authorised by
    /// the headers helper when there is one. Never a token.</summary>
    private static JsonObject Server(BacklogClaudeEndpoint endpoint)
    {
        var server = new JsonObject
        {
            ["type"] = "http",
            ["url"] = endpoint.Url.AbsoluteUri
        };

        if (endpoint.HeadersHelper is { } helper) server["headersHelper"] = helper;

        return server;
    }

    private static bool PutServer(JsonObject root, BacklogClaudeEndpoint endpoint)
    {
        if (root[ServersPropertyName] is null) root[ServersPropertyName] = new JsonObject();

        if (root[ServersPropertyName] is not JsonObject servers)
        {
            throw new InvalidOperationException($"\"{ServersPropertyName}\" is not a JSON object.");
        }

        var wanted = Server(endpoint);
        if (JsonNode.DeepEquals(servers[ServerName], wanted)) return false;

        servers[ServerName] = wanted;
        return true;
    }

    /// <summary>Takes the user-scope entry out, and <c>mcpServers</c> with it when it held only that.</summary>
    private static bool TakeServer(JsonObject root)
    {
        if (root[ServersPropertyName] is not JsonObject servers || !servers.Remove(ServerName)) return false;

        if (servers.Count == 0) root.Remove(ServersPropertyName);
        return true;
    }

    private static bool HasProjectScope(JsonObject config) =>
        config["projects"] is JsonObject projects
        && projects.Any(project => ((project.Value as JsonObject)?[ServersPropertyName] as JsonObject)?[ServerName] is not null);
}

/// <summary>A Claude folder Backlog registers itself in.</summary>
/// <param name="Name">How Settings names it: this user, or the herdr account folder as the person wrote it.</param>
/// <param name="Files">Its <c>.claude.json</c> and <c>settings.json</c>.</param>
public sealed record BacklogClaudeTarget(string Name, ClaudeConfigFiles Files);

/// <summary>What a registration says.</summary>
/// <param name="Url">The MCP endpoint, on the configured port.</param>
/// <param name="HeadersHelper">The command Claude runs for the <c>Authorization</c> header; null while the app has made no delivery grant.</param>
/// <param name="QuestionHookScript">The fully qualified path of this build's <c>ask-backlog.mjs</c>, which the hooks run.</param>
public sealed record BacklogClaudeEndpoint(Uri Url, string? HeadersHelper, string QuestionHookScript);

/// <summary>Where a Claude folder stands with Backlog's registration.</summary>
public enum BacklogClaudeState
{
    /// <summary>No user-scope <c>backlog</c> server.</summary>
    NotRegistered,

    /// <summary>The server and the five hooks are exactly what Backlog writes.</summary>
    Registered,

    /// <summary>A user-scope <c>backlog</c> server is there, but its address or helper differ, or
    /// the hooks are missing or run another build's script.</summary>
    PointsElsewhere,

    /// <summary>No user-scope server, but a project registers <c>backlog</c> itself; left alone.</summary>
    ProjectScope,

    /// <summary>A file could not be read or written; <see cref="BacklogClaudeOutcome.Problem"/> says which.</summary>
    Failed
}

/// <summary>One folder's state after a read or a write.</summary>
/// <param name="Target">The folder.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Problem">Why it <see cref="BacklogClaudeState.Failed"/>; null otherwise.</param>
public sealed record BacklogClaudeOutcome(BacklogClaudeTarget Target, BacklogClaudeState State, string? Problem = null);
