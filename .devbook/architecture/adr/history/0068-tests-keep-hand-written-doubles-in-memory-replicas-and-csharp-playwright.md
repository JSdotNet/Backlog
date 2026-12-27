# ADR 0068: Tests keep hand-written doubles, in-memory replicas and C# Playwright History

```meta
related: [".devbook/architecture/adr/0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | Levelled with inherited ADR 0014 (then 0010) as imported again: a C# Playwright suite is no longer a difference, and how that suite starts the app is one. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-12-17 | How the browser suite runs: closed-box tests may start the AppHost through `Aspire.Hosting.Testing`, in `tests/Backlog.Aspire.EndToEndTests` behind `BACKLOG_E2E=1`, and never assert on its types or annotations; the browser suite still starts it through the Aspire CLI. | The person chose Aspire's own testing builder for closed-box tests: a test must not test the AppHost project, but may start it. Plan `orchestrator-pm-roles`'s final check needed one to prove the worktree label. |
| 2026-12-10 | How the browser suite runs through Aspire moves here from chapter 8's **Testing**, which goes. | Devbook contract 46 keeps chapter 8 to concepts applied alike across contexts, and the owner placed testing with its decision record. |
| 2026-11-25 | Proposed: keep hand-written doubles, in-memory replicas and the C# Playwright suite; devbook journeys wait for a C# runner. | Step 15 of plan `app-defaults-rollout` (PR #1967) listed the org ADR 0014 (then 0010) differences as XL and L with no local decision. |
