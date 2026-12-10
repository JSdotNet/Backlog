# Requirements

```meta
type: requirements
related: [.devbook/domain/devbook/features.md]
```

> What each feature guarantees: one SHALL sentence per requirement, with its
> scenarios. A review note is an `annotation` fence. A [Sync Verdict](domain.md#sync-verdict)
> is the sweep's last word on a chapter. The Brain's are in [its own file](../brain/requirements.md).

## Unified search

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#unified-search]
```

### Requirement: Results are grouped by source, Brain first

```meta
type: requirement
```

The system SHALL group search results by the devbook they came from and put the Brain's group first.

#### Scenario: Everywhere

- **Given** a word that occurs in a Brain note and in a chapter of `backlog`
- **When** the reader searches for it with Everywhere
- **Then** the Brain group comes first and the `backlog` group after it

### Requirement: A scope chip narrows to one source

```meta
type: requirement
```

The system SHALL search only the Brain under the Brain chip and only one repository's devbook under that repository's chip.

#### Scenario: Brain only

- **Given** a word that occurs in a Brain note and in a chapter of `backlog`
- **When** the reader searches for it with the Brain chip
- **Then** only the Brain note is listed

### Requirement: A source with no database is named

```meta
type: requirement
```

The system SHALL name a source whose database has not been built as not searchable, beside the groups of the sources that answered, rather than leave it out.

#### Scenario: A repository with no index

- **Given** a configured repository whose devbook database has not been built
- **When** the reader searches with Everywhere
- **Then** that repository is listed as not searchable yet, with the reason, after the groups that answered

### Requirement: A result opens in its own devbook

```meta
type: requirement
```

The system SHALL open a result in the devbook it came from, moving the pane to that devbook when it shows another, and SHALL leave the header's scope and the task filter unchanged.

#### Scenario: A repository chapter found on the Brain

- **Given** the pane shows the Brain and a search lists a chapter of `backlog`
- **When** the reader opens that result
- **Then** the pane shows the `backlog` devbook on that chapter, and the header's scope is unchanged

## Repository devbook areas

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#repository-devbook-areas, .devbook/domain/devbook/features.md#review-folders, .devbook/arc42/adr/0077-review-folders-are-read-only-areas-beside-the-devbook-sections.md, .devbook/domain/repositories/requirements.md#archiving-a-repository]
```

> What a [review folder](domain.md#review-folder) promises. An archived
> repository's review folders follow [its devbook's rules](../repositories/requirements.md#archiving-a-repository).

### Requirement: A review folder is a path inside the repository

```meta
type: requirement
```

The system SHALL save a review folder only as a path relative to the repository's root, written with forward slashes and no leading or trailing slash, and SHALL refuse one that:

- is absolute or rooted;
- has a `.`, `..` or empty segment;
- is empty or the repository's root;
- equals or lies inside `.devbook/`, a legacy root devbook folder such as `.arc42`, or the backlog folder;
- has a segment the devbook never reads, such as `.git`;
- the repository already lists, in any case.

#### Scenario: A path typed the Windows way

- **Given** the repository `app-defaults` with no review folder
- **When** the person adds `defaults\guides\`
- **Then** the review folder is saved as `defaults/guides`

#### Scenario: A path that leaves the repository

- **Given** the repository `app-defaults`
- **When** the person adds `../other-repo/docs`
- **Then** the folder is refused, with the reason, and nothing is saved

#### Scenario: A folder inside the devbook

- **Given** the repository `app-defaults`
- **When** the person adds `.devbook/arc42`
- **Then** the folder is refused, because it is already part of the devbook

#### Scenario: The same folder twice

- **Given** `app-defaults` lists the review folder `defaults`
- **When** the person adds `Defaults`
- **Then** the folder is refused as already listed

### Requirement: One file keeps one key, the section's first

```meta
type: requirement
related: [.devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md]
```

The system SHALL keep the remarks of a review folder's file under one key, the name a devbook section gives the file when a section also reads it and otherwise its path inside the repository, and a record's state under its path inside the repository, so both read the same from either tab.

#### Scenario: A section points into the review folder

- **Given** `app-defaults` lists the review folder `defaults`, and its architecture section points at `defaults/arc42`
- **When** the reader leaves a remark on `defaults/arc42/adr/0001-tokens.md` in the review folder's tab
- **Then** the same remark shows on that record in the architecture area

#### Scenario: A record's state from either tab

- **Given** `app-defaults` lists the review folder `defaults`, and its architecture section points at `defaults/arc42`
- **When** the reader sets the state of the debt record `defaults/arc42/tdr/0001-tokens.md` in the review folder's tab
- **Then** the architecture area shows the same state on that record

#### Scenario: No section reads the file

- **Given** `app-defaults` lists the review folder `defaults`, and no section points into it
- **When** the reader leaves a remark on `defaults/guides/setup.md`
- **Then** the remark is kept for `defaults/guides/setup.md`, and shows there on every device

### Requirement: A review folder is read-only

```meta
type: requirement
```

The system SHALL offer no edit on a review folder's file, even when the repository has a local clone and [Devbook editing](context.md#devbook-editing) is on.

#### Scenario: A clone with editing on

- **Given** `app-defaults` has a local clone, lists the review folder `defaults`, and Devbook editing is on
- **When** the reader opens `defaults/guides/setup.md` in the review folder's tab
- **Then** the file reads, and no Edit is offered

### Requirement: Only a record in adr or tdr carries a state

```meta
type: requirement
related: [.devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md, .devbook/domain/devbook/domain.md#devbook-subject]
```

While [Devbook status](context.md#devbook-status) is on, the system SHALL offer a decision record's state on a Markdown file directly in an `adr/` folder inside a review folder and a debt record's state on one directly in a `tdr/` folder, and SHALL offer no state on any other file in a review folder.

#### Scenario: A decision record in a review folder

- **Given** Devbook status is on, and `app-defaults` lists the review folder `defaults`
- **When** the reader opens `defaults/arc42/adr/0001-tokens.md` in the review folder's tab
- **Then** the record's decision state is shown and can be set

#### Scenario: Any other file

- **Given** Devbook status is on, and `app-defaults` lists the review folder `defaults`
- **When** the reader opens `defaults/guides/setup.md`
- **Then** remarks are offered, and no state is shown or offered

### Requirement: Review folders follow the repository to every device

```meta
type: requirement
related: [.devbook/arc42/adr/0021-github-accounts-and-repository-registry-ride-the-task-feed.md]
```

The system SHALL carry a repository's review folders to every device the person's backlog syncs to, as part of the repository's registry entry.

#### Scenario: A device with no clone

- **Given** the person adds the review folder `defaults` to `app-defaults` on one device
- **When** a second device with no clone of `app-defaults` syncs
- **Then** the second device shows the `defaults` tab, read from the repository's branch

### Requirement: A repository with nothing to browse says so

```meta
type: requirement
```

The system SHALL say there is nothing to browse for a repository with no area switched on and no review folder listed, and show each listed review folder's tab even when no area is on.

#### Scenario: Nothing switched on

- **Given** a repository with every area switched off and no review folder
- **When** the reader opens its devbook
- **Then** the pane says there is nothing to browse and shows no tab strip

#### Scenario: Only a review folder

- **Given** a repository with every area switched off and the review folder `defaults` listed
- **When** the reader opens its devbook
- **Then** the `defaults` tab is shown

### Requirement: A review folder is not searched

```meta
type: requirement
```

The system SHALL leave a review folder's files out of every devbook search.

#### Scenario: A word only a review folder holds

- **Given** the review folder `defaults` holds the only file that mentions *retention*
- **When** the reader searches the repository for *retention*
- **Then** no result comes from `defaults`

## Rendered devbook documents

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#rendered-devbook-documents]
```

### Requirement: Decision state is shown beside the status

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPanelsViewerSwitchesTests.Status_is_not_shown_while_devbook_status_is_off, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataStatusHiddenTests.Findings_about_the_status_and_its_sign_off_go_with_it]
```

While [Devbook status](context.md#devbook-status) is on, the system SHALL show a domain chapter's decision and review state as one line beside its status, saying who decided and when, and never as fields among the chapter's metadata.

#### Scenario: An accepted chapter

- **Given** Devbook status is on, and a domain chapter approved by `jobsc` on 2026-09-02 and accepted by `ann` on 2026-09-20
- **When** the reader opens it in the domain panel
- **Then** the bar beside its status reads *approved by jobsc · 2026-09-02; accepted by ann · 2026-09-20*, and none of the approval or acceptance fields is listed with the chapter's metadata

#### Scenario: Status switched off

- **Given** Devbook status is off, and the same accepted domain chapter
- **When** the reader opens it in the domain panel
- **Then** neither its status nor the decision line is drawn, and the approval and acceptance fields are still not listed with its metadata

### Requirement: A record's state is shown from the app's store

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#subject-state, .devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_records_state_is_drawn_read_only_from_the_store, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_state_that_arrives_while_the_record_is_open_is_drawn, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.With_the_status_display_off_no_record_state_is_drawn, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.The_authored_status_reads_as_a_badge_and_nothing_writes_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPanelsReadOnlyBranchTests.The_arc42_panel_sets_a_debt_records_state_on_a_branch_and_writes_no_file, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.The_line_states_the_kind_who_and_when, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.A_subject_with_options_is_offered_where_the_status_cannot_be_edited, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.A_subject_with_no_options_is_shown_and_not_offered, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataSubjectStateTests.With_the_status_hidden_the_subject_state_is_not_drawn]
```

While [Devbook status](context.md#devbook-status) is on, the system SHALL show a decision or debt record's state from the app's own store beside the record's name, saying who set it and when.

#### Scenario: A debt record on a branch

- **Given** Devbook status is on, and a debt record under `arc42/tdr/` read from a branch snapshot
- **When** the reader picks `planned` as its state
- **Then** the record shows `planned` and *debt state set by You* on that day, and no file of the snapshot changes

#### Scenario: A decision record

- **Given** Devbook status is on, and an assistant set a decision record to `proposed` in one pull request and to `decided` in a later one
- **When** the reader opens the record
- **Then** it shows `decided` with who set it and when, and offers no state to pick

#### Scenario: Status switched off

- **Given** Devbook status is off, and a debt record whose state is `planned`
- **When** the reader opens it
- **Then** no state is drawn beside its name, and the store still keeps `planned`

### Requirement: Leaving a decision step takes its record with it

```meta
type: requirement
related: [.devbook/domain/devbook/domain.invariants.md#invariant-leaving-a-decision-step-withdraws-the-decisions-above-it]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Setting_a_proposal_back_to_draft_withdraws_approval_and_acceptance, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSubjectRulesTests.Approving_again_withdraws_an_acceptance_at_the_old_fingerprint]
```

The system SHALL withdraw a proposal's approval and acceptance when it is set back to draft, and its acceptance when it is approved again.

#### Scenario: Approved again

- **Given** a proposal that is accepted, with its approval and acceptance, in the app's store
- **When** the person approves it again in the app at the change's new fingerprint
- **Then** the proposal is approved at that fingerprint and no longer carries an acceptance

#### Scenario: Back to draft

- **Given** a proposal that is accepted, with its approval and acceptance, in the app's store
- **When** an assistant sets its state to `draft`
- **Then** the proposal carries neither its approval nor its acceptance

### Requirement: Another tool's state is carried as written

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.MetadataReaderContractTests.An_extension_keeps_its_authors_casing_and_its_value_verbatim, unit:dotnet:Backlog.UI.Components.UnitTests.DevbookMetadataFindingsTests.Extension_keys_are_never_validated]
```

The system SHALL show every `ext.` key of a chapter's metadata with its key and value exactly as written, and report no finding about it.

#### Scenario: A plugin's own key

- **Given** a chapter whose metadata holds `ext.archify.layer: core`
- **When** the reader opens it
- **Then** the chapter lists `ext.archify.layer` with the value `core`, marked as another tool's, and no finding is reported about it

### Requirement: The default branch's states are imported once

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#subject-state, .devbook/domain/devbook/domain.invariants.md#invariant-an-import-never-overwrites-a-state-the-store-holds]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_repository_is_imported_from_its_default_branch_and_marked, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_second_run_reads_nothing_writes_nothing_and_raises_no_changed, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.An_import_run_again_never_overwrites_what_the_stores_hold, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.When_the_default_branch_cannot_be_read_nothing_is_written_or_marked_and_the_next_run_retries, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.A_debt_record_imports_its_status, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.A_proposed_decision_record_is_planned_for_its_pull_request, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.An_accepted_proposal_keeps_its_authored_approval_and_acceptance]
```

The system SHALL import once the state each decision record, debt record and proposal has in a registered repository's default branch, and never over a state its store holds.

#### Scenario: A debt record planned in its file

- **Given** the default branch of `budgetbeheer` holds a debt record whose `meta` block states `planned`, and the app's store holds no state for it
- **When** the app imports the devbook of `budgetbeheer`
- **Then** the store holds `planned` for the record, set by `devbook import` at the time of the commit that added the file

#### Scenario: An accepted proposal

- **Given** the default branch holds a proposal that states `accepted`, with its approval and acceptance written by `jobsc`
- **When** the app imports the devbook
- **Then** the store holds the proposal `accepted`, with the approval and acceptance by `jobsc` at the times and fingerprints the file states

#### Scenario: A state moved on since

- **Given** the debt record was imported as `planned`, and a person has since set it to `in-progress`
- **When** the import runs again on another device
- **Then** the record stays `in-progress`

#### Scenario: The default branch cannot be read

- **Given** the default branch of `budgetbeheer` cannot be read
- **When** the app imports its devbook
- **Then** nothing is written, the repository is not marked as imported, and the next run tries again

### Requirement: Planning fields are not drawn

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#effort, .devbook/domain/devbook/domain.md#roadmap-contribution]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.MetadataViewTests.Issue_effort_roadmap_and_change_draw_no_row, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataViewTests.A_block_stating_only_planning_fields_has_no_rows_to_draw, unit:dotnet:Backlog.UI.Components.UnitTests.MetadataReaderContractTests.Effort_roadmap_and_issue_are_still_parsed_for_the_readers_that_need_them]
```

The chapter view SHALL draw nothing for a chapter's `issue`, `effort`, `roadmap` or `change` field, while the app still reads the first three.

#### Scenario: A chapter that names its issue

- **Given** a chapter whose `meta` block states `issue: JSdotNet/Backlog#42`, `effort: 5`, `roadmap: [sync-service]` and `change: add-remark-kind`
- **When** the reader opens it
- **Then** no issue badge and no effort, roadmap or change row is drawn, and its other fields are listed as before

### Requirement: A journey's run is read from the evidence branch first

```meta
type: requirement
related: [.devbook/domain/repositories/requirements.md#evidence-source]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookScenarioStoreTests.A_run_on_the_evidence_ref_is_read_before_the_chapter_s_own, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookScenarioStoreTests.Without_the_evidence_ref_the_chapter_s_own_run_is_read, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.DevbookReferenceResolverTests.A_run_published_on_the_evidence_ref_is_read_before_the_chapter_s_own, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.DevbookReferenceResolverTests.Without_a_published_run_for_the_journey_the_chapter_s_own_run_answers, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookFolderSourceBranchTests.The_evidence_ref_is_fetched_on_demand_and_names_its_commit, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookFolderSourceBranchTests.A_repository_without_the_evidence_ref_has_no_evidence, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookFolderSourceBranchTests.Evidence_files_are_fetched_only_inside_the_evidence_and_only_when_missing, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookEvidenceTests.A_run_published_at_its_repository_path_is_the_journey_s]
```

The system SHALL read a journey's run and its screenshots from the run the repository's evidence branch publishes for that journey, and from the run committed beside the scenarios file only when the branch holds none or the repository has no evidence branch.

#### Scenario: A run published on the evidence branch

Proved by: scenarios.md#the-scenarios-page-shows-the-published-run

#### Scenario: No run published for the journey

- **Given** `backlog`'s evidence branch holds runs of other journeys only
- **When** the reader opens `work/scenarios.md`
- **Then** the `guest-checkout` journey shows the run committed beside the scenarios file

#### Scenario: A repository without an evidence branch

- **Given** a repository whose evidence branch does not exist
- **When** the reader opens a scenarios file
- **Then** each journey shows the run committed beside the file, as before, and the pane is not reloaded for evidence

### Requirement: A screenshot from the evidence branch names its commit

```meta
type: requirement
tests: unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookScenarioStoreTests.A_run_on_the_evidence_ref_is_read_before_the_chapter_s_own
```

The system SHALL end the source line of a `scenario:` or `shot:` image on the evidence branch's short commit when the run it shows came from that branch.

#### Scenario: A shot from a published run

Proved by: scenarios.md#a-screenshot-names-the-evidence-commit-it-came-from

### Requirement: A written reading order is ignored

```meta
type: requirement
```

The system SHALL order an area's documents by the convention alone, each folder's introducing document first, then numbered chapters by number, the usual chapters in place and the rest by name, ignoring any order a file writes down.

#### Scenario: A file that lists an order

- **Given** a folder holding `02-b.md`, `01-a.md` and a file listing `02-b.md` before `01-a.md`
- **When** the reader opens the area
- **Then** `01-a.md` is listed before `02-b.md`

### Requirement: Proposals are decided in the Proposals tab

```meta
type: requirement
```

The system SHALL list each change proposal in the Instructions area's Proposals tab with its state and who decided it and when, offer Approve and Accept, and show a decision at a fingerprint the change has since left as lapsed.

#### Scenario: A change edited after approval

- **Given** a proposal approved at one fingerprint
- **When** its change is edited and the reader opens the Proposals tab
- **Then** its approval reads as lapsed

### Requirement: A click demo shows with its page

```meta
type: requirement
```

The system SHALL show a bounded context's click demo with the page it pairs with, by its file name or a chapter's `demo` field, in a frame isolated from the app, with a chip for each place the chapter names.

#### Scenario: A page's own demo

- **Given** a context holding `features.md` and `features.demo.html`
- **When** the reader opens `features.md`
- **Then** the demo is offered on that page and on no other

### Requirement: A scenarios file's dot shows its worst journey

```meta
type: requirement
```

The system SHALL mark a scenarios file in the menu with one dot reading the first of never run, stale and failed that any of its journeys is, and passed only when every journey passed.

#### Scenario: One journey never run

- **Given** a scenarios file whose journeys passed, failed and never ran
- **When** the menu is drawn
- **Then** its dot reads never run

### Requirement: A run that proved another signature is stale

```meta
type: requirement
```

The system SHALL show a journey's run as stale when the signature it proved differs from the journey as read now, or when the run proves no signature.

#### Scenario: A journey edited since its run

- **Given** a journey whose run passed
- **When** a part of the journey is reworded
- **Then** its run shows as stale

### Requirement: A reference to a part opens the journey there

```meta
type: requirement
```

The system SHALL open a journey at the part a reference names, marked and scrolled into view, and keep the mark until the reader picks another chapter.

#### Scenario: A part from a task's checklist

- **Given** a task's acceptance checklist names a journey's third part
- **When** the reader presses it
- **Then** the journey opens with its third part marked and in view

### Requirement: A screenshot that cannot be drawn says why

```meta
type: requirement
```

The system SHALL show, in place of a `scenario:` or `shot:` image it cannot draw, that the scenarios file is missing, that the label is unknown with the file's labels listed, or that the run never captured it.

#### Scenario: An unknown label

- **Given** a chapter shows `scenario:work/scenarios.md#nope` and the file has the labels `board` and `card`
- **When** the chapter is drawn
- **Then** the image says `nope` is unknown and lists `board` and `card`

## Remarks on a chapter

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#remarks-on-a-chapter]
```

### Requirement: A remark follows its passage

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_follows_its_paragraph_when_the_chapter_grows_above_it, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_follows_its_paragraph_when_the_chapter_shrinks_above_it, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_survives_its_paragraph_being_rewrapped, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_repeated_passage_takes_the_copy_nearest_the_remembered_index, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_without_a_digest_is_anchored_by_index_exactly_as_before]
```

The read view SHALL show a remark beside the passage it was left on after the chapter has changed above that passage.

#### Scenario: Paragraphs are added above the remarked passage

- **Given** a remark on the second paragraph of a chapter
- **When** two paragraphs are added above it and the reader opens the chapter again
- **Then** the remark shows beside the same passage, now the fourth paragraph

### Requirement: A remark whose passage has gone is never dropped

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_whose_paragraph_was_deleted_shows_at_the_end, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentAnchorTests.A_remark_whose_paragraph_changed_wording_shows_at_the_end, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.An_orphan_group_says_the_passage_changed_and_names_itself_by_it, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentTests.An_orphan_group_tells_the_reader_what_they_can_do_with_a_remark, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.An_orphan_stands_in_the_margin_level_with_the_block_it_last_named, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.A_margin_orphan_carries_its_own_label_and_hint_and_is_described_by_both, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.In_the_margin_nothing_is_left_for_the_group_at_the_end, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.A_blocks_counter_counts_the_orphans_placed_beside_it_in_the_margin]
```

The read view SHALL show a remark whose passage has been deleted or reworded rather than drop it. It SHALL label the remark "Passage changed", name the actions the reader has on it, and SHALL NOT move its stored anchor. With remarks drawn inline, it SHALL show in a labelled group at the end of the chapter. With remarks drawn in the margin, it SHALL show in the margin level with the block at the index it last named, or the nearest block when that index is out of range. It SHALL be marked approximate there and counted on that block.

#### Scenario: The remarked paragraph is deleted, remarks inline

- **Given** a remark on a paragraph of a chapter read with remarks inline
- **When** that paragraph is deleted and the reader opens the chapter again
- **Then** the remark shows at the end of the chapter, under "Passage changed"

#### Scenario: The remarked paragraph is reworded, remarks in the margin

- **Given** a remark on the second paragraph of a chapter read with remarks in the margin
- **When** that paragraph is reworded and the reader opens the chapter again
- **Then** the remark shows in the margin level with the second paragraph, marked "Passage changed" and approximate, the second paragraph's count includes it, and its stored anchor is unchanged

### Requirement: Remarks in the margin never push the chapter apart

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownMarginNotesInteropTests.A_margin_view_is_handed_to_the_script_by_the_id_it_wears, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownMarginNotesInteropTests.Without_the_script_the_margin_still_renders_and_is_not_asked_again, unit:dotnet:Backlog.UI.Components.UnitTests.MarkdownCommentMarginOrphanTests.A_row_with_nothing_beside_it_draws_no_stack_to_take_the_pointer]
```

With remarks drawn in the margin, the read view SHALL keep each block as tall as its own text. A block's remarks SHALL start level with it when there is room. Otherwise they SHALL run on down the margin beside the blocks after it and never overlap the remarks before them. A chapter insert SHALL move below them. Only the end of the chapter SHALL grow to fit the last remarks. Below the narrow breakpoint, each block's remarks SHALL stack under it.

#### Scenario: A paragraph with more remarks than it has lines

- **Given** a one-line paragraph with three remarks, followed by two paragraphs with none
- **When** the reader opens the chapter with remarks in the margin
- **Then** the next paragraph follows the first with no gap, the three remarks run on beside the two paragraphs after it, and each remark's actions can be used there

### Requirement: Open review notes are imported once as remarks

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#review-note, .devbook/domain/devbook/domain.invariants.md#invariant-an-import-never-overwrites-a-remark-the-store-holds]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.An_open_fence_becomes_a_remark_anchored_to_the_block_above_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.A_question_keeps_its_kind_and_its_replies_fold_into_the_body, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMarkdownImportTests.An_unknown_kind_reads_as_a_comment_and_a_resolved_fence_imports_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_repository_is_imported_from_its_default_branch_and_marked, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookImportWorkerTests.A_second_run_reads_nothing_writes_nothing_and_raises_no_changed, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.RemarkNotificationStoreTests.An_imported_open_remark_is_written_and_raises_no_alert]
```

The system SHALL import each open review note on a registered repository's default branch once, as a remark of the same kind beside the passage the note follows, and SHALL import no resolved note.

#### Scenario: An open question with a reply

- **Given** the default branch of `budgetbeheer` holds an open `question` review note by `jobsc` below a paragraph, with one reply
- **When** the app imports the devbook of `budgetbeheer`
- **Then** a question remark by `jobsc` shows beside that paragraph on the default branch, with the reply below its body, and no alert is raised

#### Scenario: A resolved note

- **Given** the default branch holds a resolved review note
- **When** the app imports the devbook
- **Then** no remark is added for it

#### Scenario: The next start

- **Given** the devbook of `budgetbeheer` has been imported on this device
- **When** the app starts again
- **Then** its default branch is not read again, and no remark is added

### Requirement: A named branch's remarks show only on that branch

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#remark]
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.List_answers_only_the_remarks_for_the_branch_asked, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookAnnotationStoreTests.A_remark_keeps_its_kind_and_branch_across_a_new_store, unit:dotnet:Backlog.Desktop.UI.UnitTests.SessionDevbookAnnotationStoreTests.A_remark_keeps_its_kind_and_is_listed_only_on_its_own_branch]
```

The read view SHALL show a remark left on a named branch only while that branch is read, and one left on the default branch only while that branch or the clone is read.

#### Scenario: Reading a feature branch

- **Given** a chapter with one remark left on the default branch and one left on `feature/remark-kinds`
- **When** the reader opens the chapter from `feature/remark-kinds`
- **Then** only the remark left on `feature/remark-kinds` shows, and a new remark is kept under that branch

## Review notes in a chapter

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#review-notes-in-a-chapter]
```

### Requirement: A review note never travels as the chapter's content

```meta
type: requirement
related: [.devbook/domain/devbook/domain.md#review-note]
tests: [unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.DevbookToolsTests.An_ordinary_read_leaves_out_only_the_meta_and_annotation_fences, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.Mcp.PrivateFenceTests.An_annotation_fence_quoting_a_code_sample_is_cut_whole]
```

The system SHALL leave a chapter's review notes out of everything it hands on as the chapter's content: an assistant's ordinary read, the text it searches, and an excerpt.

#### Scenario: An assistant reads a chapter with an open question

- **Given** a chapter holding an open review note beside one of its paragraphs
- **When** an assistant reads the chapter without asking for its review state
- **Then** the answer holds the chapter's prose, diagrams and code listings, and no review note

## Sync verdicts beside a chapter

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#sync-verdicts-beside-a-chapter]
```

### Requirement: A sweep replaces only the verdicts of the chapters it checked

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.DevbookSyncVerdictStoreTests.A_later_run_replaces_the_chapters_it_names_and_leaves_the_rest]
```

The system SHALL show beside a chapter the verdict of the latest sweep that checked it, and keep every other chapter's verdict when a sweep checks only some.

#### Scenario: A later sweep checks one of two chapters

- **Given** one sweep found `run-start` code-ahead and `run-finish` in conflict
- **When** a later sweep finds `run-start` aligned and says nothing about `run-finish`
- **Then** `run-start` shows aligned and `run-finish` still shows in conflict

### Requirement: A verdict keeps the sweep's word

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSyncVerdictBadgeTests.A_word_outside_the_sweeps_vocabulary_keeps_its_spelling_and_wears_the_unknown_tone]
```

The system SHALL show a verdict in the sweep's own word, and show a word outside the sweep's vocabulary as written, flagged as unknown.

#### Scenario: A word the app does not know

- **Given** a sweep recorded the verdict `drifting` for a chapter
- **When** the reader opens the chapter
- **Then** its badge reads `drifting` in the unknown tone, not the tone of a known verdict

### Requirement: A rule chapter shows how far its proof reached

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.Each_traced_heading_carries_its_mark_beside_the_sync_verdict_badge, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.The_failing_flag_is_the_tooltip_and_leads_it]
```

The system SHALL show beside a requirement's or an invariant's heading the highest rung its proof reached in the trace table on the repository's evidence source, with the flags the trace raised as its tooltip.

#### Scenario: A requirement whose tests passed

Proved by: scenarios.md#a-requirement-shows-how-far-its-proof-reached

#### Scenario: A requirement whose test failed

- **Given** the trace table holds a requirement whose linked test failed, flagged `failed` and `name drift`
- **When** the reader opens the chapter
- **Then** its mark stops at `ran` in the fault tone, and its tooltip names `failed` first

### Requirement: No trace table, no mark

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.Without_a_trace_table_no_mark_is_drawn, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookProofMarkTests.A_repository_without_evidence_or_without_a_table_has_none]
```

