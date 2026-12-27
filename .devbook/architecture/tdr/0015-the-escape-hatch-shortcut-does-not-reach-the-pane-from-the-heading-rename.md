# TDR 0015: The escape hatch shortcut does not reach the pane from the heading rename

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

**The shortcut does not reach the pane from one field.** The entry's heading
rename contains its own keydown (`interaction-guidelines.md#task-rows`,
"Escape belongs to the innermost draft"). The boundary stops the whole keydown,
not Escape alone, so Ctrl+Shift+M does not reach the pane from inside the
heading rename.

From anywhere else in the pane the shortcut opens and closes the hatch; from
that field the way to it is to leave it first. Whether that price is
acceptable, or whether the shortcut should be lifted out of the pane's own
handler so it is heard everywhere, is undecided.
[Issue #366](https://github.com/JSdotNet/Backlog/issues/366) decided that the
task fields contain Escape, and left this one question unsettled.

Carried over from:

- `design/content-editing.md`, *Materialization*, "What is true today"

## Impact

From the heading rename, the shortcut does nothing.

## Remediation options

### Option A — Contain Escape alone in the heading rename

- *Pro:* the shortcut is heard from every field.
- *Con:* the boundary has to name the keys it stops.

### Option B — Accept it

- *Pro:* no change.
- *Con:* one field where the shortcut is dead.

## Measurable outcome

Resolved when Ctrl+Shift+M opens the hatch from the heading rename, or the owner accepts the gap here.
