# ADR 0084: The nightly e2e tests and journeys run on a Linux runner with Docker

```meta
date: 2026-12-20
related: [".devbook/arc42/adr/guidelines/0014-testing.md", ".devbook/arc42/adr/0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md", ".devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/arc42/adr/0062-repository-automation-stays-powershell-and-node.md", ".devbook/arc42/07-deployment-view.md#release", ".devbook/tech/tooling.md#github-actions", ".devbook/tech/testing.md#playwright", ".devbook/ai/03-test.md"]
```

The nightly evidence run gains a job on `ubuntu-latest` that runs `Backlog.EndToEndTests`
with Docker: the e2e tests and every journey spec. The Windows job keeps the rest of the
suite and publishes both into one manifest on `evidence/main`.

## Status

```meta
```

Accepted, 2026-12-16, by the repository owner, who chose this option and approved the
record in the flow-spec run that recorded it. Built: the `e2e` job of
`.github/workflows/evidence.yml`.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one. It applies [inherited ADR 0014](guidelines/0014-testing.md): only the E2E
tests run through Aspire, evidence is kept on `evidence/main`, and `policy.testing.level` picks
what blocks.

## Context

```meta
```

**The nightly runs on Windows.** The `nightly` job of `.github/workflows/evidence.yml`
runs at 03:17 UTC on `windows-latest`. It runs `dotnet test` over
`Backlog.WithoutAppHeads.slnf` as TRX, maps the results onto the chapters through
`tools/devbook/evidence-run.mjs`, pushes the run to the orphan branch `evidence/main`,
and then exits with the trace check's code. Journey runs are only carried forward from
the previous `evidence/main`; this runner cannot walk them.

**The e2e project needs Docker.** `tests/Backlog.EndToEndTests` skips every test unless
`BACKLOG_E2E=1`. It starts the Aspire AppHost through the Aspire CLI, which runs the
Cosmos and Azure Storage emulators as Linux containers, and drives Playwright Chromium
(ADR 0068). Its eleven journey specs (`Journeys/`, procedure
`.agents/skills/journey-run.md`) live in the same project and write `run.json` and PNGs
beside each scenarios file. `windows-latest` cannot run Linux containers.

**Level 2 turned the gap into failures.** `policy["testing.level"]` in
`.devbook/config.json` went to 2 on 15 December 2026. At level 2 a skipped or failed
result, or a missing linked test, blocks. The latest scheduled run
([49672076138](https://github.com/JSdotNet/Backlog/actions/runs/49672076138)) had 97
trace errors:

| Flag | Count | Cause |
| --- | --- | --- |
| `skipped` | 60 | e2e results `NotExecuted` on Windows |
| `linked test missing` | 35 | the manifest holds some journey items but not this journey's, so every requirement it proves is flagged |
| `failed` | 2 | unit tests, fixed elsewhere; outside this record |

The repository is public, so GitHub-hosted minutes are not billed, and `ubuntu-latest`
has Docker.

## Decision

```meta
```

### 1. A Linux job runs the e2e project

```meta
```

A second job in `evidence.yml`, on `ubuntu-latest`, builds and runs
`Backlog.EndToEndTests` with `BACKLOG_E2E=1`: the e2e tests and every journey spec. It
uploads its TRX and the journey run folders as a workflow artifact. Its timeout is 90
minutes.

### 2. The Windows job merges both into one manifest

```meta
```

The Windows job keeps the rest of the suite, waits for the Linux job even when it
failed, and maps the Linux TRX and journey runs into the same manifest it publishes to
`evidence/main`.

- **The e2e project's results come from the Linux job alone.** Its skipped copies from
  the Windows run do not count.
- **A journey the Linux job did not walk whole** falls back to the run carried forward
  from `evidence/main`, which keeps its own `ranAt`.

### 3. The trace check stays as it is

```meta
```

The check and its exit code do not change. A failed e2e test or journey part now
blocks at level 2, as any failed test does.

## Why

```meta
```

- **The evidence is what ran tonight.** Every e2e result and journey on `evidence/main`
  comes from the default branch's head, on a schedule, on one known machine image.
- **Level 2 means something for the nightly.** The 60 skips and 35 missing links go;
  what is left blocking is a real failure.
- **The rest of the suite stays where it is.** Several tests guard on
  `OperatingSystem.IsWindows` (the DPAPI envelope of ADR 0102 §7 among them) and would pass
  on Linux without proving anything, so the unit suite keeps its Windows job.

## Rejected

```meta
```

- **Carry e2e TRX and journey runs from local and flow runs into `evidence/main`.**
  Evidence would depend on whoever last ran locally, on another commit and machine, and
  nothing would run them on a schedule.
- **Keep the nightly at testing level 1.** Every flag becomes a warning again, so a
  failed e2e test or journey never blocks and level 2 means nothing for the nightly.
- **Run the whole nightly on `ubuntu-latest`.** The Windows-guarded tests above would
  pass empty, and moving every test at once is a larger change than the gap needs.

## Consequences

```meta
```

- **The nightly finishes later.** An estimate, to confirm on the first run: the Linux
  job adds roughly 30 to 45 minutes of wall time per night.

  | Step | Estimate |
  | --- | --- |
  | Restore and build | about 5 minutes |
  | Cosmos emulator image, about 2.5 GB, pulled cold every run, then its cold start | the largest share |
  | Playwright Chromium install | a few minutes |
  | The e2e suite and the eleven journeys | the rest |

  The Windows job waits for it, so the publish moves back by the same time.
- **Minutes cost nothing today.** If the repository went private, the Linux job would
  bill at the Linux rate.
- **A failed e2e test or journey part fails the nightly.** It is published first, as
  every failure is, and then blocks.
- **The AppHost and the e2e suite must keep starting on Linux.** A Windows-only path or
  resource in either would skip again and show up as `skipped` flags.
- **Fallback.** If `ubuntu-latest` proves unable, a self-hosted Linux runner with Docker
  takes the job, decided by amending this record.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | Status says the Linux job is built, and cites inherited ADR 0014 (then 0010), which this record applies. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-12-16 | Accepted: a Linux job runs the e2e tests and journeys nightly; the Windows job merges its results into one manifest; the trace check is unchanged. | At testing level 2 the Windows-only nightly reported 97 trace errors, 95 of them from e2e tests and journeys it could not run. |
