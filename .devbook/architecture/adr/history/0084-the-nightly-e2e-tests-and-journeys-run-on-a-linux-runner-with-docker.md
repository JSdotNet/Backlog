# ADR 0084: The nightly e2e tests and journeys run on a Linux runner with Docker History

```meta
related: [".devbook/architecture/adr/0084-the-nightly-e2e-tests-and-journeys-run-on-a-linux-runner-with-docker.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | Status says the Linux job is built, and cites inherited ADR 0014 (then 0010), which this record applies. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-12-16 | Accepted: a Linux job runs the e2e tests and journeys nightly; the Windows job merges its results into one manifest; the trace check is unchanged. | At testing level 2 the Windows-only nightly reported 97 trace errors, 95 of them from e2e tests and journeys it could not run. |
