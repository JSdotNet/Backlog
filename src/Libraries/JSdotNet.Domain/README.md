# JSdotNet.Domain

Domain building blocks for .NET applications:

- `JSdotNet.Results`, a package of its own that depends on nothing and that `JSdotNet.Domain`
  brings along — `Result`, `Result<T>`, `Ok`, `Ok<T>`, `Failure` and `Error`: the outcome of
  an operation that can fail for a reason the caller is expected to handle, as a C#
  union read with an exhaustive `switch`. A result is `Ok` (or `Ok<T>`, holding the value) or a
  `Failure` carrying one `Error` or more, in the order they were found; `Error` is a record struct,
  not a case. Returning an `Error`, or an `ImmutableArray<Error>`, where a result is expected
  converts it to the `Failure` carrying it, so a switch has exactly two arms:

  ```csharp
  return result switch
  {
      Ok<Entry>(var entry) => entry.Title,
      Failure failure => failure.Error.Message, // failure.Errors holds them all
  };
  ```

  CS8509 is an error, so a switch that misses the `Failure` arm does not build.

  The package carries its Roslyn analyzers, so taking it, or `JSdotNet.Domain`, switches them on:

  | Id | Default | Reports |
  | --- | --- | --- |
  | `JSRES001` | error | A cast of a `Result` or `Result<T>`'s `Value`, typed `object?`, to `Ok`, `Ok<T>`, `Failure` or `Error`, which throws when the result holds another case; an `as` is not reported |
  | `JSRES002` | error | A `switch` statement over a `Result` or `Result<T>`, or over its `Value`, with a label that names `Ok`, `Ok<T>`, `Failure` or `Error`: CS8509 checks a `switch` expression only |

  Neither follows a `Value` kept in a variable first. Both read generated code too, because the
  `@code` of a `.razor` file compiles as generated code.
  A project that references `JSdotNet.Results` by `ProjectReference` adds
  `src/JSdotNet.Results.Analyzers` as an `Analyzer` reference itself.
- `JSdotNet.Domain.Entities` — three markers with no member, `IEntity`, `IAggregateRoot` and
  `IDomainEvent`, and the types that carry state:
  - `IEntity<TId>`, an `IEntity` with its `Id`, and `Entity<TId>`, equal by type and id.
  - `IVersionedAggregateRoot`, an `IAggregateRoot` with a `Version` concurrency token and the
    domain events its behaviour raised, which `DequeueEvents()` hands to the saving caller.
  - `AggregateRoot<TId>` and its immutable counterpart `ImmutableAggregateRoot<TSelf, TId>`
    (below), which both implement it. An aggregate that needs neither a version nor events
    carries `IAggregateRoot` alone.
- `JSdotNet.Domain.Rules` — named rules. `Rule.Guard<T>(id, predicate, message)` rejects a
  change: `Enforce` returns a `Result` whose `Failure` carries an `Error` coded by the rule id, `Check` answers the same
  question for callers that only read. `Rule.Effect(id)` makes a change happen through a
  `static` lambda, so the hot path allocates no closure: `Apply(state, argument, change)` changes
  an object in place, and `Apply(value, argument, change)` with a lambda that returns the new
  value replaces a value, such as a record updated with `with`, and returns it. A rule id is
  `<context>.<aggregate>.<rule>` in kebab case, as `work.task.status-lifecycle`.

