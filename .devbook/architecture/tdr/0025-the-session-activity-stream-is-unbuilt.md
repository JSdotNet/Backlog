# TDR 0025: The session activity stream is unbuilt

```meta
date: 2026-12-01
related: [".devbook/domain/sessions/domain.session-log.md#session-activity-stream", ".devbook/domain/sessions/domain.session-log.md#session-activity-entry", ".devbook/domain/sessions/model.md", ".devbook/architecture/tdr/0024-the-collections-mcp-reporting-path-is-unbuilt.md", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-12-01, found while removing the domain folder's internal copies
(plan `devbook-folder-ownership`, entry `backlog-clean-domain-internal`). No option below
is chosen; the repository owner decides which one is taken.

## The debt

The Sessions context models externally reported activity as a `Session Activity Stream`
of `Session Activity Entry` values, keyed by session identity, de-duplicated by `event_id`
and ordered by per-session sequence. No such types exist in `src/`: a search for
`SessionActivityStream` and `SessionActivityEntry` finds nothing outside the devbook. The
`AgentSessionActivity` the insights and roadmap code read is the local activity window,
not this stream.

The chapters that run ahead of the code, kept in `domain/` as the intended model:

- [Session Activity Stream](../../domain/sessions/domain.session-log.md#session-activity-stream) — the value object.
- [Session Activity Entry](../../domain/sessions/domain.session-log.md#session-activity-entry) — the value object.
- Their classes and associations in the [Sessions model](../../domain/sessions/model.md).

The stream is only filled by the Collections MCP path, [TDR 0024](0024-the-collections-mcp-reporting-path-is-unbuilt.md).

## Impact

A reader of the Sessions model sees an activity stream on every agent session that no
session has.

## Remediation options

### Option A — Build the stream with the Collections MCP path (TDR 0024, option A)

- *Pro:* the stream has a source the day it exists.
- *Con:* waits on TDR 0024.

### Option B — Withdraw the value objects with the Collections MCP chapters

- *Pro:* the model shows only what runs.
- *Con:* the de-duplication and ordering rules are lost with them.

## Measurable outcome

Resolved when a session's reported activity is read back as an ordered, de-duplicated
stream, or the value objects are withdrawn.
