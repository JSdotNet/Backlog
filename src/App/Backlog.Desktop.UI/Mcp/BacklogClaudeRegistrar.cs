using Backlog.Desktop.UI.Extensions;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The registration Settings › MCP server writes, over this app's own settings: Backlog's
/// endpoint on the configured port, written into this user's Claude folder and each herdr
/// account folder the settings name (<see cref="BacklogClaudeRegistration"/>).
/// </summary>
/// <param name="source">The MCP server's port and headers helper.</param>
/// <param name="settings">The herdr account folders.</param>
/// <param name="questionHookScript">The fully qualified path of this build's <c>ask-backlog.mjs</c>.</param>
/// <param name="currentUser">This user's Claude files; <see cref="ClaudeConfigFiles.ForCurrentUser"/>
/// unless a test names its own, so no test reads or writes the real ones.</param>
public sealed class BacklogClaudeRegistrar(
    IMcpEndpointSource source,
    WorkspaceSettingsStore settings,
    string questionHookScript,
    ClaudeConfigFiles? currentUser = null)
{
    /// <summary>How Settings names this user's own Claude folder.</summary>
    public const string CurrentUserName = "This user";

    private readonly IMcpEndpointSource _source = source ?? throw new ArgumentNullException(nameof(source));
    private readonly WorkspaceSettingsStore _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    private readonly string _questionHookScript = string.IsNullOrWhiteSpace(questionHookScript)
        ? throw new ArgumentException("The question hook script path is required.", nameof(questionHookScript))
        : questionHookScript;

    /// <summary>What a registration says now: the configured port, whether or not the listener is up.</summary>
    public BacklogClaudeEndpoint Endpoint =>
        new(BacklogMcpServerRegistration.EndpointUri(_source.Port), _source.HeadersHelper, _questionHookScript);

    /// <summary>This user's Claude folder first, then each herdr account folder in the order the
    /// settings hold them, each a <c>CLAUDE_CONFIG_DIR</c>.</summary>
    public IReadOnlyList<BacklogClaudeTarget> Targets =>
    [
        new(CurrentUserName, currentUser ?? ClaudeConfigFiles.ForCurrentUser()),
        .. _settings.McpServerHerdrAccounts.Zip(_settings.McpServerHerdrAccountFolders, (written, folder) =>
            new BacklogClaudeTarget(written, new ClaudeConfigFiles(Path.Combine(folder, ".claude.json"), Path.Combine(folder, "settings.json"))))
    ];

    /// <summary>Each target's state, read without writing.</summary>
    public async Task<IReadOnlyList<BacklogClaudeOutcome>> DescribeAllAsync(CancellationToken ct = default)
    {
        var endpoint = Endpoint;
        var outcomes = new List<BacklogClaudeOutcome>();
        foreach (var target in Targets)
        {
            outcomes.Add(await BacklogClaudeRegistration.DescribeAsync(target, endpoint, ct).ConfigureAwait(false));
        }

        return outcomes;
    }

    /// <summary>Registers Backlog in every target, or takes it out of every one; one outcome each.</summary>
    public Task<IReadOnlyList<BacklogClaudeOutcome>> ApplyAllAsync(bool register, CancellationToken ct = default) =>
        BacklogClaudeRegistration.ApplyAllAsync(Targets, register, Endpoint, ct);
}
