# TDR 0020: `color-border` misses the 3:1 boundary contrast

```meta
date: 2026-11-30
related: [".devbook/design/color-scheme.md#surface-and-border-deviation", ".devbook/design/accessibility.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: medium
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

From `design/color-scheme.md`: `color-border` does not meet the 3:1 this document requires of UI
component boundaries. It did not meet it under the guide's values either
(2.36:1), so the gap is inherited from the org palette rather than introduced by
the deviation. A neutral around `#616166` clears 3:1 against the current base, if
the heavier divider weight is judged acceptable. Whether to raise this against the org guide or override locally is open.

From `design/accessibility.md`: **`color-border` misses the 3:1 this file asks of control boundaries:** it
measures 2.49:1 against the base surface, inherited from the org guide's
2.36:1.

Carried over from:

- `design/color-scheme.md`, *Surface and Border Deviation*, "Known gap"
- `design/accessibility.md`, *Materialization*, "Gaps, tracked rather than assumed"

## Impact

Control boundaries drawn in `color-border` fall short of WCAG AA for non-text contrast.

## Remediation options

### Option A — Override locally with a neutral around `#616166`

- *Pro:* clears 3:1 now.
- *Con:* heavier dividers, and a further deviation from the org palette.

### Option B — Raise it against the org guide

- *Pro:* fixes it for every product on the palette.
- *Con:* waits on the guide's owner.

## Measurable outcome

Resolved when `color-border` measures at least 3:1 against `color-background` on the Foundations page.
