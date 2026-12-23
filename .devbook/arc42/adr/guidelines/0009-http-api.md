# ADR 0009: HTTP API

```meta
date: 2026-12-23
related: [".devbook/arc42/05-building-block-view.md#cloud-service", ".devbook/arc42/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/arc42/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0009 (dated 2026-12-23,
`defaults/arc42/adr/0009-http-api.md`), imported 2026-12-23.

## Decision

**Endpoints** are Minimal APIs, mapped in the file of the use case they expose. Each maps its route and
calls one handler. Controllers are not used. ASP.NET Core generates the OpenAPI document, and Scalar
renders it in development. Authorization, rate limits and tags are set on the route group.

**Validation.** The edge only binds. The handler pipeline checks the attributes on the command or query
([0007](0007-application-layer.md)), so the route group turns the built-in validation off with
`DisableValidation()`.

**Errors.** Every non-success response is RFC 9457 Problem Details with `type`, `title`, `status`,
`detail` and `traceId`. The `ErrorType` of a failure chooses the status, in one exhaustive mapping:

| Outcome | Status |
|---|---|
| Success | 200, 201 with a location, 202 for accepted work, 204 without a body |
| Validation failure | 400, with an `errors` extension |
| Unauthorized, forbidden | 401, 403 |
| Not found | 404 |
| Conflict, a stale version included | 409 |
| Unexpected exception | 500, without internals |

**Clients.** A .NET client inside the app is a thin typed client over the module's `.Contracts`. A client
outside it, or in another language, is generated from the OpenAPI document.

## How Backlog applies it

- `Backlog.Sync.Api` is the only HTTP API, one route group under `/api/sync`. There is no
  controller in the solution.
- An endpoint maps its payload onto a command or query and calls the injected handler. Endpoint filters
  on the group do the shared work: `OwnerScopeFilter` resolves whose data a request is about, and
  `ReplicaFaultFilter` answers the replica's two faults.
- The OpenAPI document and Scalar are mapped in Development only. A deployed service publishes no map of
  its surface.
- `Endpoints/SyncResults.cs` is the one place a `Result` becomes a response. `type` is
  `https://backlog.jsdotnet.dev/problems/{code}`, and a `code` extension carries one of the codes
  `SyncErrorCodes` declares.
- **The devices' clients are thin typed clients** over `Backlog.Modules.Sync.Contracts` and its
  `SyncRoutes`, as the decision asks (local ADR 0087 §13).
- `AddProblemDetails()`, `UseExceptionHandler()` and `UseStatusCodePages()` give an unhandled exception
  and a framework 401 the same shape, each with a `traceId`.
- A domain rule's id is not a published code. This edge translates it to one
  ([local ADR 0079 §3](../0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#3-behaviour-returns-result-coded-by-the-rule-id)).

## Deviations and gaps

**Deviations**, kept on purpose:

- **The OAuth 2.1 authorization server answers RFC 6749 error bodies**
  ([local ADR 0093 §19](../0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#19-a-remote-agent-comes-through-oauth-21-on-the-sync-service)).
  Its endpoints are protocol endpoints, and a connector client reads that shape.
- **Some codes choose their own status**, because the table has no row for them: 413 for a document that
  is too large, 415 for a file type, 429 and 503 for a store or
  channel that cannot answer now. A 401 answers a
  credential that did not match, and a 403 a cursor, a revocation or a
  connector action that belongs to another owner or device.

**Gaps:**

- Endpoints sit in `Endpoints/` in the host, not in the file of their use case.
- Validation also runs at the edge: `AddValidation()` covers the host's own request types, no group calls
  `DisableValidation()`, and endpoints refuse an empty capture or an oversized batch themselves.
- The VS Code extension's TypeScript client is written by hand, not generated.
- An edge check stops at the first rule it finds, so `errors` holds one field.

## History

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Renumbered from 0007. Hand-written .NET clients over the contracts are the rule, no longer a deviation. | app-defaults renumbered its records and changed the **Clients** rule. |
| 2026-12-20 | Replaced by app-defaults ADR 0007, which also holds what was inherited as 0007 (Minimal APIs) and 0017 (Problem Details). | Plan `backlog-solution-refactor` re-imported the app-defaults decisions. |
| 2026-12-15 | A request a rule refused answers with the field-keyed `errors` extension. | Plan `proven-domain-rules` (#2292) gave the sync pushes' refusals that answer. |
| 2026-11-26 | The OAuth 2.1 authorization server's endpoints are the exception. | Local ADR 0093 §19 makes it. |
| 2026-09-07 | Every endpoint of the sync service answers Problem Details with a `code`. | Device pairing and the Cosmos task replica needed a failure contract. |
| 2026-08-27 | First imported. | The guidelines moved into the repository from the guidelines MCP server. |
