# Invariants

```meta
type: invariants
```

What each aggregate on [`domain.md`](domain.md) enforces, one chapter per aggregate: each rule, where it is enforced, and the unit test that proves it.

## Remark

```meta
type: invariants
related: [.devbook/domain/devbook/domain.md#remark]
```

> The rules a Remark is held to as it is changed, stored and replicated. The record `DevbookAnnotation` has no behaviour of its own: each rule is a named guard or effect (local ADR 0079), declared in `DevbookAnnotationRules` or on the one type that keeps it, and the annotation store, the replication and the replica documents apply them, so `Enforced at:` names the rule and where it is applied.

### Invariant: Each change stamps the remark later than the copy it changed

```meta
type: invariant
rule: devbook.remark.change-stamps-later
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.An_edit_of_a_remark_from_a_faster_clock_lands_after_it, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.Editing_and_resolving_stamp_the_remark_for_the_next_push, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.An_edit_of_a_remark_that_arrived_from_a_faster_clock_still_lands_after_it, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_deletion_of_a_remark_that_arrived_from_a_faster_clock_still_lands_after_it]
```

Editing, resolving or deleting a remark stamps it later than the copy it changed, even when that copy arrived from a device whose clock runs ahead.
Replication picks the newer by stamp.

Enforced at: `DevbookAnnotationRules.ChangeStampsLater` (`devbook.remark.change-stamps-later`), in `DevbookAnnotationStore.Stamp()`, which `Edit()`, `SetResolved()` and `Delete()` stamp through

### Invariant: The newer version of a remark wins whole

```meta
type: invariant
rule: devbook.remark.newer-version-wins
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.An_older_copy_never_replaces_the_newer_one_held, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationReplicaMergeTests.A_newer_version_from_elsewhere_replaces_the_local_one, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationReplicaMergeTests.An_older_version_never_replaces_a_newer_local_one_even_one_already_pushed, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationReplicaMergeTests.The_replica_stamp_decides_first_then_the_device_stamp_then_the_device_id]
```

When two versions of one remark meet, the newer one replaces the other as a whole document, and an older version never replaces a newer one.
The replica's stamp decides first, then the device's stamp, then the device id.

Enforced at: `DevbookAnnotationRules.NewerVersionWins` (`devbook.remark.newer-version-wins`), in `DevbookAnnotationReplication.ShouldApply()`, which every arriving copy is offered through; `AnnotationReplicaMerge.Wins()` reduces a pulled page to one version per remark by the replica's stamp, then the device's stamp, then the device id

### Invariant: Deleting a written remark leaves a tombstone

```meta
type: invariant
rule: devbook.remark.deletion-leaves-tombstone
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.Deleting_a_written_remark_leaves_a_tombstone, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.Deleting_a_written_remark_leaves_a_tombstone_for_the_push, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationReplicaMergeTests.A_tombstone_from_elsewhere_deletes_the_local_remark]
```

Deleting a remark that has a body leaves a tombstone in its place rather than removing it, so the deletion replicates too.

Enforced at: `DevbookAnnotationRules.DeletionLeavesTombstone` (`devbook.remark.deletion-leaves-tombstone`), in `DevbookAnnotationStore.Delete()`, which sets `DeletedAt` on a written remark; the store's `Apply()` keeps a tombstone that wins

### Invariant: A draft stays on this device

```meta
type: invariant
rule: devbook.remark.draft-stays-on-device
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.A_draft_is_never_offered_to_a_push, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_fresh_remark_is_a_draft_on_the_block_it_was_asked_for, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_push_selects_what_changed_after_the_watermark_and_never_a_draft, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.Deleting_a_draft_removes_it_outright]
```

A live remark with an empty body is a draft: it stays on this device and is never replicated, and deleting it leaves no tombstone.
A draft never pushed leaves nothing to replicate.

Enforced at: `DevbookAnnotationRules.DraftStaysOnDevice` (`devbook.remark.draft-stays-on-device`), in `DevbookAnnotationStore.ListChangedSince()`, which leaves drafts out of a push; `DevbookAnnotation.IsDraft` says what a draft is, and `Delete()` removes one

### Invariant: A remark the sync service would refuse stays on this device

