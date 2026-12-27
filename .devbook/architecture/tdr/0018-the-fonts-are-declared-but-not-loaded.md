# TDR 0018: The fonts are declared but not loaded

```meta
date: 2026-11-30
related: [".devbook/design/typography-and-layout.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: medium
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**Fonts are declared but not loaded.** Nothing in the repository ships Inter,
Poppins or Fira Code. No host has an `@font-face` rule or a webfont link, so
text falls through to the system stack. The type tokens therefore describe an
intention rather than a fact. The storybook's **Typography** story measures this
and says so on the page. Closing the gap is a product decision between two
options:

- ship the `woff2` files from the library's own `wwwroot`, since the shipping
  heads are offline-capable MAUI apps and a CDN is not an option;
- rewrite these tokens to name the system stack in use.

Carried over from:

- `design/typography-and-layout.md`, *Materialization*, "Rules and known gaps"

## Impact

Every surface renders in the system stack, so type metrics differ from what the design states and per platform.

## Remediation options

### Option A — Ship the `woff2` files from the library's `wwwroot`

- *Pro:* the declared fonts render, offline.
- *Con:* adds the font files to every head.

### Option B — Rewrite the tokens to the system stack in use

- *Pro:* no assets to ship.
- *Con:* the design gives up its typefaces.

## Measurable outcome

Resolved when the font tokens name what renders: either the fonts load, or the tokens name the system stack.
