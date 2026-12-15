using System.Collections.Frozen;
using System.Security.Claims;
using System.Text.Json;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// A project manager's grant (local ADR 0080 §2, ADR 0058 §3): the app makes one per registered
/// repository, bound to it, and its token carries <see cref="RepositoryClaim"/>, read from the
/// grant store and never from the token. A caller holding it reaches the fixed list in
/// <see cref="Tools"/> — the read tools, <c>list_needs_you</c>, <c>list_sessions</c>,
/// <c>answer_question</c>, <c>decide_gate</c>, <c>transition</c> and its own <c>check_in</c> —
/// whatever scopes the grant holds, and nothing else: no <c>start_session</c>, no write beyond
/// <c>transition</c>.
/// <para>
/// <b>Each call reaches its own repository alone.</b> <see cref="RefusalAsync"/> reads the
/// repository every listed call reaches from its arguments — a <c>repository</c> it names, the
/// entry, plan, question or run it names, read through <see cref="McpRepositoryReach"/> — and
/// refuses any other repository, and any call whose repository it cannot read.
/// </para>
/// </summary>
public static class McpProjectManagerAccess
{
    /// <summary>The claim a token of a grant bound to one repository carries: the repository,
    /// as <c>owner/name</c>.</summary>
    public const string RepositoryClaim = "backlog_repository";

    /// <summary>How a listed tool names the repository it reaches.</summary>
    internal enum Reach
    {
        /// <summary>A <c>repository</c> argument, required.</summary>
        RepositoryArgument,

        /// <summary><c>find_item</c>: its entry <c>id</c> when it names one, else its
        /// <c>repository</c> or <c>repoId</c>, one of them required and each its own.</summary>
        FindItem,

        /// <summary>An entry's <c>id</c>: the entry is filed against the repository.</summary>
        Entry,

        /// <summary><c>planId</c>: every entry of the plan is filed against the repository.</summary>
        Plan,

        /// <summary><c>notificationId</c>: a question its repository's session asked about itself.</summary>
        Question,

        /// <summary><c>runId</c>: a delivery run in the repository.</summary>
        Run,

        /// <summary><c>check_in</c> as a <c>project-manager</c> with its own repository.</summary>
        CheckIn,

        /// <summary>Reaches no repository: the person's goals.</summary>
        None
    }

