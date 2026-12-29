# 11. Risks and Technical Debt

```meta
```

The open questions below must be resolved as the system moves toward MVP. Formally tracked debt is promoted to TDRs (through `flow-spec`) and linked here.

## Open Design Questions

```meta
related: [".devbook/architecture/03-context-and-scope.md#business-context"]
```

| # | Question / gap | Risk if unresolved |
|---|---|---|
| R1 | Event and sync contracts between Dev PC Management, Repositories, and Insights are undefined. | Domains drift apart; ad-hoc integrations become hard to evolve. |
| R2 | Data-ownership boundaries for the machine registry and repository registry (desktop vs. optional cloud mirror) are unspecified. | Ambiguous source of truth; sync conflicts on registry data. |
| R3 | MVP scope per domain and per access channel is not yet defined. | Scope creep; unclear what "done" means for the first release. |
| R4 | Capture and Inbox are kept as one coupled pipeline. | A future need to own capture tooling independently forces a later, costly split. |

## Architectural Risks

```meta
related: [".devbook/architecture/08-crosscutting-concepts.md#storage-and-sync", ".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md"]
```

| # | Risk | Mitigation direction |
|---|---|---|
| R5 | **Last-write-wins** edit conflicts can silently lose concurrent edits across devices. | Surface conflicts to the user; consider field-level merge for high-value fields. |
| R6 | The generated devbook database can lag the markdown it is built from. | A reader serves a drifted file from its markdown, and a background check rebuilds the database (`.devbook/architecture/08-crosscutting-concepts.md#devbook-database`). |
| R7 | Multiple candidate stacks are still open for some channels, especially mobile (.NET MAUI vs. Blazor PWA/Hybrid). | Decide and record the remaining stack choices via ADRs before deep implementation to avoid rework. |
| R8 | The device holds external credentials, listed below the table. | Local ADR 0102 §7 seals every one with the OS. |
| R9 | **File-syncing the local SQLite store corrupts it.** | Local ADR 0087 replaces file sync with the sync service. Keep the workspace root on a local disk. |
| R10 | **A replica of personal task content moves into Azure**, which changes the threat model. | Partition-scoped device tokens, managed identity with a Cosmos data-plane role, and Key Vault. |
| R11 | **Two agents editing one entry** on one device: the later save silently overwrites the earlier. | A task save, delete or reorder refuses a write based on an older `updated_at` (local ADR 0086 §12). |

