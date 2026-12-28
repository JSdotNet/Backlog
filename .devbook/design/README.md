# Design (`.devbook/design`)

```meta
related: [".devbook/architecture/02-constraints.md#technical-constraints", ".devbook/architecture/04-solution-strategy.md#technology-choices", ".devbook/architecture/08-crosscutting-concepts.md#storage-and-sync"]
```

> `.devbook/design` is the checked-in record of the Backlog product's UX and
> visual design guidelines. It says *how the product should look and behave*
> across desktop and mobile. It complements `.devbook/architecture`
> (architecture) and `.devbook/domain` (domain model). Design tokens and UX
> guidance were adapted from the JSdotNet design style guide. This folder holds
> the relevant, product-specific rules and **is the authoritative source for
> them**; nothing is fetched from elsewhere at read time.

This folder holds **guidelines only**. Wireframes, user flows and implementation
code live elsewhere.

## Purpose

```meta
```

The Backlog product spans several UI channels that share one canonical data
format (Markdown) and one design language. These files hold the binding,
testable rules that keep those channels consistent:

- one shared set of **design tokens** (materialized in `color-scheme.md`);
- **typography, spacing, and layout**;
- **interaction behavior** (auto-save, drag-and-drop reorder, keyboard
  alternatives);
- **content editing** (direct Markdown WYSIWYG);
- a common **accessibility** target (WCAG 2.1 AA);
- a per-channel **component-library** recommendation.

## Headline Principles

```meta
```

Two product-level decisions override defaults everywhere and must be honored by
every channel and component:

| # | Principle | What it means | Detailed in |
|---|---|---|---|
| 1 | **Dark mode only** | No light theme and no toggle; every palette, contrast and elevation rule targets dark surfaces. | `color-scheme.md`, `design-principles.md#dark-mode-only` |
| 2 | **No save buttons** | Every edit auto-saves, and a save-state indicator shows the state. | `design-principles.md#no-save-buttons--auto-save-everywhere`, `interaction-guidelines.md#auto-save-no-save-buttons` |

## How to Use This Folder

```meta
```

- Treat every rule marked with **MUST** / **MUST NOT** as testable acceptance
  criteria for design review.
- Read `color-scheme.md`, `typography-and-layout.md` and
  `interaction-guidelines.md` first when building a screen or component. They
  cover the majority of decisions.
- Token names are canonical. Reference tokens by name (e.g. `color-primary`),
  never by raw hex value, in product code. `color-scheme.md` and
  `typography-and-layout.md` are the only files that declare token values; every other file references token names.
- Any decision the style guide did not settle is marked `[TODO: clarify]` and
  must be resolved before that area ships.

## Living Reference: The UI Storybook

```meta
related: [".devbook/design/color-scheme.md", ".devbook/design/typography-and-layout.md", ".devbook/design/component-libraries.md", ".devbook/architecture/05-building-block-view.md#ui-components"]
```

These files are the written rules; the **storybook** is where they are visible
and runnable. It renders every component of the shared Razor library on its own,
against the same stylesheet the desktop app links, so it is the review surface
for anything specified here. Each storybook page links the chapters here that
govern it and restates none of them.

Where each rule lives in code is [UI Components](../architecture/05-building-block-view.md#ui-components).
How a page and a story are written, and the storybook's own order, are
[`.agents/rules/storybook.md`](../../.agents/rules/storybook.md).

## Table of Contents

```meta
```

| File | Scope |
|---|---|
| [`design-principles.md`](design-principles.md) | Product-level UX principles: local-first/offline UX, keyboard-first, low-chrome, AI-first surfaces, dark-mode-only. |
| [`color-scheme.md`](color-scheme.md) | MCP-sourced dark palette, semantic and role tokens, badge, chart and integration roles, contrast, elevation, per-stack mapping. |
| [`typography-and-layout.md`](typography-and-layout.md) | Type scale, font choices, spacing scale, density, grid/layout rules, iconography, metadata lines. |
| [`interaction-guidelines.md`](interaction-guidelines.md) | Auto-save, reordering, feedback, motion, screen states, task rows, shell header, panes, group shapes, combobox, action density, timelines. |
| [`content-editing.md`](content-editing.md) | Direct Markdown editing where Markdown is canonical, and what AI may propose against a document. |
| [`accessibility.md`](accessibility.md) | WCAG AA target, keyboard nav, screen-reader announcements, focus visibility, reduced motion, target sizes. |
| [`component-libraries.md`](component-libraries.md) | Per-channel component-library research and recommendation. |
| [`effort-and-mode-chips.md`](effort-and-mode-chips.md) | The effort ladder, the four mode shapes, two stage marks (not-as-configured, inferred), and the stage-list legend. |
| [`settings-pages.md`](settings-pages.md) | The Settings screen pattern a registered page follows: panel, menu groups, badges, cards, lists, `settings/{page}` addresses. |

## Provenance

```meta
```

The visual design tokens and UX patterns in this folder were adapted from the
JSdotNet design style guide (`JSdotNet/Project-Guidelines-MCP`, `design/`). They
were imported into this repository on **2026-08-27**, and this folder is
authoritative from that date. The specific upstream guides each file drew on are named in that
file. The org palette **includes a defined dark mode**, so selecting the dark
column of the org tokens met the "dark mode only" requirement. No draft
palette was invented. There is no sync back to the upstream guide: a change here
is a change to the product's design language.
