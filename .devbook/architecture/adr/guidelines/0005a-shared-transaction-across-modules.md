# ADR 0005a: Shared transaction across modules

```meta
related: [".devbook/architecture/adr/guidelines/0005-persistence.md", ".devbook/architecture/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0005a (dated 2026-12-23,
`defaults/arc42/adr/0005a-shared-transaction-across-modules.md`), imported 2026-12-23.

**Upstream still proposes this decision.** It binds nothing here.

## Decision

**Modules that share a database share a transaction.**

- A step that changes two modules in one database is a command handler of the module that owns the
  step. It sends the other module's command inside one shared transaction, so both commit or neither.
- A module still never reads or writes another module's tables.
- A module with a database or a host of its own takes part through a `[Durable]` handler
  ([0008](0008-messaging.md)).
- The shared transaction stays short: no remote call and no file write inside it.

When accepted, it replaces "modules never share one" in [0005](0005-persistence.md).

## How Backlog applies it

- Nothing is adopted. Backlog already works in much the same way: five modules share `backlog.db`, and
  a command that sends another module's command joins the unit of work already open (local ADR 0086
  §5).

## Deviations and gaps

- None while the decision is proposed. Backlog has no `SharedTransaction` type and no schema per module.
