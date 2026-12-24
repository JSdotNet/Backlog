# JSdotNet.Domain

```meta
code: [src/Core/Backlog.SharedKernel]
related: [".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/arc42/adr/guidelines/0007-application-layer.md", ".devbook/arc42/adr/guidelines/0009-http-api.md", ".devbook/domain/sync/context.md#interfaces", ".devbook/tech/shared.md#jsdotnet-domain-packages"]
```

The `JSdotNet.Domain` package family gives Backlog its results and errors: an operation that
can fail for a reason its caller must handle returns a `Result`, a C# 15 union, and a fault
nobody can anticipate stays an exception. `Result` lives in its own package,
`JSdotNet.Results`, with the namespace of the same name and no dependencies. `JSdotNet.Domain`
depends on it and carries the entity base types and the named rules of
[local ADR 0079](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md).
The family is five packages, published to nuget.org from `JSdotNet/app-defaults`:
`JSdotNet.Results`, `JSdotNet.Domain`, `JSdotNet.Domain.Testing`, `JSdotNet.Validation` and
`JSdotNet.Validation.Blazor`.

## Interfaces

```meta
```

```csharp
public union Result(Ok, Failure);
public union Result<TValue>(Ok<TValue>, Failure);

public sealed record Failure(ImmutableArray<Error> Errors)
{
    public Error Error => Errors[0];
}

return await handler.Handle(command, ct) switch
{
    Ok<EntryDto>(var entry) => Show(entry),
    Failure failure => Explain(failure.Errors),
};
```

- **Cases:** `Ok` for a success with nothing to hand back, `Ok<TValue>` for one with a
  value, and `Failure` for a failure: one `Error` or more, each with its `Code`, `Message` and
  `ErrorType`, and `Error` the first of them. A failure carries several errors so a command's
  validation reports every field that fails, as inherited ADR 0007 asks. `Error` is a record struct, not a case.
- **Creating:** `Result.Success(...)` and `Result.Failure(...)`, or a plain
  `return value;`, `return error;` or `return errors;` for an `ImmutableArray<Error>`, which
  convert implicitly to the `Failure` carrying them. `Failure` refuses `Error.None` and an empty
  array.
- **Markers:** `IAggregateRoot`, `IEntity` and `IDomainEvent`, none with a member. Backlog has no
  marker of its own. An entity implements `IEntity<TId>`, an `IEntity` with its `Id`.
- **Aggregates:** a mutable aggregate derives from `AggregateRoot<TId>`; an immutable one is a
  `record` deriving from `ImmutableAggregateRoot<TSelf, TId>`, equal by `Id`, with a `Version`
  and `ImmutableArray<IDomainEvent> PendingEvents`, whose behaviour returns `Result<TSelf>`.
  Analyzers reported as errors keep its subtypes immutable. `TaskItem` stays mutable until it
  moves. Both bases implement `IVersionedAggregateRoot`, so a repository can read the `Version`
  of any aggregate derived from one. An aggregate with no version and no events carries
  `IAggregateRoot` alone.
- **Domain events:** behaviour raises an `IDomainEvent` with `Raise(IDomainEvent)`, and the saving
  caller takes them with `IVersionedAggregateRoot.DequeueEvents()`, which replaces
  `ClearDomainEvents()`.
- **Value objects:** no marker interface; a `record` with a `static Result<T> Create(...)`
  factory that refuses an invalid value.
- **Command validation:** a validator runs `Microsoft.Extensions.Validation` and the
  `[Rule<T>]` attributes over a command and returns a `Result` whose `Failure` holds every error,
  each coded by its rule id.
- **Entities and rules:** `JSdotNet.Domain.Entities` and `JSdotNet.Domain.Rules`, per
  local ADR 0079, with the package's analyzers `JSDOM001`–`JSDOM003` and the `RuleCatalog`
  generator. `JSDOM004`–`JSDOM009` are errors that keep an `ImmutableAggregateRoot<TSelf, TId>`
  subtype and the records nested in it free of setters, `public` or `protected` `init`
  accessors, writable fields, mutable collections and persistence attributes. They also keep the subtype equal by its
  `Id`.