```meta
type: invariant
rule: devbook.remark.refused-remark-stays-on-device
tests: [unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationSyncSessionTests.A_remark_filed_under_no_repository_stays_out_of_the_push, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationSyncSessionTests.A_remark_the_service_would_refuse_does_not_hold_back_the_rest, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationSyncSessionTests.A_remark_longer_than_the_service_stores_does_not_hold_back_the_rest, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationSyncSessionTests.A_remark_left_out_is_counted_and_named_in_a_warning_that_leaves_out_its_body, unit:dotnet:Backlog.Modules.Sync.UnitTests.AnnotationRecordLimitsTests.An_unknown_kind_is_refused, unit:dotnet:Backlog.Modules.Sync.UnitTests.AnnotationRecordLimitsTests.A_branch_past_the_bound_is_refused]
```

A remark the sync service would refuse is left out of the push, named in a warning without its body, and offered again only after an edit.
The service refuses a push whole, so one such remark would hold back every other on each cycle. It refuses a remark with:

- no repository;
- a blank chapter path;
- a negative block index;
- a kind other than comment, question, suggestion or flag;
- a field past its bound, the branch name included.

Enforced at: `AnnotationSyncSession.RefusedRemarkStaysOnDevice` (`devbook.remark.refused-remark-stays-on-device`), in `AnnotationSyncSession.PushAsync()`, through `AnnotationRecordLimits.WhyRefused()`, the rule the sync endpoint runs

### Invariant: A deletion replicates without the remark's body

```meta
type: invariant
rule: devbook.remark.deletion-carries-no-body
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.A_tombstone_goes_out_without_the_body_or_the_quote, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.AnnotationSyncSessionTests.A_deleted_remark_is_sent_as_a_tombstone_however_long_it_was]
```

A tombstone goes to the sync service with an empty body and no quote, however long the remark's body was.
A deletion says nothing about what the remark said or was about, and a body past the bound would otherwise keep the deletion off every other device.

Enforced at: `DevbookAnnotationRules.DeletionCarriesNoBody` (`devbook.remark.deletion-carries-no-body`), in `AnnotationReplicaDocuments.ToChange()`

### Invariant: A remark is never written into a repository

```meta
type: invariant
rule: devbook.remark.never-written-into-a-repository
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.An_alias_that_climbs_out_still_files_the_remark_under_the_storage_folder, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.Each_repository_gets_its_own_file_under_the_storage_folder]
```

A remark is never written into a repository's devbook folders, so a reader can remark on a branch snapshot nobody can write to.

Enforced at: `DevbookAnnotationRules.NeverWrittenIntoARepository` (`devbook.remark.never-written-into-a-repository`), in `DevbookAnnotationStore.PathFor()`, which names each file for its alias under the store's own storage folder (`FolderName`); `DevbookAnnotation` holds a repository alias and a chapter path rather than a path on disk

### Invariant: An import never overwrites a remark the store holds

```meta
type: invariant
rule: devbook.remark.import-never-overwrites
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.An_import_leaves_a_held_remark_as_it_is, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.An_import_never_overwrites_a_remark_the_store_holds, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.An_import_never_brings_back_a_remark_the_person_deleted, unit:dotnet:Backlog.Desktop.UI.UnitTests.SessionDevbookAnnotationStoreTests.An_import_writes_only_what_is_absent_and_raises_changed_once]
```

Importing a repository's open review notes writes only remarks the store holds no document for, so a held remark, a tombstone included, stays as it is.
The person may have changed it.

Enforced at: `DevbookAnnotationRules.ImportNeverOverwrites` (`devbook.remark.import-never-overwrites`), in `DevbookAnnotationStore.ImportIfAbsent()`, which checks and writes under one lock, and in `SessionDevbookAnnotationStore.ImportIfAbsent()`

### Invariant: An imported remark keeps its authored time

```meta
type: invariant
rule: devbook.remark.import-keeps-authored-time
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.RemarkRuleProofs.An_imported_remark_keeps_the_time_it_was_authored, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.An_imported_remark_stamped_in_the_past_is_not_pushed_as_a_new_change]
```

An imported remark is never stamped with the store's clock. It carries its review note's date or, when the note states none, the time of the commit that added the chapter. Every device imports under the same id, and a remark stamped in the past is not pushed as a new change.

Enforced at: `DevbookAnnotationRules.ImportKeepsAuthoredTime` (`devbook.remark.import-keeps-authored-time`), in `DevbookAnnotationStore.ImportIfAbsent()`, which writes the remark's own stamps where every other write takes the store's clock

## Subject State

```meta
type: invariants
related: [.devbook/domain/devbook/domain.md#subject-state]
```

