# 11. Risks and Technical Debt

```meta
```

The open questions below must be resolved as the system moves toward MVP. Formally tracked debt is promoted to TDRs (through `flow-spec`) and linked here.

## Open Design Questions

```meta
related: [".devbook/arc42/03-context-and-scope.md#business-context"]
```

| # | Question / gap | Risk if unresolved |
|---|---|---|
| R1 | Event and sync contracts between Dev PC Management, Repositories, and Insights are undefined. | Domains drift apart; ad-hoc integrations become hard to evolve. |
| R2 | Data-ownership boundaries for the machine registry and repository registry (desktop vs. optional cloud mirror) are unspecified. | Ambiguous source of truth; sync conflicts on registry data. |
| R3 | MVP scope per domain and per access channel is not yet defined. | Scope creep; unclear what "done" means for the first release. |
| R4 | Capture and Inbox are kept as one coupled pipeline. | A future need to own capture tooling independently forces a later, costly split. |

## Architectural Risks

```meta
related: [".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md", ".devbook/arc42/adr/0030-stored-credentials-go-through-the-os-protected-envelope.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md"]
```

| # | Risk | Mitigation direction |
|---|---|---|
| R5 | **Last-write-wins** edit conflicts can silently lose concurrent edits across devices. | Surface conflicts to the user; consider field-level merge for high-value fields. |
| R6 | The generated devbook database can lag the markdown it is built from. | A reader serves a drifted file from its markdown, and a background check rebuilds the database (`.devbook/arc42/08-crosscutting-concepts.md#devbook-database`). |
| R7 | Multiple candidate stacks are still open for some channels, especially mobile (.NET MAUI vs. Blazor PWA/Hybrid). | Decide and record the remaining stack choices via ADRs before deep implementation to avoid rework. |
| R8 | The device holds external credentials, listed below the table. | Local ADR 0030 seals every one with the OS. |
| R9 | **File-syncing the local SQLite store corrupts it.** | Local ADR 0005 replaces file sync with the sync service. Keep the workspace root on a local disk. |
| R10 | **A replica of personal task content moves into Azure**, which changes the threat model. | Partition-scoped device tokens, managed identity with a Cosmos data-plane role, and Key Vault. |
| R11 | **Two agents editing one entry** on one device: the later save silently overwrites the earlier. | A task save refuses a write based on an older `updated_at` (local ADR 0071 §7). |

- **R5:** Local ADR 0005 accepts this because it resolves whole documents, not fields. Server-assigned ordering removes clock skew as a cause (`.devbook/arc42/08-crosscutting-concepts.md#task-sync`), but the loss remains.
- **R7:** The desktop client is intended to be Windows-only and close to the .NET stack.
- **R8:** The credentials are GitHub tokens, Claude and Azure Foundry keys, and the spec-manager tokens. A sync device holds a non-exportable key instead of a secret (local ADR 0058 §2). Only a device on a host with no key store, the mobile web harness today, keeps a registration credential, and a device paired before keys deletes its credential at its next sync. The OS seal is DPAPI under the signed-in user on Windows and the platform secure store on Android. A copied settings folder carries no usable key, but code running as the same user can open them. Keys are not in the backup (ADR 0010), so a new machine or reset profile means entering them again. Rotation happens at the provider and is pasted into Settings. The MCP loopback token is retired, so `settings.json` holds only grant ids (local ADR 0058 §3).
- **R9:** This has happened. A workspace root on OneDrive produced conflicted database copies and silently reverted committed status edits.
  - The sync service replaces file sync. It is built and provisioned by hand, but its delivery pipeline and a second device's real use are unproven (`.devbook/arc42/07-deployment-view.md#provisioning-and-delivery`).
  - The Storage settings screen tells the person to keep the root on a local disk (D2). `SyncedFolderDetector` names the provider when the root sits inside a synced folder. It knows OneDrive (personal and business), Dropbox, Google Drive and iCloud Drive.
  - The detector is heuristic and warns without preventing. It misses a provider folder moved away from `%USERPROFILE%`, Google Drive mounted as a drive letter, and non-Windows machines.
  - Committing a new folder on the Storage screen copies `backlog.db` through SQLite's backup API, with everything beside it, before repointing. It refuses a folder that already holds a backlog and leaves the old folder for the user to delete. "Switch without moving" only repoints.
  - A backup to a GitHub repository (local ADR 0010) makes the loss recoverable without lessening the hazard.
  - A per-device database filename was rejected: it trades contention for two silently divergent backlogs (ADR 0005, *The database filename*).
  - A second machine on a shared folder sees the first one's writes only at restart. `backlog.db` is the one database under the root, but the per-device settings and feature-flag JSON files remain there.
- **R10:** Content that was purely local becomes cloud-resident. No account keys are
  issued. See local ADR 0005.
