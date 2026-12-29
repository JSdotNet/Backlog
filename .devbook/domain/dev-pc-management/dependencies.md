# Dev PC Management

```meta
type: dependencies
related: [.devbook/architecture/08-crosscutting-concepts.md#published-languages, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
```

> Dependencies this bounded context has on other bounded contexts or
> modules, and known dependents. Note the DDD relationship pattern,
> integration mechanism, and published contract for each relationship.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| Native package managers (external) | ACL | Command execution on the target machine | `.devbook/domain/dev-pc-management/domain.md#remote-update` | Each tool's own update command. |

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Insights](../insights/features.md#personal-productivity-dashboard) | OHS + Published Language (Dev PC Management = supplier) | Published event; not built | `.devbook/domain/dev-pc-management/domain.md#machinestatuschanged`, `.devbook/domain/dev-pc-management/domain.md#complianceupdated` | Machine status and compliance changes. |

## Notes

- This context depends on no other bounded context, although Dev PCs is a window in Backlog
  ([ADR 0103](../../architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md)). An
  architecture test holds its module to its own contracts and the shared kernel.
- Dev PC Management owns the team tool baseline: its
  [tool catalog](features.md#copilot-tool-catalog) declares it, and no other
  context defines one (local ADR 0085 §1).
- Package-manager execution is behind an anti-corruption layer per tool, so
  external command semantics never leak into the domain model.
- Which agent ran where is Sessions' [Session Log](../sessions/domain.session-log.md#session-log),
  for the reason [context.md](context.md) gives.
