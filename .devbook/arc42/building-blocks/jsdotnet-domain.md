# JSdotNet.Domain

```meta
code: [src/Libraries/JSdotNet.Domain, src/Core/Backlog.SharedKernel]
related: [".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/arc42/adr/guidelines/0004-result-objects-for-expected-failures.md", ".devbook/arc42/adr/guidelines/0017-http-error-contract-and-problem-details.md", ".devbook/domain/sync/context.md#interfaces"]
```

The `JSdotNet.Domain` package family gives Backlog its results and errors: an operation that
can fail for a reason its caller must handle returns a `Result`, a C# 15 union in
`JSdotNet.Domain.Results`, and a fault nobody can anticipate stays an exception. It also
carries the entity base types and the named rules of
[local ADR 0079](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md).
It is built in this repository first, under `src/Libraries/JSdotNet.Domain`, and becomes a
package Backlog takes from outside.

## Interfaces

```meta
```

```csharp
public union Result(Ok, Error);
public union Result<TValue>(Ok<TValue>, Error);

return await handler.Handle(command, ct) switch
{
    Ok<EntryDto>(var entry) => Show(entry),
    Error error => Explain(error),
};
```

- **Cases:** `Ok` for a success with nothing to hand back, `Ok<TValue>` for one with a
  value, and `Error` with its `Code`, `Message` and `ErrorType` for a failure.
- **Creating:** `Result.Success(...)` and `Result.Failure(...)`, or a plain
  `return value;` or `return error;`, which convert implicitly. `Failure` refuses
  `Error.None`.
- **Entities and rules:** `JSdotNet.Domain.Entities` and `JSdotNet.Domain.Rules`, per
  local ADR 0079, with the package's analyzers `JSDOM001`–`JSDOM003` and the `RuleCatalog`
  generator.
- **Named rules:** each invariant is a `Guard<T>` or an `Effect` whose id is
  `<context>.<aggregate>.<rule>`, and a violation is an `Error` whose `Code` is that id
  ([local ADR 0079 §3](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#3-behaviour-returns-result-coded-by-the-rule-id)).
  The id is the code inside a domain only: each published edge translates it to the code it
  already publishes.
- **Proofs:** a `[ProofFact("<rule-id>")]` from `JSdotNet.Domain.Testing` runs once with the
  rule on and once knocked out, and fails `dotnet test` unless the verdict is PROVEN
  ([§4](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#4-a-rule-is-proved-by-a-knockout-test)).
  An invariant a knockout has nothing to switch off is marked `Enforced at: structure` instead
  ([§6](../adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#6-invariant-chapters-name-their-rule)).
- **Validation, for the UI and API edge:** `JSdotNet.Validation` surfaces a rule on a form or
  command as `[Rule<T>]` and maps its `Error` with `ToValidationResult` and
  `ToValidationProblem`; `JSdotNet.Validation.Blazor` puts that `Error` on the form field
  whose `[Rule]` names it. Both depend on `JSdotNet.Domain` for the rules they surface, and
  the domain layer never references them.

## Integration

```meta
```

`Backlog.SharedKernel` references the library by project, so every module reads results the
same way:

- **Reading:** an exhaustive `switch` expression over the cases, with no `_` arm.
  **Why:** CS8509 is a build error here, so a new case breaks every switch that does
  not handle it.
- **Guarding:** a multi-step method switches on each step and goes on from the `Ok` arm
  in a local function:
  `return step switch { Ok<T>(var value) => await RestAsync(value), Error error => error };`.
  Inside a loop, the `Ok` arm's local function answers `null` and the loop returns the
  `Error?` the switch gave, when there is one. A union's own `Value` is the case it holds,
  typed `object?`, so it is never cast to a case. `ResultPayloadCastTests` fails on a cast
  such as `(Error)step.Value!` anywhere in `src/`.
- **Several statements per arm:** a switch expression over a local function per arm,
  never a `switch` statement with `case Ok<T>:` labels. **Why:** a statement compiles
  without the CS8509 check, so a new case would pass it unnoticed.
  `ResultSwitchStatementTests` fails on such a label anywhere in `src/`.

  ```csharp
  LastError = result switch
  {
      Ok<TaskSyncSummary>(var summary) => Completed(summary),
      Error error => Failed(error),
  };
  ```

- **Asserting:** a test reads the case with `Assert.IsType<Ok<T>>(result.Value).Value`
  or `Assert.IsType<Error>(result.Value)`.
- **Mapping to HTTP:** `ErrorType` picks the status of the Problem Details answer that
  inherited ADR 0017 defines, at the sync edge described in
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
| Every module, through `Backlog.SharedKernel` | Project reference | `Result`, `Result<T>`, `Error` and the rule types |
| The sync service's error answers | `SyncResults`, one switch over the error code, then its `ErrorType` | RFC 9457 Problem Details, inherited ADR 0017 |
| `Backlog.Modules.Sync.Api` | Project reference to `JSdotNet.Validation` | `ToValidationProblem` for a rule's `Error` |
| `Backlog.Modules.Work.UI` | Project reference to `JSdotNet.Validation.Blazor` | `[Rule<T>]` on a form field, the save's `Error` on that field |

| The block needs | Mechanism | Contract |
| --- | --- | --- |
| Nothing from Backlog | — | The library references only the .NET base library |
