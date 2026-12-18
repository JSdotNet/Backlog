using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.UI.Components.Goals;

namespace Backlog.Modules.Work.UI.Goals;

/// <summary>One of the shell's tasks as the Goals view reads it, read on every asking (local ADR 0035 §6).</summary>
/// <param name="Id">The task's stored id.</param>
/// <param name="Title">What the task reads.</param>
/// <param name="Status">Its status as a dot: <see cref="GoalTaskStatus.Doing"/> or, blocked, <see cref="GoalTaskStatus.Blocked"/>.</param>
/// <param name="PlanTags">The roadmap slugs its tags carry, with or without the sigil.</param>
/// <param name="PullRequests">The pull requests it links.</param>
/// <param name="InScope">Whether the header's repository scope holds it.</param>
/// <param name="MarkedBlocked">Whether it carries a <c>blocked:</c> mark, whatever its status.</param>
/// <param name="StoredPullRequests">Every pull request link as stored, unparsed; null reads
/// <paramref name="PullRequests"/> (see <see cref="LinksForStanding"/>).</param>
public sealed record GoalsTaskCandidate(
    Guid Id,
    string Title,
    GoalTaskStatus Status,
    IReadOnlyList<string> PlanTags,
    IReadOnlyList<PullRequestRefDto> PullRequests,
    bool InScope,
    bool MarkedBlocked = false,
    IReadOnlyList<PullRequestRefDto>? StoredPullRequests = null)
{
    /// <summary>The links that decide where the task stands on a goal.</summary>
    public IReadOnlyList<PullRequestRefDto> LinksForStanding => StoredPullRequests ?? PullRequests;
}

/// <summary>An open pull request the shell's reader found.</summary>
/// <param name="Repository">Its repository, <c>owner/name</c>.</param>
/// <param name="InScope">Whether the header's repository scope holds its repository.</param>
/// <param name="Url">Where it opens, when known.</param>
public sealed record GoalsPullRequestCandidate(string Repository, int Number, string Title, bool InScope, string? Url = null);

/// <summary>
/// Everything the shell hands the Goals view: its tasks, the plan tags Work's plan
/// holds, and the open pull requests its reader found — what the attach search matches
/// and what No goal is read from.
/// </summary>
public sealed record GoalsCandidates(
    IReadOnlyList<GoalsTaskCandidate> Tasks,
    IReadOnlyList<string> Plans,
    IReadOnlyList<GoalsPullRequestCandidate> PullRequests)
{
    /// <summary>The repositories a bare pull request number in the attach search is read in,
    /// <c>owner/name</c> each: the one the header's scope holds when it holds one, else each it
    /// holds, else every registered one. Empty reads a bare number against the candidates
    /// alone.</summary>
    public IReadOnlyList<string> Repositories { get; init; } = [];

    /// <summary>A shell with nothing to hand in.</summary>
    public static GoalsCandidates Empty { get; } = new([], [], []);
}
