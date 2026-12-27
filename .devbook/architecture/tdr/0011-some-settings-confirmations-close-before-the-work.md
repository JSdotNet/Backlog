# TDR 0011: Some settings confirmations close their dialog before the work

```meta
date: 2026-11-30
related: [".devbook/design/interaction-guidelines.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**Some acts still close their dialog before the work.** The device and sync
forget/reset confirmations in Settings run synchronously and close at once, so
they show no busy state. They are quick, but they are not built to the
*Busy Actions* rules (`design/interaction-guidelines.md#busy-actions`).

Carried over from:

- `design/interaction-guidelines.md`, *Materialization*, "Known gaps"

## Impact

Should either act become slow, the dialog would vanish before the work is done and give no sign that it is still running.

## Remediation options

### Option A — Run both through `ConfirmDialog`'s busy state

- *Pro:* the same behaviour as every other act.
- *Con:* small change to two Settings pages.

## Measurable outcome

Resolved when the forget and reset confirmations stay open and busy until their act lands.
