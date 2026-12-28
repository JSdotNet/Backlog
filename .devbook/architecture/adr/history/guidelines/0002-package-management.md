# ADR 0002: Package management History

```meta
related: [".devbook/architecture/adr/guidelines/0002-package-management.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Taken over from the app defaults as a record of its own. | app-defaults split its ADR 0001. |
| 2026-12-22 | How Backlog applies it: a package no project references is declared only as an advisory pin, its comment naming the advisory, and a committed lock file resolves it at the declared version. | Carried from main commit c113c549d (PR #2800), which pinned YamlDotNet 18.1.2 past GHSA-r5w3-c3gf-w53h and recorded the rule in the guideline this one replaces, `guidelines/0002-central-package-management.md`. |
