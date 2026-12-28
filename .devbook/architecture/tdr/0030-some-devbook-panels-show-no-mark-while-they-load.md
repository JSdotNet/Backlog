# TDR 0030: Some Devbook panels show no mark while they load

```meta
date: 2026-12-29
related: [".devbook/design/interaction-guidelines.md#scoped-loading", ".devbook/design/interaction-guidelines.md#loading-states", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-12-29, found by comparing the design guidelines with the app.
No option below is chosen; the repository owner decides which one is taken.

## The debt

**Some Devbook panels say nothing while the person waits for a file.**
`design/interaction-guidelines.md#scoped-loading` asks for a skeleton on a first load, and for
a header spinner on a refresh the person waits on.

| Panel | When | What shows |
|---|---|---|
| Domain, As written (`DomainViewAsWritten`) | First load, which is also each file picked in the menu | An empty section |
| Domain, As written | Another file of the same page picked | The previous file, with no mark |
| Domain, most card pages | Another file picked | Nothing until the file is read |
| Architecture and instructions | Another file picked | No mark |

The panel that draws the AI and design folders, `DocumentDevbookView`, does show a header
spinner when another file is picked.

## Impact

A slow read looks like an empty chapter, or like a press that did nothing. Files are read from
the local disk, so the wait is usually short.

## Remediation options

### Option A — Give the panels the loaders the guideline asks for

- *Pro:* the header spinner exists already, as `FileView`'s `Refreshing`.
- *Con:* each panel needs the delay that keeps a fast read from flashing a loader.

## Measurable outcome

Resolved when each panel in the table shows a loader for a read that takes longer than the
delay in `design/interaction-guidelines.md#timing`.
