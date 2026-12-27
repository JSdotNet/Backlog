# TDR 0010: A dashboard part's first load does not yield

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

**A dashboard part's first load does not yield.** `DashboardPartBase` yields
before a fetch a press started (a refresh, a filter change), but not on a
part's first load. A provider that does synchronous work before its first await
would therefore hold the takeover's frame, against *Frame first* in
`design/interaction-guidelines.md#scoped-loading`. No provider is known to do so.

Carried over from:

- `design/interaction-guidelines.md`, *Materialization*, "Known gaps"

## Impact

None today; a future provider with synchronous work up front would delay the takeover's first frame.

## Remediation options

### Option A — Yield before the first load as well

- *Pro:* the rule holds whatever a provider does.
- *Con:* one extra render per part on open.

### Option B — Accept it while no provider does synchronous work

- *Pro:* no change.
- *Con:* the next provider can break it unnoticed.

## Measurable outcome

Resolved when a part's first load yields before it fetches, or the owner accepts the gap here.