The system SHALL show no proof mark beside any chapter of a repository whose evidence source holds no trace table.

#### Scenario: A repository that publishes no trace

- **Given** a repository whose evidence branch holds no `trace.json`
- **When** the reader opens a requirement that a sweep found aligned
- **Then** the heading shows the sync verdict badge and no proof mark

### Requirement: A verdict leads to where it is argued

```meta
type: requirement
```

The system SHALL open, from a chapter's verdict badge, the pull request or drift issue the sweep opened for that verdict.

#### Scenario: A conflict with an issue

- **Given** a chapter whose verdict is `conflict` and whose sweep opened a drift issue
- **When** the reader presses the badge
- **Then** the drift issue opens

## Choosing where the devbook is read from

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#choosing-where-the-devbook-is-read-from]
```

> The source field is the local clone or a branch, read from GitHub (local ADR 0008).

### Requirement: Typing narrows the sources

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_query_keeps_the_suggestions_containing_it_whatever_the_case, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_blank_query_is_no_filter, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_load_entry_survives_any_query_until_the_branches_are_in, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_narrows_the_list_to_the_branches_that_match, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.A_click_in_the_untouched_field_lists_every_source]
```

The system SHALL suggest, in the source field, the sources whose names contain the typed text in any case, and every source while the field is blank or untouched.

#### Scenario: Narrowing to a branch

- **Given** the branches of `backlog` are loaded, among them `claude/devbook-branch-search` and `main`
- **When** the reader types `BRANCH-search` into the source field
- **Then** `claude/devbook-branch-search` is suggested and `main` is not

### Requirement: Branches load once per session, in the background

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.Opening_the_pane_loads_once_and_the_picker_and_tabs_ask_nothing_more, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_list_says_the_branches_are_loading_while_the_first_load_runs, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.While_a_refresh_runs_the_field_keeps_naming_the_source_read, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.The_first_load_lists_compares_every_branch_and_checks_the_clone, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_second_load_answers_from_the_first_and_asks_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Loads_asked_for_at_once_share_one, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.One_caller_giving_up_does_not_cancel_the_shared_load, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_refresh_loads_again, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_load_that_runs_out_of_time_stops_the_comparisons_it_started, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_load_entry_becomes_a_refresh_once_the_overview_is_in, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.No_load_entry_is_offered_while_the_overview_loads, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Loading_branches_refreshes_the_overview, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.While_the_overview_loads_the_suggestions_say_so_and_the_entry_names_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Loading_the_branches_does_not_change_what_is_current, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsDevbookFolderStatusTests.After_a_refresh_the_source_select_is_rebuilt_on_the_source_read, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.Branches_past_the_first_page_are_listed, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.Listing_stops_at_the_ceiling, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.Branch_heads_are_paged_to_the_same_ceiling]
```

The system SHALL load a repository's branches, each compared with the default branch, and the local clone's currency once per app session in the background when the Devbook pane first opens on the repository, page by page up to 1000 branches, reuse that load for every later ask until the reader picks "Refresh branches", show "Loading branches…" in the list while it runs, and never change the source being read or hold back the pane meanwhile.

#### Scenario: Reopening the picker asks nothing again

- **Given** the pane opened on `backlog` and its branches have loaded
- **When** the reader switches section tabs and opens the source field again
- **Then** GitHub is not asked for the branches again, and the field suggests what the first load found

#### Scenario: A repository with many branches

- **Given** `backlog` has 1200 branches on GitHub and the pane reads its clone
- **When** the pane opens on `backlog`
- **Then** the first 1000 branches are compared and the pane still reads the clone

#### Scenario: The first load is still running

- **Given** the pane has just opened on `backlog` and its branches have not loaded yet
- **When** the reader opens the source field
- **Then** the list shows "Loading branches…", and picking it changes nothing

### Requirement: Only branches that change the devbook are suggested

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.Only_branches_changing_the_devbook_are_offered, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Once_the_overview_is_in_only_branches_changing_the_devbook_are_listed, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_configured_branch_is_listed_even_when_it_changes_no_devbook, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_listed_branch_left_out_by_the_filter_still_means_itself, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_branch_changes_the_sections_its_files_are_under_in_tab_order, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_legacy_root_folder_counts_as_its_section, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_folder_pointed_elsewhere_counts_as_its_section, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Code_and_instruction_files_change_no_section, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_file_renamed_out_of_a_section_changed_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_cut_short_file_list_with_no_devbook_file_may_change_it]
```

The system SHALL suggest, among the branches, only those whose diff against the default branch touches a file in a devbook area other than the instructions, on either side of a rename, or whose file list GitHub cut short before any devbook file showed, marked as one that may change the devbook; the configured branch is suggested regardless, and any branch the load listed can still be typed by name.

#### Scenario: A code-only branch

- **Given** `fix/build` changes only files under `src/` and `claude/branch-picker` changes `.devbook/domain/`
- **When** the reader opens the source field
- **Then** `claude/branch-picker` is suggested and `fix/build` is not, and typing `fix/build` and pressing Enter switches to it

### Requirement: Each branch says what it changes and how far it is from the default branch

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_branch_row_shows_a_glyph_for_each_section_it_changes_and_its_counts, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_branch_row_carries_its_sections_and_counts, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.Nothing_loaded_means_no_row, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Ahead_and_behind_come_from_the_comparison]
```

The system SHALL show, on each suggested branch, the glyph of every devbook area it changes in tab order with the area named in words for assistive technology, and its commits ahead of and behind the default branch, and show no counts on a row whose comparison nobody read.

#### Scenario: A branch changing two areas

- **Given** `claude/branch-picker` changes `.devbook/arc42/` and `.devbook/domain/`, is 3 commits ahead of `main` and 1 behind
- **When** the reader opens the source field
- **Then** its row shows the Architecture and Domain glyphs and `↑3 ↓1`, read out as "Changes Architecture", "Changes Domain", "3 ahead, 1 behind"

### Requirement: The clone says how far it is from its upstream

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_clone_row_shows_its_counts_against_its_upstream, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.The_clone_row_carries_its_counts_against_its_upstream, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_clone_git_could_not_place_has_no_counts, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_clone_with_no_upstream_has_no_counts, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_repository_with_no_clone_is_not_checked_for_one, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.Recording_the_clone_replaces_its_answer_and_keeps_the_branches, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_clone_recorded_during_a_load_is_not_overwritten_by_that_loads_older_look, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.Pulling_moves_the_clone_row_and_lists_no_branches_again]
```

