using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Tests;

/// <summary>
/// Repositories' file proposals (local ADR 0042) as a proposer sees them: each pull request
/// opened gets the next number, each commit onto its branch the next head, and a test can make
/// GitHub refuse. Every proposal and commit is kept, in order, for a test to read back.
/// </summary>
internal sealed class InMemoryPullRequestProposals : IPullRequestProposals
{
    private readonly Lock _gate = new();
    private readonly List<FileChangeProposal> _opened = [];
    private readonly List<(string Repository, string Branch, string Path, string Content, string CommitMessage)> _commits = [];
    private int _nextNumber;
    private int _nextHead;

    /// <param name="firstNumber">The number the first pull request opened gets.</param>
    public InMemoryPullRequestProposals(int firstNumber = 1) => _nextNumber = firstNumber;

    /// <summary>When set, every call is refused with this sentence, as GitHub would.</summary>
    public string? Refuses { get; set; }

    /// <summary>The proposals opened, in order.</summary>
    public IReadOnlyList<FileChangeProposal> Opened
    {
        get { lock (_gate) return [.. _opened]; }
    }

    /// <summary>The commits added onto a pending branch, in order.</summary>
    public IReadOnlyList<(string Repository, string Branch, string Path, string Content, string CommitMessage)> Commits
    {
        get { lock (_gate) return [.. _commits]; }
    }

    public Task<Result<PullRequestReference>> OpenAsync(FileChangeProposal proposal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        lock (_gate)
        {
            if (Refuses is { } refusal) return Task.FromResult<Result<PullRequestReference>>(Result.Failure<PullRequestReference>(PullRequestErrors.Refused(refusal)));

            _opened.Add(proposal);
            return Task.FromResult<Result<PullRequestReference>>(Result.Success(new PullRequestReference(proposal.Repository, _nextNumber++)));
        }
    }

    public Task<Result<string>> CommitAsync(
        string repository,
        string branch,
        string path,
        string content,
        string commitMessage,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (Refuses is { } refusal) return Task.FromResult<Result<string>>(Result.Failure<string>(PullRequestErrors.Refused(refusal)));

            _commits.Add((repository, branch, path, content, commitMessage));
            return Task.FromResult<Result<string>>(Result.Success($"head{++_nextHead}"));
        }
    }
}
