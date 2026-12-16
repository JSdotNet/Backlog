namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>Whether a merged pull request finishes the entry it was recorded on.</summary>
/// <remarks>
/// Rule: .devbook/domain/work/requirements.task.md#requirement-a-merge-moves-a-prompt-entry-to-done-once.
/// Asks <see cref="EntryStatusFlow"/>, so the move is only ever one the lifecycle allows. Strings
/// rather than GitHub types, so the MCP side can ask without referencing the GitHub client.
/// </remarks>
public static class PullRequestLanding
{
    /// <summary>The prefix a plan branch carries.</summary>
    public const string PlanBranchPrefix = "plan/";

    /// <summary>
    /// True when an entry of <paramref name="type"/> at <paramref name="status"/>
    /// moves to Done because its pull request merged into <paramref name="baseRef"/>,
    /// in a repository whose default branch is <paramref name="defaultBranch"/>.
    /// Branch names compare ordinally, because Git's are case-sensitive; an unknown
    /// base or default branch finishes nothing.
    /// </summary>
    public static bool FinishesEntry(EntryType type, EntryStatus status, string? baseRef, string? defaultBranch)
    {
        if (type != EntryType.Prompt) return false;
        if (status == EntryStatus.Done || !EntryStatusFlow.IsAllowed(status, EntryStatus.Done)) return false;

        return LandsWhereWorkFinishes(baseRef, defaultBranch);
    }

    /// <summary>
    /// True when a merge into <paramref name="baseRef"/> lands work — the repository's
    /// default branch, <paramref name="defaultBranch"/>, or a plan branch — whatever the
    /// entry recording it. The half of <see cref="FinishesEntry"/> no later change to
    /// the entry can alter, so a caller can tell a merge that will never finish an
    /// entry from one that only its current status holds back.
    /// </summary>
    public static bool LandsWhereWorkFinishes(string? baseRef, string? defaultBranch)
    {
        if (string.IsNullOrWhiteSpace(baseRef) || string.IsNullOrWhiteSpace(defaultBranch)) return false;

        return string.Equals(baseRef, defaultBranch, StringComparison.Ordinal)
            || baseRef.StartsWith(PlanBranchPrefix, StringComparison.Ordinal);
    }
}