- **Named rules:** each invariant is a `Guard<T>` or an `Effect` whose id is
  `<context>.<aggregate>.<rule>`, and a violation is an `Error` whose `Code` is that id
  ([local ADR 0079 §3](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#3-behaviour-returns-result-coded-by-the-rule-id)).
  The id is the code inside a domain only: each published edge translates it to the code it already
  publishes. An edge that never published one a client relied on for that refusal answers with the
  rule id, as Work's goal and impediment refusals do.
- **Proofs:** a `[ProofFact("<rule-id>")]` from `JSdotNet.Domain.Testing` runs once with the
  rule on and once knocked out, and fails `dotnet test` unless the verdict is PROVEN
  ([§4](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#4-a-rule-is-proved-by-a-knockout-test)).
  An invariant a knockout has nothing to switch off is marked `Enforced at: structure` instead
  ([§6](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#6-invariant-chapters-name-their-rule)).
  One that names `Adapter = typeof(X)` proves a `RuleAdapter` asks its guard, and a
  `RuleCoverageGate` given the forms' assemblies fails while an adapter in them has no such
  proof.
- **Validation, for the UI and API edge:** `JSdotNet.Validation` surfaces a rule on a form or
  command as `[Rule<T>]` and maps its `Error` with `ToValidationResult` and
  `ToValidationProblem`; `JSdotNet.Validation.Blazor` puts that `Error` on the form field
  whose `[Rule]` names it. Both depend on `JSdotNet.Domain` for the rules they surface, and
  the domain layer never references them.

## Integration

```meta
```

The root `Directory.Build.props` references `JSdotNet.Domain` and `JSdotNet.Results` on every
project that does not opt out, so every module reads results the same way. Versions and the
publish-age exemption are in
[local ADR 0079 §1](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#1-a-jsdotnetdomain-package-family-taken-from-nugetorg).

- **Reading:** an exhaustive `switch` expression over the cases, with no `_` arm.
  **Why:** CS8509 is a build error here, so a new case breaks every switch that does
  not handle it. Local ADR 0079 §8 suppressed it only while `Failure` replaced the `Error`
  case; that window is closed.
- **Guarding:** a multi-step method switches on each step and goes on from the `Ok` arm
  in a local function:
  `return step switch { Ok<T>(var value) => await RestAsync(value), Failure failure => failure };`.
  Inside a loop, the `Ok` arm's local function answers `null` and the loop returns the
  failure the switch gave, when there is one. An arm that needs one error reads it as
  `Failure { Error: var error }`. A union's own `Value` is the case it holds,
  typed `object?`, so it is never cast to a case: `JSRES001`, an error, reports a cast such
  as `(Failure)step.Value!`.
- **Several statements per arm:** a switch expression over a local function per arm,
  never a `switch` statement with `case Ok<T>:` labels. **Why:** a statement compiles
  without the CS8509 check, so a new case would pass it unnoticed. `JSRES002`, an error,
  reports such a statement over a result or its `Value`.

  ```csharp
  LastError = result switch
  {
      Ok<TaskSyncSummary>(var summary) => Completed(summary),
      Failure { Error: var error } => Failed(error),
  };
  ```

- **Asserting:** a test reads the case with `Assert.IsType<Ok<T>>(result.Value).Value`
  or `Assert.IsType<Failure>(result.Value)`, and its errors from the failure's `Errors`.
- **Analyzers:** `JSRES001` and `JSRES002` ship inside the `JSdotNet.Results` package, so they
  reach every project that references it, `tests/` and the `@code` of a `.razor` file included.
- **Mapping to HTTP:** `ErrorType` picks the status of the Problem Details answer that
  inherited ADR 0009 defines, at the sync edge described in
  [Sync's interfaces](../../domain/sync/context.md#interfaces). The answer's `code` is the
  one the edge publishes, never a rule id.

The class-based members `IsSuccess`, `Error`, `Unwrap()` and `TryGetValue` are gone, and so
are the `switch` statements the sync workers and the MCP connector settings page used to
branch with.

## Dependencies

```meta
```

| Depends on the block | Mechanism | Contract |
| --- | --- | --- |
| Every project that does not opt out | Package references in the root `Directory.Build.props` | `Result`, `Result<T>`, `Error`, `Failure`, the aggregate bases, the markers `IAggregateRoot`, `IEntity` and `IDomainEvent`, `IVersionedAggregateRoot` and the rule types |
| The sync service's error answers | `SyncResults`, one switch over the error code, then its `ErrorType` | RFC 9457 Problem Details, inherited ADR 0009 |
| `Backlog.Sync.Api` | Package reference to `JSdotNet.Validation` | `ToValidationProblem` for a rule's `Error` |
| `Backlog.SharedKernel` | Package reference to `JSdotNet.Validation` | `CommandValidator`, run by the validation step of the [handler pipeline](../adr/0085-solution-structure-modules-use-case-files-and-contracts.md#12-the-handler-pipeline) |
| `Backlog.Modules.Sync`, and the `.Contracts` projects of Events, Inbox, Notifications and Work | Package reference to `JSdotNet.Validation` | `[Rule<T>]` on a request's field, and the `RuleAdapter` that asks the rule |
| `Backlog.Modules.Work.UI` | Package reference to `JSdotNet.Validation.Blazor` | `[Rule<T>]` on a form field, the save's `Error` on that field |
| The unit-test projects that prove rules | Package reference to `JSdotNet.Domain.Testing` | `[ProofFact]` and `RuleCoverageGate` |

| The block needs | Mechanism | Contract |
| --- | --- | --- |
| Nothing from Backlog | — | The packages reference no `Backlog.*` project |