The system SHALL show, on the local clone's row, its commits ahead of and behind the branch it tracks, follow the newest check or pull of the clone without listing the branches again, and show no counts when the clone tracks no upstream or git could not place it.

#### Scenario: A clone with no upstream

- **Given** the clone of `backlog` is on a branch that tracks nothing
- **When** the reader opens the source field
- **Then** the local clone row shows its name and no counts

### Requirement: A failed branch load leaves the known sources offered

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_refused_load_says_why_and_the_picker_keeps_working, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_refused_overview_keeps_the_default_the_clone_and_the_configured_branch, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_refused_refresh_keeps_the_list_in, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_listing_that_fails_comes_back_as_a_message, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_comparison_that_fails_leaves_that_branch_out_and_nothing_else, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_failed_load_is_not_retried_by_loading_again, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_clone_check_that_fails_leaves_the_clone_unknown, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.A_refused_refresh_keeps_the_branches_the_last_load_listed, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_configured_branch_is_listed_even_when_nothing_was_loaded]
```

The system SHALL, when the branch listing is refused, say why beside the source field and keep offering the default branch, the local clone and the configured branch; leave out only a branch GitHub would not compare; not ask again until the reader refreshes; and, when a refresh is refused, keep the branches the last good load listed.

#### Scenario: Opening the pane offline

- **Given** the machine is offline and the pane has not loaded the branches of `backlog` this session
- **When** the pane opens on `backlog`
- **Then** the field says why the branches could not be read, still offers `main`, the local clone and the configured branch, and reopening the pane does not ask GitHub again

### Requirement: The version control is offered only for the clone

```meta
type: requirement
related: [.devbook/domain/devbook/features.md#the-devbook-on-the-repositorys-latest-version]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_branch_shows_no_version_control, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_clone_found_behind_warns_a_pull_is_needed_and_offers_it_without_a_check_first, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_clone_found_behind_with_local_changes_warns_with_gits_reason, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.A_clone_found_not_behind_says_nothing_on_opening, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchOverviewTests.The_warning_shows_before_the_branch_comparisons_land, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.A_behind_clone_wears_the_warning_modifier_whether_or_not_a_pull_would_work, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchOverviewTests.The_clones_answer_is_handed_out_before_the_comparisons_land, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.Only_a_scope_reading_its_clone_has_a_clone_to_update, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.The_overviews_look_at_the_clone_is_the_state_a_check_would_give, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.Nothing_loaded_seeds_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookUpdateServiceTests.A_pull_leaves_the_overview_holding_the_clone_it_left]
```

The system SHALL show the version control only while the pane reads the local clone, start it from the clone's currency the session's branch load found as soon as the clone's check lands, warn that a pull is needed whenever the clone is behind its upstream, offer "Pull latest" at once when a pull would work, announce nothing for a clone that is not behind, and pull only when the reader presses it.

#### Scenario: A clone found behind on opening

- **Given** the clone of `backlog` is 2 commits behind its upstream
- **When** the pane opens on `backlog` and the branch load lands
- **Then** a warning says the local devbook is 2 commits behind its upstream and a pull is needed
- **And** the version control offers "Pull latest" without "Check now" pressed first, and nothing is pulled

#### Scenario: A clone found behind with local changes on opening

- **Given** the clone of `backlog` is 2 commits behind its upstream and holds uncommitted edits
- **When** the pane opens on `backlog` and the clone's check lands
- **Then** a warning says a pull is needed, followed by git's reason to commit or discard the edits first
- **And** the version control still offers "Check now", not "Pull latest"

#### Scenario: Reading a branch

- **Given** the pane reads the branch `main` of `backlog`
- **When** the reader looks under the area strip
- **Then** no version control is shown

### Requirement: A typed branch is checked before it is refused

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_a_branch_before_the_list_is_loaded_fetches_it_and_switches, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_a_branch_the_list_lacks_asks_github_and_switches, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Typing_an_unknown_branch_says_so_and_leaves_the_source_alone, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_branch_typed_in_another_case_means_the_branch_as_it_is_spelled, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchCatalogTests.A_branch_that_is_gone_resolves_to_null_rather_than_throwing]
```

The system SHALL ask GitHub for a branch the reader names that the loaded list lacks, switch to it when GitHub has it, and otherwise say there is no such branch and keep the source.

#### Scenario: A branch newer than the list

- **Given** the branch list of `backlog` was loaded before `feature/x` was pushed
- **When** the reader types `feature/x` and presses Enter
- **Then** the pane reads `feature/x`

#### Scenario: A branch GitHub does not have

- **Given** `backlog` has no branch `nope`
- **When** the reader types `nope` and presses Enter
- **Then** the pane says no branch named "nope" is in the repository and keeps reading the source it read

### Requirement: Leaving the field mid-search switches nothing

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Leaving_the_field_mid_search_fetches_nothing_and_switches_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Leaving_an_emptied_field_switches_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Entering_an_emptied_field_switches_nothing_and_fetches_nothing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Leaving_the_field_on_a_named_source_switches_to_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Committing_the_source_already_read_says_nothing]
```

The system SHALL switch the source when the field is left only if its text names a source, and fetch nothing and switch nothing when it holds partial search text or nothing.

#### Scenario: Clicking away from a search

- **Given** the pane reads the clone of `backlog`
- **When** the reader types `devb` into the source field and clicks elsewhere
- **Then** nothing is fetched and the pane still reads the clone

### Requirement: Switching says what is read

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Nothing_is_said_about_the_source_until_somebody_switches_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Switching_to_a_branch_says_the_branch_is_being_read_as_a_snapshot, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.Switching_back_to_the_clone_says_the_clone_is_being_read, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneSourceStatusTests.A_refusal_on_a_branch_puts_the_branch_back_and_says_why_under_the_strip, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookSourceSelectionTests.A_repository_reading_a_branch_says_so_and_says_it_is_read_only]
```

The system SHALL say under the area strip, after the reader switches the source, whether the pane now reads the local clone or a read-only branch snapshot.

#### Scenario: Switching to a branch

- **Given** the pane reads the clone of `backlog`
- **When** the reader switches the source to `main`
- **Then** the strip says `main` is read as a snapshot, and the chapters cannot be edited

## Reviewing what a branch changed

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#reviewing-what-a-branch-changed]
```

### Requirement: Only a branch can be reviewed

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.The_toggle_is_offered_for_a_branch_and_not_for_the_local_clone, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_branch_source_can_be_reviewed_and_the_local_clone_cannot, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Switching_to_the_local_clone_closes_the_review, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Moving_to_another_repository_closes_the_review, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Closing_the_review_goes_back_to_the_chapters]
```

The system SHALL offer **Review changes** only while the pane reads a branch, and close the review when the source becomes the local clone or the pane moves to another repository.

#### Scenario: Back to the clone

- **Given** a review of the branch `feature/x` is open
- **When** the reader switches the source to the local clone
- **Then** the review closes, the chapters are shown, and Review changes is not offered

### Requirement: The review lists the branch's own commits

```meta
type: requirement
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_comparison_asks_for_the_three_dot_compare_of_the_two_refs, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_comparison_carries_the_merge_base_and_how_far_apart_the_two_are, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.The_branch_is_compared_with_the_default_branch_by_their_heads, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.Commits_are_listed_newest_first_with_short_sha_subject_and_age, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Opening_the_review_shows_the_branch_its_chapters_and_the_first_comparison]
```

The system SHALL list, in a branch review, the commits the branch holds that the default branch lacks, newest first with short SHA, subject and age, beside an entry for all the branch's changes against the default branch.

#### Scenario: Opening a review

- **Given** the pane reads `feature/x`, two commits ahead of `main`
- **When** the reader presses Review changes
- **Then** the review lists All changes vs main and the two commits, newest first

### Requirement: A commit is compared with its first parent, the branch with its merge base

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_commit_is_compared_with_its_parent, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_commit_is_read_against_its_first_parent, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_root_commit_adds_every_chapter_and_lists_no_parent_tree, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.Each_chapter_counts_what_moved_between_the_merge_base_and_the_branch, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Choosing_a_commit_lists_the_chapters_that_commit_changed]
```

The system SHALL compare a chosen commit with its first parent, and the whole branch with its merge base on the default branch.

#### Scenario: Choosing a commit

- **Given** a review of `feature/x` is open
- **When** the reader chooses a commit that edited `domain/devbook/features.md`
- **Then** the chapters listed are the ones that commit changed against its first parent

### Requirement: Changed chapters are listed and other files counted

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.The_whole_branch_lists_its_devbook_chapters_and_counts_the_rest, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_folder_pointed_elsewhere_is_where_its_chapters_are_looked_for, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_chapter_renamed_out_of_the_devbook_reads_as_removed]
```

The system SHALL list the devbook chapters a chosen change touched and count every other file it touched as "+N other files not shown".

#### Scenario: Code beside a chapter

- **Given** a commit changed one devbook chapter and three source files
- **When** the reader chooses it
- **Then** one chapter is listed and the review reads +3 other files not shown

### Requirement: A chapter is compared section by section

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_chosen_chapter_is_compared_section_by_section, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.Choosing_a_chapter_compares_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_chapter_the_scope_does_not_hold_is_an_error]
```

The system SHALL show a chosen chapter's before and after compared section by section.

#### Scenario: Choosing a chapter

- **Given** a commit edited one section of `features.md`
- **When** the reader chooses `features.md` in the review
- **Then** the comparison shows that section changed and the others unchanged

### Requirement: A partial or refused answer is said

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_truncated_commit_list_says_how_many_are_shown, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_full_file_list_says_chapters_may_be_missing, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_cut_short_earlier_tree_says_a_chapter_may_read_as_new, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_comparison_with_more_commits_than_listed_says_it_is_truncated, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubBranchComparisonTests.A_full_file_list_says_it_may_be_cut_short, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_branch_that_is_gone_is_said_rather_than_thrown, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookBranchReviewTests.A_refused_comparison_is_said_rather_than_thrown, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneBranchReviewTests.What_github_refused_is_said_in_place_of_the_review]
```

The system SHALL say in the review when GitHub listed only part of a change's commits or files, and show what GitHub refused in place of the review rather than failing.

#### Scenario: A long branch

- **Given** `feature/x` holds more commits than GitHub lists in one comparison
- **When** the reader opens its review
- **Then** the review says how many of the commits are shown

## C4 zoom navigation

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#c4-zoom-navigation]
```

> No switch gates these (local ADR 0046). Each has its cases written
> inline until a journey proves it.

### Requirement: The architecture panel is always the architecture surface

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.The_pane_is_one_surface_rather_than_tabs, unit:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.The_surface_opens_on_the_context_view_and_its_hint_is_dismissed_per_user, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.The_surface_opens_on_the_model_with_the_header_the_bar_and_the_left_navigation, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookPaneChapterNavigationTests.The_architecture_section_has_no_menu_of_the_pane_and_opens_the_chapter_in_the_surface, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.It_opens_on_the_system_context_view_with_the_hint_naming_the_ways_to_move, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.A_reader_who_dismissed_the_hint_sees_the_view_alone, unit:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.With_no_workspace_on_disk_the_surface_is_the_chapters_alone]
```

The system SHALL always show the architecture panel as one surface, with the pane's own architecture menu stood down, open it on the System context view when the repository has a C4 model and on its chapters alone when it has none, and show a dismissable hint naming the ways to move the first time it opens.

#### Scenario: A model to draw

- **Given** the repository has a C4 model
- **When** the reader opens the architecture panel
- **Then** it shows the zoom bar, a left navigation headed by a find field, and the diagram, with no tabs and no menu of the pane beside them

#### Scenario: No model to draw

- **Given** the repository has no C4 model
- **When** the reader opens the architecture panel
- **Then** the surface shows its chapters alone, with no picture

#### Scenario: First opening

- **Given** the reader has never opened the surface
- **When** they open it
- **Then** it shows the System context view and a hint naming zoom in, zoom out, jump and sideways

#### Scenario: The hint once dismissed

- **Given** the reader dismissed the hint
- **When** they open the surface again
- **Then** the System context view shows with no hint

### Requirement: The zoom bar names each level's element

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomNavigationTests, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.The_bar_rings_the_current_step_and_greys_the_steps_waiting_on_a_selection, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.The_also_links_open_the_landscape_dynamic_and_deployment_views]
```

The system SHALL head the surface with a zoom bar of the steps 1 Context, 2 Containers, 3 Components and 4 Code, each showing the element its level is about, a deeper step greyed with "pick a container" or "pick a component" until an element filling it is selected, and Landscape, Dynamic and Deployment beside it under "Also".

#### Scenario: On the context view

- **Given** the surface shows the System context view of Prompt Backlog
- **When** nothing is selected
- **Then** the bar reads 1 Context Prompt Backlog, 2 Containers Prompt Backlog, 3 Components greyed "pick a container" and 4 Code greyed "pick a component"

#### Scenario: A container selected

- **Given** the surface shows the Containers view
- **When** the reader selects Desktop App
- **Then** step 3 reads Components Desktop App and can be picked, and step 4 still reads "pick a component"

#### Scenario: The supplementary views

- **Given** the surface is open on any level
- **When** the reader looks beside the zoom bar
- **Then** Landscape, Dynamic and Deployment are offered under "Also" and none of them is a numbered step

### Requirement: Zooming moves one level and keeps the selection

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Zooming_into_the_system_opens_its_containers, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Selecting_a_container_fills_step_three_which_then_opens_its_components, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Backspace_out_of_the_components_opens_the_containers_with_that_container_selected, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.An_earlier_step_zooms_out_with_the_element_zoomed_out_of_selected, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Step_two_from_the_code_level_opens_the_containers_with_the_container_selected, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Zooming_into_an_element_with_nothing_deeper_selects_it_and_opens_nothing, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Only_cards_with_a_deeper_view_carry_a_zoom_in_chip]
```

The system SHALL zoom into a drillable element on a double-click, on its "Zoom in" chip, or on Enter while it has focus, and zoom out on an earlier zoom bar step or on Backspace while the diagram has focus, keeping the element zoomed out of selected and taking neither key outside the focused diagram.

#### Scenario: Zoom in by double-click

- **Given** the System context view shows Prompt Backlog with a Zoom in chip
- **When** the reader double-clicks Prompt Backlog
- **Then** the Containers view of Prompt Backlog opens

#### Scenario: Zoom in by keyboard

- **Given** Desktop App has focus on the Containers view
- **When** the reader presses Enter
- **Then** the Components view of Desktop App opens

#### Scenario: Zoom out keeps the selection

- **Given** the Components view of Desktop App is open
- **When** the reader presses Backspace with the diagram focused
- **Then** the Containers view opens with Desktop App selected

#### Scenario: Zoom out from the bar

- **Given** the Code view of the Devbook component is open
- **When** the reader picks step 2 Containers in the zoom bar
- **Then** the Containers view opens with Desktop App selected

#### Scenario: Keys outside the diagram

- **Given** the surface is open and the find field has focus
- **When** the reader presses Backspace or Enter
- **Then** the field takes the key and the view does not change

#### Scenario: An element with no deeper view

- **Given** the Containers view shows Cloud Database, which has no components view
- **When** the reader double-clicks it
- **Then** it is selected, no view opens, and it shows no Zoom in chip

### Requirement: A selected element opens its inspector

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4ElementInspectorTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.C4ElementInspectionTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookPanelTests.The_surface_inspector_lists_the_records_and_opens_one_in_the_surface]
```

The system SHALL show, for the selected element, its kind, description and technology, the arc42 chapters and no other folder's that document a view showing it, the ADRs that name it and the TDRs that name it or, on a container, one of its components (a proposed ADR marked as proposed, a TDR with its severity and lifecycle, a component's TDR marked with the component, each opening on the surface in place of the view), and a zoom-in button only when a deeper view of it exists.

#### Scenario: A container with records

- **Given** the Containers view is open
- **When** the reader selects Desktop App
- **Then** the inspector reads Container, its description and .NET MAUI Blazor Hybrid, lists the arc42 chapters, ADRs and TDRs that name it, and offers to open its components

#### Scenario: Debt on a component of the container

- **Given** one TDR names the Devbook component of Desktop App and none names Desktop App
- **When** the reader selects Desktop App on the Containers view
- **Then** the Technical debt section lists that TDR marked "On component Devbook"

#### Scenario: A chapter of another folder against the view

- **Given** the views map lists the domain's context map against the Containers view
- **When** the reader selects Desktop App
- **Then** "Documented in arc42" lists the arc42 chapters only

#### Scenario: An element with nothing deeper

- **Given** the Containers view is open
- **When** the reader selects Cloud Database
- **Then** the inspector shows its kind, description and technology and offers no zoom-in button

#### Scenario: An element no record names

- **Given** the Containers view is open and no ADR or TDR names Cloud Database
- **When** the reader selects Cloud Database
- **Then** the Decisions and Technical debt sections each say that nothing names it

#### Scenario: Opening a record

- **Given** Desktop App is selected and its inspector lists a proposed ADR
- **When** the reader picks that ADR
- **Then** the ADR opens on the surface beside the decision log, in place of the view

### Requirement: An overlay counts the records on each card

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4RecordOverlayTests]
```