    /// <summary>The tools a project manager's grant reaches, and how each names its repository.</summary>
    internal static FrozenDictionary<string, Reach> Reaches { get; } = new Dictionary<string, Reach>(StringComparer.Ordinal)
    {
        // The read tools.
        ["list_entries"] = Reach.RepositoryArgument,
        ["find_item"] = Reach.FindItem,
        ["read_item"] = Reach.Entry,
        ["get_plan_items"] = Reach.Plan,
        ["list_goals"] = Reach.None,
        ["list_knowledge_chapters"] = Reach.RepositoryArgument,
        ["read_knowledge_chapter"] = Reach.RepositoryArgument,
        // Its sessions, their questions and gates, and the move to Done.
        ["list_needs_you"] = Reach.RepositoryArgument,
        ["list_sessions"] = Reach.RepositoryArgument,
        ["answer_question"] = Reach.Question,
        ["decide_gate"] = Reach.Run,
        ["transition"] = Reach.Entry,
        // Its tick.
        ["check_in"] = Reach.CheckIn,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The tools a project manager's grant reaches.</summary>
    public static IReadOnlySet<string> Tools { get; } = Reaches.Keys.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The repository <paramref name="user"/>'s grant is bound to, or null for a caller
    /// whose grant names none.</summary>
    public static string? RepositoryOf(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true
        && !string.Equals(user.Identity.AuthenticationType, McpScopePolicies.StaticAuthenticationType, StringComparison.Ordinal)
        && user.FindFirst(RepositoryClaim)?.Value is { Length: > 0 } repository
            ? repository.Trim()
            : null;

    /// <summary>Whether <paramref name="user"/> holds a grant bound to one repository.</summary>
    public static bool IsBound(ClaimsPrincipal? user) => RepositoryOf(user) is not null;

    /// <summary>Whether <paramref name="user"/>, a bound caller, may call <paramref name="toolName"/>
    /// at all: one of <see cref="Tools"/>, spelled exactly. False for an unbound caller, whose own
    /// scopes decide instead.</summary>
    public static bool Admits(ClaimsPrincipal? user, string? toolName) =>
        toolName is not null && IsBound(user) && Tools.Contains(toolName);

    /// <summary>
    /// Why the bound caller <paramref name="user"/> may not make this call, or null when it may:
    /// a tool outside <see cref="Tools"/>, or one whose repository is not the grant's or cannot be
    /// read from <paramref name="arguments"/> through <paramref name="reach"/>. Null as well for a
    /// caller whose grant names no repository: nothing here holds it.
    /// </summary>
    public static async Task<string?> RefusalAsync(
        ClaimsPrincipal? user,
        string? toolName,
        IDictionary<string, JsonElement>? arguments,
        McpRepositoryReach? reach,
        CancellationToken cancellationToken = default)
    {
        if (RepositoryOf(user) is not { } bound) return null;

        if (toolName is null || !Reaches.TryGetValue(toolName, out var how))
        {
            return $"A project manager's grant for {bound} does not reach the tool '{toolName}'.";
        }

        var other = $"A project manager's grant for {bound} reaches {bound} alone, and this call reaches another repository or one it cannot name.";
        reach ??= new McpRepositoryReach();

        switch (how)
        {
            case Reach.None:
                return null;

            case Reach.RepositoryArgument:
                return reach.Names(Text(arguments, "repository"), bound)
                    ? null
                    : $"The tool '{toolName}' under a project manager's grant names its repository, {bound}, as repository.";

            case Reach.CheckIn:
                return string.Equals(Text(arguments, "kind")?.Trim(), "project-manager", StringComparison.OrdinalIgnoreCase)
                       && reach.Names(Text(arguments, "repository"), bound)
                    ? null
                    : $"A project manager's grant checks in as kind 'project-manager' with its repository, {bound}.";

            case Reach.FindItem:
                if (Guid.TryParse(Text(arguments, "id"), out var found))
                {
                    return await InEntryAsync(found).ConfigureAwait(false) ? null : other;
                }

                var named = new[] { Text(arguments, "repository"), Text(arguments, "repoId") }
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToList();

                return named.Count > 0 && named.All(value => reach.Names(value, bound))
                    ? null
                    : $"The tool 'find_item' under a project manager's grant names an id of its repository's, or its repository, {bound}.";

            case Reach.Entry:
                return Guid.TryParse(Text(arguments, "id"), out var entry) && await InEntryAsync(entry).ConfigureAwait(false) ? null : other;

            case Reach.Plan:
                var plan = await reach.RepositoriesOfPlanAsync(Text(arguments, "planId") ?? string.Empty, cancellationToken).ConfigureAwait(false);

                return plan is { Count: > 0 } && plan.All(repository => reach.Names(repository, bound)) ? null : other;

            case Reach.Question:
                return Guid.TryParse(Text(arguments, "notificationId"), out var question)
                       && reach.Names(await reach.RepositoryOfQuestionAsync(question, cancellationToken).ConfigureAwait(false), bound)
                    ? null
                    : $"A project manager's grant for {bound} answers only an open question one of {bound}'s sessions asked about itself.";

            case Reach.Run:
                return reach.Names(await reach.RepositoryOfRunAsync(Text(arguments, "runId"), cancellationToken).ConfigureAwait(false), bound)
                    ? null
                    : $"A project manager's grant for {bound} decides only the gates of {bound}'s runs.";

            default:
                return other;
        }

        async Task<bool> InEntryAsync(Guid id) =>
            (await reach.RepositoriesOfEntryAsync(id, cancellationToken).ConfigureAwait(false)).Any(repository => reach.Names(repository, bound));
    }

    /// <summary>The string <paramref name="name"/> holds in <paramref name="arguments"/>, or null.</summary>
    private static string? Text(IDictionary<string, JsonElement>? arguments, string name) =>
        arguments is not null && arguments.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
