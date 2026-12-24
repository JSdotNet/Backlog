# ADR 0082: Observability is wired once, and every log line is a `[LoggerMessage]`

```meta
date: 2026-12-23
related: [".devbook/arc42/adr/guidelines/0012-observability.md", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/domain/insights/features.md#personal-productivity-dashboard", ".devbook/arc42/09-architecture-decisions.md"]
c4: [backlog]
```

Telemetry follows inherited ADR 0012, wired once in `Backlog.Aspire.ServiceDefaults` for the
services and the MAUI hosts alike. Every product log line is a `[LoggerMessage]` method with a
constant template, enforced by the build and by a test.

## Status

```meta
```

Accepted and built, 2026-12-10. It records what chapter 8's **Observability** section held
until devbook contract 46 kept chapter 8 to concepts applied alike across contexts. A
**local** decision. It applies
[inherited ADR 0012](guidelines/0012-observability.md) and departs from none of it,
but does not cover all of it yet. The handler pipeline traces every handler (local ADR 0085 §12), and
only Sync has a `Meter` of its own. The inherited record lists the rest under its
[gaps](guidelines/0012-observability.md#deviations-and-gaps).

## Decision

```meta
```

**One wiring.** `Backlog.Aspire.ServiceDefaults` sets up OpenTelemetry for every service and
MAUI host. An application layer on the dashboard, reading errors and latency per project from
Application Insights, is not built
(`.devbook/domain/insights/features.md#personal-productivity-dashboard`).

**Logging.** Every product log line is a `[LoggerMessage]` method on the type that logs it,
with a constant message template, as inherited ADR 0012 asks. A template keeps its values as named
fields the dashboard can query, and the generated method allocates nothing when the level is
off.

```csharp
[LoggerMessage(Level = LogLevel.Warning, Message = "The MCP token broker refused grant {GrantId}: {Refusal}.")]
private static partial void LogGrantRefused(ILogger logger, Guid grantId, McpGrantRefusal refusal);
```

- **Enforced twice:** CA1848 (an `ILogger` extension call) and CA2254 (a template that is not a
  constant) are warnings under `src/`, so every build fails on them. `LoggerMessageRuleTests`
  scans the same sources, including the two MAUI heads the pull request build does not compile
  and the Razor components the analyzers cannot see. Tests may still call the extension
  methods.
- **Razor components** declare their methods in a `.razor.cs` code-behind, because the logging
  generator cannot see code the Razor generator wrote.
- **A level chosen at run time** is a `LogLevel level` parameter on a method whose attribute
  names no level.
- **Exception:** `Backlog.Sync.Api` and the desktop and mobile web harnesses use
  `LoggerMessage.Define`, also a constant template. The sync service sees two copies of the
  logging generator, and each would implement a `[LoggerMessage]` partial; the harnesses follow
  it.

## Why

```meta
```

- A log line's values reach the Aspire dashboard as named fields only when its template is
  constant; an interpolated string reaches it as one opaque message.
- The analyzers do not see the two MAUI heads the pull request build skips, nor Razor
  components, so a source scan covers what they miss.

## Rejected

```meta
```

- **`ILogger` extension calls with a template.** They allocate on every call, level off or
  not, and nothing stops an interpolated string.
- **Analyzers alone.** They miss the MAUI heads and the Razor components named above.

## Consequences

```meta
```

- A new log line costs a partial method rather than one call.
- Reworking the sync service's generator copies is the condition for dropping the
  `LoggerMessage.Define` exception.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Status says the pipeline traces every handler, and cites inherited ADR 0012, 0004 until then. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: the pipeline is built, and app-defaults renumbered its records. |
| 2026-12-23 | The `LoggerMessage.Define` exception names the sync service's host by its new name, `Backlog.Sync.Api`, and the two web harnesses by theirs. | Plan `backlog-solution-refactor`, entry `adr-0085-status-current`: the host moved to `src/App` (ADR 0085 §11), and Dev PCs added a third harness, which the exception does not cover. |
| 2026-12-20 | Status cites inherited ADR 0012 (then 0004) as imported again and names what Backlog does not cover yet. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-12-10 | Recorded: the wiring and logging rules move here from chapter 8's **Observability**, which goes. | Devbook contract 46 keeps chapter 8 to concepts applied alike across contexts, and the owner placed observability in a decision record. |