The system SHALL offer an overlay switch of None, Decisions and Debt that puts the count of ADRs, or of open TDRs, naming an element on its card, draws a card that open TDRs name on the error surface, counts under the diagram the records that name only elements below the view, and shows the open TDRs that name no element in a cross-cutting tray while Debt is chosen.

#### Scenario: Decisions

- **Given** the Containers view is open with the overlay at None
- **When** the reader chooses Decisions
- **Then** each card named by an ADR shows its count of ADRs, and no card shows a TDR count

#### Scenario: Debt with a cross-cutting record

- **Given** one TDR names the Devbook component and two TDRs name no element
- **When** the reader chooses Debt on the Components view of Desktop App
- **Then** the Devbook card reads 1 TDR on the error surface and the cross-cutting tray lists the other two

#### Scenario: Records below the view

- **Given** one ADR names only the Shell component of Desktop App
- **When** the reader chooses Decisions on the Containers view
- **Then** no card counts that ADR, and the line under the diagram says 1 ADR links only to elements below it

### Requirement: Code is drawn from the source on demand

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.C4DevbookCodeTests, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeViewTests, unit:dotnet:Backlog.UI.Components.UnitTests.C4CodeLensTests, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Zooming_into_a_component_with_code_opens_its_code_level, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Opening_the_code_level_again_reads_it_again, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.A_component_without_code_keeps_step_four_grey, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomExplorerTests.Only_a_component_with_code_carries_a_zoom_in_chip]
```

The system SHALL draw the Code level of a component from the source in the folders its building block names in `code` when it is opened, never from an authored diagram, through a lens — Domain, a tab per aggregate root; Application, a tab per namespace; or Everything — at a detail of Names, Public or All.

#### Scenario: A component with a code link

- **Given** `building-blocks/devbook.md` names `src/Modules/Devbook/Backlog.Modules.Devbook.Adapters` in `code` for the Devbook component
- **When** the reader zooms into Devbook
- **Then** the Code view lists that project's types with their members, read from the source as it is now

#### Scenario: The lens it opens on

- **Given** a component whose types' base lists name `IAggregateRoot`, `IEntity` or `IValueObject`, and another whose types name none of them
- **When** the reader opens the Code level of each
- **Then** the first opens on the Domain lens at its first aggregate root's tab, the second on the Application lens, and neither on Everything

#### Scenario: The source changed

- **Given** a public type was added to `Backlog.Modules.Devbook.Adapters` since the Code view was last opened
- **When** the reader opens the Code view of Devbook again, under the lens and tab that hold it
- **Then** the new type is shown; a type that is not public, or is nested, shows under the All detail

#### Scenario: A component with no code link

- **Given** the Inbox component has no code link
- **When** the reader selects it
- **Then** step 4 stays greyed and Inbox shows no Zoom in chip

### Requirement: The supplementary views move in their own way

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.C4DynamicPlaybackTests, unit:dotnet:Backlog.UI.Components.UnitTests.C4ZoomDeploymentTests, unit:dotnet:Backlog.UI.Components.UnitTests.C4GroupBandExplorerTests.The_zoom_tab_draws_the_groups_as_bands]
```

The system SHALL play a dynamic view one numbered step at a time, switch a deployment view between its environments from one switch with another environment drawn as a dashed door into its own view, show a selected deployment node's description, technology and the container instances it runs, each opening the container view, and draw the landscape's DSL groups as bands.

#### Scenario: Stepping a dynamic view

- **Given** the dynamic view "Capture → issue" shows step 3 of 5
- **When** the reader steps forward
- **Then** step 4 is drawn as the current step and the other steps are drawn as not current

#### Scenario: Another environment

- **Given** the Local machine deployment view is open
- **When** the reader opens the dashed Azure door
- **Then** the deployment view switches to the Azure environment

#### Scenario: A deployment node

- **Given** the Local machine deployment view is open
- **When** the reader selects the MSIX package node
- **Then** the inspector shows its description and MSIX, lists Desktop App as the container instance it runs, and Show in containers opens the Containers view with Desktop App selected

#### Scenario: Landscape groups

- **Given** the DSL groups its external systems as Capture sources, Work tracking and Operations
- **When** the reader opens Landscape
- **Then** each group is drawn as a band holding its systems

### Requirement: Records and chapters show where they land in the model

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.Decisions_opens_the_decisions_chapter_beside_the_decision_log_and_a_record_shows_where_it_lands, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.A_chapter_opens_inside_the_surface_with_its_list_and_its_links_and_Back_returns_to_the_model, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42SurfaceTests.An_embedded_view_opens_in_the_picture_and_says_the_C4_model, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_record_marks_what_it_decides_and_touches, unit:dotnet:Backlog.Desktop.UI.UnitTests.Arc42DevbookPanelTests.A_decision_record_shows_its_decision_chain, unit:dotnet:Backlog.Desktop.UI.UnitTests.C4ChapterViewsTests.A_fence_that_disagrees_with_the_model_lists_what_each_has_alone]
```

The system SHALL show beside an ADR or a TDR opened on the surface where it lands on the container view and its decision chain, and for an arc42 chapter draw each view it documents, flagging for a view drawn under a section with its own C4 mermaid fence the elements in the model but not in the fence, and those in the fence but not in the model.

#### Scenario: A decision record

- **Given** ADR 0005 names Cloud Service and Cloud Database
- **When** the reader opens ADR 0005 on the surface
- **Then** a container view beside it marks the elements it decides and touches, and its chain shows what it builds on and what builds on it

#### Scenario: A chapter that embeds its view

- **Given** chapter 05 embeds the Containers view as `![…](c4:container-view)`
- **When** the reader opens chapter 05 on the surface
- **Then** the Containers view is drawn where the embed sits, and nothing is flagged

#### Scenario: A chapter and the model disagree

- **Given** a chapter section that `_c4/references.json` maps to the Containers view draws a C4 mermaid fence holding Attachments, which the model lacks
- **When** the reader opens that chapter on the surface
- **Then** the Containers view is drawn under that section and flags Attachments as in the fence but not in the model

### Requirement: The decision log filters by status

```meta
type: requirement
```

The system SHALL head the decision log with an All, Accepted and Proposed filter, each with its count, Accepted keeping the decisions in force and every record that states no status.

#### Scenario: A record with no status

- **Given** three decisions, one proposed, one accepted and one stating no status
- **When** the reader picks Accepted
- **Then** two decisions are listed, and the filter reads Accepted 2

## Technology view

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#technology-view]
```

> The agreed design is the artifact <https://claude.ai/artifact/D5xzbYTojBsrWQwaN89QBK>.

### Requirement: Five views replace the Atlas and Layers tabs

```meta
type: requirement
```

The system SHALL show the Technology area as five views, Overview, Dependencies, Complexity, Clusters and Type lenses, switched from one tab bar, with no Atlas or Layers tab.

#### Scenario: Opening the Technology area

- **Given** a repository whose devbook has a technology folder
- **When** the reader opens the Technology area
- **Then** one tab bar offers Overview, Dependencies, Complexity, Clusters and Type lenses
- **And** neither an Atlas nor a Layers tab is offered

### Requirement: The selection is shared across the views

```meta
type: requirement
```

The system SHALL keep the technology selected in one Technology view selected when the reader switches to another.

#### Scenario: From Overview to Dependencies

- **Given** ASP.NET Core is selected in Overview
- **When** the reader switches to Dependencies
- **Then** Dependencies shows ASP.NET Core in focus

#### Scenario: From Clusters back to Overview

- **Given** the reader picked Playwright in Clusters
- **When** the reader switches to Overview
- **Then** the inspector shows Playwright

### Requirement: Used by counts the direct users

```meta
type: requirement
```

The system SHALL show as a technology's Used by the number of technologies whose `depends-on` names it.

#### Scenario: A technology three others sit on

- **Given** Razor Components, Blazor Server and ASP.NET Core are the only technologies whose `depends-on` names C# Language
- **When** the reader selects C# Language
- **Then** Used by reads 3

#### Scenario: A leaf

- **Given** no technology's `depends-on` names Playwright
- **When** the reader selects Playwright
- **Then** Used by reads 0 and the inspector says nothing depends on it

### Requirement: Breaks if it changes counts the users transitively

```meta
type: requirement
```

The system SHALL show as a technology's Breaks if it changes the number of technologies that reach it through `depends-on` at any distance, each counted once.

#### Scenario: A user reached two ways

- **Given** Blazor Server depends on Razor Components and on ASP.NET Core, and Razor Components depends on ASP.NET Core
- **And** nothing else depends on any of them
- **When** the reader selects ASP.NET Core
- **Then** Breaks if it changes reads 2

### Requirement: Rests on counts the depends-on transitively

```meta
type: requirement
```

The system SHALL show as a technology's Rests on the number of technologies it reaches through `depends-on` at any distance, each counted once.

#### Scenario: A framework three deep

- **Given** Razor Components depends on ASP.NET Core and C# Language, ASP.NET Core on .NET Runtime and C# Language, and C# Language on .NET Runtime
- **When** the reader selects Razor Components
- **Then** Rests on reads 3

#### Scenario: A foundation

- **Given** .NET Runtime declares no `depends-on`
- **When** the reader selects .NET Runtime
- **Then** Rests on reads 0 and the inspector says it sits on nothing

### Requirement: Depth is the longest chain to a foundation

```meta
type: requirement
```

The system SHALL show as a technology's Depth the number of hops in the longest `depends-on` chain from it to a technology with no `depends-on`.

#### Scenario: The longest of two paths

- **Given** ASP.NET Core depends on .NET Runtime directly and through C# Language
- **When** the reader selects ASP.NET Core
- **Then** Depth reads 2

### Requirement: Complexity is rests on plus depth, banded

```meta
type: requirement
```

The system SHALL show as a technology's Complexity its Rests on plus its Depth, banded Low below 6, Medium from 6 to 9 and High from 10.

#### Scenario: Low

- **Given** ASP.NET Core rests on 2 technologies at a depth of 2
- **When** the reader selects ASP.NET Core
- **Then** Complexity reads 4, Low

#### Scenario: Medium at the lower edge

- **Given** Razor Components rests on 3 technologies at a depth of 3
- **When** the reader selects Razor Components
- **Then** Complexity reads 6, Medium

#### Scenario: High at the lower edge

- **Given** a technology rests on 6 technologies at a depth of 4
- **When** the reader selects it
- **Then** Complexity reads 10, High

### Requirement: Colour follows the type family

```meta
type: requirement
```

The system SHALL colour each technology in the Technology views by its type's family: framework; platform; runtime; language and package; library, tool and plugin; skill; agent, service and format; protocol.

#### Scenario: Two types of one family

- **Given** a technology of type `tool` and one of type `plugin`
- **When** the reader opens Clusters
- **Then** both are drawn in the colour of the library, tool and plugin family

#### Scenario: Two families

- **Given** a technology of type `skill` and one of type `agent`
- **When** the reader opens Clusters
- **Then** they are drawn in two different colours

### Requirement: A technology not yet adopted is drawn hollow

```meta
type: requirement
```

The system SHALL draw a technology whose status is not `adopted` hollow in every Technology view that draws it, and an `adopted` one filled.

#### Scenario: A candidate beside an adopted choice

- **Given** Background Workers is `candidate` and .NET Runtime is `adopted`
- **When** the reader opens Clusters
- **Then** Background Workers is drawn hollow and .NET Runtime filled

### Requirement: The inspector opens on status, sits on and used by

```meta
type: requirement
```

The system SHALL open the inspector of every selected technology, whatever its type, on its status, what it sits on and what uses it, with the section its type chooses below them.

#### Scenario: A package

- **Given** the reader selects a technology of type `package`
- **When** the inspector opens
- **Then** it shows status, sits on and used by first, and the package section below them

#### Scenario: A type with no section of its own

- **Given** the reader selects a technology of type `protocol`
- **When** the inspector opens
- **Then** it shows status, sits on and used by

### Requirement: A lens shows only what the chapter and the graph record

```meta
type: requirement
```

The system SHALL fill a type lens only from the technology chapter's metadata and the graph, and leave out each fact the chapter does not record.

#### Scenario: A package with a version

- **Given** a package chapter declares `version: "2.2.0"`
- **When** the reader opens its lens
- **Then** the lens shows version 2.2.0

#### Scenario: A package with no version

- **Given** a package chapter declares no `version`
- **When** the reader opens its lens
- **Then** the lens shows no version line, neither empty nor a placeholder

#### Scenario: Alternatives

- **Given** the GitHub CLI chapter declares `alternatives: ["Octokit.NET", "raw REST calls"]`
- **When** the reader opens its lens
- **Then** the lens names Octokit.NET and raw REST calls as the alternatives

### Requirement: Status is changed from the inspector

```meta
type: requirement
```

The system SHALL let the reader change a technology's status from the inspector and write the new status into that technology's chapter in its layer file.

#### Scenario: Adopting a trial

- **Given** Azure Cosmos DB is `trial` in `.devbook/tech/cloud.md`
- **When** the reader sets its status to `adopted` in the inspector
- **Then** the Azure Cosmos DB chapter in `cloud.md` reads `status: adopted`
- **And** the views draw it filled

#### Scenario: A source that cannot be written

- **Given** the pane reads a branch snapshot
- **When** the reader opens the inspector
- **Then** the status is shown and cannot be changed

### Requirement: Every drawn technology is a button

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.A_dot_on_All_layers_is_a_button_that_selects_its_technology_and_opens_its_layer]
```

The system SHALL draw each technology on the Clusters map and the Complexity scatter as a button that selects it.

#### Scenario: Pressing a point

- **Given** the reader opens Complexity
- **When** the reader presses the point for .NET Runtime
- **Then** .NET Runtime is selected

#### Scenario: Tabbing to a technology

- **Given** the reader opens a layer in Clusters
- **When** the reader tabs to one of its technologies and presses Enter
- **Then** that technology is selected

#### Scenario: A dot on All layers

- **Given** the reader opens Clusters on All layers
- **When** the reader moves to bUnit's dot in the Testing cluster and presses Enter
- **Then** bUnit is selected

### Requirement: Every pointer view has a list companion

```meta
type: requirement
```

The system SHALL pair each Technology view a pointer operates with a list or table on screen that selects the same technologies and shares its selection.

#### Scenario: Selecting from the companion

- **Given** the reader opens Complexity
- **When** the reader picks .NET Runtime from its list with the keyboard
- **Then** the point for .NET Runtime is shown selected

#### Scenario: Selecting from the picture

- **Given** the reader opens Clusters
- **When** the reader presses SQLite on the map
- **Then** SQLite is the selected row of the companion list

### Requirement: A technology naming itself is not its own user

```meta
type: requirement
```

The system SHALL leave a technology out of its own Used by, Breaks if it changes and Rests on when its `depends-on` names itself.

#### Scenario: A self-reference

- **Given** Playwright's `depends-on` names Playwright and .NET Runtime, .NET Runtime declares no `depends-on`, and no other technology names Playwright
- **When** the reader selects Playwright
- **Then** Used by reads 0 and Rests on reads 1

### Requirement: The members of a cycle share one depth

```meta
type: requirement
```

The system SHALL give every member of a `depends-on` cycle the depth of the longest chain leaving it, count no hop between members, and end every walk at a technology it already visited.

#### Scenario: Two technologies naming each other

- **Given** Razor Components depends on Blazor Server, Blazor Server on Razor Components and on .NET Runtime, and .NET Runtime on nothing
- **When** the reader selects Razor Components and then Blazor Server
- **Then** each reads Depth 1 and Rests on 2
- **And** the Technology area stays responsive

### Requirement: A technology from another folder is measured, not counted

```meta
type: requirement
```

The system SHALL count another devbook folder's chapter that a technology's `depends-on` names in the measures, and leave it out of the folder's per-type, per-family and per-status counts, the Complexity scatter and the Clusters map.

#### Scenario: A depends-on into another folder

- **Given** Blazor Server's `depends-on` names .NET Runtime and a chapter of `.devbook/arc42/`, and .NET Runtime declares no `depends-on`
- **When** the reader selects Blazor Server
- **Then** Rests on reads 2
- **And** the Overview's type and status counts leave the `arc42/` chapter out
- **And** neither the Complexity scatter nor the Clusters map draws it

### Requirement: The Complexity quadrants split at 3.5 and 4.5

```meta
type: requirement
```

The system SHALL place a technology on the Complexity scatter in Hubs at used by 4 or more and rests on 5 or more, in Foundations at used by 4 or more and rests on 4 or fewer, in Deep leaves at used by 3 or fewer and rests on 5 or more, and in Leaves otherwise, and show each quadrant's name with its one line.

#### Scenario: Each side of each split

- **Given** .NET Runtime is used by 4 and rests on 0, Razor Components is used by 3 and rests on 5, Blazor Server is used by 4 and rests on 5, and Playwright is used by 3 and rests on 4
- **When** the reader opens Complexity
- **Then** .NET Runtime is in Foundations, Razor Components in Deep leaves, Blazor Server in Hubs and Playwright in Leaves

#### Scenario: The quadrant lines

- **Given** every quadrant holds a technology
- **When** the reader opens Complexity
- **Then** Foundations reads "Load-bearing. Upgrade on purpose, never in passing." and Leaves reads "Cheap to change or replace."

#### Scenario: An empty quadrant

- **Given** no technology is used by 4 or more and rests on 5 or more
- **When** the reader opens Complexity
- **Then** the Hubs line ends "None today."

### Requirement: The used-by axis is square-root scaled

```meta
type: requirement
```

The system SHALL place a technology across the Complexity scatter at the square root of its used by over that of the axis's end, which is the largest used by and never less than 4.

#### Scenario: Half way across

- **Given** the most-used technology is used by 4
- **When** the reader opens Complexity
- **Then** a technology used by 1 is drawn half way across the plot

### Requirement: Technologies at one place are one point

```meta
type: requirement
```

The system SHALL draw the technologies with the same used by and rests on as one point labelled with every name, and select the next of them each time the point is pressed again.

#### Scenario: Pressing a merged point twice

- **Given** Playwright and SQLite, in that reading order, are each used by 0 and rest on 1
- **When** the reader opens Complexity
- **Then** one point reads "Playwright · SQLite"
- **When** the reader presses it
- **Then** Playwright is selected
- **When** the reader presses it again
- **Then** SQLite is selected

### Requirement: Dependencies shows a technology at its nearest hop

```meta
type: requirement
```

The system SHALL show each technology the Dependencies view reaches once at its nearest hop, marked with every further hop and, from 2 hops, the technology one hop nearer it is reached through.

#### Scenario: Reached at one and two hops

- **Given** ASP.NET Core depends on .NET Runtime directly and through C# Language
- **When** the reader selects ASP.NET Core in Dependencies
- **Then** .NET Runtime shows once, in the 1 hop column, marked "also 2 hops"

#### Scenario: Via

- **Given** Razor Components depends only on ASP.NET Core, and ASP.NET Core on .NET Runtime
- **When** the reader selects Razor Components in Dependencies
- **Then** .NET Runtime shows at 2 hops marked "via ASP.NET Core"

### Requirement: Dependencies groups by hop or by layer

```meta
type: requirement
```

The system SHALL let the reader group the Dependencies cards by hop or by layer.

#### Scenario: Grouping by layer

- **Given** the reader selects ASP.NET Core in Dependencies
- **When** the reader sets Group by to Layer
- **Then** the cards stand in one column per layer, and each card names its hop

### Requirement: At most ten paths to a foundation

```meta
type: requirement
```

The system SHALL list at most 10 paths from the selected technology down to a foundation, say when more exist, and show the longest path running through it.

#### Scenario: More paths than the list holds

- **Given** more than 10 paths lead down from Blazor Server to a foundation
- **When** the reader selects Blazor Server in Dependencies
- **Then** 10 paths are listed with a note that more lead down
- **And** the longest path through Blazor Server is shown below them

### Requirement: Clusters opens on the selection's layer

```meta
type: requirement
```

The system SHALL open Clusters on the selected technology's layer, with that technology in focus, and on All layers when nothing is selected.

#### Scenario: Arriving with a selection

- **Given** SQLite is selected in Overview
- **When** the reader switches to Clusters
- **Then** SQLite's layer is open with SQLite in focus
- **And** the breadcrumb reads All layers, the layer and SQLite

### Requirement: The Clusters trail keeps the last six

```meta
type: requirement
```

The system SHALL keep the last 6 technologies the reader followed in Clusters as a trail, and step back along it with Back.

#### Scenario: A seventh step

- **Given** the reader has followed six technologies in Clusters
- **When** the reader follows a seventh
- **Then** the trail shows the last six, without the first

#### Scenario: Back

- **Given** the trail ends Razor Components, then ASP.NET Core
- **When** the reader presses Back
- **Then** Razor Components is in focus and ends the trail

### Requirement: An open layer groups its technologies by type family

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.An_open_layer_groups_its_pills_by_family_under_a_heading]
```

