# TDR 0024: The Collections MCP reporting path is unbuilt

```meta
date: 2026-12-01
related: [".devbook/domain/sessions/domain.md#collections-mcp", ".devbook/domain/sessions/domain.md#session-activity-publishing", ".devbook/domain/sessions/domain.session-log.md#reporting-capability", ".devbook/domain/sessions/features.md#optional-collections-mcp-reporting", ".devbook/domain/sessions/features.md#reporting-degrades-honestly", ".devbook/domain/sessions/dependencies.md", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-12-01, found while removing the domain folder's internal copies
(plan `devbook-folder-ownership`, entry `backlog-clean-domain-internal`). No option below
is chosen; the repository owner decides which one is taken.

## The debt

The Sessions context describes an optional Collections MCP that a running session reports
start, meaningful activity and finish into, and a reporting path that reads `enabled`,
`disabled` or `degraded`. No code in `src/` publishes to such an MCP, and no type models the
publisher or the capability: a search for `SessionActivityPublishing`, `ReportingCapability`
and `Collections MCP` finds nothing outside the devbook.

The chapters that run ahead of the code, kept in `domain/` as the intended model:

- [Collections MCP](../../domain/sessions/domain.md#collections-mcp) — the term.
- [Session Activity Publishing](../../domain/sessions/domain.md#session-activity-publishing) — the domain service.
- [Reporting Capability](../../domain/sessions/domain.session-log.md#reporting-capability) — the enum.
- [Optional Collections MCP reporting](../../domain/sessions/features.md#optional-collections-mcp-reporting) and
  [Reporting degrades honestly](../../domain/sessions/features.md#reporting-degrades-honestly) — the sub-features.
- The *Collections MCP* row of [the context's dependencies](../../domain/sessions/dependencies.md), already marked **Planned**.

## Impact

A reader of the Sessions chapters meets a reporting path, its states and its privacy rules
as if the product had them. No session reports activity anywhere but its local record.

## Remediation options

### Option A — Build the publisher and the capability behind a feature flag

- *Pro:* the chapters become true as written.
- *Con:* needs a Collections MCP to report into, which nothing provides today.

### Option B — Withdraw the chapters until a collection store exists

- *Pro:* the domain folder describes only what runs.
- *Con:* the privacy rules for what a session may publish are lost with them.

## Measurable outcome

Resolved when a session's milestones reach a Collections MCP and its reporting path reads
one of the three capability states, or the chapters are withdrawn.