> The rules a Subject State is held to as it is set, stored and replicated. The record `DevbookSubjectState` has no behaviour of its own: each rule is a named guard or effect (local ADR 0079), declared in `DevbookSubjectStateRules` or on the one type that keeps it; `DevbookSubjectRules` decides every operation through them, and the stores and the replica documents keep the rest, so `Enforced at:` names the rule and where it is applied.

### Invariant: A refused operation writes nothing

```meta
type: invariant
rule: devbook.subject-state.refusal-writes-nothing
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.A_refused_operation_neither_writes_nor_announces, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookSubjectStateStoreTests.A_refused_operation_leaves_the_file_as_it_was_and_says_nothing, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookSubjectStateStoreTests.A_refusal_on_a_subject_with_no_state_creates_no_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProposalDecisionTests.Accepting_with_no_approval_or_at_another_fingerprint_is_refused_and_writes_nothing]
```

An operation the rules refuse leaves the subject's state as it was, and the store neither writes nor announces anything.
A refusal carries no state, and a store writes only a state that comes back.

Enforced at: `DevbookSubjectStateRules.RefusalWritesNothing` (`devbook.subject-state.refusal-writes-nothing`), in `DevbookSubjectStateStore.Operate()`, which writes and announces only an outcome that was not refused; `DevbookSubjectOutcome.Refuse()` carries no state

### Invariant: A state is one of its kind's row

```meta
type: invariant
rule: devbook.subject-state.state-in-kinds-row
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.A_state_outside_the_kinds_row_is_refused, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.A_state_outside_the_subjects_row_is_refused, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.A_proposal_is_never_set_to_approved_or_accepted, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.A_decision_record_moves_through_its_own_row]
```

A subject is set only to a state in its kind's row, and a proposal reaches `approved` and `accepted` only by being approved and accepted (`bad-state`).

Enforced at: `DevbookSubjectStateRules.StateInKindsRow` (`devbook.subject-state.state-in-kinds-row`), in `DevbookSubjectRules.SetState()`

### Invariant: Approve and accept take a proposal alone

```meta
type: invariant
rule: devbook.subject-state.decisions-take-a-proposal-alone
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.A_debt_record_is_never_approved, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Approve_and_accept_take_a_proposal_alone, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.A_fingerprint_that_is_no_fingerprint_is_refused]
```

Only a proposal is approved or accepted, and only at a value that is a fingerprint, `sha256:` and eight lowercase hex characters (`bad-state`).

Enforced at: `DevbookSubjectStateRules.DecisionsTakeAProposalAlone` (`devbook.subject-state.decisions-take-a-proposal-alone`), in `DevbookSubjectRules.Approve()` and `Accept()`, through `IsFingerprint()`

### Invariant: An acceptance stands on an approval at the same fingerprint

```meta
type: invariant
rule: devbook.subject-state.acceptance-stands-on-approval
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.Accepting_at_another_fingerprint_than_the_approval_is_refused, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Accepting_stands_on_an_approval_at_the_same_fingerprint, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Accepting_without_an_approval_is_refused_not_approved, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Accepting_at_another_fingerprint_is_refused_as_a_mismatch]
```

A proposal is accepted only at the fingerprint it was approved at (`not-approved`, `fingerprint-mismatch`).
A change that moved since its approval has to be approved again, at what it now says, before it can be accepted.

Enforced at: `DevbookSubjectStateRules.AcceptanceStandsOnApproval` (`devbook.subject-state.acceptance-stands-on-approval`), in `DevbookSubjectRules.Accept()`

### Invariant: Leaving a decision step withdraws the decisions above it

```meta
type: invariant
rule: devbook.subject-state.leaving-a-step-withdraws-decisions
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.Setting_a_proposal_back_to_draft_withdraws_its_decisions, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Setting_a_proposal_back_to_draft_withdraws_approval_and_acceptance, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Approving_again_withdraws_an_acceptance_at_the_old_fingerprint]
```

Setting a proposal back to `draft` withdraws its approval and its acceptance, and approving it again withdraws its acceptance.
An acceptance stands on the approval it was given after, so it cannot outlive that approval.

Enforced at: `DevbookSubjectStateRules.LeavingAStepWithdrawsDecisions` (`devbook.subject-state.leaving-a-step-withdraws-decisions`), in `DevbookSubjectRules.SetState()` and `Approve()`

### Invariant: Each change stamps the state later than the copy it changed

