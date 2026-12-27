# TDR 0021: Reorder announcements are polite during a grab

```meta
date: 2026-11-30
related: [".devbook/design/accessibility.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**Reorder announces, but politely, and only where the gesture exists.** Item
reorder carries the live region `design/accessibility.md#reorder-announcements` asks for, in both
library implementations. The regions are `polite`, where the section asks for assertive during an
active grab.

The pointer grips are `aria-hidden` and take no tab stop, deliberately: the
keyboard route is `Alt+Arrow` on the row itself.

Carried over from:

- `design/accessibility.md`, *Materialization*, "Gaps, tracked rather than assumed"

## Impact

A screen reader may queue a move's announcement behind other speech while the item is held.

## Remediation options

### Option A — Switch `TaskListView`'s and `RoadmapTimeline`'s regions to assertive while grabbed

- *Pro:* the rule as written.
- *Con:* assertive speech interrupts whatever is being read.

## Measurable outcome

Resolved when both regions are assertive during an active grab.