- Analyzers, shipped in the `JSdotNet.Domain` package under `analyzers/dotnet/cs` and on as soon
  as it is taken:

  | Id | Severity | Reports |
  | --- | --- | --- |
  | `JSDOM001` | error | A constant rule id passed to `Rule.Guard` or `Rule.Effect` that is not `<context>.<aggregate>.<rule>` in kebab case, and every rule whose id another rule in the compilation also uses |
  | `JSDOM002` | warning | A public instance method of an `Entity<TId>`, `AggregateRoot<TId>` or `ImmutableAggregateRoot<TSelf, TId>` subtype that changes its state — assigns a member, raises a domain event, adds to or removes from a collection it holds, or builds a new version with `with` — and returns `void` instead of `Result` or `Result<T>`; an immutable aggregate's `Result<TSelf>` is the transition it expects. In any member of an immutable aggregate, whatever it returns, a new version — a `with` on the instance or a `Raise` — left as a statement or assigned to `_` |
  | `JSDOM003` | warning | A `throw` in an `Entity<TId>`, `AggregateRoot<TId>` or `ImmutableAggregateRoot<TSelf, TId>` subtype, or a type nested in one, of anything but `ArgumentException` and its subtypes; a rethrow and a throw helper such as `ArgumentNullException.ThrowIfNull` are not reported |
  | `JSDOM004` | error | A `set` accessor, of any accessibility, on an `ImmutableAggregateRoot<TSelf, TId>` subtype or a record nested in one |
  | `JSDOM005` | error | A `public` or `protected` `init` accessor on such a type, `internal` combinations included, so neither outside code nor a subtype can `with` it; a nested record's positional parameters are its construction and are not reported |
  | `JSDOM006` | error | A field on such a type that is not `readonly` |
  | `JSDOM007` | error | An instance field or auto-property on such a type typed as a mutable collection: an array, or any type implementing `ICollection<T>` or `ICollection` outside `System.Collections.Immutable` and `System.Collections.Frozen` (their nested builders included), as `List<T>`, `Dictionary<TKey, TValue>` or `HashSet<T>` |
  | `JSDOM008` | error | An `ImmutableAggregateRoot<TSelf, TId>` subtype with an instance field of its own — a property's backing field and a positional parameter included, its `Id` override's not — that does not declare both `Equals` over its own type and `GetHashCode()`, so C# compares it field by field |

  Raise the warnings for code that has moved to the rules with
  `dotnet_diagnostic.JSDOM002.severity = error` in its `.editorconfig`. A build that lists them in
  `WarningsNotAsErrors` keeps them warnings whatever `.editorconfig` says; clear that list for the
  project instead.

```csharp
public static readonly Guard<(EntryStatus From, EntryStatus To)> StatusLifecycle =
    Rule.Guard<(EntryStatus From, EntryStatus To)>(
        "work.task.status-lifecycle",
        t => EntryStatusFlow.Allows(t.From, t.To),
        t => $"{t.From} cannot move to {t.To}");

public Result ChangeStatus(EntryStatus target)
{
    if (StatusLifecycle.Enforce((Status, target)) is Failure refused)
        return refused;

    Status = target;
    return Result.Success();
}
```

The `JSdotNet.Domain` package carries a source generator that writes a `RuleCatalog` into every
assembly declaring a rule as a static field or property: each rule's id, declaring type and
member. A rule it cannot list (an id that is not a constant, a generic declaring type, an
instance member) or an id declared twice is a warning, `JSDOMGEN001` to `JSDOMGEN003`. A project
that references `JSdotNet.Domain` by `ProjectReference` adds `src/JSdotNet.Domain.Generators` as an
`Analyzer` reference itself; analyzers do not flow across project references.

## Immutable aggregates and value objects

An immutable aggregate is a `sealed record` deriving from `ImmutableAggregateRoot<TSelf, TId>`
with itself as `TSelf`. Its behaviour never changes it: each transition returns a new version,
built with `with`, and the caller keeps that one.

```csharp
public sealed record Booking : ImmutableAggregateRoot<Booking, BookingId>
{
    private Booking(BookingId id, int nights) => (Id, Nights) = (id, nights);

    public override BookingId Id { get; }
    public int Nights { get; private init; }

    public static Result<Booking> Book(BookingId id, int nights) => new Booking(id, nights);

    public Result<Booking> Extend(int nights) =>
        (this with { Nights = Nights + nights }).Raise(new BookingExtended(Id, nights));

    public bool Equals(Booking? other) => base.Equals(other);
    public override int GetHashCode() => base.GetHashCode();
}
```

- `Id` is abstract; the subtype declares it get-only and sets it in its constructor, so no `with`
  can change the identity.
- `Version` is the concurrency token persistence sets (`protected init`); behaviour never moves it.
- `PendingEvents` is an `ImmutableArray<IDomainEvent>`. `Raise(event)` returns a copy with the event
  appended and leaves the receiver as it was; `DequeueEvents()` returns the pending events and a
  copy with none. `IVersionedAggregateRoot.DomainEvents` is `PendingEvents`.
- Equality is the type and `Id` alone, so two versions of one aggregate are the same aggregate. A
  screen deciding whether to refresh compares `Version`. C# writes a field-by-field equality into
  every record, so a subtype with state of its own declares the two members above to keep it on
  the identity.
