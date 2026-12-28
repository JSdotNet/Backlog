# TDR 0012: The storage move's change check relies on write times

```meta
date: 2026-11-30
related: [".devbook/design/interaction-guidelines.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: medium
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**A move's change check relies on write times.** Moving the storage folder
copies in the background and refuses the move if the backlog changed during
the copy. On FAT32 or exFAT, write times are coarse enough that a same-length
write inside that window could go unseen.

Carried over from:

- `design/interaction-guidelines.md`, *Materialization*, "Known gaps"

## Impact

On a FAT32 or exFAT volume, an edit made during the copy could be left behind in the old folder.

## Remediation options

### Option A — Compare a content hash instead of the write time and length

- *Pro:* detects every change.
- *Con:* reads the files twice.

### Option B — Block edits while the copy runs

- *Pro:* nothing can change during the copy.
- *Con:* the app is read-only for the copy's length.

## Measurable outcome

Resolved when a write during the copy is detected on every file system the move allows.
