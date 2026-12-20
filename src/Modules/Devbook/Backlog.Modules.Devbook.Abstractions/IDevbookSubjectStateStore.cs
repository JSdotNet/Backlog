namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Where Backlog keeps the workflow state of a repository's devbook subjects, keyed by
/// repository alias and <see cref="DevbookSubject"/>, shaped like
/// <see cref="IDevbookAnnotationStore"/>. <see cref="SetState"/>, <see cref="Approve"/> and
/// <see cref="Accept"/> apply <see cref="DevbookSubjectRules"/> and stamp from the store's
/// clock; <see cref="Apply"/> writes a replicated document as it arrived. Refusing an
/// archived repository is the caller's (local ADR 0029 §4).
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#subject-state (local ADR 0089 §9)</remarks>
public interface IDevbookSubjectStateStore
{
    /// <summary>Raised after any write, on whichever thread wrote. Never raised
    /// for a refusal.</summary>
    event Action? Changed;

    /// <summary>One subject's state, or null when the store keeps none — which
    /// for a proposal means it has not been set to <c>draft</c> or approved yet.
    /// An unscoped subject — no alias — is answered under the empty alias.</summary>
    DevbookSubjectState? Get(string? repositoryAlias, DevbookSubject subject);

    /// <summary>Every subject state kept for one repository.</summary>
    IReadOnlyList<DevbookSubjectState> List(string? repositoryAlias);

    /// <summary>One state document by id, or null. Whether an arriving version
    /// is newer is <see cref="Apply"/>'s to decide, not a caller's on what this
    /// answered.</summary>
    DevbookSubjectState? Find(Guid id);

    /// <summary>Sets a subject's state, per
    /// <see cref="DevbookSubjectRules.SetState"/>.</summary>
    /// <param name="by">Who is setting it — the host's author, never a
    /// caller's.</param>
    DevbookSubjectOutcome SetState(string? repositoryAlias, DevbookSubject subject, string state, string by);

    /// <summary>Approves a proposal at a fingerprint, per
    /// <see cref="DevbookSubjectRules.Approve"/>.</summary>
    DevbookSubjectOutcome Approve(string? repositoryAlias, DevbookSubject subject, string fingerprint, string by);

    /// <summary>Accepts a proposal at a fingerprint, per
    /// <see cref="DevbookSubjectRules.Accept"/>.</summary>
    DevbookSubjectOutcome Accept(string? repositoryAlias, DevbookSubject subject, string fingerprint, string by);

    /// <summary>
    /// Writes a document as replication hands it over, stamps and all, when it
    /// supersedes the copy held (<see cref="DevbookSubjectRules.Supersedes"/>), and
    /// answers whether it wrote. The check is made under the same lock as the write, so
    /// a state set here in between is never overwritten by the older copy.
    /// </summary>
    bool Apply(DevbookSubjectState replicated);

    /// <summary>
    /// Writes each of <paramref name="imported"/> whose id the store holds no state
    /// for, exactly as given — who, when and the stamps included — and answers how
    /// many it wrote: the one-time import of a default branch's <c>meta</c> states. Applies
    /// no <see cref="DevbookSubjectRules"/> and reads no clock. <see cref="Changed"/> is
    /// raised once when anything was written.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/domain.invariants.md#invariant-an-import-never-overwrites-a-state-the-store-holds</remarks>
    int ImportIfAbsent(IReadOnlyList<DevbookSubjectState> imported);

    /// <summary>Every state this machine holds that changed strictly after
    /// <paramref name="watermark"/>, ordered by <c>UpdatedAt</c> — what a push
    /// selects. Across every repository, because the watermark is the
    /// device's.</summary>
    IReadOnlyList<DevbookSubjectState> ListChangedSince(DateTimeOffset watermark);
}