```meta
type: invariant
rule: devbook.subject-state.change-stamps-later
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.A_state_set_on_a_copy_from_a_faster_clock_lands_after_it, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookSubjectStateStoreTests.A_state_set_on_a_copy_from_a_faster_clock_still_lands_after_it]
```

Setting a state, approving or accepting stamps the subject's state later than the copy it changed, even when that copy arrived from a device whose clock runs ahead.
Replication tells which version is newer by the stamp, so a change stamped earlier would lose to the version it replaced.

Enforced at: `DevbookSubjectStateRules.ChangeStampsLater` (`devbook.subject-state.change-stamps-later`), in `DevbookSubjectStateStore.Stamp()`, which `Operate()` stamps through

### Invariant: The later version of a subject's state wins whole

```meta
type: invariant
rule: devbook.subject-state.later-version-wins
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.An_older_copy_never_replaces_the_later_one_held, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookSubjectStateStoreTests.A_replicated_state_no_later_than_the_one_held_is_not_written, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DevbookSubjectReplicaMergeTests.A_later_state_from_elsewhere_replaces_the_local_one_whole, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DevbookSubjectReplicaMergeTests.An_older_state_never_replaces_a_later_local_one, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DevbookSubjectReplicaMergeTests.The_replica_stamp_decides_first_then_the_device_stamp_then_the_device_id]
```

