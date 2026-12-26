# ADR 0012: Observability

```meta
related: [".devbook/architecture/adr/0082-observability-is-wired-once-and-every-log-line-is-a-loggermessage.md", ".devbook/architecture/06-runtime-view.md", ".devbook/architecture/07-deployment-view.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0012 (dated 2026-12-23,
`defaults/arc42/adr/0012-observability.md`), imported 2026-12-23. Timeouts and retries are in
[0013](0013-resilience.md).

## Decision

- OpenTelemetry logs, traces and metrics are configured once in ServiceDefaults. No service wires
  an exporter itself.
- The Aspire dashboard is the local backend and Azure Monitor the deployed one. The AppHost passes its
  connection string, and ServiceDefaults adds the exporter only when that is set.
- **Every use case gets its span, log scope and refusal log from the handler pipeline**
  ([0007](0007-application-layer.md)). A handler does not log its own start, end or failure.
- What else is logged is a `[LoggerMessage]` source-generated method, never string interpolation.
- A module's measurements sit in one metrics class per area, an `IMetrics` registered with
  `AddMetrics<T>()`.
- ServiceDefaults maps `/health` and `/alive`, and the AppHost waits on `/health`.
- A deployed app samples its traces, caps its daily ingestion and exports `Information` and above.
- **Six alert rules are modelled in the AppHost** and deploy with it. Each opens a GitHub issue.

## How Backlog applies it

- `Backlog.Aspire.ServiceDefaults/Extensions.cs` configures telemetry once. It exports over OTLP when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set, and the AppHost sets it. An `IMauiInitializeService` gives the
  desktop and Dev PCs heads the same wiring.
- **The pipeline traces every handler** it wraps, under the source `Backlog.SharedKernel.Handlers`,
  which ServiceDefaults registers (local ADR 0085 §12).
- Log lines are `[LoggerMessage]` methods (local ADR 0082). `LoggerMessageRuleTests` holds the rule
  and its few exceptions.
- **Sync owns its own signal.** `SyncTelemetry` declares one `ActivitySource` and one `Meter`, both
  named `Backlog.Modules.Sync`, and the sync service opts in. Custom attributes carry the
  `backlog.sync.` prefix. Owner and device ids go on spans only: on a metric they would add one
  series per person.
- Cosmos calls are traced through `AddAzureCosmosClient`, the Aspire client integration.
- HTTP instrumentation records no request or response body, and no enricher adds one.
- The AppHost models one alert, on exceptions, which sends a mail. It is not deployed yet
  ([chapter 7](../../07-deployment-view.md#provisioning-and-delivery)). The workflow
  `app-insights-exceptions.yml` files an issue per distinct problem.
- `infra/sync/main.bicep` caps the log workspace's daily ingestion.

## Deviations and gaps

- **ServiceDefaults has no Azure Monitor exporter.** The deployed sync service receives the connection
  string of its Application Insights component, and nothing reads it. So the exceptions workflow
  has no telemetry to read.
- **The phone head does not call `AddServiceDefaults()`**, so it exports no telemetry.
- ServiceDefaults registers no health checks and maps no health endpoint.
- No module but Sync has a `Meter`, and Sync's is not an `IMetrics` class.
- No sampling is set, and the other five alert rules do not exist.
- `IActivitySource` in `Backlog.Modules.Insights.Contracts` is not OpenTelemetry. It is a port over
  sources of developer activity, such as GitHub.