- **R5:** [Local ADR 0087](adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md) accepts the loss: it resolves whole documents, not fields.
- **R7:** The desktop client is intended to be Windows-only and close to the .NET stack.
- **R8:** The credentials are GitHub tokens, Claude keys, and the spec-manager tokens. [Local ADR 0102 §7](adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md) says how each is sealed and what the seal does not stop. [Local ADR 0093 §10](adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#10-a-local-agent-holds-a-grant-and-a-broker-mints-its-tokens) replaces a sync device's secret with a non-exportable key and retires the MCP loopback token.
- **R9:** This has happened: a workspace root on OneDrive produced conflicted database copies and silently reverted committed status edits. [Local ADR 0087](adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md) tells the failure, rejects a per-device database filename, and puts detection on the root. The sync service is built and provisioned by hand, but its delivery pipeline and a second device's real use are unproven (`.devbook/architecture/07-deployment-view.md#provisioning-and-delivery`). `SyncedFolderDetector` warns without preventing, and misses a provider folder moved away from `%USERPROFILE%`, Google Drive mounted as a drive letter, and non-Windows machines. A backup ([local ADR 0086 §14](adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md)) makes the loss recoverable without lessening the hazard.
- **R10:** See [local ADR 0087](adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md).
- **R11:** See [local ADR 0086 §12](adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#12-a-checkpoint-and-a-stale-save-is-refused).

## Technical Debt

```meta
related: [".devbook/architecture/adr/guidelines/README.md"]
```

Debt against an inherited decision sits in that decision's own **Deviations and gaps** section under `.devbook/architecture/adr/guidelines/`. Read those sections before planning work on the sync service, persistence or observability.

Debt that belongs to no single decision:

| # | Debt | Consequence |
|---|---|---|
| D1 | The organization's **coding and testing conventions** were left behind when the ADRs were imported on 2026-08-27 (2026-10-05, [TDR 0002](tdr/0002-coding-and-testing-conventions-have-no-checked-in-home.md)). | Agents and contributors have no checked-in statement of those conventions. |
| D2 | ~~The **Storage settings screen describes the pre-ADR-0003 world**~~ — **resolved.** | Kept in the table because this copy caused the data loss recorded in R9. |
| D3 | ~~**No migration mechanism for the local SQLite store**~~ — **story written, residual gap narrowed.** | **There is no mechanism for a non-additive change.** |
| D4 | ~~**Archify artifacts are invisible on a branch-sourced repository.**~~ — **resolved by retiring Archify** (2026-09-16, resolved 2026-11-19, [TDR 0001](tdr/0001-archify-artifacts-are-invisible-on-a-branch-snapshot.md)). | None: every diagram is drawn by Mermaid, from a branch or a clone. |
| D5 | **The devbook check still prints warnings, and a set of prose findings stands deliberately** (2026-09-26, [TDR 0003](tdr/0003-the-devbook-check-is-not-a-zero-warning-signal.md)). | The check is not a zero-warning signal, and agents read the deferred prose as current. |
| D6 | **The side panel reads sessions outside `ILinkedSessionStates`** (2026-11-02, the follow-up local ADR 0102 named, [TDR 0004](tdr/0004-the-side-panel-reads-sessions-outside-ilinkedsessionstates.md)). | One session's badge and side panel card can briefly disagree, and each refresh reads the record twice. |
| D7 | **The save indicator builds three of the five states, under different words** (2026-11-30, [TDR 0005](tdr/0005-the-save-indicator-builds-three-of-five-states-under-other-words.md)). | The words a person reads differ from the vocabulary the design states, and a reader of the code and of the guideline meets two names for the failed state. |
| D8 | **The save indicator has no Offline or Conflict state** (2026-11-30, [TDR 0006](tdr/0006-the-save-indicator-has-no-offline-or-conflict-state.md)). | A save that cannot reach the sync service, or meets a concurrent edit, has no state of its own to show. |
| D9 | **The icon set has no size tokens and lacks the status icons** (2026-11-30, [TDR 0007](tdr/0007-the-icon-set-has-no-size-tokens-and-lacks-the-status-icons.md)). | Icon sizes are set per component rather than from the scale, the save indicator falls back to a dot, and emoji glyphs render differently per platform. |
| D10 | **Chapter reorder is unbuilt** (2026-11-30, [TDR 0008](tdr/0008-chapter-reorder-is-unbuilt.md)). | A person moves a chapter only by cutting and pasting its source, and the keyboard and announcement rules for chapters have nothing to apply to. |
| D11 | **The roadmap drag does not autoscroll** (2026-11-30, [TDR 0009](tdr/0009-the-roadmap-drag-does-not-autoscroll.md)). | Moving a bar to a date outside the visible range takes two steps: scroll, then drag. |
| D12 | **A dashboard part's first load does not yield** (2026-11-30, [TDR 0010](tdr/0010-a-dashboard-parts-first-load-does-not-yield.md)). | None today; a future provider with synchronous work up front would delay the takeover's first frame. |
| D13 | **Some settings confirmations close their dialog before the work** (2026-11-30, [TDR 0011](tdr/0011-some-settings-confirmations-close-before-the-work.md)). | Should either act become slow, the dialog would vanish before the work is done and give no sign that it is still running. |
| D14 | **The storage move's change check relies on write times** (2026-11-30, [TDR 0012](tdr/0012-the-storage-moves-change-check-relies-on-write-times.md)). | On a FAT32 or exFAT volume, an edit made during the copy could be left behind in the old folder. |
| D15 | **The editing model edits fields, and is not yet WYSIWYG** (2026-11-30, [TDR 0013](tdr/0013-the-editing-model-edits-fields-and-is-not-wysiwyg.md)). | A person edits the body as Markdown source rather than as rendered text, and a step reads as source rather than as an indented, struck-through sub-item. |
| D16 | **The escape hatch has a shortcut but not yet a command** (2026-11-30, [TDR 0014](tdr/0014-the-escape-hatch-has-a-shortcut-but-no-command.md)). | The raw view is undiscoverable to anyone who does not know the shortcut. |
| D17 | **The escape hatch shortcut does not reach the pane from the heading rename** (2026-11-30, [TDR 0015](tdr/0015-the-escape-hatch-shortcut-does-not-reach-the-pane-from-the-heading-rename.md)). | From the heading rename, the shortcut does nothing. |
| D18 | **Document body text renders in the chrome colour** (2026-11-30, [TDR 0016](tdr/0016-document-body-text-renders-in-the-chrome-colour.md)). | Long documents read washed-out against the guideline's own content colour. |
| D19 | **The live editor's undo stops at a task checkbox** (2026-11-30, [TDR 0017](tdr/0017-the-live-editors-undo-stops-at-a-task-checkbox.md)). | A tick made by mistake needs a focus move before it can be undone. |
| D20 | **The fonts are declared but not loaded** (2026-11-30, [TDR 0018](tdr/0018-the-fonts-are-declared-but-not-loaded.md)). | Every surface renders in the system stack, so type metrics differ from what the design states and per platform. |
| D21 | **The z-index scale is not materialized** (2026-11-30, [TDR 0019](tdr/0019-the-z-index-scale-is-not-materialized.md)). | Two overlays from different components can stack in an order no one chose. |
| D22 | **`color-border` misses the 3:1 boundary contrast** (2026-11-30, [TDR 0020](tdr/0020-color-border-misses-the-3-to-1-boundary-contrast.md)). | Control boundaries drawn in `color-border` fall short of WCAG AA for non-text contrast. |
| D23 | **Reorder announcements are polite during a grab** (2026-11-30, [TDR 0021](tdr/0021-reorder-announcements-are-polite-during-a-grab.md)). | A screen reader may queue a move's announcement behind other speech while the item is held. |
| D24 | **Target sizes are unverified** (2026-11-30, [TDR 0022](tdr/0022-target-sizes-are-unverified.md)). | A target below the minimum can ship without anything noticing. |
| D25 | **The per-stack token mapping is web-only** (2026-11-30, [TDR 0023](tdr/0023-the-per-stack-token-mapping-is-web-only.md)). | None while every channel renders the web components; a native MAUI view would have no tokens to read. |
| D26 | **The Collections MCP reporting path is unbuilt** (2026-12-01, [TDR 0024](tdr/0024-the-collections-mcp-reporting-path-is-unbuilt.md)). | The Sessions chapters describe a reporting path, its states and its privacy rules that no session has. |
| D27 | **The session activity stream is unbuilt** (2026-12-01, [TDR 0025](tdr/0025-the-session-activity-stream-is-unbuilt.md)). | The Sessions model shows an activity stream on every agent session that no session has. |
| D28 | **Session activity enrichment is unbuilt** (2026-12-01, [TDR 0026](tdr/0026-session-activity-enrichment-is-unbuilt.md)). | A session row shows only its local record, though the features read as if it could say what the session is doing. |
| D29 | **The backup's sha lookup sends the default media type** (2026-12-10, [TDR 0027](tdr/0027-the-backups-sha-lookup-sends-the-default-media-type.md)). | GitHub documents that media type only up to 1 MB, so every backup between 1 and 100 MB rests on undocumented behaviour. |
| D30 | **The C4 container level has no CI drift check** (2026-12-24, [TDR 0028](tdr/0028-the-c4-container-level-has-no-ci-drift-check.md)). | The container view on `main` can be stale until the weekly devbook review refreshes it. |
| D31 | **The desktop offers no retry after a failed save** (2026-12-29, [TDR 0029](tdr/0029-the-desktop-offers-no-retry-after-a-failed-save.md)). | A person who sees that a save failed has nothing to press. The Devbook editor loses the text if the file still cannot be written as they press Done, leave or quit. |
| D32 | **Some Devbook panels show no mark while they load** (2026-12-29, [TDR 0030](tdr/0030-some-devbook-panels-show-no-mark-while-they-load.md)). | A slow read looks like an empty chapter, or like a press that did nothing. |

- **D2:** The screen told the user to point the folder at a synced one, the instruction behind R9. It now says the backlog is one SQLite database that must stay on a local disk, and `SettingsStorageCopyTests` pins that.
- **D3:** [Local ADR 0086 §4](adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md) records the additive mechanism and the gap it leaves; the first non-additive change supersedes it.
- **D4:** Resolved by [local ADR 0091 §1](adr/0091-chapter-diagrams-are-mermaid-drawn-on-demand.md).
- **D29:** [Local ADR 0086 §14](adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md) links this record from its Consequences.

New concrete debt is recorded as a TDR under `tdr/` and gets a row here: this table is the index. Each record moves through `identified → planned → in-progress → resolved` in its own `## Status` section. A resolved record stays in the folder, and its row is struck through.
