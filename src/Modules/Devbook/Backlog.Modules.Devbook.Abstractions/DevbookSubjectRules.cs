using System.Text.RegularExpressions;
using Backlog.Modules.Devbook.Abstractions.Rules;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// The rules of <c>devbook.decision@1</c>'s four state operations, as one pure
/// copy every store applies. Each takes the subject's current state (null when none),
/// who is acting and when — the host's author and clock, never a caller's — and hands
/// back the state to write or the refusal, which carries no state.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/domain.invariants.md#invariant-a-refused-operation-writes-nothing (local ADR 0089 §9)</remarks>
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
        if (inKindsRow is Failure { Error: var firstRefused })
        {
            return DevbookSubjectOutcome.Refuse(DevbookSubjectRefusal.BadState, firstRefused.Message);
        }

        var next = DevbookSubjectStateRules.LeavingAStepWithdrawsDecisions.Apply(
            Start(current, repositoryAlias, subject, at) with { State = state ?? string.Empty, By = by, At = at, UpdatedAt = at },
            subject,
            static (set, of) => of.Kind == DevbookSubjectKind.Proposal ? set with { Approval = null, Acceptance = null } : set);

        return DevbookSubjectOutcome.Done(next);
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

        var approved = Start(current, repositoryAlias, subject, at) with
        {
            State = Approved,
            By = by,
            At = at,
            Approval = decision,
            UpdatedAt = at
        };

        // The acceptance stood on the approval this one replaces.
        var next = DevbookSubjectStateRules.LeavingAStepWithdrawsDecisions.Apply(approved, 0, static (held, _) =>
            held with { Acceptance = null });

        return DevbookSubjectOutcome.Done(next);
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
    /// later; a tie keeps what is held. Beside the operations so a store applies it
    /// inside its own write, as one step with it.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/domain.invariants.md#invariant-the-later-version-of-a-subjects-state-wins-whole</remarks>
    public static bool Supersedes(DevbookSubjectState arriving, DevbookSubjectState? held)
    {
        ArgumentNullException.ThrowIfNull(arriving);

        return DevbookSubjectStateRules.LaterVersionWins.Check((arriving, held));
    }

    /// <summary>
    /// The <c>open-question</c> refusal approve and accept give a proposal while a live,
    /// unresolved remark of kind <see cref="DevbookAnnotationKind.Question"/> is open on
    /// the default branch under <c>openspec/changes/&lt;name&gt;/</c>, or null when nothing
    /// blocks. Separate from <see cref="Approve"/> and <see cref="Accept"/> because the
    /// remarks are another store's: the caller hands them over.
    /// </summary>
    /// <remarks>Rule: local ADR 0089 §13</remarks>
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
