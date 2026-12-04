using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.Modules.Devbook.Adapters.Sync;
using JSdotNet.Domain.Testing;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.Rules;

/// <summary>
/// One proving test per Subject State rule in <c>DevbookSubjectStateRules</c> (local ADR 0079
/// §4). Each <c>[ProofFact]</c> runs twice: as written, and with its rule knocked out, where it
/// has to fail on an assertion for the rule to read PROVEN. The id is the invariant's
/// <c>rule:</c> in <c>.devbook/domain/devbook/domain.invariants.md</c>.
/// </summary>
public sealed class SubjectStateRuleProofs : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";
    private const string Host = "DEV-TOWER";
    private const string Fingerprint = "sha256:2b11c532";
    private const string MovedFingerprint = "sha256:9f00aa17";

    private static readonly DevbookSubject Debt = DevbookSubject.Debt(".devbook/arc42/tdr/0001-almanac.md");
    private static readonly DevbookSubject Change = DevbookSubject.Proposal("pay-by-card");

    private readonly TemporaryDirectory _temp = new("devbook-subject-rule-proofs");

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private string Root => _temp.Path;

    private DateTimeOffset Now => _time.GetUtcNow();

    private DevbookSubjectStateStore Store() => new(Root, _time);

    private static DevbookSubjectState DebtState(string state, DateTimeOffset stamped) => new(
        DevbookSubject.IdFor(Repository, Debt),
        DevbookSubject.AliasKey(Repository),
        Debt,
        state,
        "OTHER-PC",
        stamped,
        Approval: null,
        Acceptance: null,
        UpdatedAt: stamped);

    [ProofFact("devbook.subject-state.refusal-writes-nothing")]
    public void A_refused_operation_neither_writes_nor_announces()
    {
        var store = Store();
        store.SetState(Repository, Debt, "planned", Host);
        var raised = 0;
        store.Changed += () => raised++;

        var outcome = store.SetState(Repository, Debt, "decided", Host);

        Assert.True(outcome.IsRefused);
        Assert.Equal(0, raised);
    }

    [ProofFact("devbook.subject-state.state-in-kinds-row")]
    public void A_state_outside_the_kinds_row_is_refused()
    {
        var outcome = DevbookSubjectRules.SetState(null, Repository, Debt, "decided", Host, Now);

        Assert.Equal(DevbookSubjectRefusal.BadState, outcome.Refused);
        Assert.Null(outcome.State);
    }

    [ProofFact("devbook.subject-state.decisions-take-a-proposal-alone")]
    public void A_debt_record_is_never_approved()
    {
        var outcome = DevbookSubjectRules.Approve(null, Repository, Debt, Fingerprint, Host, Now);

        Assert.Equal(DevbookSubjectRefusal.BadState, outcome.Refused);
        Assert.Null(outcome.State);
    }

    [ProofFact("devbook.subject-state.acceptance-stands-on-approval")]
    public void Accepting_at_another_fingerprint_than_the_approval_is_refused()
    {
        var approved = DevbookSubjectRules.Approve(null, Repository, Change, Fingerprint, Host, Now).State;

        var outcome = DevbookSubjectRules.Accept(approved, Repository, Change, MovedFingerprint, Host, Now);

        Assert.Equal(DevbookSubjectRefusal.FingerprintMismatch, outcome.Refused);
        Assert.Null(outcome.State);
    }

    [ProofFact("devbook.subject-state.leaving-a-step-withdraws-decisions")]
    public void Setting_a_proposal_back_to_draft_withdraws_its_decisions()
    {
        var approved = DevbookSubjectRules.Approve(null, Repository, Change, Fingerprint, Host, Now).State;
        var accepted = DevbookSubjectRules.Accept(approved, Repository, Change, Fingerprint, Host, Now).State;

        var draft = DevbookSubjectRules.SetState(accepted, Repository, Change, "draft", Host, Now).State;

        Assert.NotNull(draft);
        Assert.Null(draft.Approval);
        Assert.Null(draft.Acceptance);
    }

    [ProofFact("devbook.subject-state.change-stamps-later")]
    public void A_state_set_on_a_copy_from_a_faster_clock_lands_after_it()
    {
        var store = Store();
        var ahead = Now.AddSeconds(30);
        store.Apply(DebtState("identified", ahead));

        store.SetState(Repository, Debt, "planned", Host);

        Assert.True(store.Get(Repository, Debt)!.UpdatedAt > ahead);
    }

    [ProofFact("devbook.subject-state.later-version-wins")]
    public void An_older_copy_never_replaces_the_later_one_held()
    {
        var store = Store();
        store.Apply(DebtState("planned", Now));

        var taken = store.Apply(DebtState("identified", Now.AddMinutes(-5)));

        Assert.False(taken);
        Assert.Equal("planned", store.Get(Repository, Debt)!.State);
    }

    [ProofFact("devbook.subject-state.one-id-on-every-device")]
    public void A_state_filed_under_another_id_is_not_taken()
    {
        var change = DevbookSubjectReplicaDocuments.ToChange(DebtState("planned", Now)) with { Id = Guid.NewGuid() };

        var state = DevbookSubjectReplicaDocuments.ToState(change);

        Assert.Null(state);
    }

    [ProofFact("devbook.subject-state.never-written-into-a-repository")]
    public void An_alias_that_climbs_out_still_files_the_state_under_the_storage_folder()
    {
        var store = Store();

        store.SetState("../outside", Debt, "planned", Host);

        // Asked of the root first: with the rule off the folder may not even exist.
        Assert.Empty(Directory.GetFiles(Root, "*.json"));
        Assert.Single(Directory.GetFiles(Path.Combine(Root, DevbookSubjectStateStore.FolderName), "*.json"));
    }

    [ProofFact("devbook.subject-state.import-never-overwrites")]
    public void An_import_leaves_a_held_state_as_it_is()
    {
        var store = Store();
        store.SetState(Repository, Debt, "planned", Host);

        var written = store.ImportIfAbsent([DebtState("resolved", Now.AddDays(-1))]);

        Assert.Equal(0, written);
        Assert.Equal("planned", store.Get(Repository, Debt)!.State);
    }

    [ProofFact("devbook.subject-state.import-keeps-authored-time")]
    public void An_imported_state_keeps_the_time_it_was_authored()
    {
        var store = Store();
        var authored = Now.AddDays(-2);

        store.ImportIfAbsent([DebtState("planned", authored)]);

        Assert.Equal(authored, store.Get(Repository, Debt)!.UpdatedAt);
    }

    public void Dispose() => _temp.Dispose();
}