The system SHALL draw an open layer's technologies in Clusters as one group per type family, each under a heading naming its family, in family order.

#### Scenario: Two families in one layer

- **Given** the Shared layer holds .NET Runtime, a runtime, and Razor Components, a framework
- **When** the reader opens the Shared layer in Clusters
- **Then** a Framework heading over Razor Components comes first
- **And** a Runtime heading over .NET Runtime follows it

### Requirement: Each cluster on All layers is one tab stop

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.Each_cluster_is_one_tab_stop_its_button_first_and_the_browser_roves_it, unit:dotnet:Backlog.UI.Components.UnitTests.RovingButtonsScriptTests.A_roving_group_answers_the_arrows_home_and_end_unmodified_on_its_own_buttons, unit:dotnet:Backlog.UI.Components.UnitTests.RovingButtonsScriptTests.A_roving_group_moves_its_one_stop_and_the_focus_wrapping_and_skipping_disabled]
```

The system SHALL make each cluster on the All layers map one tab stop, its open-layer button then its dots, across which the arrow keys, Home and End move it and wrap at either end.

#### Scenario: Tabbing into a cluster

- **Given** the reader opens Clusters on All layers, and the Desktop cluster holds Blazor and Playwright
- **When** the reader tabs to the Desktop cluster
- **Then** its open-layer button has the focus
- **And** the next Tab leaves the cluster without stopping on Blazor or Playwright

#### Scenario: Moving across the dots

- **Given** the Desktop cluster's open-layer button has the focus
- **When** the reader presses the right arrow, then End, then the right arrow again
- **Then** the focus moves to Blazor, then to Playwright, then back to the open-layer button

### Requirement: A dot on All layers opens its layer on its technology

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.A_dot_on_All_layers_is_a_button_that_selects_its_technology_and_opens_its_layer]
```

The system SHALL open a dot's layer on its technology when the reader presses the dot on All layers, and move the focus to that technology in the breadcrumb.

#### Scenario: Pressing bUnit's dot

- **Given** the reader opens Clusters on All layers
- **When** the reader presses bUnit's dot in the Testing cluster
- **Then** the Testing layer is open with bUnit in focus
- **And** the focus is on bUnit in the breadcrumb

### Requirement: A cluster keeps one tab stop across a re-read

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.TechnologyClustersViewTests.A_dot_keeps_its_own_button_when_a_reread_takes_away_a_technology_before_it, unit:dotnet:Backlog.UI.Components.UnitTests.RovingButtonsScriptTests.A_roving_group_left_without_one_stop_gets_one_back]
```

The system SHALL keep exactly one tab stop in each cluster on All layers when a re-read of the folder changes the cluster's technologies.

#### Scenario: A technology before the stop is taken away

- **Given** the reader has moved the Desktop cluster's stop to Playwright
- **When** a re-read takes Blazor away
- **Then** the stop stays on Playwright

#### Scenario: The technology holding the stop is taken away

- **Given** the reader has moved the Desktop cluster's stop to Playwright
- **When** a re-read takes Playwright away
- **Then** the cluster's open-layer button is its one tab stop

### Requirement: Type lenses shows one card per type in use

```meta
type: requirement
```

The Type lenses board SHALL show one card per type in use, with its lens for the selected technology when of that type, else its most-used technology, and a Lens per type table below.

#### Scenario: The most-used technology of a type

- **Given** no framework is selected, and ASP.NET Core is the framework the most others use
- **When** the reader opens Type lenses
- **Then** the framework card shows ASP.NET Core's lens

#### Scenario: The selected technology's own card

- **Given** Razor Components, a framework, is selected
- **When** the reader opens Type lenses
- **Then** the framework card shows Razor Components' lens

#### Scenario: The lens table

- **Given** the reader opens Type lenses
- **When** the board is drawn
- **Then** a Lens per type table names, for each lens, the types it serves, what it shows and what it reads

### Requirement: The measures need no devbook database

```meta
type: requirement
```

The system SHALL compute every Technology view measure from the layer files' own metadata, so a repository whose devbook database is not built shows the same numbers.

#### Scenario: No database yet

- **Given** a repository whose devbook database has not been built
- **When** the reader opens the Technology area
- **Then** each technology shows the measures its `depends-on` gives

### Requirement: The most complex and the widest stand beside the scatter

```meta
type: requirement
```

The system SHALL list beside the Complexity scatter the six technologies that rest on the most as Most complex, and the five used by the most as Widest blast radius.

#### Scenario: A stack of twenty

- **Given** a stack of twenty technologies
- **When** the reader opens Complexity
- **Then** Most complex lists six and Widest blast radius lists five

## Domain view by unit

```meta
type: requirements
related: [.devbook/domain/devbook/features.md#domain-view-by-unit, .devbook/arc42/adr/0047-the-domain-view-reads-by-unit.md]
```

> The requirements of the Domain area read by unit, behind the
> [New domain view](context.md#new-domain-view) switch (local ADR 0047): the
> Context map, a context's page with its neighbours and its Overview, Domain,
> Features, Requirements, Model, the Glossary and the Brain and task links.

### Requirement: The flag off keeps today's Domain view

```meta
type: requirement
```

The system SHALL show the Domain area exactly as it reads today while the `devbook-domain-view` switch is off.

#### Scenario: A fresh install

- **Given** the `devbook-domain-view` switch has never been changed
- **When** the reader opens the Domain area of a repository's Devbook
- **Then** the Domain area reads as it did before the switch existed

### Requirement: The menu lists the files in reading order

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Lists_an_unsplit_context_as_its_kinds, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Lists_a_split_context_by_kind_in_reading_order]
```

The system SHALL list a bounded context's files in the devbook reading order, one row per file, each row titled by its kind.

#### Scenario: An unsplit context

- **Given** a context holding `context.md`, `domain.md`, `features.md`, `requirements.md` and `model.md`
- **When** the reader opens the context in the Domain view
- **Then** the menu lists the context, Domain, Features, Requirements and Model rows in that order, and the Glossary is in the Domain page's chapter bar

### Requirement: A split file is a child of its kind's row

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Nests_each_split_file_under_its_kind_labelled_by_its_name_without_a_database, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Labels_a_split_row_by_its_heading_from_the_database, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_further_dot_nests_one_level_deeper, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_kind_with_no_base_file_is_a_row_that_only_opens_its_children]
```

The system SHALL list a file named `<kind>.<name>.md` under its kind's row, titled by the file's own heading, and nest each further dot one level deeper.

#### Scenario: A split domain

- **Given** a context holding `domain.md` and `domain.order.md`, whose heading is *Order*
- **When** the reader opens the context in the Domain view
- **Then** the Domain row holds a child row titled *Order*

#### Scenario: Two dots

- **Given** a context holding `domain.order.md` and `domain.order.line.md`, whose heading is *Order line*
- **When** the reader opens the context in the Domain view
- **Then** *Order line* is a child of the *Order* row

### Requirement: A kind's row reads its heading and counts its pages

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_kind_row_counts_the_rows_under_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.A_kind_row_is_labelled_by_its_base_file_s_heading_from_the_database, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.The_assets_folder_draws_no_row_but_another_folder_does, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuTreeViewTests.A_counted_row_shows_its_count_after_its_label]
```

The system SHALL title a kind's row by its base file's heading unless that heading only repeats the context's name, show beside it how many rows it holds, and draw no row for the context's `assets` folder.

#### Scenario: A split context in its own words

- **Given** a context whose `actors.md` is headed *Actoren* and which holds twenty `features.<name>.md` files and an `assets` folder
- **When** the reader opens the context in the Domain view
- **Then** the menu has an *Actoren* row and a Features row showing 20, and no *Assets* row

#### Scenario: A legacy flow file

- **Given** a context holding `flow.md`, headed *Flows*, and `flow.geld-eruit.md`
- **When** the reader opens the context in the Domain view
- **Then** each is a row of its own labelled by its file name, with no count, and neither nests under the other

### Requirement: The rules are the Always true tab

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.An_aggregate_opens_on_about_with_always_true_beside_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.A_domain_file_s_rules_are_its_invariants_file_beside_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.A_split_page_reads_every_rule_of_its_own_invariants_file, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Draws_no_row_for_invariants_dependencies_demo_or_underscore_files]
```

The system SHALL show `domain.<name>.invariants.md` as the Always true tab of the `domain.<name>.md` page and give it no row of its own.

#### Scenario: An aggregate with its rules

- **Given** a context holding `domain.order.md` and `domain.order.invariants.md`
- **When** the reader opens *Order*
- **Then** the page offers the About and Always true tabs, Always true shows the rules, and the menu has no row for the invariants file

### Requirement: A rule is its claim and its proof

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.Each_rule_is_its_claim_marked_by_its_proof, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.Rules_group_by_the_concept_their_enforced_at_names_falling_back_to_the_aggregate, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesTests.Rules_under_a_group_heading_read_as_that_group_and_link_what_it_is_about, unit:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.The_aggregate_s_always_true_tab_lists_its_rules_by_concept_with_their_marks, unit:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.A_written_group_is_a_card_headed_by_its_words_with_what_it_is_about_beside_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.The_tab_counts_the_rules_and_each_mark, unit:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.An_open_rule_says_nobody_has_settled_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.Where_each_rule_is_enforced_shows_only_when_asked, unit:dotnet:Backlog.UI.Components.UnitTests.DomainAlwaysTrueTests.A_shared_grouping_s_rules_show_on_the_base_page]
```

The system SHALL show each rule on Always true as its heading, marked ✓ when its chapter names a test, ○ when it names none and ? when its `Enforced at:` line is `open`, with the rules and each mark counted, in a card per group the invariants chapter writes — headed by its words, with what its `related` names beside them — and, for a rule outside every such group, under the domain concept its `Enforced at:` line names or else under the aggregate, with its first sentence and where it is enforced hidden until the reader asks for them.

#### Scenario: Rules in the groups the chapter writes

- **Given** an *Order* invariants chapter holding a `### How an order moves` heading of `type: invariants`, whose `related` names *Order* and the order lifecycle, with two rules beneath it, one of them `open`
- **When** the reader opens Always true
- **Then** the tab reads *Always true · 2*, the bar counts one rule proved and one open, and both rules sit in one card headed *How an order moves* with *Order lifecycle* linked beside it and *Order* not linked
- **And** the open rule says it is not built until someone decides

#### Scenario: Rules by concept

- **Given** an *Order* aggregate owning *Order Line*, and an invariants chapter holding a rule enforced at `Place()` and one enforced at `OrderLine.SetQuantity()`
- **When** the reader opens Always true
- **Then** the first rule is under *Order* and the second under *Order Line*, and neither shows where it is enforced

#### Scenario: Where each is enforced

- **Given** Always true open on *Order*
- **When** the reader presses *Show where each is enforced*
- **Then** each rule shows its first sentence and its `Enforced at:` line, and pressing it again hides them

#### Scenario: Shared rules on the base page

- **Given** a `domain.md` with a `## Shared Value Objects` grouping holding *Money*, and an invariants chapter about *Money*
- **When** the reader opens the Domain row
- **Then** the chapter bar offers *Shared Value Objects*, and it shows *Money*'s rules

### Requirement: A demo is a button on its page

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDemoTests.The_Features_page_shows_a_Demo_button_that_shows_its_demo_with_the_places_its_chapters_name, unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Draws_no_row_for_invariants_dependencies_demo_or_underscore_files]
```

The system SHALL offer a `*.demo.html` file as a Demo button on the page it belongs to and give it no row of its own.

#### Scenario: A page with a demo

- **Given** a context holding `features.md` and `features.demo.html`
- **When** the reader opens Features
- **Then** the page offers a Demo button, and the menu has no row for the demo

### Requirement: Dependencies are the neighbours atop the context's page

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.Neighbours_reads_dependencies_md_into_listens_to_listen_to_and_hand_in_hand, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.A_context_without_dependencies_md_reads_its_own_Dependencies_chapter, unit:dotnet:Backlog.UI.Components.UnitTests.DomainNeighboursTests, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_board_groups_the_neighbours_and_dashes_an_external_system, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_page_opens_with_its_title_and_tags_each_card, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.The_middle_cards_summary_is_the_subdomain_type_the_host_element_and_the_status]
```

The system SHALL show a context's `dependencies.md` as the neighbours at the top of the context's page, each relation worded by the first sentence of its table's "Why" or "What it relies on" column cut to a short phrase, the whole sentence on hover, and give the file no row of its own. A neighbour stands by the way information goes: the ones that supply the context on the left as what it listens to, the ones it supplies on the right as who listens to it, read from the pattern's role mark — *(Inbox = supplier)*, *(Work = customer)* — and, where a row has none, from its table, outbound on the left and inbound on the right. Its Partnership neighbours stand below as hand in hand, and on neither side. A neighbour that is not one of the domain's contexts is a dashed card, and outside systems on one side that share a contract are one card. No card names the relationship's pattern. The middle card names the context over its subdomain, deployment and status, *Core · module · draft*, each left out when the chapters do not give it. A context that keeps its tables in a `## Dependencies` chapter of `context.md` reads the same.

#### Scenario: Each neighbour stands where its information goes

- **Given** a context whose `dependencies.md` lists Inbox as an inbound dependent with *(Inbox = supplier)*, Productivity as an outbound dependency with *(Work = supplier)*, and Roadmap Planning both as an outbound Customer/Supplier and as an inbound Partnership
- **When** the reader opens the context
- **Then** Inbox stands on the left, Productivity on the right, and Roadmap Planning only under hand in hand

#### Scenario: A context with neighbours

- **Given** a context whose `dependencies.md` lists Tasks with the Why *Notes link to and embed tasks*
- **When** the reader opens the context
- **Then** Tasks is listed with *Notes link to and embed tasks*, and the menu has no row for `dependencies.md`

#### Scenario: A partner and an outside system

- **Given** a context whose `dependencies.md` lists Devbook as a Partnership and *GitHub (external)* as an outbound ACL
- **When** the reader opens the context
- **Then** Devbook stands under hand in hand, GitHub is a dashed card on the left, and neither card says *Partnership* or *ACL*

