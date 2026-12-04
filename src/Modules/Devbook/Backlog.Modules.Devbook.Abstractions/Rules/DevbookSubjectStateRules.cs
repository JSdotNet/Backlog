using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Devbook.Abstractions.Rules;

/// <summary>
/// The rules a Subject State (<see cref="DevbookSubjectState"/>) is held to as it is set, stored
/// and replicated, one per invariant of
/// <c>.devbook/domain/devbook/domain.invariants.md#subject-state</c> (local ADR 0079). The record
/// has no behaviour of its own: <see cref="DevbookSubjectRules"/> decides every operation and the
/// stores and the replica documents keep the rest, applying these rules, so each id is the
/// chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves it. The one rule only the sync
/// session can keep — a state the service would refuse — is declared on that session.
/// </summary>
public static class DevbookSubjectStateRules
{
    private const string Approved = "approved";
    private const string Accepted = "accepted";

    /// <summary>A refused operation writes nothing: the store writes and announces only an
    /// outcome that was not refused.</summary>
    public static readonly Guard<DevbookSubjectOutcome> RefusalWritesNothing = Rule.Guard<DevbookSubjectOutcome>(
        "devbook.subject-state.refusal-writes-nothing",
        outcome => !outcome.IsRefused,
        outcome => outcome.Message ?? "The operation was refused, so nothing is written.");

    /// <summary>A subject is set only to a state in its kind's row, and a proposal never to
    /// <c>approved</c> or <c>accepted</c>: it reaches those by being approved and accepted.</summary>
    public static readonly Guard<(DevbookSubject Subject, string? State)> StateInKindsRow =
        Rule.Guard<(DevbookSubject Subject, string? State)>(
            "devbook.subject-state.state-in-kinds-row",
            set => !IsDecisionState(set.Subject, set.State) && set.Subject.States.Contains(set.State ?? string.Empty, StringComparer.Ordinal),
            set => IsDecisionState(set.Subject, set.State)
                ? $"A proposal reaches '{set.State}' through devbook_{(set.State == Approved ? "approve" : "accept")}, not set_state."
                : $"'{set.State}' is no state of a {Name(set.Subject.Kind)}; it is one of {string.Join(", ", set.Subject.States)}.");

    /// <summary>Only a proposal is approved or accepted, and only at a value that is a fingerprint.</summary>
    public static readonly Guard<(DevbookSubject Subject, string? Fingerprint, string Operation)> DecisionsTakeAProposalAlone =
        Rule.Guard<(DevbookSubject Subject, string? Fingerprint, string Operation)>(
            "devbook.subject-state.decisions-take-a-proposal-alone",
            decision => decision.Subject.Kind == DevbookSubjectKind.Proposal && DevbookSubjectRules.IsFingerprint(decision.Fingerprint),
            decision => decision.Subject.Kind != DevbookSubjectKind.Proposal
                ? $"Only a proposal can be {decision.Operation}d; this is a {Name(decision.Subject.Kind)}."
                : $"'{decision.Fingerprint}' is no fingerprint: one is 'sha256:' and eight lowercase hex characters.");

    /// <summary>A proposal is accepted only at the fingerprint it was approved at.</summary>
    public static readonly Guard<(DevbookSubject Subject, DevbookSubjectDecision? Approval, string Fingerprint)> AcceptanceStandsOnApproval =
        Rule.Guard<(DevbookSubject Subject, DevbookSubjectDecision? Approval, string Fingerprint)>(
            "devbook.subject-state.acceptance-stands-on-approval",
            acceptance => acceptance.Approval is { } approval && string.Equals(approval.Fingerprint, acceptance.Fingerprint, StringComparison.Ordinal),
            acceptance => acceptance.Approval is { } approval
                ? $"'{acceptance.Subject.Key}' was approved at {approval.Fingerprint}, not {acceptance.Fingerprint}."
                : $"'{acceptance.Subject.Key}' has no approval to accept.");

    /// <summary>Setting a proposal back to <c>draft</c> withdraws its approval and acceptance, and
    /// approving it again withdraws its acceptance.</summary>
    public static readonly Effect LeavingAStepWithdrawsDecisions = Rule.Effect("devbook.subject-state.leaving-a-step-withdraws-decisions");

    /// <summary>Setting, approving or accepting stamps the state later than the copy it changed,
    /// even one that arrived from a device whose clock runs ahead.</summary>
    public static readonly Effect ChangeStampsLater = Rule.Effect("devbook.subject-state.change-stamps-later");

    /// <summary>An arriving copy replaces the one held only when nothing is held or it is stamped
    /// strictly later; a tie keeps what is held.</summary>
    public static readonly Guard<(DevbookSubjectState Arriving, DevbookSubjectState? Held)> LaterVersionWins =
        Rule.Guard<(DevbookSubjectState Arriving, DevbookSubjectState? Held)>(
            "devbook.subject-state.later-version-wins",
            copies => copies.Held is null || copies.Arriving.UpdatedAt > copies.Held.UpdatedAt,
            copies => $"The state of '{copies.Arriving.Subject.Key}' stamped {copies.Arriving.UpdatedAt:O} is no later than the one held.");

    /// <summary>A subject has one id on every device: a state filed under any other id than its
    /// subject's is not taken.</summary>
    public static readonly Guard<(Guid Id, string? RepositoryAlias, DevbookSubject Subject)> OneIdOnEveryDevice =
        Rule.Guard<(Guid Id, string? RepositoryAlias, DevbookSubject Subject)>(
            "devbook.subject-state.one-id-on-every-device",
            filed => filed.Id == DevbookSubject.IdFor(filed.RepositoryAlias, filed.Subject),
            filed => $"State {filed.Id} is not filed under the id of '{filed.Subject.CanonicalKey}'.");

    /// <summary>A subject's state is never written into a repository: its file is named for the
    /// alias and kept under the store's own folder, whatever the alias says.</summary>
    public static readonly Effect NeverWrittenIntoARepository = Rule.Effect("devbook.subject-state.never-written-into-a-repository");

    /// <summary>An import never overwrites a state the store holds.</summary>
    public static readonly Guard<DevbookSubjectState?> ImportNeverOverwrites = Rule.Guard<DevbookSubjectState?>(
        "devbook.subject-state.import-never-overwrites",
        held => held is null,
        held => $"The store already holds the state of '{held?.Subject.Key}'; an import leaves it as it is.");

    /// <summary>An imported state keeps its authored stamps rather than the store's clock.</summary>
    public static readonly Effect ImportKeepsAuthoredTime = Rule.Effect("devbook.subject-state.import-keeps-authored-time");

    private static bool IsDecisionState(DevbookSubject subject, string? state) =>
        subject.Kind == DevbookSubjectKind.Proposal && state is Approved or Accepted;

    private static string Name(DevbookSubjectKind kind) => kind switch
    {
        DevbookSubjectKind.Proposal => "proposal",
        DevbookSubjectKind.Decision => "decision record",
        DevbookSubjectKind.Debt => "debt record",
    };
}
