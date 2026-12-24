# Technical Debt Records

```meta
index: root
related: [".devbook/arc42/11-risks-and-technical-debt.md#technical-debt", ".devbook/arc42/adr/README.md"]
```

`11-risks-and-technical-debt.md` lists the debt and says what it costs; this folder
holds the records themselves, one per item, each
with its origin, impact, severity and the remediation options that were weighed.

Debt against an **inherited** decision is not recorded here. It lives in that decision's
own *Deviations and gaps* section under `.devbook/arc42/adr/guidelines/`, beside the rule it
falls short of.

Each record moves through `identified → planned → in-progress → resolved` in its own
`## Status` section. A resolved record stays in the folder; the row in chapter 11 is
struck through, the way D2 and D3 already are.

## Records

```meta
```

- **[0001 — Archify artifacts are invisible when the Devbook reads from a branch snapshot](0001-archify-artifacts-are-invisible-on-a-branch-snapshot.md)** — identified 2026-09-16, resolved 2026-11-19 by retiring Archify (local ADR 0091).
- **[0002 — The coding and testing conventions have no checked-in home](0002-coding-and-testing-conventions-have-no-checked-in-home.md)** — identified 2026-10-05.
- **[0003 — The devbook check is not a zero-warning signal](0003-the-devbook-check-is-not-a-zero-warning-signal.md)** — identified 2026-10-05.
- **[0004 — The side panel reads sessions outside ILinkedSessionStates](0004-the-side-panel-reads-sessions-outside-ilinkedsessionstates.md)** — identified 2026-11-02.
- **[0005 — The save indicator builds three of the five states, under different words](0005-the-save-indicator-builds-three-of-five-states-under-other-words.md)** — identified 2026-11-30.
- **[0006 — The save indicator has no Offline or Conflict state](0006-the-save-indicator-has-no-offline-or-conflict-state.md)** — identified 2026-11-30.
- **[0007 — The icon set has no size tokens and lacks the status icons](0007-the-icon-set-has-no-size-tokens-and-lacks-the-status-icons.md)** — identified 2026-11-30.
- **[0008 — Chapter reorder is unbuilt](0008-chapter-reorder-is-unbuilt.md)** — identified 2026-11-30.
- **[0009 — The roadmap drag does not autoscroll](0009-the-roadmap-drag-does-not-autoscroll.md)** — identified 2026-11-30.
- **[0010 — A dashboard part's first load does not yield](0010-a-dashboard-parts-first-load-does-not-yield.md)** — identified 2026-11-30.
- **[0011 — Some settings confirmations close their dialog before the work](0011-some-settings-confirmations-close-before-the-work.md)** — identified 2026-11-30.
- **[0012 — The storage move's change check relies on write times](0012-the-storage-moves-change-check-relies-on-write-times.md)** — identified 2026-11-30.
- **[0013 — The editing model edits fields, and is not yet WYSIWYG](0013-the-editing-model-edits-fields-and-is-not-wysiwyg.md)** — identified 2026-11-30.
- **[0014 — The escape hatch has a shortcut but not yet a command](0014-the-escape-hatch-has-a-shortcut-but-no-command.md)** — identified 2026-11-30.
- **[0015 — The escape hatch shortcut does not reach the pane from the heading rename](0015-the-escape-hatch-shortcut-does-not-reach-the-pane-from-the-heading-rename.md)** — identified 2026-11-30.
- **[0016 — Document body text renders in the chrome colour](0016-document-body-text-renders-in-the-chrome-colour.md)** — identified 2026-11-30.
- **[0017 — The live editor's undo stops at a task checkbox](0017-the-live-editors-undo-stops-at-a-task-checkbox.md)** — identified 2026-11-30.
- **[0018 — The fonts are declared but not loaded](0018-the-fonts-are-declared-but-not-loaded.md)** — identified 2026-11-30.
- **[0019 — The z-index scale is not materialized](0019-the-z-index-scale-is-not-materialized.md)** — identified 2026-11-30.
- **[0020 — `color-border` misses the 3:1 boundary contrast](0020-color-border-misses-the-3-to-1-boundary-contrast.md)** — identified 2026-11-30.
- **[0021 — Reorder announcements are polite during a grab](0021-reorder-announcements-are-polite-during-a-grab.md)** — identified 2026-11-30.
- **[0022 — Target sizes are unverified](0022-target-sizes-are-unverified.md)** — identified 2026-11-30.
- **[0023 — The per-stack token mapping is web-only](0023-the-per-stack-token-mapping-is-web-only.md)** — identified 2026-11-30.
- **[0024 — The Collections MCP reporting path is unbuilt](0024-the-collections-mcp-reporting-path-is-unbuilt.md)** — identified 2026-12-01.
- **[0025 — The session activity stream is unbuilt](0025-the-session-activity-stream-is-unbuilt.md)** — identified 2026-12-01.
- **[0026 — Session activity enrichment is unbuilt](0026-session-activity-enrichment-is-unbuilt.md)** — identified 2026-12-01.
- **[0027 — The backup's sha lookup sends the default media type](0027-the-backups-sha-lookup-sends-the-default-media-type.md)** — identified 2026-12-10.
- **[0028 — The C4 container level has no CI drift check](0028-the-c4-container-level-has-no-ci-drift-check.md)** — identified 2026-12-24.
