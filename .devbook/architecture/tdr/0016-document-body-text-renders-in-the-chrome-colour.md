# TDR 0016: Document body text renders in the chrome colour

```meta
date: 2026-11-30
related: [".devbook/design/content-editing.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**Body text renders in `color-text-secondary`.** `design-principles.md#low-chrome-content-first`
reserves `color-text-primary` for content and `color-text-secondary` for
chrome. The read view has that the other way round for paragraphs, list items
and code blocks. The live editor's raw passthrough block draws its author
text the same way. It reads as intended inside a dense card and washed-out in a
document; a document surface SHOULD move to `color-text-primary`.

Carried over from:

- `design/content-editing.md`, *Materialization*, "What is true today"

## Impact

Long documents read washed-out against the guideline's own content colour.

## Remediation options

### Option A — Move document surfaces to `color-text-primary` and keep the secondary colour in dense cards

- *Pro:* each surface takes the colour its role asks for.
- *Con:* the read view needs to know which surface it is in.

## Measurable outcome

Resolved when a document surface draws its body text in `color-text-primary`.
