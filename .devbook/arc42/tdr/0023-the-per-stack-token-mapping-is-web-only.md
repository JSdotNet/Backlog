# TDR 0023: The per-stack token mapping is web-only

```meta
date: 2026-11-30
related: [".devbook/design/color-scheme.md#materialization", ".devbook/arc42/05-building-block-view.md#ui-components", ".devbook/arc42/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**Not yet materialized:** The per-stack mapping (`design/color-scheme.md#per-stack-token-mapping`) is web-only in practice.
There is no mobile MAUI `ResourceDictionary` and no IDE webview yet, so the CSS
custom properties are currently the whole story.

Carried over from:

- `design/color-scheme.md`, *Materialization*, "Not yet materialized"

## Impact

None while every channel renders the web components; a native MAUI view or an IDE webview would have no tokens to read.

## Remediation options

### Option A — Generate the other stacks from `components.css` when the first native consumer appears

- *Pro:* one source for every stack.
- *Con:* a generator to keep.

## Measurable outcome

Resolved when every stack that renders UI reads the tokens from one declaration, or the mapping is narrowed to the web stack.
