# TDR 0005: The save indicator builds three of the five states, under different words

```meta
date: 2026-11-30
related: [".devbook/design/interaction-guidelines.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**The indicator builds three of the five states, under different words.** The `SaveState` enum is `Idle`, `Saving`, `Saved` and `Failed`. `Idle` renders
nothing, which is how a surface with no edit in flight stays quiet. The labels
are `Saving...`, `Saved` and `Could not save`.
`design/interaction-guidelines.md#save-state-indicator-vocabulary` names `Saving…`, `Saved` and
`Couldn't save` instead. The vocabulary's `Error` state is the enum's `Failed`.

Carried over from:

- `design/interaction-guidelines.md`, *Materialization*, "Known gaps"

## Impact

The words a person reads differ from the vocabulary the design states, and a reader of the code and of the guideline meets two names for the failed state.

## Remediation options

### Option A — Change the labels and the enum to the vocabulary

- *Pro:* one set of words everywhere.
- *Con:* renames a value tests and hosts read.

### Option B — Change the vocabulary to the built words

- *Pro:* no code change.
- *Con:* the guideline gives up the typographic ellipsis and its own state name.

## Measurable outcome

Resolved when the indicator's labels and states and the vocabulary name the same words.
