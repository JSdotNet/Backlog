namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// The entries a merged pull request's finish is settled for, kept on this device.
/// </summary>
/// <param name="Repository">The repository as <c>owner/name</c>.</param>
/// <param name="Number">The pull request's number.</param>
/// <param name="SettledEntries">The entries whose finish on this merge is settled: moved to Done,
/// or found not finished by it. Per entry, as one pull request can land several entries' work
/// and a settle for one must not stand in for a move another is still owed.</param>
public sealed record PullRequestFinish(string Repository, int Number, IReadOnlyList<Guid> SettledEntries);

/// <summary>
/// Which of a merged pull request's entries its finish is settled for — Work's own fact
/// about its own entries (local ADR 0042 §3), so a restart neither moves an entry to
/// Done twice nor forgets a move still owed. The merge itself is read through
/// <see cref="ILinkedPullRequestStates.Kept"/>. A memory that cannot read or write answers as if
/// it held nothing; it never throws.
/// </summary>
/// <remarks>A discardable cache in app storage (local ADR 0004, local ADR 0015).</remarks>
public interface IPullRequestFinishMemory
{
    /// <summary>Every pull request with a settled entry. Empty when nothing is, or
    /// nothing could be read.</summary>
    IReadOnlyList<PullRequestFinish> ReadAll();

    /// <summary>Records that the merge of <paramref name="repository"/>#<paramref name="number"/>
    /// is settled for <paramref name="entry"/>, beside the entries already settled for it
    /// (the repository compared without regard to case).</summary>
    void Settle(string repository, int number, Guid entry);
}