#### Scenario: The middle card's line

- **Given** a core context whose `context.md` states `deployment: module` and whose status is `draft`
- **When** the reader opens the context
- **Then** the middle card reads *Core · module · draft* under its name

### Requirement: A context is one page however it is reached

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_page_opens_on_the_neighbours_with_the_Overview_below_and_no_tabs, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_middle_card_draws_no_Overview_link_on_the_context_page, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.A_dependencies_path_opens_the_same_one_page, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextMapPageTests.Picking_a_card_opens_that_contexts_one_page_as_the_menu_does]
```

The system SHALL show a bounded context as one page with no tabs, whichever way the reader reached it — a Context map card, a related link to its `context.md`, a link to its `dependencies.md`, or its menu row. The page opens on the context's neighbours and shows its Overview below them.

#### Scenario: From the map and from the menu

- **Given** a domain folder whose context map names Tasks
- **When** the reader picks the Tasks card on the Context map, and later picks the Tasks row in the menu
- **Then** both open the same Tasks page, its neighbours first and its Overview below, with no tab to choose

#### Scenario: From a link to the dependencies

- **Given** a chapter that links to `tasks/dependencies.md`
- **When** the reader follows the link
- **Then** the Tasks page opens as its menu row opens it, and the menu selects the Tasks row

### Requirement: Overview is the context's boundary

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.A_context_row_opens_on_its_neighbours_with_the_boundary_counts_proof_and_flags_below, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.An_outside_answer_a_tile_a_gate_and_a_lens_each_follow_their_reference, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_invariants_card_opens_its_units_Always_true_tab, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.How_settled_is_left_out_when_no_chapter_states_a_status, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.A_diagram_in_the_boundary_is_drawn_in_the_lifecycle_style, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.Every_diagram_in_the_repository_context_files_is_drawn_in_the_lifecycle_style, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.A_context_raising_events_offers_Events_after_Model, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.A_context_raising_no_event_offers_no_Events, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextPageTests.The_Events_lens_opens_Model_on_Events, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_proof_cards_speak_of_promises_and_guarantees_linked_to_a_test, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextViewTests.The_host_badge_is_the_element_context_md_names_in_c4, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.Any_linked_test_proves_a_requirement_or_an_invariant_whatever_its_level, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.Model_names_its_aggregate_with_the_article_it_reads_with, unit:dotnet:Backlog.UI.Components.UnitTests.DomainContextOverviewTests.Model_asks_about_it_when_the_context_has_no_single_aggregate]
```

The system SHALL show, below a context's neighbours, an Overview of the context's subdomain, deployment — the chapter's own word with its first letter raised — and status, its name, and the prose above the first chapter of its `context.md` as a lead, an Inside card and an Outside card. Each question the Outside card asks links to the contexts its sentence says answer it. Below them the Overview shows its domain and feature chapters counted per kind, each count opening its first unit, and its requirements and invariants as two cards, *N promises · M scenarios* and *N guarantees · M open*, each saying *n of m linked to a test*, a test of any level counting. Where any of its chapters states a `rating` or a `status`, it also shows its chapters per rating or status as one bar; a devbook past devbook contract 38 states none, and the bar is left out. It shows its feature flags and settings with the features each gates, the context's other pages with the question each answers, and Events as a page of its own when the context has a `model.md` and raises a domain event. Model's question is only what the context is made of, naming its aggregate when it has exactly one — *What is a task made of?* — and *What is it made of?* otherwise. A state diagram, flowchart or sequence in the boundary's prose SHALL be drawn in the lifecycle's own style, not as Mermaid.

#### Scenario: A context's Overview

- **Given** a context whose `context.md` holds the feature flag `github-integration` and whose `requirements.md` holds two requirements, one with `tests`
- **When** the reader opens the context
- **Then** the Overview stands below the neighbours, its Requirements card reads *2 promises* and *1 of 2 linked to a test*, Requirements is among its pages, and `github-integration` is among its switches

#### Scenario: Proof at any level

- **Given** a context whose requirement names a unit test and whose invariant names an end-to-end test
- **When** the reader opens the context
- **Then** both cards count their chapter as linked to a test

#### Scenario: A deployment in the chapter's word

- **Given** a context whose `context.md` states `deployment: library`
- **When** the reader opens the context
- **Then** the Overview's deployment badge reads *Library*

#### Scenario: Model names the one aggregate

- **Given** a context whose only aggregate is *Inbox Item* and which raises a domain event
- **When** the reader opens the context
- **Then** Model asks *What is an inbox item made of?*, and Events asks what it tells other contexts

### Requirement: Underscore files stay hidden

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DevbookMenuDomainUnitsTests.Draws_no_row_for_invariants_dependencies_demo_or_underscore_files]
```

The system SHALL list no file or folder whose name starts with `_`.

#### Scenario: Generated renders

- **Given** a context holding an `_archify` folder
- **When** the reader opens the context in the Domain view
- **Then** no row names `_archify` or a file inside it

### Requirement: Any other file opens as written

```meta
type: requirement
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.Actors_opens_as_written_with_its_title_lead_chapters_and_related_links, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.Skills_and_a_page_the_convention_does_not_name_open_as_written, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.Following_a_related_link_opens_its_page, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFilePageTests.No_selection_still_shows_the_placeholder, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewUnitTests.A_row_opens_the_page_for_its_file_kind, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFilePageTests]
```

The system SHALL open a file the Domain view has no page of its own for — `actors.md`, `skills.md`, a page a context adds, a legacy `index.md` — as the file as written: its kind and status above its title, the prose before its first chapter as the lead, its `related` as links to follow, and each chapter under its heading with its markdown and, where it states one, its own `related`. Following a link opens the page it names. The placeholder is left for no selection.

#### Scenario: An actors file

- **Given** a context whose `actors.md` is titled *Who works with tasks*, leads with one quoted paragraph, names `domain.md` in its `related`, and holds the chapters *Planner* and *Doer*
- **When** the reader picks its row
- **Then** the page shows *Who works with tasks*, the lead, *Planner* and *Doer* with their text, and a link to `domain.md`, and following that link opens the Domain page

### Requirement: An unsplit domain picks its units in the page

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.An_unsplit_file_offers_its_units_in_a_chapter_bar_led_by_their_kind, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_split_file_opens_on_its_one_unit_without_a_bar, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitsTests.The_chapter_bar_offers_aggregates_services_and_the_glossary_in_file_order]
```

The system SHALL offer an unsplit `domain.md`'s aggregates, domain services and Glossary as a chapter bar inside the Domain page.

#### Scenario: One domain file

- **Given** a context whose only domain file is `domain.md`, holding the aggregates *Knowledge Note* and *Remark* and the domain service *Cross-Linking*
- **When** the reader opens Domain
- **Then** the page's chapter bar offers *Knowledge Note*, *Remark*, *Cross-Linking* and Glossary, and picking *Remark* shows that aggregate

### Requirement: Wording is the chapters' own

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_summary_is_the_features_first_sentence, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_is_a_summary_of_the_chapter_not_its_prose, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitSummaryTests.A_summary_leaves_a_closing_list_of_fields_to_model]
```

The system SHALL title each row and page with the heading as written, and summarize a unit with its chapter's first sentence, read as far as the colon when it closes on a list of fields.

#### Scenario: A summary

- **Given** a feature titled *Knowledge capture* whose first sentence is *Store notes as markdown.*
- **When** the reader opens Features
- **Then** the feature is listed as *Knowledge capture* with the summary *Store notes as markdown.*

### Requirement: Technical detail is on Model only

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_reads_cards_values_and_events_in_words_and_no_field, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_service_page_is_its_summary_and_never_how_it_is_invoked, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Fields_groups_each_class_and_carries_the_notes_and_how_the_services_run]
```

The system SHALL show field types, invocation semantics and event payloads on the Model page only.

#### Scenario: An aggregate's About tab

- **Given** an aggregate whose `model.md` lists its fields with their types
- **When** the reader opens the aggregate's About tab
- **Then** the tab names no field type, and the Model page's Fields tab does

#### Scenario: A domain service's page

- **Given** a domain service whose chapter says it is called synchronously by the use case that completes the task
- **When** the reader opens the service in the chapter bar
- **Then** the page shows its first sentence and what it is held to, and says nothing of how it is invoked

### Requirement: Model draws the aggregate's boundary

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.The_page_opens_on_Diagram_with_Fields_and_Events_beside_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.An_arranged_fence_draws_the_band_its_parts_references_and_services, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_fence_that_does_not_parse_is_drawn_with_mermaid, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.The_root_sits_in_its_band_with_its_composed_parts_and_their_multiplicity, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.The_Model_row_opens_on_Diagram_with_the_aggregate_in_its_band, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Diagram_is_headed_by_the_root_and_draws_its_parts_as_a_tree_around_its_card, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.All_fields_on_the_root_card_opens_Fields, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.Each_type_the_root_names_by_id_sits_outside_the_band_once, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.A_part_s_own_ids_are_the_part_s_detail_not_the_aggregate_s_references, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.An_id_points_at_the_chapter_whose_alias_or_heading_names_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.A_class_no_band_holds_is_drawn_outside_every_aggregate, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_class_no_aggregate_holds_is_a_card_outside_every_band, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelArrangementTests.Every_model_in_this_repository_arranges, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_service_card_on_Diagram_says_what_calls_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_service_is_captioned_by_the_first_sentence_of_how_it_runs]
```

The system SHALL open a `model.md` or `model.<name>.md` row on a Diagram tab, beside Fields and Events, that draws each aggregate root inside its consistency boundary with its key fields and its composed parts and their multiplicity, places outside the boundary one entry per type the root names by id, places the context's domain services below it, each captioned by what calls it — the first sentence of its chapter's *Invocation semantics:* prose as written, without its full stop — draws a class no aggregate holds as a card outside every boundary, and draws the diagram with mermaid only when it does not parse or names no aggregate root.

#### Scenario: An aggregate with parts and references

- **Given** a `model.md` whose `classDiagram` composes *SubItem* into the aggregate root *Task* as `"0..*"` and draws a dashed line from *Task* to *Task*
- **When** the reader opens Model
- **Then** Diagram is open, *SubItem* sits inside *Task*'s boundary marked `0..*`, and the dashed reference sits outside it

#### Scenario: Each type named by id once

- **Given** a root *Task* with a `List~Id~ depends_on` attribute and a dashed `depends on` line to *Task*, a `repo_ids` attribute, a dashed line to the enumeration *Readiness*, and a part *ProjectionRef* with its own `repo_id`
- **And** a *Repository* entity chapter whose `aliases` hold `repo_ids`
- **When** the reader opens Model
- **Then** outside the boundary sit *Task* by `depends_on` and *Repository* by `repo_ids`, once each, and neither *Readiness* nor *ProjectionRef*'s `repo_id`

#### Scenario: A class no aggregate holds

- **Given** a `model.md` whose `classDiagram` holds the aggregate root *Device*, the value object *OwnerScope* that no root composes, and *TaskChange* with no stereotype
- **When** the reader opens Model
- **Then** Diagram draws *Device* in its boundary and *OwnerScope* and *TaskChange* as cards outside every boundary, *TaskChange* marked as another context's type

#### Scenario: A diagram the view cannot read

- **Given** a `model.md` whose `classDiagram` names no aggregate root
- **When** the reader opens Model
- **Then** Diagram draws the fence with mermaid

#### Scenario: What calls a service

- **Given** a `domain-service` chapter *Occurrence Spawning* whose prose says *Invocation semantics: called when a repeat is ticked. No mediator.*
- **When** the reader opens Model
- **Then** *Occurrence Spawning*'s card on Diagram is captioned *Called when a repeat is ticked*

### Requirement: Fields groups each class's attributes by kind

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelFieldsTests.Attributes_are_grouped_by_kind_in_the_tab_order, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Fields_groups_each_class_and_carries_the_notes_and_how_the_services_run, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Fields_reads_the_model_files_purpose_groups_with_meanings_and_rule_counts, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFieldBoardTests.A_fields_chapter_reads_into_purpose_groups_with_their_question_meanings_and_rule_links, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFieldBoardTests.The_rule_index_counts_the_invariants_under_each_heading, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.Fields_and_Events_read_the_model_notes_and_the_contexts_domain_chapters, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.How_a_service_runs_says_why_it_is_one_and_what_it_raises, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_service_says_why_it_is_one_from_its_because_sentence, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_service_is_looked_up_by_its_own_chapter_and_its_related, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_service_relies_on_the_rules_about_what_it_names_grouped_as_always_true_groups_them, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.How_a_service_runs_says_what_it_relies_on_and_opens_those_rules_in_place]
```

The system SHALL head Model's Fields tab with the aggregate root's kind, its chapter's status and aliases, its name and its chapter's first sentence, and list the root's fields in the purpose groups the model file's `## Fields` chapter writes — each group with the question its first paragraph asks, each field with its type, its meaning and how many invariants its `Rules:` links name, fields no group names under *Other fields* — or, when the model file writes no `## Fields` chapter, grouped by what their types say: dates and times, ids pointing elsewhere, vocabularies and other values, in that order. Beside the groups it SHALL list what the root owns — its entities, value objects, enums with their values and the context's domain services — and beneath them the model file's relationship notes and, under *Domain services · how they run*, a card per domain-service chapter reading **Invocation**, its invocation semantics or that the chapter does not say; **Why a service**, what its *It is a service because …* sentence gives after *because*, to that sentence's end; **Raises**, each event whose raiser it is with its state, said once when they share one; and **Relies on**, the rules about its chapter and what its `related` names, one line per group of a unit's Always true as *Unit · heading (n)*, each opening its rules in place — a row other than Invocation left out where the chapters give nothing for it. A fence with no aggregate root SHALL list each class that holds state with its attributes grouped by kind.

#### Scenario: A task's purpose groups

- **Given** a `model.md` whose `## Fields` chapter has a `### Work state` group asking *Where is the work?* with the bullet `` `status` — The recorded lifecycle state. Rules: `` linking two invariants of `domain.invariants.md`, and whose aggregate root *Task* also has `+Date due_on`
- **When** the reader opens Model and picks Fields
- **Then** *Work state* asks *Where is the work?*, *status* reads *Task Status*, *The recorded lifecycle state.* and *2 rules*, and *due_on* stands under *Other fields* as a *date*

#### Scenario: A task's fields with no Fields chapter

- **Given** a `model.md` with no `## Fields` chapter whose aggregate root *Task* has `+Date due_on`, `+List~Id~ depends_on`, `+TaskStatus status` for an enumeration *TaskStatus*, and `+String title`, and composes *SubItem* as `"0..*"`
- **When** the reader opens Model and picks Fields
- **Then** *due_on* is under Dates and times, *depends_on* under Ids pointing elsewhere, *status* under Vocabularies, *title* under Other values, and *SubItem* is under *Owned by the task* marked `0..*`

#### Scenario: How a service runs

- **Given** a `domain-service` chapter *Occurrence Spawning* whose prose says *Invocation semantics: called synchronously by the use case that completes the task.*
- **When** the reader opens Model and picks Fields
- **Then** *Domain services · how they run* names *Occurrence Spawning* with *Called synchronously by the use case that completes the task.* under Invocation

#### Scenario: Why a service, what it raises and what it relies on

- **Given** a `domain-service` chapter *Projection* that says *It is a service because it spans several downstream artifacts.*, is the raiser of the documented events *TaskProjected* and *TaskCompleted*, and whose `related` names *Order Line*, about which a group of *Order*'s invariants holds two rules
- **When** the reader opens Model and picks Fields
- **Then** *Projection*'s card reads Why a service *It spans several downstream artifacts.*, Raises *TaskProjected · TaskCompleted — documented, not emitted*, and Relies on *Order · Order Line (2)*
- **And** pressing *Order · Order Line (2)* shows the two rules in place, each linking to its row on Always true

