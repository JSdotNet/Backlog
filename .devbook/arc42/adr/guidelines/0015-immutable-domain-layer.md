# ADR 0015: Immutable domain layer

```meta
related: [".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0015 (as of 2026-12-20,
`defaults/arc42/adr/0015-immutable-domain-layer.md`), imported 2026-12-20.

**Upstream still proposes this decision.** It binds nothing here beyond the pilot named below.

## Decision

**The domain layer is pure and immutable.** A behaviour takes the current state and its inputs and returns
the next state, with the events it caused.

1. State is fixed at construction: no setter and no mutable field.
2. A behaviour returns `Result<TRoot>`, never `void`. The receiver stays unchanged.
3. Every path to an instance validates. `with` runs no constructor, so only the type itself uses it, and it
   checks its rules before it copies.
4. Collections are immutable types, never a `List<T>` behind a read-only interface.
5. Equality is by id. `Version` is the concurrency token.
6. The clock, new ids and randomness are arguments.
7. Events travel with the new state, in `PendingEvents`. The pipeline handles them
   ([0006](0006-application-layer.md)).
8. Only the use case replaces the reference: load, call one behaviour, save with the version it loaded.

`JSdotNet.Domain` ships the shape as `ImmutableAggregateRoot<TSelf, TId>`, with analyzers for most of the
rules. An app that adopts this also makes a discarded `Result` an error.

## How Backlog applies it

- `JSdotNet.Domain` is referenced, so the base type and its analyzers are at hand
  ([local ADR 0079 §10](../0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#10-immutable-aggregates-derive-from-immutableaggregateroottself-tid)).
- `Goal` is the pilot: a record on `ImmutableAggregateRoot<Goal, GoalId>`, saved with the version it was
  loaded at (plan step `r12-immutable-goal` of `backlog-solution-refactor`).
- Sync's `Device`, `PairingCode`, `ConnectorClient`, `ConnectorAuthorization`, `ConnectorRefreshToken` and
  `EnrolmentTicket`, and Devbook's `DevbookAnnotation` and `DevbookSubjectState`, are records that carry the
  `IAggregateRoot` marker. None derives from the immutable base.

## Deviations and gaps

- **Every other class aggregate is mutable**, on `AggregateRoot<TId>`: `TaskItem`, `Impediment`,
  `RoadmapPlan`, `InboxItem`, `InboxList`, `InboxGroup`, `KnowledgeEvent`, `EventSeries`,
  `AttachmentRequest` and `Notification`. That base is upstream's default for an existing app.
- No analyzer yet holds an immutable aggregate free of persistence attributes; `Goal` carries none.
- `TaskItem`, `RoadmapPlan` and the Inbox aggregates create ids themselves. `TaskItem` and the Inbox
  aggregates also read the clock.