When two versions of one subject's state meet, the one stamped later replaces the other as a whole document, and a tie keeps the one held.
No version is ever deleted, so no tombstone takes part. The sync service holds the same rule for a push ([Change Precedence](../sync/domain.invariants.md#change-precedence)).

Enforced at: `DevbookSubjectStateRules.LaterVersionWins` (`devbook.subject-state.later-version-wins`), in `DevbookSubjectRules.Supersedes()`, which every store's `Apply()` asks under its own lock; `DevbookSubjectReplicaMerge.Wins()` reduces a pulled page to one version per subject by the replica's stamp, then the device's stamp, then the device id

### Invariant: A subject has one id on every device

```meta
type: invariant
rule: devbook.subject-state.one-id-on-every-device
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.A_state_filed_under_another_id_is_not_taken, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectTests.The_id_is_the_same_on_every_device_for_the_same_subject, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectTests.Another_repository_or_pull_request_is_another_subject, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectTests.An_alias_names_one_repository_whatever_its_case, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DevbookSubjectReplicaMergeTests.A_record_filed_under_another_id_than_its_subjects_is_not_taken]
```

On every device a subject's state has the same id, derived from the case-insensitive repository alias and the subject's name. A pulled state filed under any other id is not taken.
Two devices that set a state on one subject before either has synced would otherwise keep two states with nothing to say which is current.

Enforced at: `DevbookSubjectStateRules.OneIdOnEveryDevice` (`devbook.subject-state.one-id-on-every-device`), in `DevbookSubjectReplicaDocuments.ToState()`, which refuses a record whose id is not its subject's; `DevbookSubject.IdFor()` derives the id, through `AliasKey()`

### Invariant: A state the sync service would refuse stays on this device

```meta
type: invariant
rule: devbook.subject-state.refused-state-stays-on-device
tests: [unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DevbookSubjectSyncSessionTests.A_state_filed_under_no_repository_stays_out_of_the_push, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.DevbookSubjectSyncSessionTests.A_state_the_service_would_refuse_is_left_out_and_named_without_holding_back_the_rest, unit:dotnet:Backlog.Modules.Sync.UnitTests.DevbookSubjectRecordLimitsTests.A_change_the_service_would_not_store_is_refused_with_a_reason]
```

A state the sync service would refuse stays out of the push, named in a warning, until its state is set again.
The service refuses a push whole, so sending it would hold back every state beside it on every cycle. It refuses a state with:

- no repository;
- a kind or state outside the contract;
- a decision on anything but a proposal;
- a field past its bound.

Enforced at: `DevbookSubjectSyncSession.RefusedStateStaysOnDevice` (`devbook.subject-state.refused-state-stays-on-device`), in `DevbookSubjectSyncSession.PushAsync()`, through `DevbookSubjectRecordLimits.WhyRefused()`, the rule the sync endpoint runs

### Invariant: A subject's state is never written into a repository

```meta
type: invariant
rule: devbook.subject-state.never-written-into-a-repository
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.An_alias_that_climbs_out_still_files_the_state_under_the_storage_folder, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookSubjectStateStoreTests.Each_repository_keeps_its_own_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookReadOnlyBranchTests.A_debt_records_state_is_set_on_a_branch_and_no_file_changes]
```

A subject's state is never written into a repository's devbook folders or into the devbook database.
That is what lets a reader set a debt record's state on a branch snapshot nobody can write to, and what keeps a state when the database is rebuilt.

Enforced at: `DevbookSubjectStateRules.NeverWrittenIntoARepository` (`devbook.subject-state.never-written-into-a-repository`), in `DevbookSubjectStateStore.PathFor()`, which names each file for its alias under the store's own storage folder (`FolderName`); `DevbookSubject` holds a repository path rather than a path on disk

### Invariant: An import never overwrites a state the store holds

```meta
type: invariant
rule: devbook.subject-state.import-never-overwrites
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.An_import_leaves_a_held_state_as_it_is, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookSubjectStateStoreTests.An_import_never_overwrites_a_state_the_store_holds, unit:dotnet:Backlog.Desktop.UI.UnitTests.SessionDevbookSubjectStateStoreTests.An_import_writes_only_what_is_absent_and_raises_changed_once]
```

Importing a repository's default-branch states writes only the states the store holds no document for, so a state already held stays as it is.
A state set in the app since says more than the Markdown the import read, and an import that ran again would otherwise undo it.

Enforced at: `DevbookSubjectStateRules.ImportNeverOverwrites` (`devbook.subject-state.import-never-overwrites`), in `DevbookSubjectStateStore.ImportIfAbsent()`, which checks and writes under one lock, and in `SessionDevbookSubjectStateStore.ImportIfAbsent()`

### Invariant: An imported state keeps its authored time

```meta
type: invariant
rule: devbook.subject-state.import-keeps-authored-time
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.SubjectStateRuleProofs.An_imported_state_keeps_the_time_it_was_authored, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookSubjectStateStoreTests.An_imported_state_stamped_in_the_past_is_not_pushed_as_a_new_change]
```

An imported state is never stamped with the store's clock. It carries the time the repository authored it or, with no record, the time of the commit that added its file.
Every device imports for itself under the same id, so a state stamped in the past is not pushed as a new change.

Enforced at: `DevbookSubjectStateRules.ImportKeepsAuthoredTime` (`devbook.subject-state.import-keeps-authored-time`), in `DevbookSubjectStateStore.ImportIfAbsent()`, which writes the state's own stamps where every other write takes the store's clock

## Shared Value Objects

```meta
type: invariants
related: [.devbook/domain/devbook/domain.md#shared-value-objects]
```

> The rules of the planning fields any devbook chapter carries, a Brain note
> included.

### Invariant: A roadmap contribution draws no graph edge

```meta
type: invariant
rule: devbook.planning-fields.roadmap-draws-no-edge
tests: unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.PlanningFieldRuleProofs.A_roadmap_contribution_is_an_attribute_and_no_reference
```

A [Roadmap Contribution](domain.md#roadmap-contribution) is kept on the chapter's node as a name and never becomes an edge in the knowledge graph.
It names a roadmap item rather than addressing a chapter, so there is no node for it to point at.

Enforced at: `DevbookGraphBuilder.RoadmapDrawsNoEdge` (`devbook.planning-fields.roadmap-draws-no-edge`), in `DevbookGraphBuilder.ApplyMeta()`, which keeps `roadmap` as a node attribute and never among the node's references

### Invariant: An unreadable effort is no estimate

```meta
type: invariant
rule: devbook.planning-fields.unreadable-effort-is-no-estimate
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Rules.PlanningFieldRuleProofs.A_negative_effort_is_no_estimate, unit:dotnet:Backlog.Modules.Work.Adapters.UnitTests.FileSystem.KnowledgeGraphTests.AMissingOrUnreadableEffortIsNull_NotZero]
```

A chapter's `effort` that is not a whole number of zero or more, a negative one included, reads as no estimate rather than as zero.
A chapter is a file nothing checks on save, so the reader is where a value it cannot use stops.

Enforced at: `DevbookGraphBuilder.UnreadableEffortIsNoEstimate` (`devbook.planning-fields.unreadable-effort-is-no-estimate`), in `DevbookGraphBuilder.ApplyMeta()`, which reads only an all-digit value; on the Roadmap side, `KnowledgeGraph.Effort()`, which reads only a value of zero or more
