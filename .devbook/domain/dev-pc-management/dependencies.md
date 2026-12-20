# Dev PC Management

```meta
type: dependencies
related: [.devbook/arc42/06-runtime-view.md#remote-pc-wake-and-status-update, .devbook/arc42/08-crosscutting-concepts.md#published-languages]
```

> Dependencies this bounded context has on other bounded contexts or
> modules, and known dependents. Note the DDD relationship pattern,
> integration mechanism, and published contract for each relationship.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | Customer/Supplier (Dev PC Management = customer) | Id reference to work items | `.devbook/domain/work/domain.task.md#task` | Compliance gaps can drive update tasks. |
| Shared kernel device identity | Shared Kernel | Shared kernel type | `.devbook/domain/work/domain.md#device` | The device identity a [Machine](domain.md#machine) is built over. |
| [Sessions](../sessions/domain.session-log.md#session-log) | Customer/Supplier (Dev PC Management = customer) | Infrastructure adapter | `.devbook/domain/sessions/domain.session-log.md#session-log` | The other machines its replicated session records name. |
| Native package managers (external) | ACL | Command execution on the target machine | `.devbook/domain/dev-pc-management/domain.md#remote-update` | Each tool's own update command. |
| Cloud service (relay/broker) | ACL | Relay and brokering ([Remote PC Wake and Status Update](../../arc42/06-runtime-view.md#remote-pc-wake-and-status-update)) | `.devbook/domain/dev-pc-management/domain.md#remote-control` | Registration, wake relay and connection details. |

- **Shared kernel device identity:** the port is the shared kernel's ([Brain, Inbox, Insights and Dev PC adapters](../../arc42/05-building-block-view.md#brain-inbox-insights-and-dev-pc-adapters)).
- **Sessions:** An adapter reads the session source for the machines the session
  records name ([Sessions adapters](../../arc42/05-building-block-view.md#sessions-adapters)).

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Insights](../insights/features.md#personal-productivity-dashboard) | Customer/Supplier (Dev PC Management = supplier) | In-process read of a published port ([Published languages](../../arc42/08-crosscutting-concepts.md#published-languages)) | `.devbook/domain/dev-pc-management/domain.md#machine` | The machines its machine filter offers. |
| [Insights](../insights/features.md#personal-productivity-dashboard) | OHS + Published Language (Dev PC Management = supplier) | Published event; not built | `.devbook/domain/dev-pc-management/domain.md#machinestatuschanged`, `.devbook/domain/dev-pc-management/domain.md#complianceupdated` | Machine status and compliance changes. |
| [Sessions](../sessions/domain.session-log.md#session-log) | Customer/Supplier (Dev PC Management = supplier) | Registry lookup by id; not built | `.devbook/domain/dev-pc-management/domain.md#machine` | Which registered [Machine](domain.md#machine) an `Environment` is. |

- **Sessions:** This lookup is not built. A session's `EnvironmentId` is the device
  identity a Machine's `MachineId` is built over, so the two already name the same
  box and nothing is asked of the registry yet. Sessions owns the session subject;
  see `.devbook/domain/sessions/dependencies.md`.

## Notes

- **Decided, not built:** [ADR 0103](../../arc42/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md)
  makes Dev PCs an app of its own that needs no Backlog module. The Machine and the machine
  list move to Sessions, and Insights reads them there (local ADR 0073 §7, amended); the Work,
  Sessions, device identity and cloud rows above leave with that move, and these tables change
  in the same pull request as the code.
- Dev PC Management owns the team tool baseline: its
  [tool catalog](features.md#copilot-tool-catalog) declares it, and no other
  context defines one (local ADR 0073 §5).
- Package-manager execution is behind an anti-corruption layer per tool, so
  external command semantics never leak into the `Machine` model.
- The desktop app is dual-role: an agent that registers and reports, and a client
  that initiates connections. That is an architecture concern, not a domain split.
- Which agent ran where is Sessions' [Session Log](../sessions/domain.session-log.md#session-log),
  for the reason [context.md](context.md) gives.
