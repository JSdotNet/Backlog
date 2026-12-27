# TDR 0019: The z-index scale is not materialized

```meta
date: 2026-11-30
related: [".devbook/design/typography-and-layout.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**The z-index scale is not materialized.** `components.css` uses small local
values (1–30) per stacking context instead. Those are not arbitrary in the
`9999` sense the rule was written against, but they are not the scale either.
Until the tokens are declared and adopted, the "use only the scale" rule is
aspirational for the web surfaces.

Carried over from:

- `design/typography-and-layout.md`, *Materialization*, "Rules and known gaps"

## Impact

Two overlays from different components can stack in an order no one chose.

## Remediation options

### Option A — Declare the `z-*` tokens and replace the local values

- *Pro:* one stacking order for the product.
- *Con:* every overlay rule changes at once.

## Measurable outcome

Resolved when `components.css` declares the z-index scale and no rule uses a literal z-index.
