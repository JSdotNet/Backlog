using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Backlog.Modules.Devbook.Abstractions.Rules;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// The rules of <c>devbook.decision@1</c>'s four state operations, as one pure
/// copy every store applies — the file store, the session fallback, and anything
/// that answers the contract later.
/// <para>
/// Pure so that a store is only a place to keep the answer: each operation takes
/// the subject's current state (null when the store keeps none), who is acting and
/// when, and hands back the state to write or the refusal. A refusal carries no
/// state, so a store that writes only what comes back writes nothing on a refusal.
/// <paramref name="by"/> and the time are the host's — its author and its clock —
/// never a caller's, which is the contract's rule and the reason neither is an
/// argument of the MCP tools.
/// </para>
/// </summary>
public static partial class DevbookSubjectRules
{
    private const string Draft = "draft";
    private const string Approved = "approved";
    private const string Accepted = "accepted";

    /// <summary>Where a proposal's change folder sits, repository-relative.</summary>
    private const string ChangesFolder = "openspec/changes";

    /// <summary>
    /// Sets a subject's state to one in its kind's row.
    /// <para>
    /// A proposal's only way to <c>approved</c> and <c>accepted</c> is
    /// <see cref="Approve"/> and <see cref="Accept"/>, so neither can be set
    /// here; that leaves <c>draft</c>, which withdraws both decisions — the person
    /// has taken the change back. A decision or debt record has no approval to
    /// keep, so its state simply moves.
    /// </para>
    /// </summary>
    public static DevbookSubjectOutcome SetState(
        DevbookSubjectState? current,
        string? repositoryAlias,
        DevbookSubject subject,
        string state,
        string by,
        DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(by);

        var inKindsRow = DevbookSubjectStateRules.StateInKindsRow.Enforce((subject, state));
        if (inKindsRow is Error refused)
        {
            return DevbookSubjectOutcome.Refuse(DevbookSubjectRefusal.BadState, refused.Message);
        }

        if (inKindsRow is Failure { Error: var firstRefused })
        {
            return DevbookSubjectOutcome.Refuse(DevbookSubjectRefusal.BadState, firstRefused.Message);
        }

        var next = new StrongBox<DevbookSubjectState>(
            Start(current, repositoryAlias, subject, at) with { State = state ?? string.Empty, By = by, At = at, UpdatedAt = at });

        DevbookSubjectStateRules.LeavingAStepWithdrawsDecisions.Apply(next, subject, static (set, of) =>
        {
            if (of.Kind == DevbookSubjectKind.Proposal) set.Value = set.Value! with { Approval = null, Acceptance = null };
        });

        return DevbookSubjectOutcome.Done(next.Value!);
    }

    /// <summary>Approves a proposal at a fingerprint of the change. Approving
    /// again replaces the approval and withdraws any acceptance, which stood on
    /// the approval it replaces.</summary>
    public static DevbookSubjectOutcome Approve(
        DevbookSubjectState? current,
        string? repositoryAlias,
        DevbookSubject subject,
        string fingerprint,
        string by,
        DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(by);

        if (Refusal(subject, fingerprint, "approve") is { } refused) return refused;

        var decision = new DevbookSubjectDecision(by, at, fingerprint);

        var next = new StrongBox<DevbookSubjectState>(Start(current, repositoryAlias, subject, at) with
        {
            State = Approved,
            By = by,
            At = at,
            Approval = decision,
            UpdatedAt = at
        });

        // The acceptance stood on the approval this one replaces.
        DevbookSubjectStateRules.LeavingAStepWithdrawsDecisions.Apply(next, 0, static (approved, _) =>
            approved.Value = approved.Value! with { Acceptance = null });

        return DevbookSubjectOutcome.Done(next.Value!);
    }

    /// <summary>Accepts a proposal, standing on an approval at the same
    /// fingerprint: with none it refuses <c>not-approved</c>, with one at another
    /// fingerprint <c>fingerprint-mismatch</c> — the change moved since it was
    /// approved, and the person has to approve what it now says first.</summary>
    public static DevbookSubjectOutcome Accept(
        DevbookSubjectState? current,
        string? repositoryAlias,
        DevbookSubject subject,
        string fingerprint,
        string by,
        DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(by);

        if (Refusal(subject, fingerprint, "accept") is { } refused) return refused;

        var accepted = DevbookSubjectStateRules.AcceptanceStandsOnApproval.Enforce((subject, current?.Approval, fingerprint));
        if (accepted is Error notAccepted)
        {
            return DevbookSubjectOutcome.Refuse(
                current?.Approval is null ? DevbookSubjectRefusal.NotApproved : DevbookSubjectRefusal.FingerprintMismatch,
                notAccepted.Message);
        }

        if (accepted is Failure { Error: var firstNotAccepted })
        {
            return DevbookSubjectOutcome.Refuse(
                current?.Approval is null ? DevbookSubjectRefusal.NotApproved : DevbookSubjectRefusal.FingerprintMismatch,
                firstNotAccepted.Message);
        }

        return DevbookSubjectOutcome.Done(Start(current, repositoryAlias, subject, at) with
        {
            State = Accepted,
            By = by,
            At = at,
            Acceptance = new DevbookSubjectDecision(by, at, fingerprint),
            UpdatedAt = at
        });
    }