- **R11:** A save today is an upsert with no `updated_at` check. The change journal records
  which session lost, so its change set can be restored ([ADR 0071](adr/0071-agent-changes-are-restorable-through-a-change-journal-beside-the-store.md)).

## Technical Debt

```meta
related: [".devbook/arc42/adr/guidelines/README.md"]
```

Debt against an inherited decision sits in that decision's own **Deviations and gaps** section under `.devbook/arc42/adr/guidelines/`. Read those sections before planning work on the sync service, persistence or observability.

Debt that belongs to no single decision:

| # | Debt | Consequence |
|---|---|---|
| D1 | The organization's **coding and testing conventions** were left behind when the ADRs were imported on 2026-08-27. | Agents and contributors have no checked-in statement of those conventions. |
| D2 | ~~The **Storage settings screen describes the pre-ADR-0003 world**~~ — **resolved.** | Kept in the table because this copy caused the data loss recorded in R9. |
| D3 | ~~**No migration mechanism for the local SQLite store**~~ — **story written, residual gap narrowed.** | **There is no mechanism for a non-additive change.** |
| D4 | ~~**Archify artifacts are invisible on a branch-sourced repository.**~~ — **resolved by retiring Archify.** | None: every diagram is drawn by Mermaid, from a branch or a clone. |
| D5 | **The devbook check still prints warnings, and a set of prose findings stands deliberately** (2026-09-26). | The check is not a zero-warning signal, and agents read the deferred prose as current. |
| D6 | **The side panel reads sessions outside `ILinkedSessionStates`** (2026-11-02, the follow-up local ADR 0042 named). | One session's badge and side panel card can briefly disagree, and each refresh reads the record twice. |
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
| D25 | **The per-stack token mapping is web-only** (2026-11-30, [TDR 0023](tdr/0023-the-per-stack-token-mapping-is-web-only.md)). | None while every channel renders the web components; a native MAUI view or an IDE webview would have no tokens to read. |

- **D1:** The conventions cover C# style and testing (unit, integration, e2e, architecture). They also cover object calisthenics, validation strategy, logging and audit logging (`.devbook/arc42/adr/guidelines/README.md`). They belong in `.agents/rules/`, where they load while code is edited. See
  [TDR 0002](tdr/0002-coding-and-testing-conventions-have-no-checked-in-home.md).
- **D2:** The screen told the user every entry was a markdown file and invited them to point the folder at a synced one. Since ADR 0003 the store is one binary SQLite file. The copy now says the backlog is a single SQLite database that must stay on a local disk. It also says a file-sync folder cannot merge it and will lose edits. It was the instruction that caused the loss in R9, whose mitigation points here. `SettingsStorageCopyTests` pins the warning and the absence of the retired advice.
- **D3:** Local **ADR 0006** records the mechanism: additive, idempotent bootstrapping by the adapter on any open whose file is not stamped with the store's current schema definition. It allows three shapes and states the boundary. `updated_at` and `deleted_at` landed through it, seeded from `created_at`. The residual gap:
  - no schema version;
  - no ordered step list or record of which step has run;
  - no defined behaviour when an older build opens a newer database.

  The first non-additive change triggers building one, and ADR 0006 supersedes itself then.
- **D4:** The lazy branch snapshot (local ADR 0008, third amendment) excluded `_archify/`
  from the content fetch, and the on-demand half was never built, so a branch reader
  never saw an Archify artifact. [Local ADR 0057](adr/0057-archify-is-retired-and-mermaid-draws-every-chapter-diagram.md)
  retires Archify: the app draws every diagram with Mermaid, so a branch and a clone
  show the same thing. See
  [TDR 0001](tdr/0001-archify-artifacts-are-invisible-on-a-branch-snapshot.md).
- **D5:** This dates from plan `devbook-adoption`, entry `fix-check-findings`. Both devbook checks exit 0 with nothing blocking. They warn on the section headings inside decision and debt records and domain events, Inbox requirements proved only by `unit` tests, and terms two chapters claim. Each prose finding left standing has an owning plan entry; [TDR 0003](tdr/0003-the-devbook-check-is-not-a-zero-warning-signal.md) has the counts and list. A new warning is found by comparing counts, not by the exit code, and agents read the deferred prose as current until the owning entries land.
- **D6:** A task row's badge reads a linked session through Tasks' port, while the task's
  side panel reads the session record straight from the Sessions adapter in the shell.
  See [TDR 0004](tdr/0004-the-side-panel-reads-sessions-outside-ilinkedsessionstates.md)
  for the evidence and the options, none chosen.

- **D7–D25:** The design guidelines' known gaps, each recorded where the guideline that states the rule falls short of what is built: [TDRs 0005–0023](tdr/README.md#records). The guidelines keep their copy until the folder-ownership cleanup removes it.

New concrete debt is recorded as a TDR under `tdr/` and linked here; `tdr/README.md` is the index.




