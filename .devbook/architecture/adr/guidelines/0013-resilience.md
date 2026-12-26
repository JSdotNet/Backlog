# ADR 0013: Resilience

```meta
related: [".devbook/tech/shared.md#microsoftextensionshttpresilience", ".devbook/architecture/06-runtime-view.md", ".devbook/architecture/adr/guidelines/0012-observability.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0013 (dated 2026-12-23,
`defaults/arc42/adr/0013-resilience.md`), imported 2026-12-23.

**Upstream's record is a draft.** Its first three rules come from the accepted observability and resilience
record it was split from.

## Decision

- HTTP clients use `AddStandardResilienceHandler()` from ServiceDefaults: a timeout, jittered
  retries and a circuit breaker. A service that needs something else overrides the handler's options.
- Polly v8 pipelines are only for adapters that do not speak HTTP, configured in that adapter.
- Resilience stays at the adapter boundary. Handlers and domain code hold no retry loop.
- Nothing that retries runs inside a command's transaction ([0005](0005-persistence.md)).
- Every call has a timeout. A write that may be retried is idempotent.
- Addresses come from service discovery, never from code.
- One W3C trace context follows a request across every hop. No correlation header of our own is added.

## How Backlog applies it

- `AddServiceDefaults()` puts the standard resilience handler on every `HttpClient` the container
  resolves, in every host but the phone.
- **Three resilience rules are Backlog's own.** An authentication failure is never resent as it is, a
  call that is not idempotent goes out once, and a call that waits for an answer has a time limit.

These clients override the handler's options, because a call is not safe to send twice or runs longer than
the standard 10 seconds:

| Client | Pipeline | Why |
|---|---|---|
| The seven replication clients, such as `TaskSyncClient` | Retries pulls only; 100 s an attempt, 5 min a call | A push sent again reads as refused by a replica that already holds it |
| `GitHub` | Retries reads only; 100 s an attempt, 5 min a call | It carries writes that must go out once, and megabyte backups |
| The spec-manager client | Retries reads only; 30 s an attempt, 2 min a call | It carries writes that must go out once |
| The Azure Maps geocoder | One retry; 10 s a call | A person is waiting for the save |
| `capture-feeds` | One retry; 10 s an attempt, 15 s a call | A person is waiting for the button they pressed |

## Deviations and gaps

**Outside every HTTP pipeline**, on purpose:

- `CosmosClient` owns its transport. Its options set a 10-second timeout and nine retries on a rate
  limit. It has no circuit breaker.
- The spec-manager event stream stays open, so its client has no timeout.
- `ProcessCopilotCliLauncher` starts a process, so its timeout and cancellation take the pipeline's
  place.

**Gaps:**

- **The phone head does not call `AddServiceDefaults()`.** Its sync, update check and download clients have
  no resilience handler.
- The Dev PCs app and its harness build their GitHub client with `new HttpClient`, with a timeout and no
  pipeline.
- `DevToolService` calls the Visual Studio Marketplace over a static client with a 20-second timeout.
  Resolving it from `IHttpClientFactory` closes this gap.
- Nothing reports a circuit breaker's state change as a metric.
