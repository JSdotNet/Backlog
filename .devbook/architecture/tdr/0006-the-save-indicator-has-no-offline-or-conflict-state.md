# TDR 0006: The save indicator has no Offline or Conflict state

```meta
date: 2026-11-30
related: [".devbook/design/interaction-guidelines.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: medium
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**No `Offline` or `Conflict` save state.** Both states are specified in
`design/interaction-guidelines.md#save-state-indicator-vocabulary`, and both need building before sync ships.

Carried over from:

- `design/interaction-guidelines.md`, *Materialization*, "Known gaps"

## Impact

A save that cannot reach the sync service, or meets a concurrent edit, has no state of its own to show.

## Remediation options

### Option A — Add both states to `SaveState` and the indicator

- *Pro:* the vocabulary is met before sync ships.
- *Con:* each host has to decide when it raises them.

## Measurable outcome

Resolved when the indicator draws an Offline and a Conflict state a host can raise.
