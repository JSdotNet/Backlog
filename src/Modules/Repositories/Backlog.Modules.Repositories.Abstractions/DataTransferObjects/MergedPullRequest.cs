namespace Backlog.Modules.Repositories.Abstractions.DataTransferObjects;

/// <summary>
/// One pull request merged within the recently-merged window, as the Recently merged view shows
/// it: where it lives, whose it is, which branch went where, and when and by whom it merged.
/// Its own record rather than a <see cref="PullRequestStatus"/>: a merged one has no act left.
/// </summary>
/// <param name="MergedByLogin">Who merged it; null where GitHub cannot name the account.</param>
public sealed record MergedPullRequest(
    string RepositoryFullName,
    int Number,
    string Url,
    string Title,
    string HeadRefName,
    string BaseRefName,
    string? AuthorLogin,
    bool ViewerDidAuthor,
    DateTimeOffset MergedAt,
    string? MergedByLogin)
{
    /// <summary>The label names, as GitHub spells them.</summary>
    public IReadOnlyList<string> Labels { get; init; } = [];

    /// <summary>The issues this pull request closed.</summary>
    public IReadOnlyList<IssueReference> ClosingIssues { get; init; } = [];
}
