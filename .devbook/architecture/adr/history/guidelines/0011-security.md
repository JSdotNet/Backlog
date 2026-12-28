# ADR 0011: Security History

```meta
related: [".devbook/architecture/adr/guidelines/0011-security.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Renumbered from 0008. | app-defaults renumbered its records. |
| 2026-12-20 | Replaced by app-defaults ADR 0008, which holds what was inherited as 0012 (authentication) and 0013 (authorization) and adds rate limiting. | Plan `backlog-solution-refactor` re-imported the app-defaults decisions. |
| 2026-11-25 | The application of local ADR 0093 to the MCP surface and to device and owner identity is built, with its tokenless row (§13). | Plan `zero-trust-auth` landed (#1878, #1971). |
| 2026-11-12 | The MCP listener takes grant tokens only. `BACKLOG_MCP_TOKEN` is accepted under a debug setting that is off by default. | Plan `zero-trust-auth` (#1828). |
| 2026-11-11 | Applied to the MCP surface by local ADR 0093. | The listener's one plaintext token opened every tool (#1753). |
| 2026-09-07 | The sync service denies by default and checks the owner. | Device pairing built the first surface with anything to protect (#413). |
| 2026-08-27 | First imported. | The guidelines moved into the repository from the guidelines MCP server. |
