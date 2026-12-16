# ADR 0079: Domain rules are named, return Result and are proved by knockout tests

```meta
date: 2026-12-15
related: [".devbook/arc42/adr/guidelines/0004-result-objects-for-expected-failures.md", ".devbook/arc42/adr/guidelines/0017-http-error-contract-and-problem-details.md", ".devbook/arc42/adr/0073-the-bounded-contexts-are-redrawn.md", ".devbook/arc42/adr/0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md", ".devbook/arc42/adr/0067-each-module-ships-its-own-ui-project-and-the-apps-compose-them.md", ".devbook/arc42/08-crosscutting-concepts.md", ".devbook/arc42/09-architecture-decisions.md"]
c4: [backlog]
c4-touches: [backlog.desktop.work, backlog.desktop.repositories]
```

Every aggregate invariant becomes a named rule object whose id is `<context>.<aggregate>.<rule>`.
Aggregate behaviour enforces it and returns a `Result` whose error code is that id. A knockout
test proves each rule load-bearing in the ordinary `dotnet test`: the test passes with the rule
on and fails with it off. The types live in a self-contained `JSdotNet.Domain` package family,
built in this repository first.

## Status

```meta
```

Accepted, 2026-12-04, by the person in the research page
[Proven Domain Rules](https://claude.ai/code/artifact/17fc2ee9-975e-4f32-93c1-289efc16b324).
Built: plan `proven-domain-rules` landed on `main` in PR #2300 (merge `d6313029`, 2026-12-06).
A **local** decision; bare ADR numbers are local.

## Context

```meta
```

The devbook holds the rule inventory as prose: some 365 `Enforced at:` lines across the contexts
ADR 0073 drew. Each invariant's meta names its unit tests, and the rules are enforced inside the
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

### 1. A `JSdotNet.Domain` package family, built here first

`src/Libraries/JSdotNet.Domain/` is a self-contained folder: its own `JSdotNet.Domain.slnx`,
`Directory.Build.props`, `Directory.Packages.props`, `src/` and `tests/`. It references no
`Backlog.*` project and no file outside the folder. Backlog references its projects by
`ProjectReference`.

| Package | Holds |
| --- | --- |
| `JSdotNet.Domain` | `Result`, `Ok`, `Error`, `Result<T>`; `Entity<TId>`, `AggregateRoot<TId>` with Id, Version and domain events; `IEntity<TId>`, `IAggregateRoot`; the named `Guard<T>` and `Effect` rules. Under `analyzers/dotnet/cs` it also carries the Roslyn rules `JSDOM001`–`JSDOM003` over rule ids and their use, built from the unpackable `JSdotNet.Domain.Analyzers` project, and the `RuleCatalog` source generator from `JSdotNet.Domain.Generators` |
| `JSdotNet.Domain.Testing` | `[ProofFact]`, the knockout scope and the verdicts |
| `JSdotNet.Validation` | `[Rule<T>]` and the mapping from a rule violation to a validation result, for the UI and API edge |
| `JSdotNet.Validation.Blazor` | The bridge from a violation to a Blazor form's field messages |

The validation packages carry no `Domain` in their name: they serve the UI and API edge, not the
domain layer, and depend on `JSdotNet.Domain` for the rules they surface. They incubate in the
same folder.

Moving the folder to `JSdotNet/app-defaults`, publishing it to nuget.org and updating the
app-defaults guidance is a follow-up plan, outside `proven-domain-rules`.

### 2. `Result` moves out of the SharedKernel

`Result`, `Ok`, `Error` and `Result<T>` move from `Backlog.SharedKernel/Results` into
`JSdotNet.Domain`. SharedKernel keeps no copy.

### 3. Behaviour returns `Result`, coded by the rule id

Aggregate behaviour returns `Result`; a violation is an `Error` whose code is the rule id, as
`work.task.status-lifecycle`, so every layer above can tell which rule failed. Aggregates stop
throwing for rule violations; exceptions stay for what no caller can anticipate. A rule is a
named object, not an inline `if`: a `Guard<T>` rejects a change, an `Effect` makes one happen.

The rule id is the code inside a domain only. Each published edge — the sync API, the MCP
tools, the HTTP Problem Details of
[guideline 0017](guidelines/0017-http-error-contract-and-problem-details.md) — translates it to
the code that edge already publishes, so no client-visible code changes.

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

The contexts are the ones ADR 0073 redrew: Tasks, Roadmap and Progress are Work; Environment is
Repositories. Insights, whose invariants are all `Enforced at: open`, adopts the package when it
is implemented; so does every open invariant elsewhere.

## Consequences

```meta
```

- Every aggregate method that throws for a rule today changes signature to return `Result`, and
  its callers handle the `Error`; `InvalidStatusTransitionException` and its kin go.
- Each ruled invariant gains a `[ProofFact]` test; a vacuous existing test turns the suite red
  until it is fixed. A structure invariant gains none: its ordinary tests stay its proof.
- An invariant chapter is ruled, open or structure (§6); one that is none of them is unfinished.
- `JSdotNet.Domain.slnx` builds and tests on its own, and Backlog's build includes its projects.
- The test run grows by one rule-off case per proving test, run serially.
- A project that references `JSdotNet.Domain` by `ProjectReference` adds
  `JSdotNet.Domain.Generators` as an `Analyzer` reference itself: analyzers do not flow across
  project references. A `RuleCoverageGate` over a domain assembly reads its `RuleCatalog` and
  fails while a rule it declares has no `[ProofFact]`.
- `.editorconfig` raises `JSDOM002` (a state change that returns `void`) and `JSDOM003` (a
  `throw` other than an `ArgumentException`) to errors for `src/**.cs`.
- Each rule-off case writes its verdict to `TestResults/rule-proofs.json`. The `dotnet` job of
  `.github/workflows/pull-request.yml` merges those files into a *Rule proofs* table on the job
  summary and keeps them as the `rule-proofs` artifact. The `domain-library` job builds and tests
  `JSdotNet.Domain.slnx` alone on Linux, so a dependency on the repository around the folder
  fails before the move.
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
- **Validation attributes as the only check.** Validation is opt-in and silently skipped when
  its generated metadata is missing, so it is a first line, never the only one.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-15 | Amended in place: §1's validation packages are `JSdotNet.Validation` and `JSdotNet.Validation.Blazor`, renamed from `JSdotNet.Domain.Validation` and `JSdotNet.Domain.Validation.Blazor`, for the UI and API edge. | Entry `rename-validation` of plan `jsdotnet-validation-rename`: the packages serve the edge, not the domain layer, and take that name before the family moves to `JSdotNet/app-defaults`. |
| 2026-12-15 | Consequences: an `Effect` knockout counts its evaluations, so the open limit goes; no invariant is left unmarked and the metadata check's baseline is gone. | Entry 35 of plan `proven-domain-rules` (#2569) made an effect proof able to reach MISWIRED; entry `rule-unmarked-invariants` ruled the last fourteen invariants or marked them structure. |
| 2026-12-15 | §3: the rule id is a violation's code inside a domain, and each published edge translates it to the code it already publishes. | Decision entry 30 of plan `proven-domain-rules`: no client-visible code changes; entry 33 brings the code level with it. |
| 2026-12-15 | §6 and Consequences: a third state, `Enforced at: structure`, beside a rule and `open`; §6 names devbook contract 41 for `rule`. The 42 invariants a knockout has nothing to switch off are re-marked. | Decision entry 31 of plan `proven-domain-rules`; entry 34 makes `check-metadata.mjs` enforce rule, open or structure. |
| 2026-12-15 | No change to §4: the MISWIRED row stands for an `Effect`; the open Consequence now says so. | Decision entry 32 of plan `proven-domain-rules`; entry 35 makes an effect proof able to reach MISWIRED. |
| 2026-12-08 | Built; §1's table says the analyzers and the `RuleCatalog` generator ship inside the `JSdotNet.Domain` package rather than as packages of their own; Consequences name the coverage gate, the `.editorconfig` severities, the CI rule-proofs report and the open `Effect` limit. | The final check of plan `proven-domain-rules`: PR #2300 built them that way. |
| 2026-12-04 | Proposed and accepted. | Entry `record-adr` of plan `proven-domain-rules` records the choices the research page settled. |
