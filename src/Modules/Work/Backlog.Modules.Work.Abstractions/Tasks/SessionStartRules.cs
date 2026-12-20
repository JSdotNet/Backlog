namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// The Start session action's rules for one entry (local ADR 0094 §1;
/// <c>.devbook/domain/sessions/features.md#start-a-session-from-an-entry</c>), as pure functions
/// over what an entry names and what this machine has.
/// <para>
/// One rule with two readers: the Tasks pane's offer (<c>SessionStartOffer</c> in Work's UI) and
/// the <c>start_session</c> MCP tool in Work's adapters, which do not see each other. Both decide
/// here, so the tool never refuses what the pane offers, nor offers what it refuses.
/// </para>
/// </summary>
public static class SessionStartRules
{
    /// <summary>The reason given when the entry names no repository.</summary>
    public const string NoRepository = "This prompt names no repository, so there is no clone folder to start a session in.";

    /// <summary>Why a plan entry's own queue is refused: a plan is queued only as a whole
    /// (local ADR 0097 §14).</summary>
    public const string QueueThePlanAsAWhole = "Queued with its plan — queue the plan as a whole";

    /// <summary>Whether an entry of <paramref name="type"/> offers Start session at all: only a
    /// saved prompt, the type written to be run by an AI session.</summary>
    public static bool Offers(EntryType type, bool persisted) => type == EntryType.Prompt && persisted;

    /// <summary>A plan tag without its sigil or surrounding space; empty for none.</summary>
    public static string Bare(string? tag) => (tag ?? string.Empty).Trim().TrimStart('+', '#').Trim();

    /// <summary>The first plan tag an entry stores — its <c>+</c> sigil — or null.</summary>
    public static string? PlanTagOf(IEnumerable<string?> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        return tags.FirstOrDefault(tag => !string.IsNullOrWhiteSpace(tag) && tag.TrimStart().StartsWith('+'));
    }

    /// <summary>
    /// The plan an entry is queued only with: its plan tag (<see cref="PlanTagOf"/>) when a
    /// roadmap item carries that tag — <paramref name="roadmapTags"/>, matched bare and without
    /// regard to case — else null. A <c>+spike</c> no roadmap item carries names no plan, and the
    /// entry starts on its own.
    /// </summary>
    public static string? QueuedOnlyWithPlan(IEnumerable<string?> tags, IEnumerable<string> roadmapTags)
    {
        ArgumentNullException.ThrowIfNull(roadmapTags);

        if (PlanTagOf(tags) is not { } tag) return null;

        var bare = Bare(tag);

        return roadmapTags.Any(planned => string.Equals(Bare(planned), bare, StringComparison.OrdinalIgnoreCase)) ? tag : null;
    }

    /// <summary>The sentence that names the repositories with no clone folder.</summary>
    public static string NoCloneFolder(IReadOnlyList<string> repositories)
    {
        ArgumentNullException.ThrowIfNull(repositories);

        var named = repositories.Count switch
        {
            1 => repositories[0],
            _ => string.Join(", ", repositories.Take(repositories.Count - 1)) + " or " + repositories[^1]
        };

        return $"No clone folder is set for {named}. Set one in Settings › Repositories to start a session there.";
    }
}
