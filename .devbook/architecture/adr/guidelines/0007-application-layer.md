# ADR 0007: Application layer

```meta
related: [".devbook/architecture/05-building-block-view.md", ".devbook/architecture/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0007 (dated 2026-12-21,
`defaults/arc42/adr/0007-application-layer.md`), imported 2026-12-23.

## Decision

**Handlers.** Each use case is a command or query record with a hand-written handler, registered under
`ICommandHandler<TCommand, TResult>` or `IQueryHandler<TQuery, TResult>`. There is no mediator and no
façade. A handler carries no HTTP type and returns its use case's own `Response`, never a domain entity.

**One pipeline** wraps every handler, whoever calls it. It comes from the `JSdotNet.Handlers` package.
From outer to inner:

| Step | What it does |
|---|---|
| Tracing | An activity and log scope per call, with the rule id on a failure |
| Validation | Checks the attributes on the command or query |
| Errors | Turns an unexpected exception into a `Failure` |

**A command handler owns its save.** It ends with `SaveChangesAsync` on its module's unit of work
([0005](0005-persistence.md)). A unit-of-work step in the pipeline is rejected, because it cannot tell
one command from a step of a larger one.

**Validation.** A command or query is a `[ValidatableType]` that `Microsoft.Extensions.Validation`
checks in the pipeline, not at the HTTP edge and not with FluentValidation. A domain rule that needs
only the command sits on it as `[Rule<TAdapter>]`. The aggregate enforces that rule again.

**Expected outcomes** are the `Result<T>` union of `JSdotNet.Results`, matched by an exhaustive
`switch`. A failure carries its errors as data, and an error's `ErrorType` says what kind it is. An
unexpected technical fault inside a handler stays an exception.

**Time.** `TimeProvider` is injected wherever code needs the current time.

## How Backlog applies it

- `src/Core/Backlog.SharedKernel/Handlers/` declares `ICommandHandler`, `IQueryHandler` and the
  decorators once. There is no mediator, FluentValidation or Scrutor in the solution.
- **Every module registers its handlers inside the pipeline.** Screens, MCP tools, endpoints, jobs and
  other modules inject the interface. `ModuleHandlerRegistrationTests` resolves each one.
- A handler takes no `HttpContext`: a sync endpoint resolves the owner from the token and passes it as a
  value.
- `JSdotNet.Results` holds `Result`, `Result<T>`, `Ok`, `Failure` and `Error`. An `Error` is a stable
  code, a message safe to show, and an `ErrorType`.
- Aggregates return their refusals as a `Failure` coded by the rule id
  ([local ADR 0079 §3](../0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#3-behaviour-returns-result-coded-by-the-rule-id)).
  Outside the domain, an edge translates the id to the code it already publishes; the
  exceptions that section names publish the id itself.
- `TimeProvider` is registered and injected. `ClockReadTests` refuses a new direct read of the clock.

## Deviations and gaps

**Deviations**, kept on purpose:

- **The pipeline is Backlog's own and has two more steps for a command**, inside the three above: a unit of
  work, and the events the command raised (local ADR 0085 §12). The decision has the handler save.
  A person kept the
  pipeline on 2026-12-23. `JSdotNet.Handlers` and `JSdotNet.UnitOfWork` are not referenced; taking them
  is a question of its own.
- **Two conditions of the sync replica travel as exceptions**, "the store is still starting" and "that
  continuation is older than the feed reaches". Neither answers the question a handler asked.
  `ReplicaFaultFilter` turns each into the problem body every other failure gets.

**Gaps:**

- **Few requests are a `[ValidatableType]`**: only a command with a named rule that needs the command
  alone, and a handler that answers a `Result`. No query is one.
- The handler interfaces leave the result type open, and a handler without a result returns a bare
  `Task`. The errors step can then only pass the exception on. The decision's interfaces always
  answer a `Result`.
- A command marked `[OutsideUnitOfWork]` spans several transactions or none (local ADR 0086 §5).
- Repositories' pull-request handlers are not registered, so they run outside the pipeline: the one
  `PullRequests` builds them over its cache (local ADR 0102 §10).