- `JSDOM004`–`JSDOM007` hold it to that, as errors: no `set`, no `public` or `protected` `init`, only
  `readonly` fields and no mutable collection, on the aggregate and on every record nested in it.
  `JSDOM008`, an error too, reports a subtype with state of its own that leaves the equality pair
  out. A mutable `AggregateRoot<TId>` or `Entity<TId>` subtype is not reported.
- `JSDOM002` reports a new version built and thrown away, and `JSDOM003` a throw of anything but an
  argument guard, as on the mutable base.

A value object has no marker type: it is a `record` with a `static Result<T> Create(...)` factory
that refuses an invalid value. `with` on a value object skips `Create`, so only the type's own
members use it.

```csharp
public sealed record Nights
{
    private Nights(int value) => Value = value;
    public int Value { get; private init; }

    public static Result<Nights> Create(int value) =>
        value >= 1 ? new Nights(value) : Error.Validation("sample.booking.nights", "A stay is a night or more.");
}
```

## Proving the rules

`JSdotNet.Domain.Testing` proves a rule load-bearing in the ordinary xUnit v3 run, with no
mutation tool (Backlog local ADR 0079 §4). A `[ProofFact("<rule-id>")]` test runs as two cases,
both with the trait `proves` set to the id:

- `[rule on]` — the test as written.
- `[proof: rule off]` — the test with the rule knocked out, in the `Rule knockouts` collection,
  which never runs in parallel. It runs the test with the rule on first, then off, and reports a
  verdict as its result message. Only PROVEN passes.

| Rule on | Rule off | Verdict |
| --- | --- | --- |
| passes | fails on an assertion, the rule evaluated | PROVEN |
| passes | passes | VACUOUS |
| fails | — | BROKEN |
| passes | fails, the rule never evaluated | MISWIRED |
| passes | fails on an unexpected exception | INCONCLUSIVE |

```csharp
[ProofFact("work.task.status-lifecycle")]
public void Should_RefuseTheMove_When_DoneGoesBackToDraft()
{
    var task = Tasks.InStatus(EntryStatus.Done);

    var result = task.ChangeStatus(EntryStatus.Draft);

    Assert.True(result is Failure { Error.Code: "work.task.status-lifecycle" });
    Assert.Equal(EntryStatus.Done, task.Status);
}

// Fails while a rule the domain assembly declares has no [ProofFact] here.
public sealed class WorkRulesAreProved() : RuleCoverageGate(typeof(TaskItem).Assembly);
```

A gate answers for every rule its assembly declares. Where one assembly's rules are proved in
more than one test project, or move onto the rules a step at a time, a gate overrides
`Covers(RuleDescriptor)` to hold only its share.

`RuleKnockout.Disable(rule)` is the knockout itself: it writes the rule's private field through
`UnsafeAccessor` and restores it when disposed, so shipped code keeps no switch. Either
knockout counts the rule's evaluations — a guard asked, an effect reached — so a proof whose
rule-off run fails with the rule never reached reads MISWIRED, a guard's or an effect's alike.

Each rule-off case also records its verdict in `TestResults/rule-proofs.json` in its test
project's output folder, rewritten whole as each case finishes: one row per rule id with the
worst verdict its proving tests reached — BROKEN, then VACUOUS, then MISWIRED, then
INCONCLUSIVE, the order devbook's `proof` procedure takes — and each test's name, verdict and
duration. A rule-off
case's duration covers both its runs, and the cases run one at a time, so `ruleOffSeconds` is
what the proofs add to a test run. Backlog's pull request workflow merges these files into a
table on the job summary and keeps them as the `rule-proofs` artifact.

## Surfacing a rule on a form

`JSdotNet.Validation` puts a guard on a form or command through `Microsoft.Extensions.Validation`,
so the form shows the aggregate's own rule before the save, with no second copy of its logic:

```csharp
[ValidatableType]
public sealed class BookingForm
{
    [Rule<StayIsANightOrMoreOnForm>]   // maps the form onto the guard and asks it
    public int? Nights { get; set; }
}

public sealed class StayIsANightOrMoreOnForm : RuleAdapter<BookingForm, int>
{
    protected override Guard<int> Guard => BookingRules.StayIsANightOrMore;

    protected override bool TryMap(BookingForm form, out int nights)
    {
        nights = form.Nights.GetValueOrDefault();
        return form.Nights is not null;   // nothing to judge yet
    }
}
```

