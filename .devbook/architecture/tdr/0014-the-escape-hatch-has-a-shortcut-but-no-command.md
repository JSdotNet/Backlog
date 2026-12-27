# TDR 0014: The escape hatch has a shortcut but not yet a command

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

**The escape hatch has a shortcut but not yet a command.** `design/content-editing.md#raw-markdown-escape-hatch` asks for the raw view "via a command and keyboard
shortcut". Ctrl+Shift+M opens it and Escape closes it. The pane carries no
control that reveals it, and there is no command palette to list it in. Only
a reader who knows the shortcut can find the hatch. The command half stays
unmet until there is a palette.

Carried over from:

- `design/content-editing.md`, *Materialization*, "What is true today"

## Impact

The raw view is undiscoverable to anyone who does not know the shortcut.

## Remediation options

### Option A — List it in a command palette once one exists

- *Pro:* the rule as written.
- *Con:* waits on a palette.

### Option B — Add a control to the pane that reveals it

- *Pro:* discoverable now.
- *Con:* one more control in the detail pane.

## Measurable outcome

Resolved when the raw view can be opened without knowing the shortcut.
