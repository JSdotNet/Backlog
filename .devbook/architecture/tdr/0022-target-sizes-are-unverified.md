# TDR 0022: Target sizes are unverified

```meta
date: 2026-11-30
related: [".devbook/design/accessibility.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: medium
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**Target sizes are unverified.** No test asserts the ≥ 44 × 44 px minimum, and
dense rows are exactly where it tends to fail. The badge-sized sync direction picker,
the Clusters map's dots, the 24 × 44 px drag grips, the 32 px caption
toggles, the Devbook menu's open remark count and the Brain chip's ↗ segment are the six recorded exceptions (`design/accessibility.md#target-sizes-and-text`), not gaps.

Carried over from:

- `design/accessibility.md`, *Materialization*, "Gaps, tracked rather than assumed"

## Impact

A target below the minimum can ship without anything noticing.

## Remediation options

### Option A — Measure every interactive element's box in the storybook and fail below 44 × 44 px outside the recorded exceptions

- *Pro:* the rule is held, not assumed.
- *Con:* a test over every story.

## Measurable outcome

Resolved when a test asserts the minimum target size outside the recorded exceptions.
