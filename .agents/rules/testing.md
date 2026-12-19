---
name: testing
description: What a test in Backlog proves, at which level, with which doubles and tools, and which practices are expected, allowed, or not decided.
paths:
  - "tests/**"
---

# Testing

## What a test is for

- A test proves a claim — requirement, invariant, contract, structure rule — not code. One claim,
  one proof, at the lowest level that can show it, reviewable in a minute from its name, table,
  approved file or screenshot. Its level follows the level of proof in `.agents/rules/devbook-domain.md`.
- Every proof can fail. **Red first:** show the new test failing before the fix, in the run's
  Build & Test output or the pull request's Evidence section.

## Levels — what a test touches, not its project's suffix

| Level | Box | In Backlog |
| --- | --- | --- |
| Static | white | the build, its analyzers, `Backlog.ArchitectureTests` |
| Unit | white | one type or module, in its `*.UnitTests` project |
| App seam / component | grey | a use case on the shared doubles; a component through bUnit |
| Integration | grey | `WebApplicationFactory`, real SQLite, in-memory replicas; never the AppHost; may sit in a `*.UnitTests` project |
| End-to-end journey | black | `tests/Backlog.EndToEndTests`, run as `.agents/rules/context-loading.md` says |
| Closed-box app model | black | `tests/Backlog.Aspire.EndToEndTests`: starts the AppHost through `Aspire.Hosting.Testing`'s `DistributedApplicationTestingBuilder` ([aspire.dev/testing](https://aspire.dev/testing/overview/)) and observes from outside |
| Exploratory | black | the `qa:qa` agent's walk of the running app (`.devbook/ai/03-test.md`) |

A test may start the AppHost — at the black-box levels, through `DistributedApplicationTestingBuilder`
or the Aspire CLI — but never tests the AppHost project itself: no assertion on its types or
annotations, only on what the running app does, read through its endpoints, its resource states,
or the Docker CLI. Below the black-box levels, no project references or starts the AppHost;
`Backlog.ArchitectureTests` only reads its source files as text.

## Expected

- **Scenario names.** A test that proves a `#### Scenario:` is named by its title in snake_case
  (a `/// Scenario:` comment stays allowed); any other test reads as the claim it proves.
- **Example tables.** A rule with cases is a `[Theory]` whose rows a person can review.
- **Rule proofs.** A ruled invariant is proved by a `[ProofFact("<rule-id>")]` knockout test
  (local ADR 0079); a structure invariant keeps its ordinary test.
- **Approval files.** Output is compared with an approved expectation: a file checked in beside the
  test, or an inline constant as `DevbookBlockMarkupTests` does. No approval library is adopted.
- **Architecture tests.** A structure rule is a package-free reflection or text scan in `Backlog.ArchitectureTests`.
- **App-seam tests.** Behaviour behind a port is proved at the use case, on the shared doubles.
- **Journeys.** A requirement a user triggers has a journey in its context's `scenarios.md` or
  `scenarios.<name>.md`, proved in `Backlog.EndToEndTests` until local ADR 0068's C# scenario runner exists.
- **QA agent walk.** A change that runs gets the `qa:qa` walk at the depth its kind sets.

## Backlog's stack

Org ADR 0010 (Testing) sets it (xUnit v3 on Microsoft Testing Platform); local ADR 0068, still
Proposed, records where Backlog differs, and this rule follows it as it stands:

- Doubles are hand-written. When a shared double under `tests/Shared/TestDoubles` implements the
  same interface, reuse it or say above yours `// Differs from <shared double>: <how>`; a module's
  own double for an interface no shared double implements is fine. No NSubstitute, Bogus or Testcontainers.
- Time is `FakeTimeProvider`; a token is `TestContext.Current.CancellationToken`; a poll goes
  through `WaitUntilAsync` in `tests/Shared/Polling.cs`.
- End-to-end is C# `Microsoft.Playwright` under xUnit, behind `BACKLOG_E2E=1`, starting its own
  `aspire start --isolated`; local ADR 0068 keeps C# Playwright, pending its acceptance.
- A closed-box test of the app model sits behind the same `BACKLOG_E2E=1` and starts the AppHost
  through `Aspire.Hosting.Testing`; a persistent container it starts is removed by the test.

## Allowed, gated, not decided

- **Allowed, not required:** hand-written test-data builders (no Bogus); nightly, report-only
  mutation testing; property-based tests; approved schema, contract and story-screenshot files;
  a trace table from claim to test.
- **Gates:** coverage is reported, never a gate. Deterministic counts — queries, allocations,
  payload size — may fail a pull request; wall-clock timings never do.
- **Not decided:** type-level proofs, new analyzers, C4 fitness tests (the `c4` job of
  `devbook-metadata.yml` already checks levels 3–4), generated diagrams, telemetry assertions,
  timing budgets, benchmarks, load tests, CodeQL, model checking.
