using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Work.Adapters.FileSystem;

/// <summary>
/// The pull request a branch opened, answered out of Repositories' contract (local ADR
/// 0042 §4), beside <see cref="LinkedPullRequestStates"/> and mapped by its
/// <see cref="LinkedPullRequestStates.Map"/>, so the Plans view's heading says what a
/// task row says of the same pull request.
/// <para>
/// The contract finds pull requests by number, not by branch, so the branch is looked up
/// in its two lists — open, then recently merged — both through its one cache. A merged
/// one is read again by number for the checks the merged list does not carry; that read
/// is kept for good once made.
/// </para>
/// </summary>
public sealed class BranchPullRequests : IBranchPullRequests, IDisposable
{
    private readonly IPullRequests _pullRequests;

    public BranchPullRequests(IPullRequests pullRequests)
    {
        _pullRequests = pullRequests ?? throw new ArgumentNullException(nameof(pullRequests));
        _pullRequests.Changed += OnChanged;
    }

    public event Action? Changed;

    public void Dispose() => _pullRequests.Changed -= OnChanged;

    private void OnChanged(PullRequestsChanged change) => Changed?.Invoke();

    public async Task<BranchPullRequest?> OfHeadBranchAsync(
        string headBranch,
        IReadOnlyCollection<string>? repositories = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(headBranch) || !_pullRequests.IsConfigured) return null;

        var branch = headBranch.Trim();

        try
        {
            var open = await _pullRequests.ListOpenAsync(repositories, PullRequestReadOptions.Default, cancellationToken).ConfigureAwait(false);
            if (open.PullRequests
                    .Where(pull => Heads(pull.HeadRefName, branch))
                    .OrderByDescending(pull => pull.UpdatedAt)
                    .FirstOrDefault() is { } pull)
            {
                var placed = PullRequestStacks.PlaceAmongListing(pull, open);
                return Answer(placed ?? pull, placed is not null);
            }

            var merged = await _pullRequests.ListMergedAsync(repositories, PullRequestReadOptions.Default, cancellationToken).ConfigureAwait(false);
            if (merged.PullRequests
                    .Where(done => Heads(done.HeadRefName, branch))
                    .OrderByDescending(done => done.MergedAt)
                    .FirstOrDefault() is not { } landed)
            {
                return null;
            }

            var reference = new PullRequestReference(landed.RepositoryFullName.Trim(), landed.Number);
            var read = await _pullRequests.ReadAsync([reference], PullRequestReadOptions.Default, cancellationToken).ConfigureAwait(false);

            return read.PullRequests.FirstOrDefault(status => status.Reference.Names(reference.RepositoryFullName, reference.Number)) is { } status
                ? Answer(status, placed: true)
                : new BranchPullRequest(Key(landed.RepositoryFullName, landed.Number), new LinkedPullRequest(LinkedPullRequestState.Merged));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Unreadable is not a state: the heading shows no pull request.
            return null;
        }
    }

    private static BranchPullRequest Answer(PullRequestStatus pull, bool placed) =>
        new(Key(pull.RepositoryFullName, pull.Number), LinkedPullRequestStates.Map(pull, placed));

    private static LinkedPullRequestKey Key(string repository, int number) => new(repository.Trim(), number);

    private static bool Heads(string? head, string branch) =>
        string.Equals(head?.Trim(), branch, StringComparison.OrdinalIgnoreCase);
}