    /// <summary>
    /// Whether a copy that arrived from another device replaces the one this
    /// device holds: when it holds none, or the arriving one is stamped strictly
    /// later. A tie is the same version, or a race nobody can order, and keeps
    /// what is held — the rule the replica applies to a push.
    /// <para>
    /// Here, beside the operations, so every store applies it inside its own
    /// write: the check and the write have to be one step, or a state set on this
    /// device between them is overwritten by the older copy.
    /// </para>
    /// </summary>
    public static bool Supersedes(DevbookSubjectState arriving, DevbookSubjectState? held)
    {
        ArgumentNullException.ThrowIfNull(arriving);

        return DevbookSubjectStateRules.LaterVersionWins.Check((arriving, held));
    }

    /// <summary>
    /// The <c>open-question</c> refusal approve and accept give a proposal while a
    /// question on its change is open, or null when nothing blocks.
    /// <para>
    /// Open means a live remark of kind <see cref="DevbookAnnotationKind.Question"/>,
    /// typed into and not resolved, in this repository, on the default branch —
    /// the contract carries no branch — at any address under the change's folder,
    /// <c>openspec/changes/&lt;name&gt;/</c>: its proposal or one of its deltas. A
    /// comment, a suggestion or a flag never blocks. A record is never refused
    /// here: approve and accept refuse it <c>bad-state</c> on their own.
    /// </para>
    /// <para>
    /// Separate from <see cref="Approve"/> and <see cref="Accept"/> because the
    /// remarks are another store's: the caller hands them over, and the rule
    /// stays pure.
    /// </para>
    /// </summary>
    public static DevbookSubjectOutcome? OpenQuestion(
        string? repositoryAlias,
        DevbookSubject subject,
        IEnumerable<DevbookAnnotation> remarks)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(remarks);

        if (subject.Kind != DevbookSubjectKind.Proposal) return null;

        var alias = DevbookSubject.AliasKey(repositoryAlias);
        var folder = $"{ChangesFolder}/{subject.Key}/";

        var open = remarks
            .Where(remark => remark is { IsLive: true, IsDraft: false, Resolved: false, Kind: DevbookAnnotationKind.Question })
            .Where(remark => DevbookAnnotation.BranchKey(remark.Branch) is null)
            .Where(remark => string.Equals(DevbookSubject.AliasKey(remark.RepositoryAlias), alias, StringComparison.Ordinal))
            .Select(remark => DevbookChapterKey.Normalize(remark.ChapterPath))
            .Where(path => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

        return open.Count == 0
            ? null
            : DevbookSubjectOutcome.Refuse(
                DevbookSubjectRefusal.OpenQuestion,
                $"'{subject.Key}' has an open question at {string.Join(", ", open)}. Answer and resolve it first.");
    }

    /// <summary>Whether a value is a <c>devbook.chapter.fingerprint@1</c>:
    /// <c>sha256:</c> and eight lowercase hex characters.</summary>
    public static bool IsFingerprint(string? value) => value is not null && FingerprintPattern().IsMatch(value);

    /// <summary>What approve and accept refuse before they look at any state.</summary>
    private static DevbookSubjectOutcome? Refusal(DevbookSubject subject, string fingerprint, string operation)
    {
        return DevbookSubjectStateRules.DecisionsTakeAProposalAlone.Enforce((subject, fingerprint, operation)) switch
        {
            Error refused => DevbookSubjectOutcome.Refuse(DevbookSubjectRefusal.BadState, refused.Message),
            Failure { Error: var refused } => DevbookSubjectOutcome.Refuse(DevbookSubjectRefusal.BadState, refused.Message),
            Ok => null,
        };
    }

    /// <summary>The state an operation starts from: what the store keeps, or a
    /// fresh document under the subject's derived id.</summary>
    private static DevbookSubjectState Start(DevbookSubjectState? current, string? repositoryAlias, DevbookSubject subject, DateTimeOffset at)
    {
        var alias = DevbookSubject.AliasKey(repositoryAlias);

        return current ?? new DevbookSubjectState(
            DevbookSubject.IdFor(alias, subject),
            alias,
            subject,
            string.Empty,
            string.Empty,
            at,
            Approval: null,
            Acceptance: null,
            UpdatedAt: at);
    }

    // \z rather than $: a value with a trailing newline is not a fingerprint.
    [GeneratedRegex(@"^sha256:[0-9a-f]{8}\z", RegexOptions.CultureInvariant)]
    private static partial Regex FingerprintPattern();
}