### Requirement: Events reads each event as a contract

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_reads_each_event_as_a_contract, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.A_domain_event_reads_as_a_contract, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_says_what_the_context_listens_to, unit:dotnet:Backlog.UI.Components.UnitTests.DomainEventIndexTests.A_context_listens_to_the_published_languages_another_context_supplies, unit:dotnet:Backlog.UI.Components.UnitTests.DomainEventIndexTests.An_event_reads_when_it_fires_who_consumes_it_and_its_payload_as_rows, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.Fields_and_Events_read_the_model_notes_and_the_contexts_domain_chapters, unit:dotnet:Backlog.UI.Components.UnitTests.DomainEventIndexTests.An_event_fires_on_the_moves_a_lifecycle_raises_it_on, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_says_which_move_an_event_would_fire_on, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.An_asked_event_opens_Events_on_its_contract, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.Events_names_each_raiser_with_its_kind, unit:dotnet:Backlog.UI.Components.UnitTests.DomainChapterContractsTests.An_events_raisers_carry_the_kind_of_chapter_they_are, unit:dotnet:Backlog.UI.Components.UnitTests.DomainModelViewTests.A_move_an_event_fires_on_opens_its_lifecycle_on_the_Domain_page, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.A_move_an_event_fires_on_opens_its_lifecycle_on_the_Domain_page, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_lifecycle_the_host_asks_for_takes_focus_on_About]
```

The system SHALL head Model's Events tab *What ‹context› tells other contexts*, list each `domain-event` chapter of the context in an *All events* index with what raises it, when, its consumers and its state, and show the picked event's contract beneath — what raises it, each raiser followed by its kind (*Projection service*, *Task aggregate*), its consumers, its payload and its published-language rules as the chapter writes them — the first event picked until the reader picks another. It SHALL mark an event *Emitted* only when the chapter that raises it says it emits or publishes it and no chapter says it is not emitted yet, and *Documented* otherwise. Where a transition of a `stateDiagram-v2` the context's domain files draw names the event, the contract SHALL end on the moves it fires on, each read *Ready → In progress* from the states' labels, under *Would fire on* while it is documented and *Fires on* once it is emitted, each move opening the Domain page on the unit whose chapter draws that lifecycle, on About, with the lifecycle focused. Under *What ‹context› listens to* it SHALL list each row of the context's `dependencies.md` in which another context supplies a published language.

#### Scenario: A documented event

- **Given** a `domain-event` chapter *StatusChanged* whose `related` names the aggregate *Task*, with *Payload* and *Consumers* sub-chapters, in a context whose chapters say it publishes no domain events yet
- **When** the reader opens Model and picks Events
- **Then** *StatusChanged* is raised by *Task*, shows its payload and consumers, and is marked *Documented*

#### Scenario: Who raises it, by kind

- **Given** a `domain-event` chapter *TaskProjected* raised by the domain service *Projection* and the aggregate *Task*
- **When** the reader opens Model, picks Events and picks *TaskProjected*
- **Then** the contract reads it is raised by *Projection service* and *Task aggregate*

#### Scenario: Following a move to its lifecycle

- **Given** a Tasks `domain.md` whose *Task* lifecycle raises *TaskProjected* on *Ready → In progress*
- **When** the reader picks *TaskProjected* on Events and presses *Ready → In progress* under *Would fire on*
- **Then** the Domain page opens on *Task*'s About with that lifecycle focused

### Requirement: The Features page opens on its title, lead and legend

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_page_title_names_the_context_and_the_lead_counts_its_features, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Without_a_context_name_the_page_title_is_Features, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.The_Features_row_opens_the_board_in_columns_with_each_cards_proof, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_legend_names_a_flag_and_a_setting_apart]
```

The system SHALL open the Features page of a `features.md` or `features.<name>.md` row on a title naming its context, *What Tasks lets a person do* for Tasks (*Features* when the context has no name), a lead counting its features, and a legend naming the flag chip (decided at release) and the setting chip (chosen by a person) apart, each by its glyph, the requirement tally and the *Proposed* mark.

#### Scenario: Opening the Features of Tasks

- **Given** a context *Tasks* whose `features.md` holds two features
- **When** the reader opens Features
- **Then** the page is titled *What Tasks lets a person do*, and its lead begins *2 features and their sub-features*

### Requirement: Features stand in columns by what they build on

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.Features_stand_in_columns_by_what_they_build_on_in_the_context, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_deprecated_feature_goes_to_the_end_of_its_column_and_a_proposed_one_says_so, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_card_counts_its_sub_features_and_names_its_flag_or_setting, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_card_counts_its_requirements_and_how_many_are_proved_from_their_tests, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_split_file_reads_its_one_feature_with_the_depth_the_base_file_gives_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Cards_stand_in_columns_with_their_counts_flag_and_proof, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_proposed_card_is_dashed_and_deprecated_features_gather_at_the_end_of_the_last_column, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_column_left_with_only_deprecated_features_is_not_drawn, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_flag_and_a_setting_chip_lead_with_their_kinds_glyph_and_name_it_to_a_listener, unit:dotnet:Backlog.UI.Components.UnitTests.FlagIconTests, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_card_shows_no_summary_and_no_tally_without_requirements, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_picked_proposed_card_carries_the_selected_class, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.The_Features_row_opens_the_board_in_columns_with_each_cards_proof, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.A_split_features_file_reads_its_one_feature_in_the_column_the_base_file_gives_it]
```

The system SHALL draw the features of a `features.md` or `features.<name>.md` row in columns by how many of the context's features each builds on through `depends-on`, each card showing its title, its sub-feature count, its flag or setting, *n req · m tested* when it has requirements and, past the first column, the features it comes after; a proposed feature dashed, a picked card edged in the brand colour even when proposed or hovered, and the deprecated features gathered, struck through, in one box at the end of the last column, a column they leave empty not drawn.

#### Scenario: Three levels

- **Given** a `features.md` whose *Checkout* depends on *Ordering*, whose *Quotes* depends on *Checkout*, and whose deprecated *Fax orders* depends on nothing
- **When** the reader opens Features
- **Then** *Ordering* stands in the first column, *Checkout* in the second and *Quotes* in the third, and *Fax orders* is struck through in the *Deprecated · 1* box at the end of the third

#### Scenario: A card's proof

- **Given** a feature *Checkout* behind the flag *New checkout*, with two sub-features, whose requirements group holds two requirements of which one names a test
- **When** the reader opens Features
- **Then** *Checkout*'s card says 2 sub-features, the flag *New checkout*, 2 req · 1 tested and after Ordering, and a feature with no requirements shows no tally

### Requirement: Picking a feature shows its detail

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.The_detail_names_what_it_builds_on_and_the_model_chapters_its_related_names, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Picking_a_card_opens_its_detail_and_reports_the_pick, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Following_a_chapter_in_the_detail_hands_its_reference_to_the_host, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_gate_reads_its_link_then_its_kind_as_separate_words, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_promises_pane_counts_the_requirements_and_bars_how_many_a_test_proves, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.A_features_requirements_link_opens_Requirements_on_that_features_group, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_feature_names_the_decision_records_its_related_names_by_number, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_gate_reads_its_chapters_scope_and_default_from_context_md, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeaturesTests.A_gate_in_another_context_names_only_its_kind, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_detail_says_which_records_decided_it_and_follows_one, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_feature_naming_no_record_draws_no_decided_in_row, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_gate_line_reads_its_kind_scope_and_default]
```

The system SHALL show, for the feature the reader picks on Features, what it builds on, the flag it is gated by or the setting it is configured by (*Always on* when neither), the gate chapter's scope and default where it states them, the model chapters its `related` names and its sub-features, each a link to the chapter it names, and, under Decided in, each decision record its `related` names by its number, and beside them what it promises: its requirement count, a bar of how many a linked test proves, and a link that opens its group on Requirements.

#### Scenario: Picking Checkout

- **Given** a feature *Checkout* behind the flag *New checkout* that depends on *Ordering*, whose `related` names the aggregate *Order*, and whose requirements group holds two requirements of which one names a test
- **When** the reader picks *Checkout* on Features
- **Then** the detail names *Ordering* under Builds on, *New checkout · flag* under Gated by and *Order* under Model it uses, and promises 2 requirements, 1 of 2 linked to a test

#### Scenario: Picking a feature a decision settled

- **Given** *Checkout*, whose `related` names `.devbook/arc42/adr/0012-one-step-checkout.md`, behind the flag *New checkout* whose chapter states `default: off`
- **When** the reader picks it
- **Then** Gated by reads *New checkout · flag · default off*, and Decided in reads *ADR 0012*

### Requirement: Requirements read per feature with their proof

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_requirements_file_reads_one_group_per_feature_with_its_tally, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_requirement_reads_its_shall_sentence_and_whether_a_test_proves_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_scenario_reads_as_given_when_then_rows_with_an_and_clause_split_into_bullets, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.An_and_row_joins_the_row_above_it, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_clause_is_not_split_inside_a_code_span_or_emphasis, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_split_requirements_file_reads_its_one_feature, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.Requirements_written_straight_under_the_title_are_one_group, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Requirements_read_per_feature_with_the_shall_sentence_and_proof, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_scenario_reads_as_rows_with_an_and_clause_as_bullets, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.Picking_another_feature_shows_its_requirements, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_group_reads_the_gate_of_the_feature_it_names, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_group_naming_no_feature_or_an_ungated_one_shows_no_gate, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.The_requirements_header_names_the_features_flag]
```

The system SHALL show on a `requirements.md` or `requirements.<name>.md` row, per feature, its heading naming the flag or setting its feature hangs on, each requirement with its SHALL sentence set apart and whether a test its `tests` field names proves it, and each scenario as Given, When and Then rows, a row joining clauses with ", and" read as one bullet per clause.

#### Scenario: A proved requirement

- **Given** a requirement whose `tests` names one test and whose scenario reads *Then the payment is refused, and the order stays paid*
- **When** the reader opens Requirements
- **Then** the requirement is marked Test linked, and its Then row holds the bullets *the payment is refused* and *the order stays paid*

### Requirement: Requirements read as the design lays them out

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_page_opens_on_its_summary_and_sets_the_shall_word_apart, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_long_feature_opens_two_requirements_and_lists_the_rest_as_rows, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_shall_sentence_splits_around_its_first_shall_outside_code, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.The_page_opens_on_a_card_counting_the_rules_its_features_lean_on, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.No_rule_card_shows_when_no_feature_leans_on_one, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.The_rule_card_opens_the_domain_page_on_always_true]
```

The system SHALL open the Requirements page on a card saying what a requirement is with how many the file holds and how many a test proves, and, when the file's features lean on any rule, a What is always true card counting the distinct rules, on Domain, that opens the Domain page on the first such unit's Always true tab; list the features By feature · tested, each with its proved and total count and a bar; and draw each requirement as a card holding its title, a *Test linked* or dashed *No test linked* mark, its SHALL sentence with the word SHALL set apart, the tasks referencing it, and each scenario's GIVEN, WHEN and THEN rows on the card's foot. A feature with more than three requirements opens its first two and lists the rest as rows that each open in place, four of them before an *and n more* row.

#### Scenario: A feature with seven requirements

- **Given** a feature whose requirements file holds seven requirements
- **When** the reader opens it on Requirements
- **Then** the first two read as cards, four more as rows reading Show, and a last row reads *and 1 more in* the feature
- **And** pressing a row opens that requirement in place

#### Scenario: The rule card opens Always true

- **Given** a requirements file whose features lean on two of *Task*'s rules
- **When** the reader presses the *What is always true* card reading *2 rules · on Domain*
- **Then** the Domain page opens on *Task* with Always true picked

### Requirement: A feature's rules show under it

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_sentence_explaining_invariants_gives_way_to_the_units_always_true_link, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_group_with_no_invariants_explained_or_aggregate_named_links_no_unit, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_sentence_naming_rules_no_unit_here_holds_stays, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.The_rules_in_place_replace_the_invariants_sentence_and_link_each_to_its_row, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.An_aggregate_can_be_opened_on_always_true, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewFeaturesPageTests.Requirements_read_as_rows_and_a_rule_shown_in_place_opens_its_row_on_Always_true, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_term_an_aggregates_rules_are_about_links_that_aggregate_with_its_rule_count, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_chapter_inside_an_aggregate_links_that_aggregate, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_chapter_inside_an_aggregate_with_no_rules_links_nothing, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.What_is_always_true_lists_the_rules_in_place_and_counts_them, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_rule_shown_in_place_opens_on_where_it_is_enforced_and_links_to_its_row_on_always_true, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRequirementsTests.A_file_outside_the_domain_its_rules_are_about_links_the_aggregate]
```

The system SHALL show under a requirements group's heading, in place of its sentence explaining invariants, What is always true: the rules about what the group, its requirements, its feature or that sentence names — every rule of an aggregate it names, and the rules of a concept, term or file one of an aggregate's invariants groups is about — and, for a chapter inside an aggregate that no group is about, every rule of that aggregate. It counts the rules it shows, keeps the sentence where no rule of the context matches, and shows each rule as Always true marks it, opening on where it is enforced with a link to its row on Always true.

#### Scenario: The rules a task keeps

- **Given** a requirements group whose text says *The rules a task keeps are its invariants*, linking `domain.invariants.md#task`
- **When** the reader opens Requirements, opens a rule under What is always true and follows it to Always true
- **Then** the sentence is not shown, and the Domain page opens on *Task* with Always true picked and that rule's row marked

#### Scenario: A feature naming a term the rules are about

- **Given** a feature whose `related` names the term *My Day*, and a group of *Task*'s invariants whose `related` names it too
- **When** the reader opens the feature on Requirements
- **Then** What is always true reads the number of that group's rules *· on Domain* and lists them, each with its ✓, ○ or ? mark

### Requirement: A unit's rules show wherever they apply

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.The_rules_about_a_concept_are_those_its_enforced_at_line_or_its_group_names, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.The_rules_about_a_unit_are_every_rule_on_its_always_true, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.Each_rule_knows_its_row_on_always_true, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_list_draws_each_rule_as_always_true_does_and_shows_three_before_the_rest, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_list_one_past_the_limit_shows_every_rule, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_row_opens_on_where_the_rule_is_enforced_and_links_to_its_row, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.Always_true_marks_the_rule_a_link_opened_it_on, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_member_cards_rule_count_opens_its_rules_in_place_and_each_lands_on_always_true, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.The_host_can_open_a_unit_on_a_rule, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_domain_service_shows_what_is_always_true_of_the_units_it_touches, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_glossary_rows_rule_count_opens_its_rules_in_place, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.How_a_service_runs_says_what_it_relies_on_and_opens_those_rules_in_place, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_fields_rule_count_opens_the_fields_rules_in_place_marked, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_fields_rule_no_invariants_file_holds_reads_as_its_heading_unmarked, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_requirements_link_to_one_rule_shows_that_rule_alone, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_parts_rule_count_on_the_diagram_opens_its_rules_in_place, unit:dotnet:Backlog.UI.Components.UnitTests.DomainRulesInPlaceTests.A_features_detail_shows_what_is_always_true_of_what_it_uses]
```

The system SHALL show the rules about a thing on every page that draws it, in one list: on Features under a feature's promises, on Model behind a field's rule count on Fields, a part's on Diagram and a domain service's *Relies on* line, on About behind a member card's rule count, on a domain service's page for the units its `related` names, and on the Glossary behind a row's rule count — wherever a group's `related` or a rule's `Enforced at:` type names it. Each rule reads as its claim with its ✓, ○ or ? mark, opens in place on its first sentence and where it is enforced, and links to its row on its unit's Always true tab, which opens with that row marked and focused. A list shows three rules and the rest behind *n more*, or all four when there are four; Always true stays the full list.

#### Scenario: A field's rules on Model

- **Given** a model file whose `status` field links two of *Order*'s invariants, one named by a test and one `open`
- **When** the reader opens Fields and presses *2 rules* on `status`
- **Then** the two rules show under the row, marked ✓ and ?, and pressing one shows where it is enforced and *On Order's Always true →*

#### Scenario: A member's rules on About

- **Given** an *Order* aggregate owning *Order Line*, and two rules enforced at `OrderLine`
- **When** the reader presses *2 rules* on the *Order Line* card and follows the first rule
- **Then** the rules show on the card, and Always true opens with that rule's row marked

#### Scenario: A long list

- **Given** a thing five rules are about
- **When** the reader opens its rules
- **Then** three show, and *2 more rules* shows the other two

### Requirement: The context map reads as a map and as a list

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextMapPageTests, unit:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.A_folder_the_map_names_nowhere_is_still_a_context_with_no_line, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewContextMapPageTests.Every_context_folder_of_the_repositorys_own_devbook_is_listed, unit:dotnet:Backlog.UI.Components.UnitTests.ContextMapWorkspaceTests.A_context_whose_element_is_a_composition_is_listed_as_one_with_its_lines, unit:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.A_folder_the_fence_labels_a_composition_is_listed_as_one, unit:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.A_folder_the_list_of_parts_that_are_not_contexts_calls_a_composition_is_listed_as_one, unit:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.List_names_a_composition_last_and_counts_it_among_no_parts_and_Map_marks_its_card, unit:dotnet:Backlog.UI.Components.UnitTests.ContextMapTests.Only_a_bullet_calling_a_part_a_composition_and_a_labelled_node_make_one]
```

The system SHALL offer the context map, under its file's heading and a sentence counting its contexts as *parts of the product*, as a Map tab that draws the contexts and their relations and a List tab that names the contexts in reading order. Map and List hold every context the map names — a row of its Subdomain landscape table or a node of its Mermaid fence — and every context folder of the domain folder it names nowhere, in that order. A folder the map names nowhere is a supporting context with no "Why" and no line, and its page states no subdomain type. A folder the map names as a composition — its C4 element carries the `Composition` tag, or, in a `context-map.md`, its fence node reads *composition, not a context* or its list of the parts that are not contexts calls it one — is shown as a composition, not as a supporting context, counted among neither the core nor the supporting contexts nor the heading's *parts of the product*, and its page states no subdomain type. Map draws each context as a card on an ellipse, ordered to cross as few lines as it can, and one line per pair of contexts the fence joins, with a head at both ends when the pair points both ways. A line between two core contexts is amber and any other grey, and a line the fence draws `-.->` is dashed, the legend reading the first two *between core parts* and *with a supporting part*. Each card says whether its context is core or supporting and how many lines touch it, and no line runs beneath a card it does not join. Pointing at or focusing a card fades every line that does not touch it, and the card says it zooms in. A line's tooltip and accessible name are the "Why" of the matching row in the source context's dependency tables, or the other context's when the source keeps none. Picking a card opens that context's page. List's sentence says that picking a context opens it on its neighbours. List names the core contexts and then the supporting ones, each group headed by its kind, its count and what the kind is for and each context with its "Why" from the Subdomain landscape table, then the published-languages table under the chapter's own headings with each contract named short — an event or type as the map spells it, a term in words, never its devbook path — and each Owner cell opening the owner's Model on Events at that event when the contract names an event the owner's domain files document, the owner's page when it names none, and plain words for an owner the map does not know; and then each strategic rule as a card titled by its first sentence. No pattern name shows on either tab.

