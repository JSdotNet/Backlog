# ADR 0006: Domain layer

```meta
related: [".devbook/architecture/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0006 (dated 2026-12-20,
`defaults/arc42/adr/0006-domain-layer.md`), imported 2026-12-23.

## Decision

- **The domain model holds the business rules**: rich aggregates on the base types of
  `JSdotNet.Domain`. Every state change is a method on an aggregate root that checks named rules and
  returns a `Result`. Nothing sets a property from outside.
- The model takes no database, HTTP or clock.
- **Handlers orchestrate** and hold no business rule.
- **Validation has two layers.** The pipeline checks what the command alone can tell
  ([0007](0007-application-layer.md)). Invariants and state rules live in the domain.
- **A value object earns its place** with several fields that belong together, or a rule that spans
  them. A single id, name or number stays a primitive.
- Queries skip the model ([0005](0005-persistence.md)).
- **Consistency stops at the module.** One command is one transaction in one module, and a workflow
  across modules is eventual.

## How Backlog applies it

- Aggregates derive from `AggregateRoot<TId>`, and `Goal` from the immutable base
  ([0006a](0006a-immutable-domain-layer.md)).
- A rule is a named class with an id. It returns a `Result` coded by that id, and a knockout test proves
  it (local ADR 0079).
- An invariant's chapter names the code that enforces it, in the `domain.*.invariants.md` files.
- `InfrastructureKnowsNoContextTests` refuses a technology under a `Domain/` folder.

## Deviations and gaps

- **Nine modules have no `Domain/` folder**, among them Brain, Capture and Insights. Most of them read,
  route or report. Devbook's two aggregate records sit outside such a folder.
- **Records in Sync and Devbook carry the `IAggregateRoot` marker** without a base type
  ([0006a](0006a-immutable-domain-layer.md#how-backlog-applies-it)).
- **Consistency crosses modules**: a command that sends another module's command commits with it (local
  ADR 0086 §5).
- `TaskItem`, `InboxItem`, `InboxList` and `InboxGroup` still read the clock. `ClockReadTests` lists
  them.
