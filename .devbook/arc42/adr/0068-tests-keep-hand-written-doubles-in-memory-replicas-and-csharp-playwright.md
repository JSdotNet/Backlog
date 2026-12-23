# ADR 0068: Tests keep hand-written doubles, in-memory replicas and C# Playwright

```meta
date: 2026-12-20
related: [".devbook/arc42/adr/guidelines/0014-testing.md", ".devbook/arc42/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/arc42/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/tech/testing.md", ".devbook/ai/03-test.md", ".devbook/arc42/09-architecture-decisions.md"]
c4: [backlog]
```

Backlog's tests keep these choices. All but the browser suite's language differ from
inherited ADR 0014:

- hand-written `Stub*`, `Fake*` and `InMemory*` doubles instead of NSubstitute, and no
  Bogus;
- in-memory replicas instead of throwaway containers for integration tests;
- the C# `Microsoft.Playwright` suite under xUnit, which inherited ADR 0014 now allows, started
  with `aspire start` instead of the testing builder.

## Status

```meta
```

Proposed, 2026-11-25. Plan `app-defaults-rollout`, entry 37 (`backlog-deviation-adrs`).

A **local** decision. It records deliberate differences from
[inherited ADR 0014: Testing](guidelines/0014-testing.md#deviations-and-gaps), as imported on
2026-12-23. The rest of that ADR applies. Plan entry 34 (`backlog-e2e`) moves the E2E setup onto it:
the suite runs `aspire start` isolated, reads its URLs from Aspire, and checks every
resource's error logs. That entry kept C# Playwright and left the choice to this record.

## Context

```meta
```

| Inherited ADR 0014 says | Backlog has | Size of a move |
| --- | --- | --- |
| NSubstitute doubles, Bogus builders | About 4,500 references to hand-written doubles across 38 test projects | XL |
| Real dependencies in throwaway containers | In-memory replicas and stores (`InMemoryTaskStore`, the `*SyncDoubles`); the Cosmos emulator only under the AppHost | L |
| A .NET suite starts the app through Aspire's testing builder | `tests/Backlog.EndToEndTests`, C# xUnit with `Microsoft.Playwright`, starts it with `aspire start` | Not sized |

**Doubles.** The doubles encode behaviour: an in-memory store that honours the
store's contract, a clock, a GitHub that answers like GitHub. Many tests depend on
that behaviour, not only on a canned return. NSubstitute would replace a shared
double with per-test setup that repeats the same behaviour in many places.

**Containers.** The only real dependency in the cloud tier is Cosmos. Its Linux
emulator is slow to start, exhausts Docker subnets when instances pile up, and loses
its data overnight. A container per test run would add minutes and a flaky start to
every run of the suite. The local store is a SQLite file, which the adapter tests
already open for real with no container.

**Playwright.** The E2E suite drives the MAUI-hosted Blazor UI through the web
harnesses and the shared C# page helpers (`DesktopHarness.*`), written in the
language the rest of the repository is. A TypeScript suite would duplicate them.
The cost of staying in C#: devbook's scenario tools find only `*.spec.ts`-style files,
so a journey in a Backlog `scenarios.md` has no spec those tools can derive or run. On
2026-10-15 the person chose a C# scenario runner over a TypeScript suite. That runner
is not built.

## Decision

```meta
```

**Keep**, all three:

1. **Doubles stay hand-written.** A new test reuses the module's existing double, or
   adds one beside it. NSubstitute and Bogus are not added.
2. **Integration tests stay on in-memory replicas** and real SQLite files. Cosmos is
   exercised against the emulator only through the AppHost-run E2E suite.
3. **E2E stays C# `Microsoft.Playwright` under xUnit**, started by its own `aspire
   start` (plan entry 34). Devbook journeys get a C# runner, decided in its own record
   when it is built, not a second suite in TypeScript.

**How the browser suite runs.** Every test lives under `tests/`, as inherited ADR 0014 asks. Unit,
architecture and integration tests run without Aspire. Two closed-box levels start the AppHost.
`tests/Backlog.Aspire.EndToEndTests` starts its app model through `Aspire.Hosting.Testing`'s
`DistributedApplicationTestingBuilder` ([aspire.dev/testing](https://aspire.dev/testing/overview/)),
behind the same `BACKLOG_E2E=1`, and reads what it started from outside, through the Docker CLI
or a resource's endpoint. `WorktreeLabelTests` is its first test, and it removes the persistent
containers it starts. A test may start the AppHost but never tests it: no assertion reads the
AppHost's types or annotations. The browser suite, `tests/Backlog.EndToEndTests`, runs through
the Aspire CLI, as a person runs the app, from its global setup (`E2EAppHost`, an xUnit
assembly fixture):

| Step | What the setup does |
| --- | --- |
| Before the first test | `aspire start --isolated`, detached, then `aspire wait` until `cosmos`, `storage`, `sync` and the three frontends are healthy, then until `sync` answers from Cosmos rather than 503 |
| Each test | reads a frontend's URL from `aspire describe`; no port is written down |
| After the last test | fails on any `aspire otel logs --severity Error` entry of any resource, and on any error line in `aspire logs <frontend>-browser-logs` of the three frontends, that no test declared, then `aspire stop` |

- **Isolated:** Aspire picks the ports and keeps the user secrets apart, so two worktrees
  can run the suite at once.
- **Declared errors:** a test that causes an error on purpose declares it by resource,
  log-id window and message. ConferenceDay stops `sync` while the phone still calls it,
  so the phone's resilience timeouts in that window are expected. The setup declares the
  harnesses' retries on the 503 `sync` answers before Cosmos is ready.
- **Gated:** nothing starts without `BACKLOG_E2E=1`. With `BACKLOG_E2E_ATTACH=1` the suite
  uses this worktree's running AppHost, counts only new errors, and leaves it running.
- **Not yet:** only the tracked browser that a `-browser-logs` child opens writes to its
  stream, and the suite drives its own Chromium, so the browser-log check reads empty
  streams.

## Consequences

```meta
```

- Each double has to keep up with its interface by hand. A compile error points at the
  double when the interface changes.
- A Cosmos behaviour that the in-memory replica gets wrong is caught only by E2E or in
  production. The replica tests have to state the Cosmos behaviour they copy.
- Until the C# scenario runner exists, no devbook journey in this repository has a
  scenario-run result. E2E evidence comes from the xUnit suite.
- An app-defaults review reads this record for the rows of inherited ADR 0014.

## Rejected

```meta
```

- **Move to NSubstitute and Bogus (XL).** Rewriting about 4,500 references buys a
  library, not a defect fixed.
- **Testcontainers for Cosmos (L).** It brings the emulator's start-up time and
  flakiness into every integration run.
- **Port the E2E suite to `@playwright/test` (L).** It would give devbook's scenario
  tools a suite to run. It would also duplicate the C# harness helpers in TypeScript,
  against the person's 2026-10-15 choice.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | Levelled with inherited ADR 0014 (then 0010) as imported again: a C# Playwright suite is no longer a difference, and how that suite starts the app is one. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-12-17 | How the browser suite runs: closed-box tests may start the AppHost through `Aspire.Hosting.Testing`, in `tests/Backlog.Aspire.EndToEndTests` behind `BACKLOG_E2E=1`, and never assert on its types or annotations; the browser suite still starts it through the Aspire CLI. | The person chose Aspire's own testing builder for closed-box tests: a test must not test the AppHost project, but may start it. Plan `orchestrator-pm-roles`'s final check needed one to prove the worktree label. |
| 2026-12-10 | How the browser suite runs through Aspire moves here from chapter 8's **Testing**, which goes. | Devbook contract 46 keeps chapter 8 to concepts applied alike across contexts, and the owner placed testing with its decision record. |
| 2026-11-25 | Proposed: keep hand-written doubles, in-memory replicas and the C# Playwright suite; devbook journeys wait for a C# runner. | Step 15 of plan `app-defaults-rollout` (PR #1967) listed the org ADR 0014 (then 0010) differences as XL and L with no local decision. |
