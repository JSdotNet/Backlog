# ADR 0079: Domain rules are named, return Result and are proved by knockout tests

```meta
date: 2026-12-24
related: [".devbook/arc42/adr/guidelines/0007-application-layer.md", ".devbook/arc42/adr/guidelines/0014-testing.md", ".devbook/arc42/adr/guidelines/0006a-immutable-domain-layer.md", ".devbook/arc42/adr/guidelines/0009-http-api.md", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/arc42/adr/0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md", ".devbook/arc42/08-crosscutting-concepts.md", ".devbook/arc42/09-architecture-decisions.md"]
c4: [backlog]
c4-touches: [backlog.desktop.work, backlog.desktop.repositories]
```

Every aggregate invariant becomes a named rule object whose id is `<context>.<aggregate>.<rule>`.
Aggregate behaviour enforces it and returns a `Result` whose error code is that id. A knockout
test proves each rule load-bearing in the ordinary `dotnet test`: the test passes with the rule
on and fails with it off. A failed `Result` carries every error, not only the first, and
immutable aggregates derive from their own record base. The types live in the `JSdotNet.Domain`
package family, which Backlog takes from nuget.org and `JSdotNet/app-defaults` publishes.

## Status

```meta
```

Accepted, 2026-12-04, by the person in the research page
[Proven Domain Rules](https://claude.ai/code/artifact/17fc2ee9-975e-4f32-93c1-289efc16b324).
Built: plan `proven-domain-rules` landed on `main` in PR #2300 (merge `d6313029`, 2026-12-06).
Amended 2026-12-15 by the person in
[Backlog refactor proposals](https://claude.ai/artifact/LahpafLJyiABF41PvcDmw3), plan
`jsdotnet-domain-refactor-prep`: §2's `Failure` case, §8's transition and §9–§11.
Built on the plan's branch `plan/jsdotnet-domain-refactor-prep`, PRs #2567–#2592; §8 completed
in PR #2592.
Amended 2026-12-17 by plan `jsdotnet-domain-to-app-defaults`: §1 and §2 put `Result` in its own
package with its analyzers, and §1 and §9 name the domain markers.
Amended 2026-12-19 by plan `backlog-uses-jsdotnet-packages`: §1 and Consequences take the five
packages from nuget.org, switched in PR #2711, in place of the copy this repository built first.
A **local** decision; bare ADR numbers are local. It applies inherited
[ADR 0014](guidelines/0014-testing.md), which asks for a knockout proof of every named rule, and
§10 ships the base type of inherited [ADR 0006a](guidelines/0006a-immutable-domain-layer.md).
That one is still proposed upstream and binds only the pilot:
`Goal` derives from `ImmutableAggregateRoot<Goal, GoalId>`, and every other class aggregate stays on
`AggregateRoot<TId>`. `JSDOM009` holds upstream's rule that an immutable aggregate carries no
persistence attribute, and `Goal` carries none.

## Context

```meta
```

The devbook holds the rule inventory as prose: some 365 `Enforced at:` lines across the contexts
ADR 0085 §1 drew. Each invariant's meta names its unit tests, and the rules are enforced inside the
aggregates — `TaskItem.ChangeStatus` throws `InvalidStatusTransitionException`. Nothing shows
those tests would fail if a rule went missing: a test that passes whatever the rule does is
vacuous, and today's suite cannot tell it from one that proves the rule.

App-defaults already asks for behaviour methods that return `Result`
([domain model](https://github.com/JSdotNet/app-defaults/blob/main/defaults/arc42/building-blocks/domain-model.md))
and for edge validation that never stands in for the domain
([validation](https://github.com/JSdotNet/app-defaults/blob/main/defaults/arc42/08-crosscutting-concepts.md#validation)).
Backlog's `Result`, `Ok`, `Error` and `Result<T>` lived in `Backlog.SharedKernel/Results`, where no
other repository could reuse them.

## Decision

```meta
```

### 1. A `JSdotNet.Domain` package family, taken from nuget.org

`JSdotNet/app-defaults` builds the family, tests it and publishes it to nuget.org at one shared
version. Backlog holds no copy of its source and takes it by `PackageReference`. The family is
five packages:

| Package | Holds |
| --- | --- |
| `JSdotNet.Results` | `Result`, `Result<T>`, `Ok`, `Ok<T>`, `Error`, `Failure` and `ErrorType`, in the namespace `JSdotNet.Results`, and `HttpResults`, which reads an HTTP answer back into a `Result<T>` and which nothing here calls yet. It depends on no package. Under `analyzers/dotnet/cs` it carries the Roslyn rules `JSRES001` and `JSRES002` over how a result is read (§2), built from the unpackable `JSdotNet.Results.Analyzers` project |
| `JSdotNet.Domain` | `Entity<TId>`, `AggregateRoot<TId>` and `ImmutableAggregateRoot<TSelf, TId>` with Id, Version and typed domain events; the memberless markers `IEntity`, `IAggregateRoot` and `IDomainEvent`; `IEntity<TId>`, an `IEntity` with its Id; `IVersionedAggregateRoot`, an `IAggregateRoot` with the version and events both aggregate bases carry; the named `Guard<T>` and `Effect` rules. Under `analyzers/dotnet/cs` it also carries the Roslyn rules `JSDOM001`–`JSDOM003` over rule ids and their use and `JSDOM004`–`JSDOM009` over immutable aggregates (§10), built from the unpackable `JSdotNet.Domain.Analyzers` project, and the `RuleCatalog` source generator from `JSdotNet.Domain.Generators` |
| `JSdotNet.Domain.Testing` | `[ProofFact]`, the knockout scope, the verdicts and the `RuleCoverageGate` |
| `JSdotNet.Validation` | `[Rule<T>]` and the mapping from a rule violation to a validation result, for the UI and API edge |
| `JSdotNet.Validation.Blazor` | The bridge from a violation to a Blazor form's field messages |

`JSdotNet.Domain` depends on `JSdotNet.Results`, because behaviour returns a `Result`. A handler, an
endpoint or an MCP tool that returns one needs only `JSdotNet.Results`.

The validation packages carry no `Domain` in their name: they serve the UI and API edge, not the
domain layer, and depend on `JSdotNet.Domain` for the rules they surface.

Backlog takes them like this:

- **Versions:** `Directory.Packages.props` pins all five, and Dependabot's `jsdotnet` group moves
  them together.
- **Every project:** the root `Directory.Build.props` references `JSdotNet.Domain` and
  `JSdotNet.Results`, for their analyzers and the `RuleCatalog` generator as much as their types.
  A project that uses neither opts out with `UseJSdotNetDomainResults` set to `false`.
- **Where needed:** a project that proves or surfaces rules references `JSdotNet.Domain.Testing`,
  `JSdotNet.Validation` or `JSdotNet.Validation.Blazor` itself.
- **Publish age:** `nuget.config` exempts `JSdotNet.*` from the 72-hour minimum publish age, by
  the person's decision of 2026-12-19. The minimum stays for every other package.

### 2. `Result` moves out of the SharedKernel

`Result`, `Ok`, `Error` and `Result<T>` move from `Backlog.SharedKernel/Results` into the
library, where `JSdotNet.Results` holds them. SharedKernel keeps no copy.

`Result` and `Result<T>` gain a `Failure` case beside `Ok` and `Ok<T>`:

```csharp
public sealed record Failure(ImmutableArray<Error> Errors)
{
    public Error Error => Errors[0];
}
```

A `Failure` holds one error or more, so a command's validation reports every field that fails
rather than the first. `Error` is the first error, for a caller that shows one. An `Error` and an
`ImmutableArray<Error>` each convert implicitly to `Result` and `Result<T>`, so behaviour keeps
writing `return error;` and a validator writes `return errors;`.

Inherited [ADR 0007](guidelines/0007-application-layer.md) asks for this: a failure carries
its errors as data. The shape follows the union of the Nijhuis template's
[ADR 0020](https://github.com/BasNijhuis/Awesome-Opinionated-.NET-React-SSR-Template/blob/main/docs/adr/0020-result-as-csharp-union.md).

A result is read with a `switch` expression, which CS8509 checks for a missing case. Two
analyzers in `JSdotNet.Results`, both errors, hold a project that takes that package or
`JSdotNet.Domain` to it: `JSRES001` reports a cast of a result's `Value` to one of its cases or to
`Error`, and `JSRES002` a `switch` statement over a result whose labels name one of them.

### 3. Behaviour returns `Result`, coded by the rule id

Aggregate behaviour returns `Result`; a violation is an `Error`, carried by a `Failure`, whose
code is the rule id, as
`work.task.status-lifecycle`, so every layer above can tell which rule failed. Aggregates stop
throwing for rule violations; exceptions stay for what no caller can anticipate. A rule is a
named object, not an inline `if`: a `Guard<T>` rejects a change, an `Effect` makes one happen.

The rule id is the code inside a domain only. Each published edge — the sync API, the MCP
tools, the HTTP Problem Details of
[guideline 0009](guidelines/0009-http-api.md) — translates it to
the code that edge already publishes, so no client-visible code changes.

The exception is a context whose edge never published a code a client relied on for that
refusal: it may publish the rule id itself. Work's goal and impediment refusals do, by the
person's choice in PR #2388, since those codes had no external consumer to keep: `GoalsErrors`
answers on the MCP tools and in the UI with the rule id, as `work.goal.item-belongs-to-one-goal`,
and `GoalsErrorCodeTests` ties each such code to its rule. Work's `transition` names the refusing
rule in its answer too
([ADR 0093 §5](0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#5-an-agents-status-change-goes-through-the-task)).

Events' `add_knowledge_event` is an exception too. It answers a broken rule with its id, as
`events.knowledge-event.end-not-before-start`. The tool published other codes for those refusals
until PR #2281, on `main` since 2026-12-06, before this section asked an edge to translate. No
client is known to have relied on them, so they are not restored. The Events screens show the
message, not the code.

A refusal no invariant names keeps its old code, as `work.goal_not_found`. Sync
(`SyncPublishedCodes`) and Notifications (`NotificationsPublishedCodes`) translate.

### 4. A rule is proved by a knockout test

`JSdotNet.Domain.Testing` proves rules; no mutation-testing tool does. A
`[ProofFact("<rule-id>")]` test runs twice: once as written, once with that rule knocked out.
The knockout swaps a private field of `Guard<T>` or `Effect` through `UnsafeAccessor` from the
test assembly. Shipped code has no public switch, flag or conditional compilation for it.

| Rule on | Rule off | Verdict |
| --- | --- | --- |
| passes | fails on an assertion | PROVEN |
| passes | passes | VACUOUS |
| passes | fails, the rule never evaluated | MISWIRED |
| passes | fails on an unexpected exception, not an assertion | INCONCLUSIVE |
| fails | — | BROKEN |

Anything but PROVEN fails `dotnet test`, so the ordinary CI test run is the proof: no separate
tool or schedule.

Rule-off runs mutate process-wide state, so they run in one non-parallel xUnit collection;
rule-on runs stay parallel.

A rule surfaced on a form or command (§5, §11) is proved there too: a
`[ProofFact("<rule-id>", Adapter = typeof(X))]` drives the `RuleAdapter` and knocks out the
guard it should ask, so an adapter that judges the value itself turns the proof VACUOUS, and one
that asks another rule MISWIRED. Such a proof covers its rule for the `RuleCoverageGate` as a
proof at the aggregate does, and a gate given the forms' assemblies fails while an adapter in
them has no proof naming it.

**Accepted limit.** A knockout proves a rule is load-bearing, not that its predicate's
boundaries are right (`<` against `<=`). Ordinary tests at the edge values cover boundaries;
mutation testing can be added later without changing the rules.

### 5. Blazor editors surface the same rule

Blazor editors adopt `Microsoft.Extensions.Validation`: `[ValidatableType]` on the form model
and `AddValidation()` per assembly. A guard reaches a form through `[Rule<T>]`, which calls the
same rule, and its violation lands as a field message. Edge validation never replaces the
aggregate's rule.

### 6. Invariant chapters name their rule

An invariant chapter carries `rule: <id>` in its meta, a field devbook contract 41 defines, so a
chapter, its rule and its proving test share one key.

An invariant is in one of three states:

| State | Meta and `Enforced at:` line | When |
| --- | --- | --- |
| Ruled | `rule: <id>`; the line names the rule object | A named `Guard<T>` or `Effect` holds it, and a `[ProofFact]` proves it |
| Open | `Enforced at: open` | Not built yet |
| Structure | No `rule:`; `Enforced at: structure — <what holds it>` | A knockout has nothing to switch off: a type's shape, a negative "nothing happens", a default value, or a computed shape with no branch. A computed-shape one names its ordinary test on the same line |

### 7. Scope

The contexts are the ones ADR 0085 §1 redrew: Tasks, Roadmap and Progress are Work; Environment is
Repositories. Insights holds no invariant yet: no code keeps its Productivity Ledger, and
[its page](../../domain/insights/domain.invariants.md) lists the rules it is to hold. They become
invariants, each ruled or structure (§6), when it is built. An invariant marked
`Enforced at: open` adopts the package when it is implemented.

### 8. `Failure` replaces the `Error` case in steps

Every exhaustive switch over a `Result` in Backlog names the `Error` case, so the move runs in
three steps rather than one change:

1. `Failure` is added as a case beside `Error`; the implicit conversions still produce `Error`.
2. Every switch gains a `Failure` arm, one area at a time: Sync, then Work, then Inbox with
   Brain, then the rest.
3. The implicit conversions produce `Failure`, and the `Error` case is removed from the union.

CS8509, the non-exhaustive switch error, was suppressed solution-wide from step 1 to the end of
step 3, and for no longer: a switch without its `Failure` arm compiled only while the `Error`
case still answered for it. The suppression went in the change that removed the `Error` case.

All three steps have landed: `Result` is `(Ok, Failure)`, `Error` is a record struct and no
case, and CS8509 is an error again.

### 9. Domain events are typed

Domain events implement an `IDomainEvent` marker. Behaviour raises one with
`Raise(IDomainEvent)`, and the caller that saves an aggregate takes its events with
`IVersionedAggregateRoot.DequeueEvents()`, which returns and clears them in one call and replaces
`ClearDomainEvents()`. `Backlog.SharedKernel.Domain.IDomainEvent` gives way to the package's.

### 10. Immutable aggregates derive from `ImmutableAggregateRoot<TSelf, TId>`

An immutable aggregate is a `record` deriving from the abstract record
`ImmutableAggregateRoot<TSelf, TId>`: equal by `Id` alone, with a `Version` and an
`ImmutableArray<IDomainEvent> PendingEvents`. A behaviour returns `Result<TSelf>`, a new instance
carrying the events it raised; the handler swaps the reference and saves it. Analyzers reported
as errors hold its subtypes immutable: no setter (`JSDOM004`), no `public` or `protected` `init`
(`JSDOM005`), no writable field (`JSDOM006`) and no mutable collection (`JSDOM007`); the
compiler already keeps a class from deriving from a record. A subtype with state of its own
declares `Equals` over its own type and `GetHashCode()`, both handing on to the base, or C#
compares it field by field; `JSDOM008`, an error too, reports one that leaves either out.
`JSDOM009`, an error, reports a persistence attribute such as `[Table]`, `[Key]` or `[Owned]` on
the aggregate, a member of it or a record nested in it: its mapping belongs to the store.
`JSDOM002` and `JSDOM003` hold immutable aggregates as they hold the mutable base, and
`JSDOM002` also reports a new version — a `with` on the instance or a `Raise` — that a member of
any return type builds and throws away. The mutable `AggregateRoot<TId>` stays for aggregates not yet moved,
such as `TaskItem`.

`Goal` is the one immutable aggregate. Its identity is the `GoalId` record struct, its attachments
an `ImmutableArray<GoalAttachment>`, and every behaviour returns `Result<Goal>`: the next version,
with the `GoalChanged` it raised through `Raise`. `GoalChanges` saves that version over the
`Version` it loaded, and the store refuses the save once another write moved the row on
([ADR 0086 §12](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#12-a-checkpoint-and-a-stale-save-is-refused)).

### 11. Value objects and command validation

A value object carries no marker interface: it is a `record` with a `static Result<T> Create(...)`
factory that refuses an invalid value. `Backlog.SharedKernel.Domain.IValueObject` gives way.
The C4 Code view reads a value object off that shape: a `record` or `record struct` whose static
`Create` returns `Result` of itself. It reads `ImmutableAggregateRoot` as a root, beside the
marker names it reads in any repository.

A command validator runs `Microsoft.Extensions.Validation` over the command, the same
`[Rule<T>]` attributes §5 puts on a form, and returns a `Result` whose `Failure` holds every error
it found, each coded by its rule id. A rule that needs the aggregate's current state stays in the
aggregate. The handler pipeline's validation step runs it over every `[ValidatableType]` command
([ADR 0085 §12](0085-solution-structure-modules-use-case-files-and-contracts.md#12-the-handler-pipeline)),
and each `RuleAdapter` on a command has a `[ProofFact]` that validates the command, as one on a
form validates the form.

## Consequences

```meta
```

- Every aggregate method that throws for a rule today changes signature to return `Result`, and
  its callers handle the `Error`; `InvalidStatusTransitionException` and its kin go.
- Each ruled invariant gains a `[ProofFact]` test; a vacuous existing test turns the suite red
  until it is fixed. A structure invariant gains none: its ordinary tests stay its proof.
- An invariant chapter is ruled, open or structure (§6); one that is none of them is unfinished.
- A change to a rule type, an analyzer or the proof kit is made and tested in
  `JSdotNet/app-defaults`, and reaches Backlog as a new package version.
- The test run grows by one rule-off case per proving test, run serially.
- The generator and analyzers arrive inside the packages. Every project that does not opt out
  references both packages directly (§1), so its rules do not hang on whether NuGet passes an
  analyzer on through a project reference.
- A `RuleCoverageGate` over a domain assembly reads its `RuleCatalog` and fails while a rule it
  declares has no `[ProofFact]`.
- `.editorconfig` raises `JSDOM002` (a state change that returns `void`) and `JSDOM003` (a
  `throw` other than an `ArgumentException`) to errors for `src/**.cs`.
- Each rule-off case writes its verdict to `TestResults/rule-proofs.json`. The `dotnet` job of
  `.github/workflows/pull-request.yml` merges those files into a *Rule proofs* table on the job
  summary and keeps them as the `rule-proofs` artifact.
- A failed `Result` is read as `Failure`, and a caller that shows one message reads
  `failure.Error`; one that shows every field reads `failure.Errors`.
- From §8 step 1 until step 3 landed, CS8509 was off for the solution, so a switch that missed
  a case compiled. Each area's change was reviewed for its `Failure` arms; step 3 turned the
  check back on, and it found the lone `is Error` checks and sole `Error` arms the area changes
  had missed.
- `JSdotNet.Domain`'s analyzers grow the immutability, identity-equality and persistence rules for
  `ImmutableAggregateRoot` subtypes, reported as errors; `JSDOM002` and `JSDOM003` cover both
  bases.
- Every caller of `ClearDomainEvents()` moves to `DequeueEvents()`.
- The markers `IAggregateRoot`, `IEntity` and `IDomainEvent` live in `JSdotNet.Domain`. Backlog has
  none of its own: `Backlog.SharedKernel.Domain` is gone. An entity implements `IEntity<TId>`, so a
  reader finds it as `IEntity` without naming its id type.
- An aggregate that keeps no version and raises no events carries `IAggregateRoot` alone. Eight do,
  six in Sync and two in Devbook, and they keep a record's equality by value.
- `IAggregateRoot` is no `IEntity`. A scan for `IEntity` finds a mutable root, through `Entity<TId>`,
  and never an immutable one.
- An `Effect` knockout counts its evaluations as a guard's does, so an effect proof whose rule
  never ran reads MISWIRED (§4). An effect that replaces a value uses the value-returning
  `Apply<T, TArg>(T, TArg, Func<T, TArg, T>)`.
- No invariant is left unmarked: the fourteen that were none of the three states (§6) when
  `check-metadata.mjs` began to enforce them are ruled or structure, and its baseline is gone.

## Rejected

```meta
```

- **Stryker.NET or another mutation-testing tool.** Mutates hundreds of sites, runs on its own
  schedule and reports a score; the question is only whether each named rule is load-bearing.
- **A public knockout switch, flag or `#if` in shipped code.** Puts a test seam in production;
  `UnsafeAccessor` from the test assembly needs none.
- **Exceptions for rule violations.** Carry no rule id a form or endpoint can map, and differ
  from app-defaults.
- **Building the package in `JSdotNet/app-defaults` first.** It needs a real consumer to settle;
  a self-contained folder moves later unchanged.
- **Keeping a failure to one `Error`.** A command that fails on three fields would show the
  person one, then the next on each retry.
- **Switching every `Result` to `Failure` in one change.** It touches every switch in every
  module at once; the steps of §8 let each area land and be reviewed on its own.
- **A marker interface for value objects.** It enforces nothing a `record` and its `Create`
  factory do not, and the C4 Code view reads that factory instead.
- **FluentValidation for commands.** A second validation library beside the
  `Microsoft.Extensions.Validation` and `[Rule<T>]` forms already use, with a second copy of
  each rule.
- **Deriving every aggregate from a base.** Both bases are equal by `Id`. Sync's in-memory stores
  spend a one-time code or a refresh token by comparing the stored record by value, so two racing
  callers could then both spend it.
- **`Version` and `DequeueEvents()` on `IAggregateRoot` itself.** An aggregate that has neither would
  have to invent both, and a constant version reads as a concurrency token nobody checks.
- **Making every aggregate immutable at once.** `TaskItem` is large and widely called; the mutable
  base stays until each aggregate moves.
- **Validation attributes as the only check.** Validation is opt-in and silently skipped when
  its generated metadata is missing, so it is a first line, never the only one.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-24 | §3 excepts Events' `add_knowledge_event`, which publishes the rule id, and links the exception ADR 0093 §5 records for Work's `transition`. §7 says Insights holds no invariant yet. | Final check of plan `proven-domain-rules`: the Events tool has answered with rule ids since PR #2281, and no client is known to have relied on its earlier codes. |
| 2026-12-23 | §1 and §10 name `JSDOM009`, no persistence attribute on an immutable aggregate, and Status no longer waits for it. No decision changes. | Plan `backlog-solution-refactor`, entry `jsdotnet-packages-bump`: the packages moved to 1.0.32, and the rule first shipped in 1.0.30. |
| 2026-12-21 | Built: §10's first immutable aggregate, `Goal`, on `ImmutableAggregateRoot<Goal, GoalId>`; Status names the persistence-attribute rule app-defaults has still to add. No decision changes. | Plan `backlog-solution-refactor`, entry `r12-immutable-goal` (proposal R12). |
| 2026-12-21 | §11: the handler pipeline's validation step runs the command validator, and a `RuleAdapter` on a command is proved by a `[ProofFact]` that validates the command. | Plan `backlog-solution-refactor`, entry `r23-handler-pipeline`. |
| 2026-12-20 | Status cites inherited ADRs 0014 and 0006a (then 0010 and 0015) and names the pilot, `Goal`. No decision changes. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-12-19 | Amended in place: §1 and Consequences take the five packages from nuget.org by `PackageReference`, published from `JSdotNet/app-defaults`. `src/Libraries/JSdotNet.Domain/`, its `JSdotNet.Domain.slnx` and the `domain-library` CI job are gone, and `JSdotNet.*` is exempt from the 72-hour minimum publish age. | Entry `amend-adr-packages` of plan `backlog-uses-jsdotnet-packages`: the packages are published, and PR #2711 replaced the copy built here. The person decided the exemption on 2026-12-19: "Exclude my own packages from the 72 hour rule". |
| 2026-12-17 | Amended in place: §1 and §9 make `IAggregateRoot` a marker with no member, add the marker `IEntity`, and move the version and events to `IVersionedAggregateRoot`. Backlog's own `IAggregateRoot` is gone, and its eight aggregates carry the package's. | Entry `reshape-library` of plan `jsdotnet-domain-to-app-defaults`: those eight hold no version and raise no events, and moving members off an interface after the first publish would be a breaking change. |
| 2026-12-17 | Amended in place: §1 and §2 name `JSRES001` and `JSRES002`, shipped in `JSdotNet.Results`, which replace Backlog's `ResultPayloadCastTests` and `ResultSwitchStatementTests`. | Entry `results-analyzers` of plan `jsdotnet-domain-to-app-defaults`: the two architecture tests scanned Backlog's `src/` for text, and an analyzer also reaches another application that takes the package, at build time. |
| 2026-12-17 | Amended in place: §1 and §2 put `Result` and its cases in a package of their own, `JSdotNet.Results`, namespace `JSdotNet.Results`, split out of `JSdotNet.Domain` (namespace `JSdotNet.Domain.Results`), which now depends on it. | Entry `split-results` of plan `jsdotnet-domain-to-app-defaults`: a caller returns a `Result` without taking the domain package, and renaming the namespace after the first publish would be a breaking change. |
| 2026-12-16 | §3 states the exception: an edge that never published a code a client relied on for a refusal may publish the rule id, as Work's goal and impediment refusals do. | Final check of plan `proven-domain-rules`: PR #2388 published Work's goal and impediment rule ids by the person's choice; decision 30's text had not said so. |
| 2026-12-16 | §1 and §10 name `JSDOM008`, an immutable aggregate's equality by `Id`; §10 extends `JSDOM002` and `JSDOM003` to immutable aggregates and `JSDOM002` to a discarded new version. | Entry `immutability-analyzer-gaps` of plan `jsdotnet-domain-refactor-prep` closes what the analyzers left to documentation. |
| 2026-12-16 | Built: SharedKernel's `IDomainEvent`, `IValueObject` and `IEntity` are gone and the C4 Code view reads §11's record convention and `ImmutableAggregateRoot`; Consequences keep the kernel's `IAggregateRoot` until the app-defaults move; Rejected no longer says no code reads a value object's shape. | Entry `retire-sharedkernel-markers` of plan `jsdotnet-domain-refactor-prep`. |
| 2026-12-16 | Built: §8 completed, `Result` is `(Ok, Failure)` and CS8509 an error again; §1 and §10 name `JSDOM004`–`JSDOM007`; §4 adds the adapter proof a `[ProofFact]` with `Adapter` makes. | Entry `review-plan` of plan `jsdotnet-domain-refactor-prep` records what PRs #2571–#2592 built. |
| 2026-12-15 | Amended: `Result` gains a `Failure` case carrying every error, reached in the steps of §8 with CS8509 suppressed for that window only; typed domain events with `DequeueEvents()` (§9); `ImmutableAggregateRoot<TSelf, TId>` (§10); value objects without a marker and a command validator returning every error (§11). | Entry `record-decisions` of plan `jsdotnet-domain-refactor-prep` records what the refactor proposals settled, before the code moves. |
| 2026-12-15 | Amended in place: §1's validation packages are `JSdotNet.Validation` and `JSdotNet.Validation.Blazor`, renamed from `JSdotNet.Domain.Validation` and `JSdotNet.Domain.Validation.Blazor`, for the UI and API edge. | Entry `rename-validation` of plan `jsdotnet-validation-rename`: the packages serve the edge, not the domain layer, and take that name before the family moves to `JSdotNet/app-defaults`. |
| 2026-12-15 | Consequences: an `Effect` knockout counts its evaluations, so the open limit goes; no invariant is left unmarked and the metadata check's baseline is gone. | Entry 35 of plan `proven-domain-rules` (#2569) made an effect proof able to reach MISWIRED; entry `rule-unmarked-invariants` ruled the last fourteen invariants or marked them structure. |
| 2026-12-15 | §3: the rule id is a violation's code inside a domain, and each published edge translates it to the code it already publishes. | Decision entry 30 of plan `proven-domain-rules`: no client-visible code changes; entry 33 brings the code level with it. |
| 2026-12-15 | §6 and Consequences: a third state, `Enforced at: structure`, beside a rule and `open`; §6 names devbook contract 41 for `rule`. The 42 invariants a knockout has nothing to switch off are re-marked. | Decision entry 31 of plan `proven-domain-rules`; entry 34 makes `check-metadata.mjs` enforce rule, open or structure. |
| 2026-12-15 | No change to §4: the MISWIRED row stands for an `Effect`; the open Consequence now says so. | Decision entry 32 of plan `proven-domain-rules`; entry 35 makes an effect proof able to reach MISWIRED. |
| 2026-12-08 | Built; §1's table says the analyzers and the `RuleCatalog` generator ship inside the `JSdotNet.Domain` package rather than as packages of their own; Consequences name the coverage gate, the `.editorconfig` severities, the CI rule-proofs report and the open `Effect` limit. | The final check of plan `proven-domain-rules`: PR #2300 built them that way. |
| 2026-12-04 | Proposed and accepted. | Entry `record-adr` of plan `proven-domain-rules` records the choices the research page settled. |
