using Backlog.Modules.Work.Abstractions.Tasks.Services;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// The one merge act a row's menu offers, and the pull request it is about.
/// </summary>
/// <remarks>The act is <see cref="LinkedPullRequest.MergeOffer"/> (local ADR 0042), read from
/// the last status so the label can name it before the click; a status that moved since is
/// GitHub's to refuse.</remarks>
public sealed record PullRequestMergeOffer(EntryPullRequestLink PullRequest, LinkedPullRequestMerge Act)
{
    /// <summary>The menu's words, naming the pull request by number because a row
    /// can record more than one.</summary>
    public string Label => Act switch
    {
        LinkedPullRequestMerge.CancelAutoMerge => $"Cancel auto-merge for #{PullRequest.Number}",
        LinkedPullRequestMerge.MergeNow => $"Merge #{PullRequest.Number} now",
        _ => $"Merge #{PullRequest.Number} when checks pass"
    };
}
