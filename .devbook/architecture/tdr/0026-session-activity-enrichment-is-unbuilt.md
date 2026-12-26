# TDR 0026: Session activity enrichment is unbuilt

```meta
date: 2026-12-01
related: [".devbook/domain/sessions/domain.md#session-activity-enrichment", ".devbook/domain/sessions/domain.session-log.md#session-enrichment-summary", ".devbook/domain/sessions/features.md#session-activity-enrichment", ".devbook/domain/sessions/features.md#latest-meaningful-activity", ".devbook/architecture/tdr/0025-the-session-activity-stream-is-unbuilt.md", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-12-01, found while removing the domain folder's internal copies
(plan `devbook-folder-ownership`, entry `backlog-clean-domain-internal`). No option below
is chosen; the repository owner decides which one is taken.

## The debt

The Sessions context describes a domain service that layers a session's reported activity
onto the locally read row and derives a `Session Enrichment Summary` — the latest
meaningful activity and when it arrived — for the session list to show. No code in `src/`
merges external activity into a session or derives that summary: a search for
`SessionActivityEnrichment` and `SessionEnrichmentSummary` finds nothing outside the devbook.

The chapters that run ahead of the code, kept in `domain/` as the intended model:

- [Session Activity Enrichment](../../domain/sessions/domain.md#session-activity-enrichment) — the domain service.
- [Session Enrichment Summary](../../domain/sessions/domain.session-log.md#session-enrichment-summary) — the value object.
- [Session activity enrichment](../../domain/sessions/features.md#session-activity-enrichment) and
  [Latest meaningful activity](../../domain/sessions/features.md#latest-meaningful-activity) — the feature and its sub-feature.

Enrichment reads the stream of [TDR 0025](0025-the-session-activity-stream-is-unbuilt.md).

## Impact

The session list shows only what the local record holds; the features read as if a row
could say what a session is doing.

## Remediation options

### Option A — Build the merge once the stream exists (TDR 0025, option A)

- *Pro:* the feature becomes true as written.
- *Con:* waits on TDRs 0024 and 0025.

### Option B — Withdraw the feature and the service with the stream

- *Pro:* the features describe only what a person can see.
- *Con:* the rule that local evidence stays authoritative is lost with them.

## Measurable outcome

Resolved when a session row shows its latest reported activity beside the local record, or
the feature and the service are withdrawn.
