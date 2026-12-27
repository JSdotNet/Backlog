# ADR 0009: HTTP API History

```meta
related: [".devbook/architecture/adr/guidelines/0009-http-api.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Renumbered from 0007. Hand-written .NET clients over the contracts are the rule, no longer a deviation. | app-defaults renumbered its records and changed the **Clients** rule. |
| 2026-12-20 | Replaced by app-defaults ADR 0007, which also holds what was inherited as 0007 (Minimal APIs) and 0017 (Problem Details). | Plan `backlog-solution-refactor` re-imported the app-defaults decisions. |
| 2026-12-15 | A request a rule refused answers with the field-keyed `errors` extension. | Plan `proven-domain-rules` (#2292) gave the sync pushes' refusals that answer. |
| 2026-11-26 | The OAuth 2.1 authorization server's endpoints are the exception. | Local ADR 0093 §19 makes it. |
| 2026-09-07 | Every endpoint of the sync service answers Problem Details with a `code`. | Device pairing and the Cosmos task replica needed a failure contract. |
| 2026-08-27 | First imported. | The guidelines moved into the repository from the guidelines MCP server. |
