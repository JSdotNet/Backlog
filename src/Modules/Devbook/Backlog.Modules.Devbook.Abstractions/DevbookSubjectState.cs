using Backlog.SharedKernel.Domain;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// One person's decision on a change proposal — who approved or accepted it,
/// when, and at which <c>devbook.chapter.fingerprint@1</c> of the change. A change
/// edited since has another fingerprint, which the decision does not cover.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/domain.invariants.md#invariant-an-acceptance-stands-on-an-approval-at-the-same-fingerprint</remarks>
public sealed record DevbookSubjectDecision(string By, DateTimeOffset At, string Fingerprint);

/// <summary>
/// The workflow state Backlog keeps for one subject in one repository — the
/// store's record, and the document that replicates. <see cref="Id"/> is
/// <see cref="DevbookSubject.IdFor"/>; <see cref="By"/> and <see cref="At"/> say who set
/// <see cref="State"/> and when; <see cref="Approval"/> and <see cref="Acceptance"/> are
/// a proposal's alone; <see cref="UpdatedAt"/> is what replication compares.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#subject-state</remarks>
public sealed record DevbookSubjectState(
    Guid Id,
    string RepositoryAlias,
    DevbookSubject Subject,
    string State,
    string By,
    DateTimeOffset At,
    DevbookSubjectDecision? Approval,
    DevbookSubjectDecision? Acceptance,
    DateTimeOffset UpdatedAt) : IAggregateRoot;

/// <summary>
/// Why a state operation was refused, per <c>devbook.decision@1</c>. A refusal
/// writes nothing, and its caller reports it rather than retrying around it.
/// </summary>
public enum DevbookSubjectRefusal
{
    /// <summary>An open question on the change blocks its approval. Wire code
    /// <c>open-question</c>, from <see cref="DevbookSubjectRules.OpenQuestion"/>:
    /// a live, unresolved <c>question</c> remark under the change's
    /// folder.</summary>
    OpenQuestion,

    /// <summary>Accept with no approval to stand on. Wire code
    /// <c>not-approved</c>.</summary>
    NotApproved,

    /// <summary>Accept at a fingerprint other than the approval's. Wire code
    /// <c>fingerprint-mismatch</c>.</summary>
    FingerprintMismatch,

    /// <summary>A state outside the subject's row, approved or accepted through
    /// <c>set_state</c>, approve or accept on anything but a proposal, or a
    /// fingerprint that is not one. Wire code <c>bad-state</c>.</summary>
    BadState
}

/// <summary>
/// What a state operation came to: the state it leaves, or the refusal and why —
/// a result, not an exception (guideline ADR 0004). <see cref="Refused"/> is one of the
/// contract's codes; <see cref="RepositoryArchived"/> is the host's own (local ADR 0029 §4)
/// and kept out of <see cref="DevbookSubjectRefusal"/>, which maps to the contract's codes.
/// Both make <see cref="IsRefused"/> true.
/// </summary>
public sealed record DevbookSubjectOutcome(DevbookSubjectState? State, DevbookSubjectRefusal? Refused, string? Message)
{
    /// <summary>Refused because the repository is archived, not by the
    /// contract's rules; <see cref="Refused"/> is null then.</summary>
    public bool RepositoryArchived { get; private init; }

    public bool IsRefused => Refused is not null || RepositoryArchived;

    public static DevbookSubjectOutcome Done(DevbookSubjectState state) => new(state, null, null);

    public static DevbookSubjectOutcome Refuse(DevbookSubjectRefusal refusal, string message) => new(null, refusal, message);

    /// <summary>The repository is archived, and nothing was written.</summary>
    public static DevbookSubjectOutcome Archived(string message) => new(null, null, message) { RepositoryArchived = true };
}
