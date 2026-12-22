namespace Backlog.Modules.Repositories.Contracts.Services;

/// <summary>The issue a filing became: which repository, and which number.</summary>
public sealed record FiledIssue(string RepositoryFullName, int Number)
{
    /// <summary>The issue's page.</summary>
    public string Url => $"https://github.com/{RepositoryFullName}/issues/{Number}";

    /// <summary>The issue as its link reads, <c>#number</c>.</summary>
    public string Label => $"#{Number}";
}

/// <summary>Why an issue, or a file for it, could not be filed: a sentence for a person.</summary>
public sealed class IssueFilingException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// Files an issue on a repository, and commits a file an issue links to (local ADR 0085 §5): what
/// the shell's feedback report sends through, so the shell names no GitHub type. Repositories
/// answers it over the GitHub client. Both throw <see cref="IssueFilingException"/> when the
/// repository refused.
/// </summary>
public interface IIssueFiling
{
    /// <summary>Commits <paramref name="content"/> at <paramref name="path"/> on
    /// <paramref name="branch"/> and answers the URL the file is served from.</summary>
    Task<string> UploadFileAsync(
        string owner,
        string name,
        string path,
        string branch,
        byte[] content,
        string commitMessage,
        CancellationToken cancellationToken = default);

    /// <summary>Opens an issue on the repository.</summary>
    Task<FiledIssue> CreateIssueAsync(
        string owner,
        string name,
        string title,
        string body,
        CancellationToken cancellationToken = default);
}
