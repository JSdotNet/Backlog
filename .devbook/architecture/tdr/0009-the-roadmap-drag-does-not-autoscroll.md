# TDR 0009: The roadmap drag does not autoscroll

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

**The roadmap drag does not autoscroll.** `design/interaction-guidelines.md#autoscroll` is written for any
scrollable container, and the task list satisfies it. It has an edge zone at
each end of the container, where the scroll speed rises with depth into the zone
up to a cap. The timeline's own gesture, `backlogRoadmapTimeline`, carries no
scroll logic at all, so a bar cannot be dragged past the edge of what the
timeline is showing. The rule is unmet there, not misstated here.

Carried over from:

- `design/interaction-guidelines.md`, *Materialization*, "Known gaps"

## Impact

Moving a bar to a date outside the visible range takes two steps: scroll, then drag.

## Remediation options

### Option A — Hand the timeline's gesture to the shared edge-autoscroll loop, as the Board and the Calendar do

- *Pro:* one loop for every pointer drag.
- *Con:* the timeline positions its scroller in rem, where the loop's other callers work in pixels.

## Measurable outcome

Resolved when a roadmap bar dragged into the timeline's edge zone scrolls it.
