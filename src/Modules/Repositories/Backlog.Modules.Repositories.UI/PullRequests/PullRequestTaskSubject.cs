using Backlog.Modules.Repositories.Contracts.DataTransferObjects;

namespace Backlog.Modules.Repositories.UI.PullRequests;

/// <summary>
/// One pull request, open or merged, as the pane asks its host which task it belongs to.
/// Repositories' own words, so this project references no Work project.
/// </summary>
/// <param name="ClosingIssues">The issues the pull request says it closes.</param>
/// <param name="SessionId">The session the pane matched the pull request to, or null.</param>
/// <remarks>Decision: local ADR 0085 §5</remarks>
public sealed record PullRequestTaskSubject(
    string RepositoryFullName,
    int Number,
    string Title,
    string HeadRefName,
    IReadOnlyList<IssueReference> ClosingIssues,
    string? SessionId);
