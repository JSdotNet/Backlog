# ADR 0006: Application layer

```meta
related: [".devbook/arc42/05-building-block-view.md", ".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0006 (as of 2026-12-20,
`defaults/arc42/adr/0006-application-layer.md`), imported 2026-12-20.

## Decision

**Handlers.** Each use case is a command or query record with a hand-written handler, registered under
`ICommandHandler<TCommand, TResult>` or `IQueryHandler<TQuery, TResult>`. There is no mediator and no
façade. A handler carries no HTTP type and returns its use case's own `Response`, never a domain entity.

**One pipeline** wraps every handler, whoever calls it. From outer to inner:

| Step | What it does |
|---|---|
| Tracing | An activity and log scope per call, with the rule id on a failure |
| Validation | Checks the attributes on the command or query |
| Errors | Turns an unexpected exception into a `Failure` |
| Unit of work | One connection and one transaction per command |
| Events | Handles the events the command raised, inside that transaction |

A query skips the last two. One small `Decorate` helper in the shared core does the wiring, without
MediatR or Scrutor.

**Validation.** A command or query is a `[ValidatableType]` that `Microsoft.Extensions.Validation`
checks in the pipeline, not at the HTTP edge and not with FluentValidation. A domain rule that needs
only the command sits on it as `[Rule<TAdapter>]`. The aggregate enforces that rule again.

**Expected outcomes** are the `Result<T>` union of `JSdotNet.Results`, matched by an exhaustive
`switch`. A failure carries its errors as data, and an error's `ErrorType` says what kind it is. An
unexpected technical fault inside a handler stays an exception.

**Time.** `TimeProvider` is injected wherever code needs the current time.

## How Backlog applies it

- `src/Core/Backlog.SharedKernel/Handlers/` declares `ICommandHandler` and `IQueryHandler` once. There
  is no mediator, FluentValidation or Scrutor in the solution.
- Work, Inbox, Sync, Repositories and Capture answer their use cases through handlers. A handler takes
  no `HttpContext`: a sync endpoint resolves the owner from the token and passes it as a value.
- `JSdotNet.Results` holds `Result`, `Result<T>`, `Ok`, `Failure` and `Error`. An `Error` is a stable
  code, a message safe to show, and an `ErrorType`.
- Aggregates return their refusals as a `Failure` coded by the rule id
  ([local ADR 0079 §3](../0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#3-behaviour-returns-result-coded-by-the-rule-id)).
  Outside the domain, an edge translates the id to the code it already publishes.
- `TimeProvider` is registered and injected. `ClockReadTests` refuses a new direct read of the clock.

## Deviations and gaps

**Deviation**, kept on purpose: two conditions of the sync replica travel as exceptions, "the store is
still starting" and "that continuation is older than the feed reaches". Neither answers the question a
handler asked. `ReplicaFaultFilter` turns each into the problem body every other failure gets.

**Gaps plan `backlog-solution-refactor` closes:**

| Today | The decision | Plan step |
|---|---|---|
| No pipeline: a handler runs undecorated | Tracing, validation and errors around every handler | `r23-handler-pipeline` |
| Only a command with a named rule that needs the command alone, and a handler that answers a `Result`, is a `[ValidatableType]`; no query is | Every command and query is | `validate-commands` did those commands; no step for the rest |
| An unexpected exception reaches the caller | It becomes a `Failure` | `r23-handler-pipeline` |
| Screens, MCP tools and other modules call façades | They inject the handler interface | `pilot-tasks-drop-facades`, then each `wave3-*` step |
| Handlers return shared DTOs | Each returns its own `Response` | `pilot-tasks-drop-facades`, then each `wave3-*` step |

**Gaps no step names:**

- The pipeline handles domain events before the commit, but only the goal, the plan, the task, the
  Inbox item, the knowledge event, the event series and the notification raise one (local ADR 0086
  §6); the other aggregates announce a write through their module's change signal.
- A command marked `[OutsideUnitOfWork]` still spans several transactions (local ADR 0086 §5).
- The handler interfaces leave the result type open, and a handler without a result returns a bare
  `Task`. The decision's interfaces always answer a `Result`.
- `TaskItem`, `InboxItem`, `InboxList` and `InboxGroup` still read the clock directly. `ClockReadTests`
  lists them.
- Repositories' pull-request handlers are not registered: the one `PullRequests` builds them over its
  cache (local ADR 0102 §10). `ModuleHandlerRegistrationTests` names them as its exception.
