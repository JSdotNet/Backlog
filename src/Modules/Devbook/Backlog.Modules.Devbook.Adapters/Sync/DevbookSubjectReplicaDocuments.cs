using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Abstractions.Rules;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Devbook.Adapters.Sync;

/// <summary>
/// Where the devbook subject exchange's wire shape and the subject state store's record meet,
/// in both directions (local ADR 0074 §2).
/// <para>
/// A change this device could not file reads as null rather than throwing: one whose fields
/// the wire's own rule refuses, one whose key names no subject, or one filed under any id but
/// <see cref="DevbookSubject.IdFor"/> of its alias and subject. That last is what keeps two
/// devices on one document per subject — a state under a stray id would be a second state
/// nothing reads.
/// </para>
/// </summary>
public static class DevbookSubjectReplicaDocuments
{
    /// <summary>The wire shape of one stored state.</summary>
    public static DevbookSubjectChange ToChange(DevbookSubjectState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        return new DevbookSubjectChange(
            state.Id,
            state.UpdatedAt,
            new DevbookSubjectPayload(
                state.RepositoryAlias,
                DevbookSubjects.KindName(state.Subject.Kind),
                state.Subject.Key,
                state.Subject.PullRequest,
                state.State,
                state.By,
                state.At,
                Payload(state.Approval),
                Payload(state.Acceptance)));
    }

    /// <summary>The stored record for one arriving change, or null when this
    /// device could not file it — see the class remarks.</summary>
    public static DevbookSubjectState? ToState(DevbookSubjectChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (DevbookSubjectRecordLimits.WhyRefused(change) is not null) return null;

        var payload = change.Subject;

        if (!DevbookSubjects.TryParseKind(payload.Kind, out var kind)) return null;

        DevbookSubject subject;
        try
        {
            subject = new DevbookSubject(kind, payload.Key, payload.PullRequest);
        }
        catch (ArgumentException)
        {
            // A key the wire rule lets through and the contract cannot name —
            // a path that normalizes to nothing.
            return null;
        }

        if (!DevbookSubjectStateRules.OneIdOnEveryDevice.Check((change.Id, payload.RepositoryAlias, subject))) return null;

        return new DevbookSubjectState(
            change.Id,
            payload.RepositoryAlias,
            subject,
            payload.State,
            payload.By,
            payload.At,
            Decision(payload.Approval),
            Decision(payload.Acceptance),
            change.UpdatedAt);
    }

    private static DevbookSubjectDecisionPayload? Payload(DevbookSubjectDecision? decision) =>
        decision is null ? null : new DevbookSubjectDecisionPayload(decision.By, decision.At, decision.Fingerprint);

    private static DevbookSubjectDecision? Decision(DevbookSubjectDecisionPayload? payload) =>
        payload is null ? null : new DevbookSubjectDecision(payload.By, payload.At, payload.Fingerprint);
}