#### Scenario: A context folder the map names nowhere

- **Given** a domain folder with the context folders *capture*, *inbox* and *ledger*, and a context map whose landscape table and fence name Capture and Inbox only
- **When** the reader opens Context map, then picks List
- **Then** Map draws three cards, Ledger's marked supporting with no line touching it, and List names Ledger among the supporting contexts with no "Why"

#### Scenario: A context folder the map names as a composition

- **Given** the domain folder's *calendar* context folder, and a context map whose fence draws `Calendar(["Calendar<br/>(composition, not a context)"])` and whose parts that are not contexts name Calendar *a composition beside the shell*
- **When** the reader opens Context map, then picks List
- **Then** Map marks Calendar's card a composition, not supporting, List names Calendar as a composition outside the core and supporting groups, and Calendar's page states no subdomain type

#### Scenario: Contracts by their short names

- **Given** a published-languages row whose contract cell is `.devbook/domain/capture/domain.md#itemcaptured`, and a fence edge labelled *ItemCaptured*
- **When** the reader opens Context map and picks List
- **Then** the row's contract reads `ItemCaptured`, opens that chapter when picked, and shows no path

#### Scenario: A rule as a card

- **Given** a strategic rule *Only the owning context defines a published language. Consumers conform to that contract.*
- **When** the reader opens List
- **Then** a card is titled *Only the owning context defines a published language* and reads *Consumers conform to that contract.* beneath it

#### Scenario: Switching to the list

- **Given** a domain folder with three bounded contexts
- **When** the reader opens Context map and picks List
- **Then** the three contexts are listed in reading order

#### Scenario: Reading a line and zooming to a context

- **Given** a context map whose fence draws `Inbox -->|OHS + Published Language| Tasks`, and an Inbox `dependencies.md` whose row for Tasks says why *A triaged item becomes a draft task*
- **When** the reader points at the Inbox card, then picks the Tasks card
- **Then** every line that does not touch Inbox fades, the Inbox–Tasks line reads *A triaged item becomes a draft task* and never *OHS*, and the Tasks page opens on its neighbours

#### Scenario: Parts of the product

- **Given** a context map with four bounded contexts and two relationships
- **When** the reader opens Context map, then picks List
- **Then** Map's sentence begins *4 parts of the product and how they rely on each other*, and List's *4 parts of the product and 2 relationships*

#### Scenario: Following a contract's owner

- **Given** a published-languages table whose rows name Tasks as owner of `.devbook/domain/work/domain.md#taskcompleted`, an event Tasks' `domain.md` documents, and Sync as owner of `SyncRoutes`
- **When** the reader opens List and presses the Tasks owner, then returns and presses the Sync owner
- **Then** Tasks opens Model on Events at *TaskCompleted*, and Sync opens the Sync page

### Requirement: A lifecycle draws as one row of states

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.Moves_between_neighbours_run_straight_forward_on_top_and_back_underneath_and_the_restore_loop_runs_outermost_above, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_way_back_over_a_state_runs_in_a_lane_below_the_row, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_state_box_reads_its_alias_its_description_and_its_class, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.An_event_in_a_label_is_a_chip_under_its_transition_dashed_until_it_is_emitted, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_way_in_from_several_states_under_one_label_is_one_note_not_an_arc_each, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_one_line_note_is_a_caption_under_its_state_and_a_start_into_the_first_state_is_not_drawn, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.The_row_scales_to_its_column_rather_than_scrolling, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.Marks_that_would_meet_under_the_row_take_separate_lines, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowsTests.A_diagram_the_row_cannot_hold_is_left_to_mermaid, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewModelPageTests.An_event_chip_on_a_unit_opens_Model_on_that_events_contract]
```

The system SHALL draw each `stateDiagram-v2` a domain chapter opens with as one row of states that fits the column without scrolling sideways: each state a box with its label and its description, a move to the next state on top and a move back to the one before underneath, every other forward move above the row and every other way back below it, the way from the last state back to the first as a loop round the outside above it, the event a transition raises as a chip under it that is dashed while the event is documented but not yet emitted and that opens Model's Events tab on that event's contract, a way in from several states under one label as one note under the row, a one-line note as a caption under its state, and a legend beside the row. A state diagram the row cannot hold — composite states, a fork, a note block — is not drawn as a row.

#### Scenario: A lifecycle with a restore

- **Given** a domain chapter whose `stateDiagram-v2` runs *Draft* to *Ready* to *Done* and back from *Done* to *Draft* as *Restored*
- **When** the reader opens the unit's About
- **Then** *Draft*, *Ready* and *Done* stand in one row, and *Restored* loops round the outside above it

#### Scenario: An event and a drop

- **Given** a lifecycle whose *Ready* to *In progress* label reads *started (TaskProjected, not yet emitted)*, and whose *Draft*, *Ready* and *In progress* each go to *Archived* under one label
- **When** the reader opens the unit's About
- **Then** the move reads *started* with a dashed *TaskProjected* chip under it, and one note says *Also into Archived: Draft, Ready and In progress* in place of three arcs
- **And** pressing the chip opens Model on Events at *TaskProjected*'s contract

### Requirement: A unit draws the flows its chapter opens with

```meta
type: requirement
related: [.devbook/arc42/adr/0047-the-domain-view-reads-by-unit.md]
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_draws_the_lifecycle_and_the_members_flows_the_chapter_opens_with, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_service_page_draws_the_process_its_chapter_opens_with, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_unit_that_draws_nothing_has_no_flow_section, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.A_chapter_opens_with_its_flows_titled_by_their_bold_line, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.A_flow_with_no_bold_line_is_titled_by_its_chapter, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFlowFiguresTests.Every_diagram_in_the_repository_domain_files_is_drawn_in_the_lifecycle_style]
```

The system SHALL draw, on an aggregate's About below its card and on a domain service's page below its summary, every `stateDiagram-v2`, `flowchart` and `sequenceDiagram` the unit's chapter, or a typed chapter inside it, holds — where devbook contract 37 puts each lifecycle and process a `flow.md` drew — in the lifecycle's own cards, lines and type and never as Mermaid. Each SHALL be titled by the bold line above its fence, else by its chapter's heading, with the markdown between the two as its lead and the chapter inside the unit named beside its title. A unit whose chapter draws none SHALL show no flow section.

#### Scenario: A lifecycle in its aggregate's chapter

- **Given** a `domain.md` whose `## Task` opens with **Task lifecycle**, a lead and a `stateDiagram-v2`, and whose `### Readiness` value object opens with **Readiness derivation** and a `flowchart`
- **When** the reader opens Domain on Task
- **Then** About draws *Task lifecycle* as one row of states with its lead and legend, and *Readiness derivation · Readiness* as a flowchart, below the summary card

### Requirement: The Glossary lists terms and model chapters A to Z

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Lists_every_term_and_model_chapter_of_the_context_a_to_z, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Each_row_shows_its_kind_its_aliases_as_code_chips_and_its_first_sentence, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_deprecated_term_is_struck_through_and_says_so_in_words, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_proposed_term_carries_a_proposed_badge, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.The_filter_matches_a_heading_or_an_alias, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.The_glossary_opens_on_its_lead_and_a_labelled_find_box_hinting_at_aliases, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.The_show_pills_count_and_narrow_to_model_terms_or_borrowed, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_term_naming_its_own_heading_in_another_context_is_borrowed, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_long_list_shows_fifteen_and_the_rest_behind_more, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Terms_that_name_each_other_are_easily_confused_as_one_card_and_a_one_way_pointer_is_not, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Reached_from_the_domain_chapter_bar_it_lists_the_split_files_too, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_rows_first_sentence_keeps_its_links_and_follows_them_against_its_own_file, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_model_chapter_opens_the_model_on_fields_and_a_term_does_not, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Each_row_opens_the_model_file_its_own_domain_file_pairs_with, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.With_no_model_file_or_nowhere_to_go_no_row_links_to_the_model, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.A_domain_file_pairs_with_its_named_model_file_else_model_md, unit:dotnet:Backlog.UI.Components.UnitTests.DomainGlossaryTests.Each_model_kind_names_the_tab_it_opens_on]
```

The system SHALL offer, from the Domain page's chapter bar, a Glossary that lists every term chapter under `## Ubiquitous Language` and every model chapter of the context's domain files A to Z, each with its kind, its aliases as code chips and its first sentence with its links kept, a model chapter's row ending on *Open the model*, which opens the Model file the row's own domain file pairs with — as *How it is built* picks it — on Fields, a domain event's on its contract on Events and a domain service's on Diagram; that filters by heading or alias and by one choice of All, Model, Terms or Borrowed, each with its count; that, where a chapter still states a `proposed` or `deprecated` status, as one from before devbook contract 38 does, gives its row that badge and strikes a deprecated chapter through; that marks as borrowed, linking there, a term whose `related` names its own heading in another context; and that sets beside the list, as one Easily confused card per group, the term chapters that name each other in `related`.

#### Scenario: Filtering by an alias

- **Given** a term *Customer* with the alias `Client`
- **When** the reader types `client` into the Glossary's filter
- **Then** *Customer* is listed

#### Scenario: Two terms that name each other

- **Given** a term *Basket* whose `related` names *Draft Order*, and *Draft Order*'s names *Basket*
- **When** the reader opens the Glossary
- **Then** Easily confused sets *Basket* beside *Draft Order* in one card, each with its first sentence

#### Scenario: A borrowed word

- **Given** a term *Roadmap Tag* whose `related` names `.devbook/domain/work/domain.plan.md#roadmap-tag`
- **When** the reader presses Borrowed
- **Then** *Roadmap Tag* is listed, reading *borrowed from roadmap*, and following that opens the roadmap context's chapter

#### Scenario: A first sentence with a link

- **Given** a term *Customer* whose first sentence reads *Whoever places the order through `checkout`.*, with *order* linked to its context's *Order* chapter
- **When** the reader opens the Glossary
- **Then** *Customer*'s row reads *Whoever places the order through checkout.*, with *order* a link that opens the *Order* chapter and `checkout` as code

#### Scenario: Opening the model from a row

- **Given** a context with `domain.md` and `domain.invoice.md`, and `model.md` and `model.invoice.md`
- **When** the reader presses *Open the model* on the aggregate *Invoice*, then on the domain event *OrderPlaced* of `domain.md`
- **Then** the first opens `model.invoice.md` on Fields and the second `model.md` on Events at *OrderPlaced*'s contract, and a term's row has no such link

### Requirement: A unit, feature or term shows the Brain notes linking to it

```meta
type: requirement
related: [.devbook/domain/brain/requirements.md#requirement-backlinks-reach-only-the-owner-and-write-nothing]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.A_unit_lists_the_notes_linking_to_it_or_to_a_chapter_inside_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.A_glossary_term_carries_its_notes_badge_and_box_and_a_term_with_none_carries_neither, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.A_model_part_counts_the_notes_linking_to_its_chapter, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.Links_to_a_whole_file_name_no_chapter_and_a_note_is_listed_once_per_chapter, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.A_feature_card_counts_the_notes_its_detail_lists, unit:dotnet:Backlog.UI.Components.UnitTests.DomainFeatureBoardTests.A_card_counts_the_brain_notes_linking_to_it_or_a_sub_feature, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.BrainBacklinkTests.A_repository_s_links_read_per_heading_once_per_note_and_heading]
```

The system SHALL show under each unit, feature and glossary term of the Domain view the From your Brain box for the owner's Brain notes linking to that chapter or to a chapter inside it, and on each feature card, model-diagram part and glossary term a teal **◆ n note** badge counting them, and draw neither where no note links.

#### Scenario: Notes on an aggregate and its entity

- **Given** a Brain note *Plan* linking to the aggregate *Task* and a note *Steps idea* linking to its entity *Sub Item*
- **When** the reader opens the Domain page on *Task*
- **Then** the box under *Task* lists *Plan* and *Steps idea*, and on Model *SubItem*'s part reads ◆ 1 note

#### Scenario: Notes on a feature and its sub-feature

- **Given** a Brain note linking to *Checkout* and one linking to its sub-feature *Invoice*
- **When** the reader opens Features
- **Then** Checkout's card reads ◆ 2 notes, and its detail's box lists both

#### Scenario: A term no note links to

- **Given** a Brain note linking to the term *Inbox* and none to the term *Today*
- **When** the reader opens the Glossary
- **Then** *Inbox* carries ◆ 1 note and its box, and *Today* carries neither

### Requirement: A feature or requirement shows the tasks naming it

```meta
type: requirement
related: [.devbook/domain/brain/features.md#bi-directional-linking]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.A_feature_shows_the_tasks_naming_it_gold_or_dashed_and_the_notes_linking_to_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.A_requirement_shows_the_tasks_naming_it_and_nothing_on_the_view_is_teal_but_the_Brains, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewBrainTaskLinksTests.Links_to_a_whole_file_name_no_chapter_and_a_note_is_listed_once_per_chapter]
```

The system SHALL show on a feature's detail and on each requirement the tasks whose Devbook references name that chapter as task chips, gold when this backlog holds the task and dashed, reading *not in this backlog*, when it does not, and pressing a gold chip SHALL open the task.

#### Scenario: Two tasks on Capture

- **Given** a task this backlog holds and a task id it does not hold, both naming the feature *Capture* in their Devbook references
- **When** the reader picks *Capture* on Features
- **Then** the detail shows the held task as a gold chip reading its title and the other as a dashed chip reading *not in this backlog*, and pressing the gold chip opens the task

### Requirement: An enum row reads the words before its values

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitSummaryTests.An_enums_label_is_the_words_before_its_values, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.An_enum_row_leads_with_its_label_and_links_the_lifecycle_that_draws_it]
```

The system SHALL lead an enum row on an aggregate's About with the words its chapter puts before the colon of the sentence naming its values, and end the row on a link that focuses the lifecycle on the page whose states are all its values. A row has no label when it has no values, when that sentence has no colon, or when the words hold a code span or a link, end in *one of*, run past six words or repeat the heading.

#### Scenario: Task's enums

- **Given** a *Task* aggregate whose *Task Status* chapter reads *Lifecycle state: `draft`, `ready`, `in_progress`, `done`* and whose chapter draws a lifecycle of those states, and a *Weekday* reading *A day of the week, `monday` through `sunday`*
- **When** the reader opens Task's About
- **Then** *Task Status* is led by *Lifecycle state* and ends on *How it moves →*, which focuses the Task lifecycle, and *Weekday* has no label and no link

### Requirement: About links to how the aggregate moves and is built

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.About_links_to_how_the_aggregate_moves_and_how_it_is_built, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.A_split_aggregate_links_to_its_own_model_split, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.When_no_name_matches_the_chapters_related_decides_before_model_md, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.A_related_entry_on_a_chapter_at_any_level_decides, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.The_splits_own_related_is_read_before_its_chapters, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.A_name_match_wins_over_related_and_related_naming_no_model_file_falls_back]
```

The system SHALL end an aggregate's About card on links to *Always true*, *How it moves* — which focuses the first lifecycle its own chapter draws on the page, else the first a member's chapter draws — *How it is built*, which opens Model on Diagram, and the Glossary, in that order. *How it is built* opens the Model file named for the domain file — `model.<name>.md` beside `domain.<name>.md`, `model.md` beside `domain.md` — when there is one, else the first Model file a `related` entry names, the file's own before its chapters' at any level, else `model.md`, else the context's first Model file.

#### Scenario: Task on an unsplit file

- **Given** a context with `domain.md`, whose *Task* draws its lifecycle, and `model.md`
- **When** the reader opens Task's About
- **Then** the card reads *What is always true · N →*, *How it moves →*, *How it is built →* and *Glossary →*, and *How it is built* opens `model.md` on Diagram

#### Scenario: A split whose related names its Model file

- **Given** a context with `domain.boekingsservice.md`, whose chapter's `related` names `model.domain-services.md`, and with `model.md` and `model.domain-services.md`
- **When** the reader follows *How it is built* from that file's page
- **Then** `model.domain-services.md` opens, and with a `model.boekingsservice.md` beside it, that file opens instead

### Requirement: A unit's events say who hears them and when none is sent yet

```meta
type: requirement
tests: [unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitsTests.An_event_a_chapter_says_is_not_emitted_is_not_sent, unit:dotnet:Backlog.UI.Components.UnitTests.DomainUnitPageTests.A_units_events_say_what_the_rest_of_the_domain_hears_and_when_none_is_sent_yet, unit:dotnet:Backlog.Desktop.UI.UnitTests.DomainViewDomainPageTests.The_events_heading_names_the_domain_the_context_map_heads]
```

The system SHALL head the events a unit raises *What the rest of ‹domain› hears*, ‹domain› being the context map's heading and *the domain* when the map has none or its heading names the map, and SHALL say *Not sent yet.* of each event Model marks *Documented*: once under the list when none of them is sent, else on each row that is not.

#### Scenario: Tasks publishes no events yet

- **Given** a context map headed *Backlog* and a Tasks `domain.md` saying *This context publishes no domain events yet.*
- **When** the reader opens Task's About
- **Then** the events read under *What the rest of Backlog hears*, with one *Not sent yet.* under the list
