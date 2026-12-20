namespace Backlog.Modules.Repositories.Abstractions.DataTransferObjects;

/// <summary>
/// A merged pull request as it is remembered across a restart, a settled fact (local ADR 0102 §10):
/// where it went and when, what a reader draws it with, and the head branch and closing issues
/// its task and session are found by. It carries no checks, reviews or mergeability: a stale one
/// would offer a merge GitHub would now refuse.
/// </summary>
/// <param name="BaseRefName">The branch it merged into, or null where the read did not
/// say.</param>
/// <param name="DefaultBranch">The repository's default branch at the read, or null
/// where the read did not say.</param>
public sealed record SettledPullRequest(
    string RepositoryFullName,
    int Number,
    DateTimeOffset? MergedAt,
    string? BaseRefName,
    string? DefaultBranch,
    string Title,
    string Url,
    string? AuthorLogin)
{
    /// <summary>The pull request by repository and number.</summary>
    public PullRequestReference Reference => new(RepositoryFullName, Number);

    /// <summary>The branch it merged from, or empty where the read did not say.</summary>
    public string HeadRefName { get; init; } = "";

    /// <summary>The issues it closed.</summary>
    public IReadOnlyList<IssueReference> ClosingIssues { get; init; } = [];

    /// <summary>The label names, as GitHub spells them.</summary>
    public IReadOnlyList<string> Labels { get; init; } = [];
}
