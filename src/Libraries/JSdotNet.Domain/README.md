# JSdotNet.Domain

Domain building blocks for .NET applications:

- `JSdotNet.Domain.Results` — `Result`, `Result<T>`, `Ok`, `Ok<T>` and `Error`: the outcome of an
  operation that can fail for a reason the caller is expected to handle, as a C# union read with
  an exhaustive `switch`.
- `JSdotNet.Domain.Entities` — `IEntity<TId>`, `Entity<TId>` (equal by type and id),
  `IAggregateRoot` and `AggregateRoot<TId>` with its `Version` concurrency token and the domain
  events its behaviour raises.
- `JSdotNet.Domain.Rules` — named rules. `Rule.Guard<T>(id, predicate, message)` rejects a
  change: `Enforce` returns a `Result` whose `Error` code is the rule id, `Check` answers the same
  question for callers that only read. `Rule.Effect(id)` makes a change happen through a
  `static` lambda, so the hot path allocates no closure. A rule id is
  `<context>.<aggregate>.<rule>` in kebab case, as `work.task.status-lifecycle`.

```csharp
public static readonly Guard<(EntryStatus From, EntryStatus To)> StatusLifecycle =
    Rule.Guard<(EntryStatus From, EntryStatus To)>(
        "work.task.status-lifecycle",
        t => EntryStatusFlow.Allows(t.From, t.To),
        t => $"{t.From} cannot move to {t.To}");

public Result ChangeStatus(EntryStatus target)
{
    if (StatusLifecycle.Enforce((Status, target)) is Error error)
        return error;

    Status = target;
    return Result.Success();
}
```

## Where it lives

The package incubates in [JSdotNet/Backlog](https://github.com/JSdotNet/Backlog), its first
consumer, and is meant to move to [JSdotNet/app-defaults](https://github.com/JSdotNet/app-defaults)
and be published from there (Backlog local ADR 0079). Until then it is packable but not published.

This folder is self-contained so it can move as is: its own `JSdotNet.Domain.slnx`,
`Directory.Build.props`, `Directory.Packages.props` and `global.json`, none of which imports
anything from the repository around it. `JSdotNet.Domain.ArchitectureTests` fails when a project
here references a `Backlog.*` project, a package this folder's `Directory.Packages.props` does
not declare, or a path outside the folder. Every later `JSdotNet.Domain*` package and its tests
go in this folder too.

```powershell
dotnet build src/Libraries/JSdotNet.Domain/JSdotNet.Domain.slnx
dotnet test --solution src/Libraries/JSdotNet.Domain/JSdotNet.Domain.slnx
```
