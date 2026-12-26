# TDR 0017: The live editor's undo stops at a task checkbox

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

**The live editor's undo stops at a task checkbox.** Its keys are the editor's
only from the open block's source or a focused rendered block. A tick leaves
focus on a task checkbox, where Ctrl/Cmd+Z, Ctrl/Cmd+Shift+Z and Ctrl+Y are
ignored. The tick just made therefore cannot be undone from the keyboard
without moving focus first. That falls short of
`interaction-guidelines.md#undo-and-history`, "Undo always available".

Carried over from:

- `design/content-editing.md`, *Materialization*, "What is true today"

## Impact

A tick made by mistake needs a focus move before it can be undone.

## Remediation options

### Option A — Handle the undo keys on the task checkbox too

- *Pro:* undo from wherever a tick leaves focus.
- *Con:* the checkbox has to reach the editor's history.

## Measurable outcome

Resolved when Ctrl/Cmd+Z undoes a tick with focus still on its checkbox.
