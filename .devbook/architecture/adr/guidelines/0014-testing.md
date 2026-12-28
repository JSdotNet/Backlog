# ADR 0014: Testing

```meta
related: [".devbook/tech/testing.md", ".devbook/architecture/adr/0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md", ".devbook/architecture/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0014 (dated 2026-12-23,
`defaults/arc42/adr/0014-testing.md`), imported 2026-12-23.

## Decision

**Every test proves one claim at the lowest level that shows it.** A claim is something the devbook
writes down: a requirement, an invariant, a contract, a structure rule or a quality attribute.

| Level | Drives through | Proves |
|---|---|---|
| Static proof | Compiler, analyzers, architecture tests | Structure, boundaries, impossible states |
| Unit | A type's public methods | Invariants, rules over values |
| App seam | A use case through its handler, ports faked | Requirements and their scenarios |
| Component | A rendered component, with bUnit | What a component shows and answers |
| Integration | HTTP through `WebApplicationFactory`, real dependencies | Contracts, adapters, persistence, the handler pipeline |
| E2E | The UI, against the whole app under Aspire | The few journeys the app lives by |
| Exploratory | A person or an agent | What nobody wrote down yet |

- A new test is seen to fail before the change that makes it pass.
- Coverage is reported, never a gate. A deterministic count may gate; a timing never does.
- xUnit v3 on Microsoft Testing Platform, NSubstitute for doubles and Bogus for test data.
- Every named domain rule has a `[ProofFact]` knockout proof. Mutation testing is not adopted.
- Integration tests run real dependencies in throwaway containers and never start the AppHost.
- Only E2E tests run through Aspire: own ports per worktree, no hard-coded URL, and a server-side or
  browser error fails the run.
- A service the app does not own has a fake for integration tests and a harness for local runs.
- Evidence is kept on the orphan branch `evidence/main`.
- `policy.testing.level` in `.devbook/config.json` picks which findings block: 1 Foundation,
  2 Traceable, 3 Reviewable, 4 Guarded.

## How Backlog applies it

- `.agents/rules/testing.md` is the working rule for a change, and `policy.testing.level` is 2.
- Tests run on xUnit v3 and Microsoft Testing Platform, in projects under `tests/`. Components and
  screens are tested with bUnit.
- `Backlog.ArchitectureTests` holds the structure rules.
- Domain rules carry `[ProofFact]` proofs from `JSdotNet.Domain.Testing`
  ([local ADR 0079 §4](../0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#4-a-rule-is-proved-by-a-knockout-test)).
- The sync service is hosted in-process with `WebApplicationFactory`.
- `Backlog.EndToEndTests` drives the harnesses with `Microsoft.Playwright` in C#, its journeys included.
  `Backlog.Aspire.EndToEndTests` starts the app model through `Aspire.Hosting.Testing`.
- The pull request workflow publishes a coverage report, and no build fails on it.
- The evidence procedures sit in `.agents/skills/`, and `evidence.yml` publishes to `evidence/main`.

## Deviations and gaps

**Deviations** ([local ADR 0068](../0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md)):

- Doubles and test data are hand-written. NSubstitute and Bogus are not used.
- Integration tests use in-memory replicas and real SQLite files, not containers. Cosmos DB is exercised
  only through the emulator in the E2E suite.
- The browser suite starts the app with `aspire start`, not through the testing builder the decision names
  for an xUnit suite.