- `RuleValidationAttribute` and `AsyncRuleValidationAttribute` (on `AsyncValidationAttribute`, for
  a policy that needs I/O) carry the rule id and fail with the rule's `Error`, as a
  `ValidationResult` on the member. An async rule answers only asynchronous validation: its
  synchronous `IsValid` throws, so a form that carries one is validated with
  `EditContext.ValidateAsync`, never `Validate`. `ErrorMessage` is the rule id, the key an `IStringLocalizer`
  looks a translation up by; with none, the message is the rule's own.
- `error.ToValidationResult(memberName)` and `result.ToValidationProblem(memberName)` turn an
  `Error` the aggregate returned into the same shapes, so a caller sees one format whichever layer
  caught it. `validationResult.ToError()` is the reverse: a rule's result gives its `Error` back,
  any other becomes `Error.Validation(<member>, <message>)`.
- `CommandValidator.ValidateAsync(command, services, cancellationToken)` validates a
  `[ValidatableType]` command for a handler pipeline and answers a `Result`: `Ok`, or a `Failure`
  with one `Error` per failing member — a rule's keeps the rule id as its code, any other is
  `Error.Validation` keyed by the member's path (`Stay.Guest`, `Stays[1].Guest` below the top
  level). With an `IStringLocalizerFactory` registered, a rule's error carries the translation of
  its rule id, or its own message when there is none. A type with no metadata is `Ok`; services
  without `AddValidation()` throw.
- `JSdotNet.Validation.Blazor` adds `store.Add(editContext, error)` to a
  `ValidationMessageStore`: the message goes on the field whose `[Rule]` carries the error's code,
  or on the form as a whole when none does.

Validation is opt-in, and a form the source generator built no metadata for is skipped without a
word. Prove each surfaced rule a second time at the boundary: a `[ProofFact]` that runs
`EditContext.ValidateAsync` over the services `AddValidation()` registers fails with the rule off
only when the form really asked it.

Name the adapter the proof drives, and list the assemblies that hold the forms on the gate:

```csharp
[ProofFact("sample.booking.stay-is-a-night-or-more", Adapter = typeof(StayIsANightOrMoreOnForm))]
public async Task A_stay_of_no_nights_is_refused_on_the_form() { /* validate the form, assert the message */ }

public sealed class BookingRulesAreProved()
    : RuleCoverageGate(typeof(BookingRules).Assembly, typeof(BookingForm).Assembly);
```

- The knockout disables the guard, so the proof is PROVEN while the adapter asks it. An adapter
  that judges the value itself still refuses with the guard off: the proof turns VACUOUS and names
  the adapter that never asked.
- The rule-off case reports MISWIRED when `Adapter` is no `RuleAdapter`, or asks another rule than
  the proof names.
- The proof covers its rule for the gate as a proof at the aggregate does. The gate also fails
  while a `RuleAdapter` in its adapter assemblies has no proof naming it. The kit finds adapters by
  their base type's name, so `JSdotNet.Domain.Testing` takes no dependency on the validation package.

## Where it lives

These packages incubate in [JSdotNet/Backlog](https://github.com/JSdotNet/Backlog), their first
consumer, and are meant to move to [JSdotNet/app-defaults](https://github.com/JSdotNet/app-defaults)
and be published from there (Backlog local ADR 0079). Until then they are packable but not published.

This folder is self-contained so it can move as is: its own `JSdotNet.Domain.slnx`,
`Directory.Build.props`, `Directory.Packages.props` and `global.json`, none of which imports
anything from the repository around it. `JSdotNet.Domain.ArchitectureTests` fails when a project
here references a `Backlog.*` project, a package this folder's `Directory.Packages.props` does
not declare, or a path outside the folder. Every later `JSdotNet.Results*`, `JSdotNet.Domain*` or
`JSdotNet.Validation*` package and its tests go in this folder too.

```powershell
dotnet build src/Libraries/JSdotNet.Domain/JSdotNet.Domain.slnx
dotnet test --solution src/Libraries/JSdotNet.Domain/JSdotNet.Domain.slnx
```
