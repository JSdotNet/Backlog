# TDR 0008: Chapter reorder is unbuilt

```meta
date: 2026-11-30
related: [".devbook/design/interaction-guidelines.md#materialization", ".devbook/design/accessibility.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

Two design files recorded the gap, in the words below; each *Materialization* section now links this record instead.

`design/interaction-guidelines.md` read: **Chapter reorder is unbuilt.** Nothing in the product reorders *chapters
within a document*. No grip, keyboard move or announcement exists for it in the
library or in any host. `#keyboard-accessible-reordering` and the chapter half of
`#nesting--indent-rules-chapters` are therefore requirements waiting on an
implementation, not a built gesture falling short of them. There is no review
surface to ask for until there is something to review.

`design/accessibility.md` read: Reordering *chapters within a document* is unbuilt altogether, so the rule is unmet for want
of a gesture, not a region. That includes the indent announcement.

Carried over from the *Materialization* section of `design/interaction-guidelines.md`
and `design/accessibility.md`.

## Impact

A person moves a chapter only by cutting and pasting its source, and the keyboard and announcement rules for chapters have nothing to apply to.

## Remediation options

### Option A — Build chapter reorder on the item reorder's machinery in `TaskListView`

- *Pro:* one gesture for items and chapters.
- *Con:* a chapter carries nesting the item list does not.

### Option B — Withdraw the chapter rules until a surface needs them

- *Pro:* no work.
- *Con:* the guideline no longer says how it should behave.

## Measurable outcome

Resolved when a chapter can be moved by pointer and by key, with its announcement, or the chapter rules are withdrawn.
