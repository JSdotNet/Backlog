# ADR 0004: Observability and resilience

```meta
related: [".devbook/arc42/adr/0082-observability-is-wired-once-and-every-log-line-is-a-loggermessage.md", ".devbook/arc42/06-runtime-view.md", ".devbook/tech/shared.md#microsoftextensionshttpresilience", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0004 (dated 2026-12-15,
`defaults/arc42/adr/0004-observability-and-resilience.md`), imported 2026-12-20.

## Decision

**Observability.**

- OpenTelemetry logs, traces and metrics are configured once in ServiceDefaults. No service wires
  an exporter itself.
- The Aspire dashboard is the local backend. A deployed environment gets its exporter through the
  AppHost.
- Every log message is a `[LoggerMessage]` source-generated method, never string interpolation.
- A module emits its own traces and metrics through one `ActivitySource` and `Meter` named after
  it. ServiceDefaults registers them by name.
- ServiceDefaults maps `/health` and `/alive`.

**Resilience.**

- HTTP clients use `AddStandardResilienceHandler()` from ServiceDefaults: a timeout, jittered
  retries and a circuit breaker.
- Polly v8 pipelines are only for adapters that do not speak HTTP, configured in that adapter.
- Resilience stays at the adapter boundary. Handlers and domain code hold no retry loop.

## How Backlog applies it

- `Backlog.Aspire.ServiceDefaults/Extensions.cs` configures telemetry once. It exports over OTLP when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set, and the AppHost sets it. An `IMauiInitializeService` gives the
  MAUI heads the same wiring.
- Log lines are `[LoggerMessage]` methods (local ADR 0082). `LoggerMessageRuleTests` holds the rule
  and its few exceptions.
- **Sync owns its own signal.** `SyncTelemetry` declares one `ActivitySource` and one `Meter`, both
  named `Backlog.Modules.Sync`, and the sync service opts in. Custom attributes carry the
  `backlog.sync.` prefix. Owner and device ids go on spans only: on a metric they would add one
  series per person.
- Cosmos calls are traced through `AddAzureCosmosClient`, the Aspire client integration.
- `AddServiceDefaults()` puts the standard resilience handler on every `HttpClient` the container
  resolves.
- **Three resilience rules are Backlog's own.** An authentication failure is never resent as it is, a
  call that is not idempotent goes out once, and a call that waits for an answer has a time limit.
- HTTP instrumentation records no request or response body, and no enricher adds one.

## Deviations and gaps

**Clients with a pipeline of their own.** Each replaces the standard one, because a call is not safe
to send twice or runs longer than the standard 10 seconds:

| Client | Pipeline | Why |
|---|---|---|
| The seven replication clients, such as `TaskSyncClient` | Retries pulls only; 100 s an attempt, 5 min a call | A push sent again reads as refused by a replica that already holds it |
| `GitHub` | Retries reads only; 100 s an attempt, 5 min a call | It carries writes that must go out once, and megabyte backups |
| The spec-manager client | Retries reads only; 30 s an attempt, 2 min a call | It carries writes that must go out once |
| The Azure Maps geocoder | One retry; 10 s a call | A person is waiting for the save |
| `capture-feeds` | One retry; 10 s an attempt, 15 s a call | A person is waiting for the button they pressed |

**Outside every HTTP pipeline:**

- `CosmosClient` owns its transport. Its options set a 10-second timeout and nine retries on a rate
  limit. It has no circuit breaker.
- `DevToolService` calls the Visual Studio Marketplace over a static client with a 20-second timeout.
  Resolving it from `IHttpClientFactory` closes this gap.
- The spec-manager event stream stays open, so its client has no timeout.
- `CopilotCliLauncher` starts a process, so its timeout and cancellation take the pipeline's place.

**Gaps:**

- No module but Sync has an `ActivitySource` or a `Meter`.
  Plan step `r23-handler-pipeline` of `backlog-solution-refactor` traces every handler.
- ServiceDefaults registers no health checks and maps no health endpoint.
- Nothing reports a circuit breaker's state change as a metric.
- `IActivitySource` in `Backlog.Modules.Insights.Abstractions` is not OpenTelemetry. It is a port over
  sources of developer activity, such as GitHub.
